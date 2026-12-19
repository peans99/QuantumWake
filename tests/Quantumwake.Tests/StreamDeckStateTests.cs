using System.IO.Compression;
using System.Text.Json;
using Quantumwake.Core.Telemetry;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// Lit Stream Deck keys (1.2.73): which keys the game's telemetry can speak
/// for, how they read, and the two settings a profile gives those keys.
/// </summary>
public class StreamDeckStateTests
{
    private static TelemetryFrame Frame(Dictionary<string, object> values, params string[] sections) =>
        TelemetryFrame.Decode(TelemetryEncoder.Encode(values, sections));

    private const string Gear = "spaceship_movement/v_toggle_landing_system";
    private const string Decouple = "spaceship_movement/v_ifcs_vector_decoupling_toggle";

    [Theory]
    [InlineData("DEPLOYED", "on")]
    [InlineData("RETRACTED", "off")]
    [InlineData("DEPLOYING", "moving")]
    [InlineData("RETRACTING", "moving")]
    public void The_gear_keys_follow_the_gear(string gear, string lit)
    {
        var read = StreamDeckState.Read(Frame(new() { ["vehicle.state.flight.state.gear"] = gear }));

        Assert.Equal(lit, read[Gear]);
        Assert.Equal(lit, read["spaceship_movement/v_deploy_landing_system"]);
        Assert.Equal(lit, read["spaceship_movement/v_retract_landing_system"]);
    }

    [Fact]
    public void Staggered_fire_is_lit_while_the_game_says_it_is_on()
    {
        // 1.3.14, for WEAPONS: off is a false proto3 leaves out, so the
        // settings message coming with gimbals alone reads as stagger off.
        var on = StreamDeckState.Read(Frame(new() { ["weapons.settings.staggered_fire"] = true }));
        var off = StreamDeckState.Read(Frame(new() { ["weapons.settings.gimbals_locked"] = true }));

        Assert.Equal("on", on["spaceship_weapons/v_weapon_staggered_fire_toggle"]);
        Assert.Equal("off", off["spaceship_weapons/v_weapon_staggered_fire_toggle"]);
    }

    [Fact]
    public void Decouple_is_lit_when_decoupled()
    {
        var coupled = StreamDeckState.Read(Frame(new() { ["vehicle.state.flight.settings.ifcs_coupled.active"] = true }));
        // Coupled off is a false proto3 leaves out: the settings message still came.
        var decoupled = StreamDeckState.Read(Frame(new() { ["vehicle.state.flight.settings.course_prediction"] = true }));

        Assert.Equal("off", coupled[Decouple]);
        Assert.Equal("on", decoupled[Decouple]);
    }

    [Fact]
    public void The_flight_assists_follow_their_switch_not_whether_they_are_acting()
    {
        // As a Hull B sat on a pad on 4.10.3: proximity assist switched on,
        // not acting; G-safe on and acting; ESP and the limiter left out (off).
        var read = StreamDeckState.Read(Frame(new()
        {
            ["vehicle.state.flight.settings.ifcs_proximity_assist.enabled"] = true,
            ["vehicle.state.flight.settings.ifcs_g_safe.enabled"] = true,
            ["vehicle.state.flight.settings.ifcs_g_safe.active"] = true,
        }));

        Assert.Equal("on", read["spaceship_movement/v_ifcs_proximity_assist_toggle"]);
        Assert.Equal("on", read["spaceship_movement/v_ifcs_toggle_gforce_safety"]);
        Assert.Equal("off", read["spaceship_movement/v_ifcs_toggle_esp"]);
        Assert.Equal("off", read["spaceship_movement/v_ifcs_speed_limiter_toggle"]);
    }

    [Fact]
    public void A_false_counts_as_off_only_when_its_message_arrived()
    {
        var powered = StreamDeckState.Read(Frame(new() { ["vehicle.state.power.engines"] = true }));
        var noPower = StreamDeckState.Read(Frame(new() { ["vehicle.state.name"] = "X" }));

        Assert.Equal("on", powered["spaceship_power/v_power_toggle_thrusters"]);
        Assert.Equal("off", powered["spaceship_power/v_power_toggle_shields"]);
        Assert.False(noPower.ContainsKey("spaceship_power/v_power_toggle_shields"));
        Assert.Equal("off", noPower["lights_controller/v_lights"]);
    }

    [Fact]
    public void On_foot_or_without_telemetry_no_key_is_lit()
    {
        Assert.Empty(StreamDeckState.Read(null));
        Assert.Empty(StreamDeckState.Read(Frame(new() { ["actor.state.locomotion"] = "ON_FOOT" })));
    }

    [Fact]
    public void A_gear_value_it_does_not_know_lights_nothing()
    {
        var read = StreamDeckState.Read(Frame(new() { ["vehicle.state.flight.state.gear"] = "7" }));

        Assert.False(read.ContainsKey(Gear));
    }

    [Fact]
    public void Countermeasure_keys_show_how_many_are_left_and_turn_amber_when_low()
    {
        var values = StreamDeckState.Values(Frame(new()
        {
            ["weapons.countermeasures[0].type"] = "DECOY", ["weapons.countermeasures[0].amount"] = 48,
            ["weapons.countermeasures[1].type"] = "NOISE", ["weapons.countermeasures[1].amount"] = 3,
        }));

        Assert.Equal(new StreamDeckState.KeyValue("48", false), values["spaceship_defensive/v_weapon_countermeasure_decoy_launch"]);
        Assert.Equal(new StreamDeckState.KeyValue("3", true), values["spaceship_defensive/v_weapon_countermeasure_noise_launch"]);
    }

    [Fact]
    public void An_empty_launcher_reads_zero_because_its_entry_still_arrived()
    {
        // proto3 drops the 0 amount; the entry naming the type still comes.
        var values = StreamDeckState.Values(Frame(new() { ["weapons.countermeasures[0].type"] = "DECOY" }));

        Assert.Equal(new StreamDeckState.KeyValue("0", true), values["spaceship_defensive/v_weapon_countermeasure_decoy_launch"]);
    }

    [Fact]
    public void Boost_shows_its_reserve_and_nothing_shows_without_a_frame()
    {
        var values = StreamDeckState.Values(Frame(new() { ["vehicle.state.flight.instruments.boost.reserves"] = 0.15f }));

        Assert.Equal(new StreamDeckState.KeyValue("15%", true), values["vehicle_driver/v_boost"]);
        Assert.Empty(StreamDeckState.Values(null));
    }

    [Fact]
    public void Keys_with_a_figure_are_given_the_state_address_too()
    {
        Assert.True(StreamDeckState.CanLight("spaceship_defensive/v_weapon_countermeasure_decoy_launch"));
        Assert.False(StreamDeckState.CanLight("spaceship_general/v_flightready"));
    }

    [Fact]
    public void Every_lit_key_is_a_preset_an_mfd_switch_or_one_of_the_gear_pair()
    {
        // A light on an action no deck key or MFD page can carry would be dead
        // code. The MFD reads the same lights (1.2.83); staggered fire is lit
        // for WEAPONS (1.3.14) and has no deck preset.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        var presets = File.ReadAllText(Path.Combine(dir!.FullName, "integrations", "streamdeck", "presets.json"));
        var mfd = AppKeys.MfdActions.Select(a => a.Id).ToHashSet();

        foreach (var action in StreamDeckState.Actions.Except(["spaceship_movement/v_deploy_landing_system", "spaceship_movement/v_retract_landing_system"]))
            // Or a preset's action where the game keeps it now (1.3.64): the
            // presets name the doors under spaceship_general, the game seat_general.
            Assert.True(presets.Contains($"\"{action}\"") || mfd.Contains(action)
                || presets.Contains($"/{action[(action.IndexOf('/') + 1)..]}\""), action);
    }

    [Fact]
    public void Only_keys_that_can_be_lit_are_told_the_action_and_where_to_ask()
    {
        var commands = new[]
        {
            new DeckCommand(Gear, "Flight", "Landing Gear", "n", "", null),
            new DeckCommand("spaceship_general/v_flightready", "Flight", "Flight Ready", "r", "", null),
        };
        const string url = "http://127.0.0.1:31337/api/streamdeck/state";

        using var zip = new ZipArchive(new MemoryStream(StreamDeckProfiles.Build("15", commands, null, url)));
        var settings = new Dictionary<string, JsonElement>();
        foreach (var entry in zip.Entries.Where(e => e.FullName.Contains("/Profiles/") && e.FullName.EndsWith("manifest.json")))
        {
            using var doc = JsonDocument.Parse(entry.Open());
            foreach (var action in doc.RootElement.GetProperty("Controllers")[0].GetProperty("Actions").EnumerateObject())
                if (action.Value.GetProperty("UUID").GetString() == "com.nlebel.starcitizen.command")
                    settings[action.Value.GetProperty("Settings").GetProperty("label").GetString()!] = action.Value.GetProperty("Settings").Clone();
        }

        Assert.Equal(Gear, settings["Landing Gear"].GetProperty("action").GetString());
        Assert.Equal(url, settings["Landing Gear"].GetProperty("stateUrl").GetString());
        Assert.False(settings["Flight Ready"].TryGetProperty("action", out _));
        Assert.False(settings["Flight Ready"].TryGetProperty("stateUrl", out _));
    }

    /// <summary>
    /// The keys nearly every profile is made of are presets, whose own id is
    /// "preset/Flight/gear". Until 1.2.115 the builder looked that id up, found
    /// no light, and every preset key was built dark.
    /// </summary>
    [Fact]
    public void A_preset_key_is_lit_by_the_game_action_it_presses()
    {
        var gear = new DeckCommand("preset/Flight/gear", "Flight", "Landing Gear", "n", "", null, true, Action: Gear);
        using var zip = new ZipArchive(new MemoryStream(StreamDeckProfiles.Build("15", [gear], null, "http://127.0.0.1:31337/api/streamdeck/state")));
        var settings = zip.Entries.Where(e => e.FullName.Contains("/Profiles/") && e.FullName.EndsWith("manifest.json"))
            .Select(e => { using var doc = JsonDocument.Parse(e.Open()); return doc.RootElement.GetProperty("Controllers")[0].GetProperty("Actions").Clone(); })
            .SelectMany(a => a.EnumerateObject()).Single(a => a.Value.GetProperty("UUID").GetString() == "com.nlebel.starcitizen.command").Value.GetProperty("Settings");
        Assert.Equal(Gear, settings.GetProperty("action").GetString());
    }

    [Fact]
    public void Pip_and_face_keys_say_off_while_their_system_has_no_power()
    {
        // Engines and weapons on; shield generators a false proto3 left out.
        var values = StreamDeckState.Values(Frame(new() { ["vehicle.state.power.engines"] = true, ["vehicle.state.power.weapons"] = true }));

        Assert.Equal(new StreamDeckState.KeyValue("OFF", true), values["spaceship_power/v_engineering_assignment_shields_increase"]);
        Assert.Equal("OFF", values["spaceship_defensive/v_shield_raise_level_forward"].Text);
        Assert.Equal("OFF", values["spaceship_defensive/v_shield_reset_level"].Text);
        Assert.False(values.ContainsKey("spaceship_power/v_engineering_assignment_weapons_increase"));
        Assert.False(values.ContainsKey("spaceship_power/v_engineering_assignment_engine_max"));
        Assert.True(StreamDeckState.CanLight("spaceship_defensive/v_shield_raise_level_left"));
    }

    [Fact]
    public void Without_a_power_message_no_key_claims_its_system_is_off()
    {
        var values = StreamDeckState.Values(Frame(new() { ["vehicle.state.lights_enabled"] = true }));
        Assert.DoesNotContain(values.Keys, k => k.Contains("engineering_assignment") || k.Contains("v_shield_"));
    }

    [Theory]
    [InlineData("OPENED", "LOCKED", "on", "on")]
    [InlineData("CLOSED", "UNLOCKED", "off", "off")]
    public void Door_keys_light_while_open_and_lock_keys_while_locked(string open, string locked, string doorLamp, string lockLamp)
    {
        var read = StreamDeckState.Read(Frame(new() { ["vehicle.state.doors.open_state"] = open, ["vehicle.state.doors.lock_state"] = locked }));

        Assert.Equal(doorLamp, read["spaceship_general/v_toggle_all_doors"]);
        Assert.Equal(doorLamp, read["spaceship_general/v_close_all_doors"]);
        Assert.Equal(lockLamp, read["spaceship_general/v_toggle_all_doorlocks"]);
        Assert.Equal(lockLamp, read["spaceship_general/v_unlock_all_doors"]);
    }

    [Fact]
    public void A_door_state_the_game_left_unset_lights_nothing()
    {
        var read = StreamDeckState.Read(Frame(new() { ["vehicle.state.doors.open_state"] = "OPENED" }));
        Assert.Equal("on", read["spaceship_general/v_open_all_doors"]);
        Assert.False(read.ContainsKey("spaceship_general/v_lock_all_doors"));
    }

    /// <summary>The door lamps light under the map the game keeps them in now (1.3.64), as well as the old one.</summary>
    [Fact] public void Door_lamps_light_under_either_map()
    {
        foreach (var map in new[] { "spaceship_general", "seat_general" })
            foreach (var name in new[] { "v_toggle_all_doors", "v_lock_all_doors" })
                Assert.True(StreamDeckState.CanLight($"{map}/{name}"), $"{map}/{name}");
    }
}
