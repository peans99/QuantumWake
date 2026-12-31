using Microsoft.Extensions.Logging.Abstractions;
using Quantumwake.Core.Locations;
using Quantumwake.Core.State;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// The balance and the map footer's cross-check, left to the game's telemetry
/// while a fresh frame has them, and what happens to the money check when one
/// takes over from the other.
/// </summary>
public sealed class ScreenBalanceStandDownTests : IDisposable
{
    private static readonly ScreenTextLine Figure = new("3,958,160", 990, 1294, 25);
    private static readonly ScreenTextLine[] Map = ScreenFrameFixtures.Map;

    /// <summary>The bar alone, as on the home screen.</summary>
    private static readonly ScreenTextLine[] Home = [.. Map.Where(l => l.Top > 1300)];

    private readonly string _root = Path.Combine(Path.GetTempPath(), "qw-balance-" + Guid.NewGuid().ToString("N"));
    private readonly SessionStore _store = new(":memory:");
    private readonly LogLibrary _library;
    private readonly ScreenReadingStore _readings;
    private readonly TelemetryWalletStore _wallet;
    private readonly Clock _clock = new();
    private readonly Screen _screen = new();
    private readonly TelemetryService _telemetry;
    private readonly ScreenInsightService _insight;
    private readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    public ScreenBalanceStandDownTests()
    {
        Directory.CreateDirectory(_root);
        _library = new LogLibrary(_store);
        _readings = new ScreenReadingStore(Path.Combine(_root, "data"));
        _wallet = new TelemetryWalletStore(_root);
        _telemetry = new TelemetryService(new TelemetryStore(_root), NullLogger<TelemetryService>.Instance,
            gameRunning: () => false, clock: _clock);
        _insight = new ScreenInsightService(_library, _readings, _screen, stream: _telemetry.Fresh, gameWallet: _wallet);
    }

    public void Dispose()
    {
        _store.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    // ---- the balance ----

    [Fact]
    public async Task With_a_balance_in_the_stream_there_is_no_second_look_and_the_reading_says_why()
    {
        _screen.Lines = Map;
        Stream(Balance(1_250_000));

        var read = await Shot("a.jpg");

        Assert.Equal(0, _screen.Patches);
        Assert.Null(read.Wallet!.Balance);
        Assert.Equal(StreamCover.BalanceLeft, read.Wallet.Trouble);
        var check = Check(read, "Wallet");
        Assert.Equal(("unchecked", StreamCover.BalanceLeft), (check.Verdict, check.Note));
        Assert.Null(_readings.LastWallet());
    }

    [Fact]
    public async Task Without_a_stream_and_once_it_is_stale_the_second_look_is_taken()
    {
        _screen.Lines = Map;
        Assert.Equal(3_958_160, (await Shot("a.jpg")).Wallet!.Balance);
        var looks = _screen.Patches;
        Assert.True(looks >= WalletSecondLook.Agreement);

        Stream(Balance(1_250_000));
        await Shot("b.jpg");
        Assert.Equal(looks, _screen.Patches);

        _clock.Now += TimeSpan.FromSeconds(3);
        Assert.Equal(3_958_160, (await Shot("c.jpg")).Wallet!.Balance);
        Assert.True(_screen.Patches > looks);
    }

    /// <summary>The main menu, most of a loading screen, and a wallet at exactly zero.</summary>
    [Fact]
    public async Task A_fresh_frame_with_no_balance_leaves_the_reader_on()
    {
        _screen.Lines = Map;
        Stream(Frame(("game.state", "LOADING"), ("actor.state.locomotion", "SEATED")));

        Assert.Equal(3_958_160, (await Shot("a.jpg")).Wallet!.Balance);
        Assert.NotNull(_readings.LastWallet());
    }

    [Fact]
    public async Task A_kiosk_loses_its_balance_and_keeps_its_rows_and_prices()
    {
        _screen.Lines = ScreenKioskFixtures.OwnBuySide;
        var before = await Shot("a.jpg");
        Assert.Equal(2_092_773, before.Wallet!.Balance);

        Stream(Balance(1_250_000));
        var during = await Shot("b.jpg");

        Assert.Equal(ScreenKind.Kiosk, during.Kind);
        Assert.Null(during.Wallet!.Balance);
        Assert.Null(during.Kiosk!.BalanceRead);
        Assert.NotEmpty(during.Kiosk.Rows);
        Assert.Contains(during.Kiosk.Rows, r => r.Price is not null);
        Assert.Equal(before.Kiosk!.Rows, during.Kiosk.Rows);
        Assert.Equal(before.Kiosk.CargoCapacity, during.Kiosk.CargoCapacity);
        Assert.Equal("a.jpg", _readings.LastWallet()!.Shot);
    }

    [Fact]
    public async Task A_refinery_loses_its_funds_and_keeps_the_rest()
    {
        _screen.Lines = MiningFrames.F_23_08_03_23B_Whole;
        Assert.Equal(867_190, (await Shot("a.jpg")).Wallet!.Balance);

        Stream(Balance(1_250_000));
        var during = await Shot("b.jpg");
        Assert.Null(during.Wallet!.Balance);
        Assert.Equal(5339, during.Refinery!.CapacityPercent);

        _screen.Lines = MiningFrames.F_23_08_18_EFC_Whole;
        Assert.Equal(6, (await Shot("c.jpg")).Refinery!.Lots.Count);
    }

    /// <summary>What the game says now is not what it said on the evening an old picture was taken.</summary>
    [Fact]
    public async Task A_picture_out_of_the_archive_is_read_as_ever()
    {
        _screen.Lines = Map;
        Stream(Balance(1_250_000, "Stanton", "Lorville"));

        var read = await Shot("old.jpg", _now.AddDays(-3));

        Assert.Equal(3_958_160, read.Wallet!.Balance);
        Assert.NotEqual("not compared", Check(read, "Where you were").Belief);
    }

    // ---- the money check across a handover ----

    /// <summary>
    /// A screen figure, an evening on the stream while the balance fell by half
    /// a million, and the first figure read once it stops.
    /// </summary>
    [Fact]
    public async Task The_first_figure_after_the_stream_is_checked_against_the_games_and_not_the_old_screen_one()
    {
        Ledger();
        Kept("before.jpg", _now.AddHours(-2), 4_458_160);
        _wallet.Note(_now.AddMinutes(-90), 4_458_160);
        _wallet.Note(_now.AddMinutes(-60), 3_958_160);
        _wallet.Note(_now.AddMinutes(-1), 3_958_160);
        _screen.Lines = [Figure, .. Map];

        var check = Check(await Shot("after.jpg"), "Wallet");

        Assert.Equal("agrees", check.Verdict);
    }

    [Fact]
    public async Task Money_that_moved_after_the_stream_stopped_is_still_found_and_dated_from_it()
    {
        Ledger();
        Kept("before.jpg", _now.AddHours(-2), 4_458_160);
        _wallet.Note(_now.AddMinutes(-60), 3_968_160);
        _screen.Lines = [Figure, .. Map];

        var check = Check(await Shot("after.jpg"), "Wallet");

        Assert.Equal("differs", check.Verdict);
        Assert.Contains("10,000 aUEC left", check.Note);
        Assert.Contains("the game's telemetry last gave the balance", check.Note);
    }

    [Fact]
    public async Task A_second_figure_after_the_stream_is_checked_against_the_first()
    {
        Ledger();
        _wallet.Note(_now.AddMinutes(-60), 9_999_999);
        Kept("first.jpg", _now.AddMinutes(-10), 3_958_160);
        _screen.Lines = [Figure, .. Map];

        Assert.Equal("agrees", Check(await Shot("second.jpg"), "Wallet").Verdict);
    }

    /// <summary>The other way: the stream starts on a balance far from the last screen one, and nothing is said of it off a screen.</summary>
    [Fact]
    public async Task When_the_stream_starts_nothing_is_said_to_have_moved()
    {
        Ledger();
        Kept("before.jpg", _now.AddMinutes(-5), 1_000_000);
        Stream(Balance(3_958_160));
        _screen.Lines = [Figure, .. Map];

        Assert.Equal("unchecked", Check(await Shot("after.jpg"), "Wallet").Verdict);
    }

    [Fact]
    public void The_games_figure_as_of_a_moment_is_dated_by_when_it_last_held()
    {
        var t = _now.AddHours(-1);
        Assert.Null(_wallet.Before(t));
        _wallet.Note(t, 100);
        _wallet.Note(t.AddSeconds(60), 100);
        _wallet.Note(t.AddSeconds(90), 200);
        _wallet.Note(t.AddSeconds(150), 200);

        Assert.Null(_wallet.Before(t));
        Assert.Equal(new WalletBaseline(t.AddSeconds(80), 100, FromGame: true), _wallet.Before(t.AddSeconds(80)));
        Assert.Equal(new WalletBaseline(t.AddSeconds(120), 200, FromGame: true), _wallet.Before(t.AddSeconds(120)));
        Assert.Equal(new WalletBaseline(t.AddSeconds(150), 200, FromGame: true), _wallet.Before(t.AddDays(1)));
    }

    // ---- cash on hand ----

    [Fact]
    public void A_screen_figure_from_just_before_the_stream_gives_way_to_it_and_one_after_it_wins()
    {
        var up = _now.AddMinutes(-10);
        Kept("before.jpg", up.AddSeconds(-1), 1_000_000);
        _wallet.Note(up, 3_958_160);

        var live = WalletStandings.Now(_readings, _library, _wallet, up.AddSeconds(1))!;
        Assert.Equal((WalletStanding.Telemetry, 3_958_160L, true), (live.Source, live.Balance, live.Live));

        // Stopped, nothing read since: the game's last, dated, no longer called live.
        var later = WalletStandings.Now(_readings, _library, _wallet, up.AddMinutes(5))!;
        Assert.Equal((WalletStanding.Telemetry, up, false), (later.Source, later.ShotAt, later.Live));

        Kept("after.jpg", up.AddMinutes(6), 3_900_000);
        Assert.Equal(WalletStanding.Screen, WalletStandings.Now(_readings, _library, _wallet, up.AddMinutes(7))!.Source);
    }

    // ---- the map ----

    [Fact]
    public async Task The_log_is_not_set_against_the_map_while_the_game_names_the_place()
    {
        Session();
        _screen.Lines = Map;
        Assert.Equal("differs", Check(await Shot("a.jpg"), "Where you were").Verdict);

        Stream(Balance(1, "Pyro", "Dudley & Daughters"));
        var read = await Shot("b.jpg");

        var check = Check(read, "Where you were");
        Assert.Equal(("unchecked", "not compared"), (check.Verdict, check.Belief));
        Assert.Equal((-155.25, 68.33, "DUDLEY & DAUGHTERS"), (read.Map!.Longitude, read.Map.Gigametres, read.Map.PlaceRead));
        Assert.Contains(read.Checks, c => c.Subject == "Contracts");

        _clock.Now += TimeSpan.FromSeconds(3);
        Assert.Equal("differs", Check(await Shot("c.jpg"), "Where you were").Verdict);
    }

    [Fact]
    public async Task A_frame_that_names_no_place_leaves_the_map_check_on()
    {
        Session();
        _screen.Lines = Map;
        Stream(Balance(1));
        Assert.Equal("differs", Check(await Shot("a.jpg"), "Where you were").Verdict);

        // A loading screen's hierarchy is not where the pilot is.
        Stream(Frame(("game.state", "LOADING"), ("actor.state.location.hierarchy[0].display_name", "Stanton")));
        Assert.Equal("differs", Check(await Shot("b.jpg"), "Where you were").Verdict);
    }

    // ---- the live loop ----

    [Fact]
    public async Task Live_a_screen_kept_for_its_balance_alone_is_not_kept_and_the_frame_log_says_why()
    {
        var settings = new LiveScreenStore(_root);
        settings.Answer(true);
        var frames = new LiveFrameLog(Path.Combine(_root, "live"));
        var live = new LiveScreenService(settings, _insight, _readings, NullLogger<LiveScreenService>.Instance, new Taken(), frames,
            fights: new CombatLog(Path.Combine(_root, "combat")), rocks: new RockLog(Path.Combine(_root, "rocks")),
            strays: new StrayBarCatcher(Path.Combine(_root, "strays")), telemetry: _telemetry);
        async Task Steps(int n) { for (var i = 0; i < n; i++) await live.Step(Path.Combine(_root, "frame.bmp"), CancellationToken.None); }

        _screen.Lines = Home;
        Stream(Balance(3_958_160, "Stanton"));
        await Steps(6);
        Assert.Empty(_readings.All());
        Assert.Equal(0, _screen.Patches);

        _clock.Now += TimeSpan.FromSeconds(3);
        await Steps(6);
        Assert.Equal(3_958_160, Assert.Single(_readings.All()).Wallet!.Balance);

        var gates = File.ReadAllLines(frames.PathFor(DateTimeOffset.Now)).Where(l => l.Contains(",gate,Balance,") || l.Contains(",gate,Map check,"))
            .Select(l => l.Split(',')[^1].Trim('"')).ToArray();
        Assert.Equal(["not read: the stream carries it", "not read: the stream names the place",
            "read: no balance in the stream", "read: no place in the stream"], gates);
    }

    // ---- the bench ----

    private async Task<ScreenSighting> Shot(string name, DateTimeOffset? taken = null)
    {
        var path = Path.Combine(_root, name);
        File.WriteAllBytes(path, [0xFF, 0xD8]);
        if (taken is { } at) File.SetLastWriteTimeUtc(path, at.UtcDateTime);
        var read = await _insight.ReadShotAsync(path);
        Assert.Equal(name, _readings.All()[0].Shot);
        return read;
    }

    private static ScreenCheck Check(ScreenSighting read, string subject) => Assert.Single(read.Checks, c => c.Subject == subject);

    private void Kept(string shot, DateTimeOffset at, long balance) =>
        _readings.Add(new ScreenSighting(shot, at, ScreenKind.MobiGlas, "", [], null, null, null, new WalletReading(balance, null), [], 1));

    /// <summary>A ledger with something in it, all from before any of this.</summary>
    private void Ledger() => Save(_now.AddDays(-2), _now.AddDays(-2).AddHours(1),
        trades: [new CommodityTrade(_now.AddDays(-2).AddMinutes(5), "SCShop_Admin_lt_base_g", 1_000, 96, IsSell: true, Mode: null)]);

    private void Session() => Save(_now.AddHours(-1), _now.AddHours(1),
        [new LocationVisit(_now.AddMinutes(-30), "Stanton4_NewBabbage", "New Babbage", "Stanton", "microTech", LocationKind.City)]);

    private void Save(DateTimeOffset from, DateTimeOffset to, LocationVisit[]? visits = null, CommodityTrade[]? trades = null) =>
        _store.Save(new SessionSummary
        {
            Id = "s", SourceFile = "s.log", StartedAt = from, EndedAt = to, Handle = "tester", Locations = visits ?? [], Trades = trades ?? [],
        }, "fingerprint:s");

    private void Stream(TelemetryFrame frame)
    {
        _telemetry.Set(TelemetryLink.Streaming, null);
        _telemetry.Take(frame);
    }

    private static TelemetryFrame Balance(long balance, params string[] place) => Frame(
        [("actor.state.locomotion", "ON_FOOT"), (StreamCover.BalancePath, balance),
         .. place.Select((name, i) => ($"actor.state.location.hierarchy[{i}].display_name", (object)name))]);

    private static TelemetryFrame Frame(params (string Path, object Value)[] values) =>
        TelemetryFrame.Decode(TelemetryEncoder.Encode(values.ToDictionary(v => v.Path, v => v.Value), []));

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Taken : IGameScreenCapture
    {
        public GameCapture Capture(string path) => new(true, null, 3440, 1440);
    }

    /// <summary>The whole frame has whatever it is given; the wallet's panel, read up close, always has the figure.</summary>
    private sealed class Screen : IScreenReader
    {
        public ScreenTextLine[] Lines = [];
        public int Patches;

        public Task<IReadOnlyList<ScreenTextLine>> ReadAsync(string imagePath, CancellationToken token = default) =>
            Task.FromResult<IReadOnlyList<ScreenTextLine>>(Lines);

        public Task<IReadOnlyList<ScreenTextLine>> ReadAsync(
            string imagePath, ScreenPatch patch, ScreenTreatment treatment, CancellationToken token = default)
        {
            if (patch != ScreenFrames.WalletPanel(Lines)) return Task.FromResult<IReadOnlyList<ScreenTextLine>>([]);
            Patches++;
            return Task.FromResult<IReadOnlyList<ScreenTextLine>>([Figure]);
        }
    }
}
