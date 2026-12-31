using Microsoft.Extensions.Logging.Abstractions;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// What the screen reader leaves alone while the game's telemetry says it
/// already: the missile band, and the mining reads outside mining. The loop is
/// stepped by hand over a painted-in reader that counts what it is asked for.
/// </summary>
public sealed class ScreenStandDownTests : IDisposable
{
    private const int W = 2560, H = 1440;

    private readonly string _root = Path.Combine(Path.GetTempPath(), "qw-standdown-" + Guid.NewGuid().ToString("N"));
    private readonly SessionStore _store = new(":memory:");
    private readonly Clock _clock = new();
    private readonly Screen _screen = new();
    private readonly Heard _voice = new();
    private readonly LiveScreenStore _settings;
    private readonly TelemetryService _telemetry;
    private readonly LiveScreenService _live;
    private readonly TelemetryCalloutService _callouts;
    private readonly CombatLog _fights;
    private readonly LiveFrameLog _frames;

    public ScreenStandDownTests()
    {
        Directory.CreateDirectory(_root);
        _settings = new LiveScreenStore(_root);
        _settings.Answer(true);
        _settings.SetVoice(true);
        _settings.SetKeepFights(true);
        _fights = new CombatLog(Path.Combine(_root, "combat"));
        _frames = new LiveFrameLog(Path.Combine(_root, "live"));
        _telemetry = new TelemetryService(new TelemetryStore(_root), NullLogger<TelemetryService>.Instance,
            gameRunning: () => false, clock: _clock);
        var readings = new ScreenReadingStore(Path.Combine(_root, "data"));
        _live = new LiveScreenService(_settings, new ScreenInsightService(new LogLibrary(_store), readings, _screen), readings,
            NullLogger<LiveScreenService>.Instance, new Taken(), _frames, _voice,
            fights: _fights, rocks: new RockLog(Path.Combine(_root, "rocks")),
            strays: new StrayBarCatcher(Path.Combine(_root, "strays")), telemetry: _telemetry);
        _callouts = new TelemetryCalloutService(_telemetry, _settings, NullLogger<TelemetryCalloutService>.Instance, _voice, screen: _live);
    }

    public void Dispose()
    {
        _store.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    // ---- the missile ----

    [Fact]
    public async Task Without_a_stream_the_band_is_read_in_a_fight_and_the_missile_is_said_kept_and_recorded()
    {
        _screen.Territory = true;
        await Steps(2);
        Assert.Equal(0, _screen.Bands);

        _screen.Missile = true;
        await Steps(1);

        Assert.Equal(1, _screen.Bands);
        MissileOnceEverywhere();
    }

    [Fact]
    public async Task With_a_ship_in_the_stream_the_band_is_not_read_and_the_missile_still_reaches_everything()
    {
        _screen.Territory = _screen.Missile = true;
        Stream(Ship());
        await Steps(6);

        Assert.Equal(0, _screen.Bands);
        Assert.Equal(3, _screen.Copies);
        Assert.DoesNotContain("Missile inbound", _voice.Lines);
        // The banner has no twin in the stream.
        Assert.Single(_voice.Lines, l => l == "Entering hostile territory");

        Stream(Ship("MAJOR_ON"));
        await Steps(4);

        Assert.Equal(0, _screen.Bands);
        MissileOnceEverywhere();
    }

    /// <summary>Beside a followed bar in a fight, the other place the band was read.</summary>
    [Fact]
    public async Task The_band_beside_a_patch_stands_down_too()
    {
        _screen.Territory = _screen.Bar = true;
        await Steps(4);
        var before = _screen.Bands;
        Assert.True(before > 0);

        Stream(Ship());
        await Steps(6);
        Assert.Equal(before, _screen.Bands);

        _clock.Now += TimeSpan.FromSeconds(3);
        await Steps(3);
        Assert.True(_screen.Bands > before);
    }

    [Fact]
    public async Task A_missile_the_stream_called_is_not_called_again_when_the_stream_stops()
    {
        _screen.Territory = _screen.Missile = true;
        Stream(Ship("MAJOR_FLASHING"));
        await Steps(2);

        _clock.Now += TimeSpan.FromSeconds(3);
        Assert.Null(_telemetry.Fresh());
        await Steps(3);

        Assert.True(_screen.Bands > 0);
        MissileOnceEverywhere();
    }

    [Fact]
    public async Task A_missile_the_screen_called_is_not_called_again_when_the_stream_starts()
    {
        _screen.Territory = true;
        await Steps(2);
        _screen.Missile = true;
        await Steps(1);

        Stream(Ship("MAJOR_ON"));
        await Steps(3);

        MissileOnceEverywhere();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("OFF")]
    public async Task A_ship_whose_light_does_not_work_leaves_the_reader_on(string? light)
    {
        _screen.Territory = true;
        Stream(Ship(light));
        await Steps(3);

        Assert.Equal(1, _screen.Bands);
    }

    [Fact]
    public void A_missile_in_the_stream_is_not_written_down_with_reading_off()
    {
        _settings.Answer(false);
        Stream(Ship("MAJOR_ON"));

        Assert.Equal(["Missile inbound"], _voice.Lines);
        Assert.Empty(Recorded());
        Assert.Null(_live.Describe(_settings).Status.Combat);
    }

    [Fact]
    public void Another_missile_after_the_handover_is_another_call_either_way()
    {
        var t = new DateTimeOffset(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);
        var hud = new HudWatch();
        var stream = new TelemetryWatch(hud.Missiles);

        Assert.Single(stream.See(Ship("MAJOR_ON"), t));
        Assert.Empty(stream.See(null, t.AddSeconds(2)));
        Assert.Empty(hud.SeeMissile(true, t.AddSeconds(3)));
        Assert.Empty(hud.SeeMissile(false, t.AddSeconds(4)));
        Assert.Empty(hud.SeeMissile(false, t.AddSeconds(9)));
        Assert.Single(hud.SeeMissile(true, t.AddSeconds(20)));
        Assert.Empty(hud.SeeMissile(false, t.AddSeconds(24)));

        // The light was lit when the stream stopped; without a frame it counts as dark.
        Assert.Empty(stream.See(null, t.AddSeconds(30)));
        Assert.Single(stream.See(Ship("MAJOR_ON"), t.AddSeconds(31)));
    }

    // ---- the mining gate ----

    public static TheoryData<string, string?, bool, bool> Modes => new()
    {
        // case, mode ("-" no stream), hull can mine, read
        { "no stream, mining hull", "-", true, true },
        { "no stream, other hull", "-", false, false },
        { "MINING, mining hull", "MINING", true, true },
        { "MINING, a hull the data says cannot", "MINING", false, true },
        { "COMBAT, mining hull that never said MINING", "COMBAT", true, true },
        { "QUANTUM_NAVIGATION, the same", "QUANTUM_NAVIGATION", true, true },
        { "COMBAT, other hull", "COMBAT", false, false },
        { "no mode, mining hull", null, true, true },
        { "a mode this build lacks", "10", true, true },
        { "no mode, other hull", null, false, false },
    };

    [Theory]
    [MemberData(nameof(Modes))]
    public void The_fracture_gate(string which, string? mode, bool hull, bool reads) =>
        Assert.True(reads == new MiningGate().Fracture(mode == "-" ? null : Moded(mode), hull).Read, which);

    [Fact]
    public void Another_mode_stops_the_reads_only_in_a_ship_that_has_said_MINING()
    {
        var gate = new MiningGate();
        Assert.True(gate.Fracture(Moded("MINING"), true).Read);

        Assert.False(gate.Fracture(Moded("COMBAT"), true).Read);
        Assert.False(gate.Fracture(Moded("QUANTUM_NAVIGATION"), true).Read);
        Assert.True(gate.Fracture(Moded("INACTIVE"), true).Read);
        Assert.True(gate.Fracture(Moded(null), true).Read);
        Assert.True(gate.Fracture(null, true).Read);
        Assert.True(gate.Fracture(Moded("COMBAT", "ARGO_MOLE"), true).Read);
        Assert.True(gate.Fracture(Moded("MINING"), true).Read);
    }

    [Fact]
    public void On_foot_only_MINING_turns_the_reads_on()
    {
        var gate = new MiningGate();
        TelemetryFrame Foot(string? mode) => Frame(("actor.state.locomotion", "ON_FOOT"), ("actor.state.operator_mode", mode));

        Assert.False(gate.Fracture(Foot(null), false).Read);
        Assert.False(gate.Fracture(Foot("INACTIVE"), false).Read);
        Assert.True(gate.Fracture(Foot("MINING"), false).Read);
        Assert.False(gate.Fracture(Foot("INACTIVE"), false).Read);
    }

    [Fact]
    public void The_ping_is_read_as_ever_until_the_ship_has_said_it_looks_and_always_in_plain_flight()
    {
        var gate = new MiningGate();
        Assert.True(gate.Ping(null).Read);
        Assert.True(gate.Ping(Moded("QUANTUM_NAVIGATION")).Read);
        Assert.True(gate.Ping(Moded("SCANNING")).Read);

        Assert.False(gate.Ping(Moded("QUANTUM_NAVIGATION")).Read);
        Assert.False(gate.Ping(Moded("TURRET")).Read);
        Assert.True(gate.Ping(Moded("COMBAT")).Read);
        Assert.True(gate.Ping(Moded("FLIGHT")).Read);
        Assert.True(gate.Ping(Moded("MINING")).Read);
    }

    [Fact]
    public async Task The_bar_is_not_searched_for_when_the_gate_says_no_and_the_log_says_which_rule_decided()
    {
        Stream(Moded("COMBAT"));
        await Steps(2);
        Assert.Equal(1, _screen.Searches);

        Stream(Moded("MINING"));
        await Steps(2);
        Assert.Equal(2, _screen.Searches);

        Stream(Moded("COMBAT"));
        await Steps(4);
        Assert.Equal(2, _screen.Searches);

        _clock.Now += TimeSpan.FromSeconds(3);
        await Steps(2);
        Assert.Equal(3, _screen.Searches);

        var gates = File.ReadAllLines(_frames.PathFor(DateTimeOffset.Now))
            .Where(l => l.Contains(",gate,Fracture,")).Select(l => l.Split(',')[^1].Trim('"')).ToArray();
        Assert.Equal(4, gates.Length);
        Assert.Equal("not read: the stream says COMBAT", gates[2]);
    }

    [Fact]
    public async Task A_bar_already_followed_is_followed_to_its_end_when_the_mode_changes()
    {
        Stream(Moded("MINING"));
        _screen.Bar = true;
        await Steps(6);
        Assert.True(_live.Describe(_settings).Status.Fracture!.Active);

        Stream(Moded("COMBAT"));
        await Steps(3);
        Assert.True(_live.Describe(_settings).Status.Fracture!.Active);

        _screen.Bar = false;
        await Steps(6);
        Assert.False(_live.Describe(_settings).Status.Fracture!.Active);
        var searches = _screen.Searches;
        await Steps(4);
        Assert.Equal(searches, _screen.Searches);
    }

    // ---- the bench ----

    private async Task Steps(int count)
    {
        for (var i = 0; i < count; i++) await _live.Step(Path.Combine(_root, "frame.bmp"), CancellationToken.None);
    }

    /// <summary>A frame arrives and the telemetry callouts look at it, as they do within 150 ms.</summary>
    private void Stream(TelemetryFrame frame)
    {
        _telemetry.Set(TelemetryLink.Streaming, null);
        _telemetry.Take(frame);
        _callouts.Tick(DateTimeOffset.UtcNow);
    }

    private void MissileOnceEverywhere()
    {
        Assert.Single(_voice.Lines, l => l == "Missile inbound");
        Assert.Single(_live.Describe(_settings).Status.Combat!.Callouts, c => c.Kind == "missile");
        Assert.Equal(1, Assert.Single(CombatLog.Fights(Recorded())).Missiles);
    }

    private IReadOnlyList<CombatEntry> Recorded() =>
        _fights.Between(DateTimeOffset.UtcNow.AddHours(-1), DateTimeOffset.UtcNow.AddHours(1));

    private static TelemetryFrame Ship(string? misl = "NOMINAL") => Frame(
        ("vehicle.state.name", "ANVL_Hornet_F7C_Mk2_1"), ("vehicle.state.class_name", "ANVL_Hornet_F7C_Mk2"),
        ("vehicle.state.annunciators.misl", misl));

    private static TelemetryFrame Moded(string? mode, string ship = "MISC_Prospector") => Frame(
        ("actor.state.locomotion", "SEATED"), ("vehicle.state.name", ship + "_1"), ("vehicle.state.class_name", ship),
        ("vehicle.state.annunciators.misl", "NOMINAL"), ("actor.state.operator_mode", mode));

    private static TelemetryFrame Frame(params (string Path, string? Value)[] values) => TelemetryFrame.Decode(TelemetryEncoder.Encode(
        values.Where(v => v.Value is not null).ToDictionary(v => v.Path, v => (object)v.Value!), []));

    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 31, 20, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class Heard : ICalloutVoice
    {
        public readonly List<string> Lines = [];
        public void Say(string text) => Lines.Add(text);
    }

    private sealed class Taken : IGameScreenCapture
    {
        public GameCapture Capture(string path) => new(true, null, W, H);
    }

    private sealed class Screen : IScreenReader
    {
        public bool Territory, Missile, Bar;
        public int Copies, Bands, Searches;

        public Task<IReadOnlyList<ScreenTextLine>> ReadAsync(string imagePath, CancellationToken token = default)
        {
            Copies++;
            // The words a cockpit always has, or a lone line reads as a tooltip.
            var lines = new List<ScreenTextLine>
            {
                new("SCM", 800, 544, 16), new("GUN", 798, 574, 16), new("ESP", 750, 720, 16), new("87% H-FUEL", 621, 908, 16),
            };
            if (Territory) lines.Add(new ScreenTextLine("HOSTILE TERRITORY", W / 2.0 - 60, 120, 18));
            if (Missile) lines.Add(new ScreenTextLine("INBOUND MISSILE", W / 2.0 - 60, 400, 30));
            return Task.FromResult<IReadOnlyList<ScreenTextLine>>(lines);
        }

        public Task<IReadOnlyList<ScreenTextLine>> ReadAsync(
            string imagePath, ScreenPatch patch, ScreenTreatment treatment, CancellationToken token = default)
        {
            if (patch != HudText.MissileBand(W, H)) return Task.FromResult<IReadOnlyList<ScreenTextLine>>([]);
            Bands++;
            return Task.FromResult<IReadOnlyList<ScreenTextLine>>(
                Missile ? [new ScreenTextLine("INBOUND MISSILE", W / 2.0 - 60, 400, 30)] : []);
        }

        /// <summary>A yellow window bar, 60 x 24 at 1585, 692, when there is one.</summary>
        public Task<ColourPatch?> PixelsAsync(string imagePath, ScreenPatch patch, CancellationToken token = default)
        {
            if (patch == ChargeWindow.SearchArea(W, H)) Searches++;
            int left = (int)patch.Left, top = (int)patch.Top, width = (int)patch.Width, height = (int)patch.Height;
            var bgra = new byte[width * height * 4];
            for (var y = 0; Bar && y < height; y++)
                for (var x = 0; x < width; x++)
                    if (x + left is >= 1585 and < 1645 && y + top is >= 692 and < 716)
                        (bgra[(y * width + x) * 4], bgra[(y * width + x) * 4 + 1], bgra[(y * width + x) * 4 + 2]) = (70, 205, 230);
            return Task.FromResult<ColourPatch?>(new ColourPatch(left, top, width, height, bgra));
        }
    }
}
