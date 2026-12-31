using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Quantumwake.Core.Events;
using Quantumwake.Core.State;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;
using Quantumwake.LogSim;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// Where the pilot is and what the game is doing, decided once on the server
/// (1.4.74): a fresh frame wins, a stale one leaves the log's answer with its
/// confidence, and with telemetry off nothing differs from before.
/// </summary>
public sealed class NowWhereTests : IDisposable
{
    private readonly SessionStore _sessions = new(":memory:");
    private readonly string _dir = Directory.CreateTempSubdirectory("qw-where-").FullName;

    public void Dispose()
    {
        _sessions.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static readonly DateTimeOffset T0 = new(2026, 12, 30, 20, 0, 0, TimeSpan.Zero);

    private static TelemetryFrame F(params (string Path, object Value)[] values) =>
        TelemetryFrame.Decode(TelemetryEncoder.Encode(values.Select(v => new KeyValuePair<string, object>(v.Path, v.Value))));

    private static readonly TelemetryFrame AtTressler = F(
        ("actor.state.locomotion", "ON_FOOT"),
        ("actor.state.location.hierarchy[0].display_name", "Stanton System"),
        ("actor.state.location.hierarchy[1].display_name", "Stanton"),
        ("actor.state.location.hierarchy[2].display_name", "microTech"),
        ("actor.state.location.hierarchy[3].display_name", "Port Tressler"));

    private static PlayerLocation LogAt(string id)
    {
        var machine = new LocationStateMachine();
        machine.Apply(new LocationInventoryEvent(T0, "nekron", id));
        return machine.State;
    }

    private static NowWhere? Where(TelemetryFrame? frame, PlayerLocation log) =>
        NowWhere.Resolve(GameSays.From(frame), GamePhase.Of(frame), log);

    [Fact]
    public void The_games_place_wins_and_has_no_confidence_to_state()
    {
        var where = Where(AtTressler, LogAt("RR_P3_L1"))!;

        Assert.Equal((NowWhere.FromGame, "Port Tressler", "Stanton System", null), (where.Source, where.Place, where.System, where.Confidence));
        Assert.Equal(["Stanton System", "microTech", "Port Tressler"], where.Chain);
        Assert.Equal(["microTech", "Stanton System"], where.Within);
        Assert.Equal((NowWhere.AtPlace, null), (where.Kind, where.LastKnown));
    }

    private static TelemetryFrame Named(params string[] names) =>
        F([("actor.state.locomotion", "SEATED"), .. names.Select((n, i) => ($"actor.state.location.hierarchy[{i}].display_name", (object)n))]);

    /// <summary>Open space, as the stream says it: the system alone, or with its star. The log's station is offered as the last one, not as the place.</summary>
    [Theory]
    [InlineData("Nyx System")]
    [InlineData("Stanton System", "Stanton")]
    [InlineData("Stanton")]
    public void The_system_alone_is_open_space_and_is_said_once(params string[] names)
    {
        var log = LogAt("RR_P3_L1");
        var where = Where(Named(names), log)!;

        Assert.Equal((NowWhere.FromGame, NowWhere.InSpace, "Open space", names[0]), (where.Source, where.Kind, where.Place, where.System));
        Assert.Equal([names[0], "Open space"], where.Chain);
        Assert.Equal([names[0]], where.Within);
        Assert.Equal((log.Current!.DisplayName, null), (where.LastKnown, where.Confidence));
        Assert.Null(Where(Named(names), PlayerLocation.Unknown)!.LastKnown);
    }

    [Theory]
    [InlineData("microTech", "Stanton System", "Stanton", "microTech")]
    [InlineData("Daymar", "Stanton System", "Stanton", "Crusader", "Daymar")]
    [InlineData("Nyx I", "Nyx System", "Nyx", "Nyx I")]
    public void A_planet_with_nothing_named_on_it_is_a_body_with_the_last_place_beside_it(string body, params string[] names)
    {
        var where = Where(Named(names), LogAt("RR_P3_L1"))!;

        Assert.Equal((NowWhere.AtBody, body), (where.Kind, where.Place));
        Assert.Equal(names[0], where.Within[^1]);
        Assert.NotNull(where.LastKnown);
    }

    /// <summary>As deep as a planet, and not one: it is a place, and needs no last one.</summary>
    [Theory]
    [InlineData("Nyx System", "Nyx", "Stanton Gateway")]
    [InlineData("Stanton", "Port Tressler")]
    [InlineData("Port Tressler")]
    public void A_station_at_the_star_or_without_its_system_is_a_place(params string[] names)
    {
        var where = Where(Named(names), LogAt("RR_P3_L1"))!;

        Assert.Equal((NowWhere.AtPlace, names[^1], null), (where.Kind, where.Place, where.LastKnown));
        Assert.Equal(where.Chain.Count, where.Chain.Distinct().Count());
        Assert.DoesNotContain("Nyx", where.Chain);
    }

    /// <summary>The deck's Location key says it as Now does, and no page's rule parts from it.</summary>
    [Fact]
    public void The_deck_key_says_open_space_with_the_system_under_it()
    {
        LiveFace Key(params string[] names) => new StreamDeckLive().Faces(Named(names), T0)["location"];

        Assert.Equal(("Open space", "Nyx System"), (Key("Nyx System").Text, Key("Nyx System").Sub));
        Assert.Equal(("Port Tressler", null), (Key("Stanton System", "Stanton", "microTech", "Port Tressler").Text, Key("Stanton System", "Stanton", "microTech", "Port Tressler").Sub));
    }

    [Fact]
    public void Without_a_frame_or_a_place_in_it_the_log_answers_with_its_confidence()
    {
        var log = LogAt("RR_P3_L1");
        foreach (var frame in new[] { null, F(("actor.state.locomotion", "ON_FOOT")) })
        {
            var where = Where(frame, log)!;
            Assert.Equal((NowWhere.FromLog, log.Current!.DisplayName, log.Current.System, "High"), (where.Source, where.Place, where.System, where.Confidence));
            Assert.Equal(log.Current.DisplayName, where.Chain[^1]);
        }

        Assert.Null(Where(null, PlayerLocation.Unknown));
    }

    [Fact]
    public void In_the_main_menu_or_loading_there_is_no_place_and_the_logs_last_one_is_not_it()
    {
        Assert.Null(Where(F(("game.state", "FRONT_END")), LogAt("RR_P3_L1")));
        Assert.Null(Where(F(("game.state", "LOADING"), ("game.game_mode", "SC_Default")), LogAt("RR_P3_L1")));
    }

    [Theory]
    // No frame: the process and the log, as before.
    [InlineData(false, false, null, null, true, GameStateNow.Closed)]
    [InlineData(true, false, null, null, true, GameStateNow.Playing)]
    [InlineData(true, false, null, null, false, GameStateNow.Menu)]
    // A frame is the game speaking, whatever the process check and the log say.
    [InlineData(false, true, "IN_GAME", "SC_Default", false, GameStateNow.Playing)]
    [InlineData(false, true, "FRONT_END", "SC_Frontend", true, GameStateNow.Menu)]
    [InlineData(true, true, "LOADING", "SC_Default", true, GameStateNow.Loading)]
    [InlineData(true, true, null, "SC_Frontend", true, GameStateNow.Menu)]
    // A frame with no game block (4.10) proves the game runs and leaves the rest to the log.
    [InlineData(false, true, null, null, true, GameStateNow.Playing)]
    [InlineData(false, true, null, null, false, GameStateNow.Menu)]
    public void The_game_state_takes_a_frame_first_and_the_log_after(bool running, bool fresh, string? state, string? mode, bool logInGame, string expected)
    {
        var phase = state is null && mode is null ? null : new GamePhase(state, false, mode);
        Assert.Equal(expected, GameStateNow.Resolve(running, fresh, phase, logInGame));
    }

    [Fact]
    public void The_pause_menu_is_play()
    {
        Assert.Equal(GameStateNow.Playing, GameStateNow.Resolve(true, true, GamePhase.Of(F(("game.menu_open", true))), logInGame: false));
    }

    /// <summary>
    /// The whole way through: a real stream over a log that stopped yesterday
    /// at another place, then the same stream gone quiet.
    /// </summary>
    [Fact]
    public async Task The_snapshot_follows_the_stream_and_goes_back_to_the_log_when_it_is_stale()
    {
        await using var mock = new TelemetryMock(new TelemetryFlight(), TimeSpan.FromMilliseconds(20));
        await mock.StartAsync();
        mock.World(true);
        mock.Hold(AtTressler.Values);
        mock.Hold(new Dictionary<string, object> { ["game.state"] = "IN_GAME", ["game.game_mode"] = "SC_Default" });

        var store = new TelemetryStore(_dir);
        store.Change(s => s with { Endpoint = mock.Endpoint });
        var clock = new Ahead();
        var telemetry = new TelemetryService(store, NullLogger<TelemetryService>.Instance, gameRunning: () => false, clock: clock);
        await telemetry.StartAsync(CancellationToken.None);
        var live = new LiveSessionService(new NoHub(), new LogLibrary(_sessions), NullLogger<LiveSessionService>.Instance, telemetry: telemetry)
        {
            GameProcessRunning = () => false,
        };
        var ended = DateTimeOffset.UtcNow.AddDays(-1);
        live.OnEvent(new LocationInventoryEvent(ended, "nekron", "RR_P3_L1"));

        // Telemetry off: today's answer, a closed game and the log's place with its confidence.
        var off = live.Snapshot();
        Assert.Equal((GameStateNow.Closed, false, NowWhere.FromLog, off.Location, "High"),
            (off.GameState, off.GameRunning, off.Where!.Source, off.Where.Place, off.Where.Confidence));

        store.Change(s => s with { Enabled = true });
        await Until(() => telemetry.Fresh()?.Text("game.state") == "IN_GAME");
        var on = live.Snapshot();
        Assert.Equal((GameStateNow.Playing, true, NowWhere.FromGame, "Port Tressler"), (on.GameState, on.GameRunning, on.Where!.Source, on.Where.Place));
        // The log's own fields stay the log's: the briefing and the trade advice need its place id.
        Assert.Equal((off.Location, off.LocationId, "High"), (on.Location, on.LocationId, on.Confidence));

        // One frame's age past the one limit, with the stream stopped, and the log answers again.
        await telemetry.StopAsync(CancellationToken.None);
        clock.By = Freshness.Frame + TimeSpan.FromSeconds(1);
        Assert.Null(telemetry.Fresh());
        var stale = live.Snapshot();
        Assert.Equal((GameStateNow.Closed, NowWhere.FromLog, off.Location, "High"),
            (stale.GameState, stale.Where!.Source, stale.Where.Place, stale.Where.Confidence));
    }

    /// <summary>The deck, the lit keys and the stream's own reader let a frame go at one moment.</summary>
    [Fact]
    public void A_deck_key_goes_stale_when_the_frame_does()
    {
        Assert.True(Freshness.FrameIsFresh(Freshness.Frame));
        Assert.False(Freshness.FrameIsFresh(Freshness.Frame + TimeSpan.FromMilliseconds(1)));
        Assert.Equal("live", StreamDeckProfiles.LiveStatus(true, TelemetryLink.Streaming, Freshness.Frame));
        Assert.Equal("stale", StreamDeckProfiles.LiveStatus(true, TelemetryLink.Streaming, Freshness.Frame + TimeSpan.FromMilliseconds(1)));
    }

    /// <summary>The deck's key turns amber where the voice says "Hydrogen low", and not before.</summary>
    [Theory]
    [InlineData("hydrogen", "hydrogen_fuel")]
    [InlineData("quantum-fuel", "quantum_fuel")]
    public void A_fuel_key_is_low_where_the_callout_is(string key, string field)
    {
        var kind = key == "hydrogen" ? TelemetryWatch.FuelKind : TelemetryWatch.QuantumFuelKind;
        foreach (var level in new[] { .24f, .21f, .19f, .11f, .09f })
        {
            var frame = F(("vehicle.state.name", "Clipper"), ($"vehicle.state.flight.instruments.{field}", level));
            var said = new TelemetryWatch().See(frame, T0).Any(c => c.Kind == kind);
            var face = new StreamDeckLive().Faces(frame, T0)[key];
            Assert.Equal(said, face.Level is not null);
            Assert.Equal(level < .1f ? "critical" : level < .2f ? "low" : null, face.Level);
        }
    }

    /// <summary>Boost turns at one figure on the live key, the command key and (OneAnswerTests) the MFD.</summary>
    [Theory]
    [InlineData(.35f, false)]
    [InlineData(.21f, false)]
    [InlineData(.19f, true)]
    public void The_decks_two_boost_keys_turn_together(float reserve, bool low)
    {
        var frame = F(("vehicle.state.name", "Clipper"), ("vehicle.state.flight.instruments.boost.reserves", reserve));

        Assert.Equal(low, new StreamDeckLive().Faces(frame, T0)["boost"].Level is not null);
        Assert.Equal(low, StreamDeckState.Values(frame)["vehicle_driver/v_boost"].Warn);
    }

    private static async Task Until(Func<bool> done)
    {
        for (var i = 0; i < 1000 && !done(); i++) await Task.Delay(10);
        Assert.True(done());
    }

    /// <summary>The wall clock, moved forward on demand.</summary>
    private sealed class Ahead : TimeProvider
    {
        public TimeSpan By;
        public override DateTimeOffset GetUtcNow() => DateTimeOffset.UtcNow + By;
    }

    private sealed class NoHub : IHubContext<LiveHub>
    {
        public IHubClients Clients => throw new NotSupportedException("these tests never broadcast");
        public IGroupManager Groups => throw new NotSupportedException("these tests never broadcast");
    }
}
