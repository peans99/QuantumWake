using Quantumwake.Core.State;
using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// Cash on hand: the last balance a screenshot showed, carried forward by the
/// ledger's movements since.
/// </summary>
/// <remarks>
/// The ledger is a movement record and <c>Game.log</c> never states a total,
/// so this is the one figure on the Ledger that does not come from the logs.
/// What is defended is the arithmetic and the provenance: the figure is the
/// screen's, the movement is the ledger's after that moment and not before,
/// and a reading the pilot has set aside carries nothing.
/// </remarks>
public class WalletStandingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qw-wallet-standing-" + Guid.NewGuid().ToString("N"));
    private readonly SessionStore _sessions = new(":memory:");
    private readonly LogLibrary _library;
    private readonly ScreenReadingStore _readings;

    public WalletStandingTests()
    {
        _library = new LogLibrary(_sessions);
        _readings = new ScreenReadingStore(_dir);
    }

    public void Dispose()
    {
        _sessions.Dispose();
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static readonly DateTimeOffset Shot = new(2026, 9, 11, 0, 53, 54, TimeSpan.Zero);

    private void Trades(params CommodityTrade[] trades) =>
        _sessions.Save(
            new SessionSummary
            {
                Id = "s1",
                SourceFile = "s1.log",
                StartedAt = Shot.AddHours(-2),
                EndedAt = Shot.AddHours(2),
                Handle = "nekron",
                Trades = trades,
            },
            "fingerprint:s1");

    private static CommodityTrade Sale(DateTimeOffset at, decimal amount) =>
        new(at, "SCShop_Admin_lt_base_g", amount, 96, IsSell: true, Mode: null);

    private static CommodityTrade Buy(DateTimeOffset at, decimal amount) =>
        new(at, "SCShop_Admin_lt_base_g", amount, 96, IsSell: false, Mode: null);

    private void Read(string shot, DateTimeOffset at, long? balance, bool dismissed = false) =>
        _readings.Add(new ScreenSighting(shot, at, ScreenKind.Kiosk, "a kiosk", [], null, null, null,
            new WalletReading(balance, balance is null ? "abbreviated" : null), [], 100, Dismissed: dismissed));

    // ---- The game's own figure, from telemetry (1.2.75) ----

    private TelemetryWalletStore Game(params (DateTimeOffset At, long Balance)[] points)
    {
        var store = new TelemetryWalletStore(_dir);
        foreach (var (at, balance) in points) store.Note(at, balance);
        return store;
    }

    [Fact]
    public void The_games_figure_wins_when_it_is_newer_than_the_screen()
    {
        Trades(Buy(Shot.AddMinutes(10), 42_000));
        Read("a.jpg", Shot, 2_092_773);
        var game = Game((Shot.AddMinutes(20), 2_050_000));

        var standing = WalletStandings.Now(_readings, _library, game, Shot.AddMinutes(20).AddSeconds(3))!;

        Assert.Equal(WalletStanding.Telemetry, standing.Source);
        Assert.Equal(2_050_000, standing.Balance);
        Assert.Null(standing.Shot);
        Assert.Equal(0, standing.MovementsSince);   // the buy came before the game's figure
        Assert.True(standing.Live);
    }

    [Fact]
    public void A_newer_screenshot_wins_over_an_old_game_figure()
    {
        var game = Game((Shot.AddHours(-3), 1_000_000));
        Read("a.jpg", Shot, 2_092_773);

        var standing = WalletStandings.Now(_readings, _library, game)!;

        Assert.Equal(WalletStanding.Screen, standing.Source);
        Assert.Equal(2_092_773, standing.Balance);
    }

    [Fact]
    public void A_game_figure_from_a_while_ago_is_not_live_and_is_carried_by_the_ledger()
    {
        var game = Game((Shot, 2_000_000));
        Trades(Sale(Shot.AddMinutes(30), 12_000));

        var standing = WalletStandings.Now(_readings, _library, game, Shot.AddHours(1))!;

        Assert.False(standing.Live);
        Assert.Equal(1, standing.MovementsSince);
        Assert.Equal(2_012_000, standing.Estimate);
    }

    [Fact]
    public void An_unchanged_balance_is_one_point_and_only_its_seen_time_moves()
    {
        var game = Game((Shot, 2_000_000), (Shot.AddSeconds(1), 2_000_000), (Shot.AddMinutes(5), 2_000_000));

        Assert.Single(game.Points);
        Assert.Equal(Shot.AddMinutes(5), game.Last!.Value.SeenAt);
        Assert.Single(new TelemetryWalletStore(_dir).Points);
    }

    [Fact]
    public void A_change_with_a_matching_line_is_logged_and_one_without_is_not()
    {
        // A sale the log has, then a fee it does not.
        Trades(Sale(Shot.AddSeconds(2), 12_000));
        var game = Game((Shot, 2_000_000), (Shot.AddSeconds(3), 2_012_000), (Shot.AddMinutes(4), 2_009_500));

        var unlogged = WalletMoves.Unlogged(game.Points, _library.Ledger());

        var move = Assert.Single(unlogged);
        Assert.Equal(-2_500, move.Amount);
        Assert.Equal(Shot.AddSeconds(3), move.From);
        Assert.Equal(Shot.AddMinutes(4), move.To);
    }

    [Fact]
    public void Two_lines_a_second_apart_are_set_against_their_own_changes()
    {
        Trades(Buy(Shot.AddSeconds(1), 500), Sale(Shot.AddSeconds(2), 1_000));
        var game = Game((Shot, 10_000), (Shot.AddSeconds(1), 9_500), (Shot.AddSeconds(2), 10_500));

        Assert.Empty(WalletMoves.Unlogged(game.Points, _library.Ledger()));
    }

    [Fact]
    public void A_line_the_balance_never_showed_leaves_only_the_difference()
    {
        // A sale logged for 12,000 that paid 11,000: 1,000 is what the log got wrong.
        Trades(Sale(Shot.AddMinutes(1), 12_000));
        var game = Game((Shot, 100_000), (Shot.AddMinutes(10), 111_000));

        Assert.Equal(-1_000, Assert.Single(WalletMoves.Unlogged(game.Points, _library.Ledger())).Amount);
    }

    [Fact]
    public void Nothing_read_means_no_standing_rather_than_a_zero()
    {
        Trades(Sale(Shot.AddHours(-1), 100_000));

        Assert.Null(WalletStandings.Now(_readings, _library));
    }

    /// <summary>
    /// This install's own figure, on the day the kiosk first read in full.
    /// The movement before the shot is already inside the balance the screen
    /// showed; only what came after carries it forward.
    /// </summary>
    [Fact]
    public void The_screen_is_the_figure_and_only_the_movement_since_carries_it()
    {
        Trades(
            Sale(Shot.AddHours(-1), 500_000),
            Buy(Shot.AddMinutes(10), 42_000),
            Sale(Shot.AddMinutes(30), 12_000));
        Read("ScreenShot-2026-09-10_20-53-54-CF5.jpg", Shot, 2_092_773);

        var standing = WalletStandings.Now(_readings, _library)!;

        Assert.Equal(2_092_773, standing.Balance);
        Assert.Equal("ScreenShot-2026-09-10_20-53-54-CF5.jpg", standing.Shot);
        Assert.Equal(Shot, standing.ShotAt);
        Assert.Equal(-30_000, standing.MovedSince);
        Assert.Equal(2, standing.MovementsSince);
        Assert.Equal(2_062_773, standing.Estimate);
    }

    [Fact]
    public void With_nothing_moved_since_the_estimate_is_the_figure_itself()
    {
        Trades(Sale(Shot.AddHours(-1), 500_000));
        Read("a.jpg", Shot, 2_092_773);

        var standing = WalletStandings.Now(_readings, _library)!;

        Assert.Equal(0, standing.MovedSince);
        Assert.Equal(0, standing.MovementsSince);
        Assert.Equal(2_092_773, standing.Estimate);
    }

    [Fact]
    public void An_empty_ledger_still_carries_the_figure()
    {
        Read("a.jpg", Shot, 2_092_773);

        var standing = WalletStandings.Now(_readings, _library)!;

        Assert.Equal(2_092_773, standing.Estimate);
        Assert.Equal(0, standing.MovementsSince);
    }

    /// <summary>
    /// A newer reading the pilot has set aside is not the newest word: the one
    /// before it is, and the movement counts from that one.
    /// </summary>
    [Fact]
    public void A_dismissed_reading_gives_way_to_the_one_before_it()
    {
        Trades(Buy(Shot.AddMinutes(10), 42_000));
        Read("older.jpg", Shot, 2_092_773);
        Read("misread.jpg", Shot.AddMinutes(20), 209_277, dismissed: true);

        var standing = WalletStandings.Now(_readings, _library)!;

        Assert.Equal("older.jpg", standing.Shot);
        Assert.Equal(2_092_773, standing.Balance);
        Assert.Equal(-42_000, standing.MovedSince);
    }
}
