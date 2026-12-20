using System.IO.Compression;
using System.Text.Json;
using System.Text.RegularExpressions;
using Quantumwake.Core.Controls;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// S3 (1.3.55): live deck keys. What each shows for a frame, the states it is
/// drawn in, and how the profile builds them.
/// </summary>
public class StreamDeckLiveTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 18, 22, 0, 0, TimeSpan.Zero);

    private static TelemetryFrame Frame(Dictionary<string, object> values, params string[] sections) =>
        TelemetryFrame.Decode(TelemetryEncoder.Encode(values, sections));

    private static Dictionary<string, LiveFace> Faces(Dictionary<string, object> values, params string[] sections) =>
        new StreamDeckLive().Faces(Frame(values, sections), Now);

    [Fact]
    public void Flight_readings_carry_their_units_and_scales()
    {
        var faces = Faces(new()
        {
            ["vehicle.state.flight.instruments.speed"] = 212f,
            ["vehicle.state.flight.instruments.radar_altitude"] = float.MaxValue,
            ["vehicle.state.flight.instruments.altitude"] = 3400f,
            ["vehicle.state.flight.instruments.heading"] = -86f,
        });

        Assert.Equal("212 m/s", faces["speed"].Text);
        Assert.Equal(212 / 250.0, faces["speed"].Ratio!.Value, 6);
        Assert.Equal("NO GROUND", faces["radar-altitude"].Text);
        Assert.Null(faces["radar-altitude"].Ratio);
        Assert.Equal("3.4 km", faces["altitude"].Text);
        Assert.Equal("274°", faces["heading"].Text);
    }

    /// <summary>
    /// The first real 5.0 evening sent radar altitude in every in-ship frame:
    /// float.MaxValue, about 5.946e10 m away from a surface, and real heights
    /// up to 22.6 km (one frame of 127 km). The key read "59.46 Gm" before.
    /// </summary>
    [Theory]
    [InlineData(5.9462263e10f, "NO GROUND")]
    [InlineData(float.MaxValue, "NO GROUND")]
    [InlineData(127175f, "127 km")]
    [InlineData(22582f, "23 km")]
    [InlineData(14.02f, "14 m")]
    public void Radar_altitude_beyond_the_ceiling_is_no_ground(float metres, string text)
    {
        var face = Faces(new() { ["vehicle.state.flight.instruments.radar_altitude"] = metres })["radar-altitude"];
        Assert.Equal(text, face.Text);
    }

    /// <summary>
    /// Health and shield level have no max in 5.0. As on the MFD, within 0..1
    /// is a fraction with the hull's amber and red; larger is shown as sent.
    /// </summary>
    [Fact]
    public void A_share_is_a_fraction_up_to_one_and_shown_as_sent_above()
    {
        Assert.Equal(("20%", "critical"), Pick(Faces(new() { ["vehicle.state.health"] = .2f })["hull"]));
        Assert.Equal(("40%", "low"), Pick(Faces(new() { ["vehicle.state.health"] = .4f })["hull"]));
        var big = Faces(new() { ["vehicle.state.health"] = 3500f })["hull"];
        Assert.Equal("3500", big.Text);
        Assert.Null(big.Ratio);
        Assert.Null(big.Level);

        static (string?, string?) Pick(LiveFace f) => (f.Text, f.Level);
    }

    [Fact]
    public void A_reading_not_in_the_frame_is_left_out_not_zero()
    {
        var faces = Faces(new() { ["vehicle.state.flight.instruments.speed"] = 10f });

        Assert.False(faces.ContainsKey("hydrogen"));
        Assert.False(faces.ContainsKey("annunciator"));
        Assert.False(faces.ContainsKey("mission"));
    }

    [Fact]
    public void The_warning_lights_come_in_the_games_order_with_their_levels()
    {
        var face = Faces(new()
        {
            ["vehicle.state.annunciators.pwr"] = "NOMINAL", ["vehicle.state.annunciators.shld"] = "MAJOR_FLASHING",
            ["vehicle.state.annunciators.prox"] = "OFF",
        }, "vehicle.state.annunciators")["annunciator"];

        Assert.Equal(["PWR", "WPN", "THR", "SHLD", "COOL", "QDRV", "RADR", "PROX", "HIT", "MISL"], face.Lamps!.Select(l => l.Name));
        Assert.Equal(["ok", null, null, "major"], face.Lamps!.Take(4).Select(l => l.State));
        Assert.Equal("off", face.Lamps![7].State);
        Assert.Equal("critical", face.Level);
        // Flashing in the game blinks on the key (1.3.58); a steady lamp says nothing.
        Assert.Equal([null, null, null, true], face.Lamps!.Take(4).Select(l => l.Flash));
    }

    [Fact]
    public void Countermeasures_count_and_go_amber_at_three()
    {
        var faces = Faces(new()
        {
            ["weapons.countermeasures[0].type"] = "DECOY", ["weapons.countermeasures[0].amount"] = 24,
            ["weapons.countermeasures[1].type"] = "NOISE",
        }, "weapons.countermeasures[0]", "weapons.countermeasures[1]");

        Assert.Equal("24", faces["decoys"].Text);
        Assert.Null(faces["decoys"].Level);
        // proto3 leaves a zero out: an entry that arrived with no amount has none left.
        Assert.Equal("0", faces["noise"].Text);
        Assert.Equal("low", faces["noise"].Level);
    }

    /// <summary>
    /// The plan reads the contract's revision as "the details changed": a frame
    /// with the same revision and no details keeps the last ones, a new
    /// revision without them drops them, and no tracked contract drops them.
    /// </summary>
    [Fact]
    public void The_mission_is_kept_per_revision()
    {
        var live = new StreamDeckLive();
        const string c = "actor.state.tracked_contract";
        var full = Frame(new()
        {
            [c + ".revision"] = 4, [c + ".details.title"] = "Cargo run", [c + ".details.objectives_completed"] = 1,
            [c + ".details.objectives_total"] = 3, [c + ".details.ends_at_unix_ms"] = Now.AddMinutes(12).ToUnixTimeMilliseconds(),
        }, "actor.state", c, c + ".details");

        var first = live.Faces(full, Now)["mission"];
        Assert.Equal("Cargo run", first.Text);
        Assert.Equal("1/3 · 12:00", first.Sub);

        Assert.Equal("Cargo run", live.Faces(Frame(new() { [c + ".revision"] = 4 }, "actor.state", c), Now)["mission"].Text);
        Assert.False(live.Faces(Frame(new() { [c + ".revision"] = 5 }, "actor.state", c), Now).ContainsKey("mission"));
        live.Faces(full, Now);
        Assert.False(live.Faces(Frame(new() { ["actor.state.crime_stat"] = 1 }, "actor.state"), Now).ContainsKey("mission"));
    }

    [Fact]
    public void Quantum_travel_shows_the_eta_and_destination_while_travelling()
    {
        var face = Faces(new()
        {
            ["vehicle.state.quantum_travel.state"] = "TRAVELING", ["vehicle.state.quantum_travel.eta_seconds"] = 133f,
            ["vehicle.state.quantum_travel.destination.display_name"] = "ARC-L1",
        }, "vehicle.state.quantum_travel")["quantum"];

        Assert.Equal(("QT TRAVELLING", "2:13", "ARC-L1"), (face.Title, face.Text, face.Sub));
    }

    [Theory]
    [InlineData(true, TelemetryLink.Streaming, 1.0, "live")]
    [InlineData(true, TelemetryLink.Streaming, 6.0, "stale")]
    [InlineData(true, TelemetryLink.Stalled, 60.0, "stale")]
    [InlineData(true, TelemetryLink.NotListening, 6.0, "offline")]
    [InlineData(true, TelemetryLink.Connecting, 6.0, "offline")]
    [InlineData(true, TelemetryLink.Quiet, 61.0, "offline")]
    [InlineData(true, TelemetryLink.Streaming, null, "offline")]
    [InlineData(false, TelemetryLink.Off, 1.0, "offline")]
    public void A_key_is_live_stale_or_offline(bool enabled, TelemetryLink link, double? ageSeconds, string expected) =>
        Assert.Equal(expected, StreamDeckProfiles.LiveStatus(enabled, link, ageSeconds is { } s ? TimeSpan.FromSeconds(s) : null));

    [Fact]
    public void Dead_needs_the_health_max_beside_a_zero()
    {
        Assert.True(StreamDeckProfiles.Dead(Frame(new() { ["actor.vitals.health.max"] = 100f }, "actor.vitals.health")));
        Assert.True(StreamDeckProfiles.Dead(Frame(new() { ["actor.vitals.health.max"] = 100f, ["actor.vitals.health.current"] = 0f })));
        Assert.False(StreamDeckProfiles.Dead(Frame(new() { ["actor.vitals.health.max"] = 100f, ["actor.vitals.health.current"] = 40f })));
        Assert.False(StreamDeckProfiles.Dead(Frame(new() { ["actor.vitals.oxygen.max"] = 100f }, "actor.vitals.health")));
    }

    [Fact]
    public void Every_live_key_has_a_preview_and_its_kind_and_style_are_known()
    {
        var samples = StreamDeckLive.Samples();
        foreach (var item in StreamDeckLive.Items)
        {
            Assert.True(samples.ContainsKey(item.Id), item.Id);
            Assert.Contains(item.Kind, new[] { "gauge", "status", "annunciator", "text", "pips" });
            Assert.Contains(item.Style, new[] { "number", "bar", "ring", "graph", "tape", "bars", "lamps", "text", "pips", "columns" });
        }
        Assert.Equal(StreamDeckLive.Items.Count(), StreamDeckLive.Items.Select(i => i.Id).Distinct().Count());
    }

    /// <summary>The plugin's settings page lists the live keys from data/live.js, which must be this list.</summary>
    [Fact]
    public void The_plugins_list_of_live_keys_is_the_apps()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        var script = File.ReadAllText(Path.Combine(dir!.FullName, "integrations", "streamdeck", "com.nlebel.starcitizen.sdPlugin", "data", "live.js"));
        var json = Regex.Match(script, @"globalThis\.SC_LIVE = (\[.*\]);", RegexOptions.Singleline).Groups[1].Value;
        using var doc = JsonDocument.Parse(json);

        var plugin = doc.RootElement.EnumerateArray().Select(e => (e.GetProperty("id").GetString(), e.GetProperty("title").GetString(),
            e.GetProperty("kind").GetString(), e.GetProperty("style").GetString(), e.GetProperty("description").GetString()));
        Assert.Equal(StreamDeckLive.Items.Select(i => ((string?)i.Id, (string?)i.Title, (string?)i.Kind, (string?)i.Style, (string?)i.Description)), plugin);
    }

    /// <summary>
    /// 33 readings in one folder was three pages of More on a 15-key deck
    /// (1.3.65). Each key has a folder, each folder fits one page beside Back,
    /// and all six open from Live.
    /// </summary>
    [Fact]
    public void Live_keys_sort_into_folders_that_open_from_live_and_fit_a_page()
    {
        Assert.All(StreamDeckLive.Items, i => Assert.True(StreamDeckLive.Folders.ContainsKey(i.Id), i.Id));
        var groups = StreamDeckProfiles.Commands(new ControlCatalogue([], []), null).Where(c => c.Live is not null).GroupBy(c => c.Group).ToList();
        Assert.Equal(["Live Flight", "Live Fuel & Hull", "Live Power", "Live Combat", "Live Pilot", "Live Session"], groups.Select(g => g.Key));
        Assert.All(groups, g => Assert.InRange(g.Count(), 2, 14));
        Assert.Equal(["shields", "decoys", "noise"], groups.Single(g => g.Key == "Live Combat").Select(c => c.Live));

        var (folders, parent) = StreamDeckProfiles.Tree(groups.Select(g => g.Key));
        Assert.Equal(["Live"], folders.Where(f => parent[f] == StreamDeckProfiles.HomePages));
        Assert.All(groups, g => Assert.Equal("Live", parent[g.Key]));
        // One folder picked stands on the first page: a folder of one folder is a press for nothing.
        (folders, parent) = StreamDeckProfiles.Tree(["Live Power"]);
        Assert.Equal(["Live Power"], folders);

        // Each folder key looks like what it holds.
        Assert.Equal(["flight", "engine", "power", "combat", "scan", "scan"], groups.Select(g => StreamDeckProfiles.GroupAppearance(g.Key).Icon));
    }

    [Fact]
    public void Live_keys_are_a_folder_of_their_own_and_build_as_sc_live()
    {
        var commands = StreamDeckProfiles.Commands(new ControlCatalogue([], []), null);
        var live = commands.Where(c => c.Live is not null).ToList();
        Assert.Equal(StreamDeckLive.Items.Count(), live.Count);
        Assert.All(live, c => Assert.True(StreamDeckProfiles.IsLive(c.Group), c.Group));
        Assert.All(live, c => Assert.Null(c.Problem));

        var shields = live.Single(c => c.Live == "shields") with { Key = "o" };
        var speed = live.Single(c => c.Live == "speed");
        var profile = StreamDeckProfiles.Build("15", [shields, speed], null, null, null,
            "http://127.0.0.1:31337/api/streamdeck/press", "http://127.0.0.1:31337/api/streamdeck/state");

        using var zip = new ZipArchive(new MemoryStream(profile));
        var keys = zip.Entries.Where(e => e.FullName.EndsWith("/manifest.json") && e.FullName.Contains("/Profiles/"))
            .SelectMany(e => { using var d = JsonDocument.Parse(e.Open()); return d.RootElement.GetProperty("Controllers")[0].GetProperty("Actions").EnumerateObject().Select(a => a.Value.Clone()).ToList(); })
            .Where(a => a.GetProperty("UUID").GetString() == "com.nlebel.starcitizen.live")
            .ToDictionary(a => a.GetProperty("Settings").GetProperty("live").GetString()!, a => a.GetProperty("Settings"));

        Assert.Equal("ring", keys["shields"].GetProperty("style").GetString());
        Assert.Equal("http://127.0.0.1:31337/api/streamdeck/state", keys["shields"].GetProperty("stateUrl").GetString());
        Assert.Equal("spaceship_power/v_power_toggle_shields", keys["shields"].GetProperty("action").GetString());
        Assert.Equal("o", keys["shields"].GetProperty("keyOverride").GetString());
        // No action: nothing to press, so no key and no press address.
        Assert.False(keys["speed"].TryGetProperty("action", out _));
        Assert.False(keys["speed"].TryGetProperty("pressUrl", out _));
    }

    // Power pips off the screen (1.3.56).

    private static LivePower Read(double ageSeconds, bool marked = true) => new(Marked: marked,
        Reading: new PowerReading([new("WPN", 3, 6), new("THR", 0, 5), new("SHD", 4, null)], 7, 9), ReadAt: Now.AddSeconds(-ageSeconds));

    [Fact]
    public void Pip_keys_show_what_the_power_screen_read()
    {
        var faces = StreamDeckPips.Faces(Read(1), Now);

        Assert.Equal(("WPN PIPS", "3/6", 3.0, 6, "live"), (faces["pips-weapons"].Title, faces["pips-weapons"].Text, faces["pips-weapons"].Number, faces["pips-weapons"].Of, faces["pips-weapons"].Status));
        Assert.Equal(.5, faces["pips-weapons"].Ratio!.Value, 6);
        // A system with no power reads as an empty column, not as missing.
        Assert.Equal("0/5", faces["pips-thrusters"].Text);
        // Room that could not be counted: the count alone, no boxes.
        Assert.Equal(("4", null), (faces["pips-shields"].Text, faces["pips-shields"].Of));
        Assert.Equal("POWER 7/9", faces["power"].Title);
        Assert.Equal(["WPN", "THR", "SHD"], faces["power"].Bars!.Select(b => b.Name));
    }

    /// <summary>The screen's own clock, not telemetry's: these keys work with telemetry off.</summary>
    [Theory]
    [InlineData(4.0, true, "live", null)]
    [InlineData(30.0, true, "stale", null)]
    [InlineData(120.0, true, "offline", "NOT READ")]
    [InlineData(120.0, false, "offline", "MARK SCREEN")]
    public void A_pip_key_goes_stale_and_offline_on_the_screen_reading_and_says_why(double age, bool marked, string status, string? why)
    {
        var face = StreamDeckPips.Faces(Read(age, marked), Now)["pips-weapons"];
        Assert.Equal((status, why), (face.Status, face.Sub));
        Assert.Equal(("offline", "MARK SCREEN"), (StreamDeckPips.Faces(new LivePower(), Now)["power"].Status, StreamDeckPips.Faces(new LivePower(), Now)["power"].Sub));
    }

    /// <summary>
    /// The pip keys already on a deck show the count while it is live, and
    /// telemetry's OFF on a system with no power wins over it.
    /// </summary>
    [Fact]
    public void The_decks_own_pip_keys_show_the_count_and_off_wins()
    {
        var frame = Frame(new() { ["vehicle.state.power.weapons"] = true }, "vehicle.state.power");
        var values = StreamDeckState.Values(frame);
        StreamDeckPips.AddValues(values, Read(1), Now);

        Assert.Equal(new StreamDeckState.KeyValue("3/6", false), values["spaceship_power/v_engineering_assignment_weapons_increase"]);
        Assert.Equal("3/6", values["spaceship_power/v_engineering_assignment_weapons_max"].Text);
        Assert.Equal("OFF", values["spaceship_power/v_engineering_assignment_engine_increase"].Text);

        var stale = new Dictionary<string, StreamDeckState.KeyValue>();
        StreamDeckPips.AddValues(stale, Read(30), Now);
        Assert.Empty(stale);
    }

    /// <summary>
    /// One reader for the screen: the pip keys are handed the screen reader's
    /// last answer and have nothing to read the screen with, so turning them
    /// on cannot start a second capture.
    /// </summary>
    [Fact]
    public void Pip_keys_only_read_the_screen_readers_answer()
    {
        var takes = typeof(StreamDeckPips).GetMethods(System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.Static)
            .SelectMany(m => m.GetParameters()).Select(p => p.ParameterType).Distinct();
        Assert.All(takes, t => Assert.Contains(t, new[] { typeof(LivePower), typeof(DateTimeOffset), typeof(Dictionary<string, StreamDeckState.KeyValue>) }));
    }

    [Fact]
    public void Pip_keys_press_their_systems_increase()
    {
        var items = StreamDeckLive.Items.ToDictionary(i => i.Id);
        Assert.Equal("spaceship_power/v_engineering_assignment_weapons_increase", items["pips-weapons"].Action);
        Assert.Equal("spaceship_power/v_engineering_assignment_engine_increase", items["pips-thrusters"].Action);
        Assert.Equal("spaceship_power/v_engineering_assignment_shields_increase", items["pips-shields"].Action);
        Assert.Null(items["power"].Action);
    }

    /// <summary>A pip key wears its system's colour from the Power folder, so it matches that column's + and − keys.</summary>
    [Fact]
    public void Pip_keys_wear_the_power_folders_column_colours()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(dir!.FullName, "integrations", "streamdeck", "com.nlebel.starcitizen.sdPlugin", "data", "appearance.json")));
        string ColourOf(string match) => doc.RootElement.GetProperty("actions").EnumerateArray()
            .First(r => r.GetProperty("match").EnumerateArray().Any(m => m.GetString() == match)).GetProperty("color").GetString()!;

        var faces = StreamDeckPips.Faces(Read(1), Now);
        Assert.Equal(ColourOf("pip_wpn"), faces["pips-weapons"].Color);
        Assert.Equal(ColourOf("pip_eng"), faces["pips-thrusters"].Color);
        Assert.Equal(ColourOf("pip_shd"), faces["pips-shields"].Color);
        Assert.Equal(ColourOf("pip_wpn"), faces["power"].Bars![0].Color);
    }
}
