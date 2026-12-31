using System.IO.Compression;
using System.Text.Json;
using Quantumwake.Core.Controls;
using Quantumwake.Server;
namespace Quantumwake.Tests;
public class StreamDeckTests
{
    [Theory]
    [InlineData("preset/Flight/flight_ready", "Flight", "Flight Ready", "flight")]
    [InlineData("preset/Flight/exit_seat", "Flight", "Exit Seat", "seat")]
    [InlineData("preset/Mining/lights", "Mining", "Lights", "lights")]
    [InlineData("preset/Mining/ping", "Mining", "Ping", "scan")]
    [InlineData("preset/Mining/scan_mode", "Mining", "Scan Mode", "scan")]
    [InlineData("preset/Power/pip_shd_max", "Power", "SHD MAX", "shield")]
    [InlineData("preset/Power/pip_eng_max", "Power", "ENG MAX", "engine")]
    [InlineData("preset/Power/pip_wpn_max", "Power", "WPN MAX", "weapons")]
    [InlineData("preset/Salvage/salvage_fire_fracture", "Salvage", "Fire Fracture", "salvage")]
    [InlineData("spaceship_power/v_engineering_assignment_weapons_max", "Power", "Weapons MAX", "weapons")]
    [InlineData("spaceship_power/v_engineering_assignment_shields_max", "Power", "Shields MAX", "shield")]
    [InlineData("preset/Scan/prev_contact", "Scan", "Prev Contact", "scan")]
    [InlineData("preset/Tractor Beam/throw", "Tractor Beam", "Throw", "tractor")]
    [InlineData("spaceship_salvage/tractor_beam_vehicle_increase_distance", "Vehicles - Salvage", "Tractor Beam Vehicle- Increase Distance", "tractor")]
    [InlineData("preset/Combat/missile_mode", "Combat", "Missile Mode", "missile")]
    public void Function_icons_are_not_confused_by_category_names(string id, string group, string label, string icon)
    {
        Assert.Equal(icon, StreamDeckProfiles.Appearance(id, group, label).Icon);
    }

    /// <summary>
    /// The game names its ship folders "Vehicles - ...", so matching "vehicle" for
    /// the ground-vehicle picture put a buggy on Cockpit, MFDs, Seats, View and
    /// Mobiglas (1.2.92). Names are the ones the 4.10.3 catalogue gives.
    /// </summary>
    [Theory]
    [InlineData("Vehicles - Cockpit", "flight")] [InlineData("Vehicles - Multi Function Displays (MFDs)", "flight")]
    [InlineData("Vehicles - Seats and Operator Modes", "utilities")] [InlineData("Vehicles - View", "utilities")]
    [InlineData("Vehicle - Mobiglas", "utilities")] [InlineData("Lights", "utilities")]
    [InlineData("VOIP, FOIP and Head Tracking", "utilities")]
    [InlineData("Turret Movement", "combat")] [InlineData("Turret Advanced", "combat")]
    [InlineData("E.V.A - All", "ground")] [InlineData("On Foot - All", "ground")]
    [InlineData("Ground Vehicle - Movement", "ground")] [InlineData("Ground Vehicle", "ground")]
    [InlineData("Flight - HUD", "flight")] [InlineData("Vehicles - Mining", "mining")]
    public void Ship_folders_are_not_given_the_ground_vehicle_picture(string group, string icon)
    {
        Assert.Equal(icon, StreamDeckProfiles.GroupAppearance(group).Icon);
        Assert.NotNull(typeof(StreamDeckProfiles).Assembly.GetManifestResourceStream("streamdeck.icon." + icon));
    }

    /// <summary>
    /// Scan and Tractor Beam (1.2.66) and Shields (1.2.68) are folders of their own, each with a
    /// folder picture: a group whose icon has no PNG would fail every profile
    /// build, since every page carries every group's picture.
    /// </summary>
    [Theory] [InlineData("Scan", "scan")] [InlineData("Tractor Beam", "tractor")] [InlineData("Vehicles - Scanning", "scan")]
    [InlineData("Shields", "shield")] [InlineData("Vehicles - Shields and Countermeasures", "combat")]
    public void Scan_tractor_beam_and_shields_are_folders_with_their_own_picture(string group, string icon)
    {
        Assert.Equal(icon, StreamDeckProfiles.GroupAppearance(group).Icon);
        Assert.NotNull(typeof(StreamDeckProfiles).Assembly.GetManifestResourceStream("streamdeck.icon." + icon));
        var presets = StreamDeckProfiles.Commands(new ControlCatalogue([], []), null).Where(c => c.Preset).ToList();
        if (!group.StartsWith("Vehicles")) Assert.Contains(presets, c => c.Group == group);
    }

    /// <summary>
    /// 4.10.3 left the single-mode switches unbound and put M on the
    /// industrial cycle, so the mining and salvage folders carry that key too:
    /// otherwise a default install's folder has no mode key that works.
    /// </summary>
    [Fact] public void Mining_and_salvage_carry_the_industrial_cycle_that_default_bindings_reach()
    {
        var cycle = new ActionInfo("seat_general", "v_cycle_industrial_mode", "Cycle Industrial Operator Modes", "", "m", "", "", "", "press", "");
        var mining = new ActionInfo("seat_general", "v_toggle_mining_mode", "Toggle Mining Operator Mode", "", "", "", "", "", "press", "");
        var commands = StreamDeckProfiles.Commands(new ControlCatalogue([], [cycle, mining]), null);
        foreach (var group in new[] { "Mining", "Salvage" })
            Assert.Equal("m", commands.Single(c => c.Id == $"preset/{group}/next_mode").Key);
        Assert.NotNull(commands.Single(c => c.Id == "preset/Mining/mining_mode").Problem);
    }
    /// <summary>
    /// The door actions moved from spaceship_general to seat_general, and
    /// every Doors key read "could not be matched" and was offered no key
    /// (1.3.64). A preset finds an action that changed map by its name, when
    /// only one map has it; a name two maps share is left unmatched rather
    /// than guessed.
    /// </summary>
    [Fact] public void A_preset_finds_its_action_after_the_game_moves_it_to_another_map()
    {
        string[] names = ["v_toggle_all_doors", "v_open_all_doors", "v_close_all_doors", "v_toggle_all_doorlocks", "v_lock_all_doors", "v_unlock_all_doors"];
        var moved = names.Select(n => new ActionInfo("cockpit_general", n, n, "", "", "", "", "", "press", "")).ToList();
        var doors = StreamDeckProfiles.Commands(new ControlCatalogue([], moved), null).Where(c => c.Group == "Doors" && c.Preset).ToList();
        Assert.Equal(6, doors.Count);
        Assert.All(doors, d => Assert.StartsWith("cockpit_general/", d.Action));
        // Unbound, so the page can offer a free key: the problem is the key, not the match.
        Assert.All(doors, d => Assert.DoesNotContain("could not be matched", d.Problem));

        var twice = moved.Append(new ActionInfo("vehicle_general", "v_toggle_all_doors", "x", "", "", "", "", "", "press", "")).ToList();
        var toggle = StreamDeckProfiles.Commands(new ControlCatalogue([], twice), null).Single(c => c.Id == "preset/Doors/toggle");
        Assert.Contains("could not be matched", toggle.Problem);
    }
    /// <summary>
    /// Shields is a folder of its own (1.2.68): the six faces and reset. The
    /// game gives none of them a key, on 4.10.3 or the 5.0 PTU, so on default
    /// bindings every one is greyed with the reason until it is bound, and a
    /// face bound in game is sent with that key.
    /// </summary>
    [Fact] public void Shield_faces_are_their_own_folder_and_wait_for_a_binding()
    {
        string[] faces = ["forward", "back", "left", "right", "up", "down"];
        var actions = faces.Select(f => new ActionInfo("spaceship_defensive", "v_shield_raise_level_" + f, "Shield raise level " + f, "", "", "", "", "", "press", ""))
            .Append(new ActionInfo("spaceship_defensive", "v_shield_reset_level", "Shield reset levels", "", "", "", "", "", "press", "")).ToList();
        var shields = StreamDeckProfiles.Commands(new ControlCatalogue([], actions), null).Where(c => c.Group == "Shields").ToList();
        Assert.Equal(["Front", "Back", "Left", "Right", "Top", "Bottom", "Reset"], shields.Select(c => c.Label.Split('\n')[1]));
        Assert.All(shields, c => { Assert.True(c.Preset); Assert.NotNull(c.Problem); Assert.Equal("1.2.68", c.Since); });
        // Each face drawn as itself (1.2.115): seven identical shields read as a list.
        Assert.Equal(["shield_front", "shield_back", "shield_left", "shield_right", "shield_top", "shield_bottom", "shield_balance"], shields.Select(c => c.Appearance.Icon));
        var bound = new ControlProfile("default", null, [], [new("spaceship_defensive", "v_shield_raise_level_forward", ControlInput.Parse("kb1_np_8"), null, null)]);
        var front = StreamDeckProfiles.Commands(new ControlCatalogue([], actions), bound).Single(c => c.Id == "preset/Shields/front");
        Assert.Null(front.Problem);
        Assert.Equal("np_8", front.Key);
    }
    private static ControlCatalogue Catalogue => new([new("ship", "Ship", "FLIGHT")], [new("ship", "gear", "Landing Gear", "", "n", "", "", "", "", "")]);
    [Fact] public void Rebound_keys_replace_defaults_and_explicitly_cleared_keys_stay_unbound()
    {
        var rebound = new ControlProfile("default", null, [], [new("ship", "gear", ControlInput.Parse("kb1_lalt+g"), null, null)]);
        Assert.Equal("lalt+g", StreamDeckProfiles.Commands(Catalogue, rebound)[0].Key);
        var cleared = rebound with { Bindings = [new("ship", "gear", ControlInput.Parse("kb1_ "), null, null)] };
        Assert.NotNull(StreamDeckProfiles.Commands(Catalogue, cleared)[0].Problem);
        Assert.Equal("n", StreamDeckProfiles.Commands(Catalogue, null)[0].Key);
    }
    [Theory] [InlineData("15",5,3)] [InlineData("xl",8,4)]
    public void Every_page_fits_the_device_and_every_folder_points_to_a_page(string model, int columns, int rows)
    {
        var commands = Enumerable.Range(0,80).Select(n => new DeckCommand("ship/"+n, "Ship", "Action " + n, "n", "", null)).ToList();
        using var bytes = new MemoryStream(StreamDeckProfiles.Build(model, commands, "C:/SC/PTU/Bin64/StarCitizen.exe"));
        using var zip = new ZipArchive(bytes);
        var sent = new List<string>(); var folders = new List<string>();
        foreach (var entry in zip.Entries.Where(e => e.FullName.Contains("/Profiles/") && e.FullName.EndsWith("/manifest.json")))
        {
            using var doc = JsonDocument.Parse(entry.Open());
            var actions = doc.RootElement.GetProperty("Controllers")[0].GetProperty("Actions");
            foreach(var action in actions.EnumerateObject())
            {
                var slot=action.Name.Split(',').Select(int.Parse).ToArray(); Assert.InRange(slot[0],0,columns-1); Assert.InRange(slot[1],0,rows-1);
                var value=action.Value; var kind=value.GetProperty("UUID").GetString();
                if(kind=="com.nlebel.starcitizen.command") sent.Add(value.GetProperty("Settings").GetProperty("label").GetString()!);
                if(kind=="com.elgato.streamdeck.profile.openchild") folders.Add(value.GetProperty("Settings").GetProperty("ProfileUUID").GetString()!);
            }
        }
        Assert.Equal(80,sent.Distinct().Count());
        foreach(var folder in folders) Assert.Contains(zip.Entries,e => e.FullName.EndsWith("/Profiles/"+folder+"/manifest.json"));
    }

    /// <summary>
    /// Folder names are drawn by the Stream Deck app, which clips a line at
    /// the key's edges instead of wrapping it (1.3.69). These were the 17
    /// of 67 folders on this install whose names ran off the key.
    /// </summary>
    [Theory]
    [InlineData("Movement", "Movement", 12)]
    [InlineData("Tractor Beam", "Tractor\nBeam", 12)]
    [InlineData("Ship Systems", "Ship\nSystems", 12)]
    [InlineData("Live Combat", "Live\nCombat", 12)]
    [InlineData("Live Fuel & Hull", "Live Fuel\n& Hull", 12)]
    [InlineData("Vehicles - Shields and Countermeasures", "Shields and\nCounter-\nmeasures", 10)]
    [InlineData("spaceship_auto_weapons", "Spaceship\nAuto\nWeapons", 10)]
    [InlineData("RemoteRigidEntityController", "Remote\nRigid Entity\nController", 10)]
    [InlineData("IFCS_controls", "IFCS\nControls", 12)]
    [InlineData("Flight", "Flight", 14)]
    public void A_folder_name_takes_the_largest_size_whose_lines_fit_the_key(string name, string shown, int size)
    {
        var label = StreamDeckProfiles.FolderLabel(name);
        Assert.Equal((shown, size), (label.Text, label.Size));
        Assert.All(label.Text.Split('\n'), line => Assert.True(StreamDeckProfiles.TitleWidth(line, label.Size) <= 60, $"{line} at {label.Size}"));
    }

    [Fact] public void Folder_keys_name_the_face_their_titles_were_measured_in()
    {
        var commands = new[] { new DeckCommand("tractor/a", "Tractor Beam", "Tractor Beam Toggle", "n", "", null) };
        using var zip = new ZipArchive(new MemoryStream(StreamDeckProfiles.Build("15", commands, null)));
        var titled = zip.Entries.Where(e => e.FullName.Contains("/Profiles/") && e.FullName.EndsWith("/manifest.json"))
            .SelectMany(e => { using var doc = JsonDocument.Parse(e.Open()); return doc.RootElement.GetProperty("Controllers")[0].GetProperty("Actions").EnumerateObject().Select(a => a.Value.GetProperty("States")[0].Clone()).ToList(); })
            .Where(state => state.TryGetProperty("Title", out _)).ToList();
        Assert.NotEmpty(titled);
        Assert.All(titled, state => Assert.Equal(StreamDeckProfiles.FolderFont, state.GetProperty("FontFamily").GetString()));
    }

    [Fact] public void Folder_back_and_more_keys_each_have_their_own_picture_inside_their_page()
    {
        var commands = Enumerable.Range(0, 40).Select(n => new DeckCommand("ship/" + n, "Ship", "Action " + n, "n", "", null)).ToList();
        using var zip = new ZipArchive(new MemoryStream(StreamDeckProfiles.Build("15", commands, null)));
        var used = new Dictionary<string, string>();
        foreach (var entry in zip.Entries.Where(e => e.FullName.Contains("/Profiles/") && e.FullName.EndsWith("/manifest.json")))
        {
            var page = entry.FullName[..^"manifest.json".Length];
            using var doc = JsonDocument.Parse(entry.Open());
            foreach (var action in doc.RootElement.GetProperty("Controllers")[0].GetProperty("Actions").EnumerateObject())
            {
                var state = action.Value.GetProperty("States")[0];
                if (!state.TryGetProperty("Image", out var image)) continue;
                Assert.Contains(zip.Entries, e => e.FullName == page + image.GetString());
                used[action.Value.GetProperty("Name").GetString() == "Back" ? "back" : action.Value.GetProperty("Name").GetString() == "More" ? "more" : "folder"] = image.GetString()!;
                Assert.Equal("bottom", state.GetProperty("TitleAlignment").GetString());
            }
        }
        Assert.Equal("Images/flight.png", used["folder"]);
        Assert.Equal("Images/back.png", used["back"]);
        Assert.Equal("Images/next.png", used["more"]);
    }

    [Fact] public void Exported_commands_keep_their_bindings_and_receive_distinct_function_icons()
    {
        var commands = new[] {
            new DeckCommand("ship/gear", "Flight", "Landing Gear", "rctrl+n", "", null),
            new DeckCommand("ship/v_self_destruct", "Ship & Utilities", "Self Destruct", "backspace", "delayed_press_medium", null, HoldFor: 0.5),
            new DeckCommand("mining/mining_power_up", "Mining", "Laser Power", "mwheel_up", "", null),
        };
        Assert.Equal("gear", commands[0].Appearance.Icon);
        Assert.Equal("warning", commands[1].Appearance.Icon);
        Assert.Equal("mining", commands[2].Appearance.Icon);
        Assert.NotEqual(commands[0].Appearance.Color, commands[2].Appearance.Color);
        using var zip = new ZipArchive(new MemoryStream(StreamDeckProfiles.Build("15", commands, null)));
        var keys = new Dictionary<string, JsonElement>();
        foreach (var entry in zip.Entries.Where(e => e.FullName.Contains("/Profiles/") && e.FullName.EndsWith("manifest.json")))
        {
            using var doc = JsonDocument.Parse(entry.Open());
            foreach (var action in doc.RootElement.GetProperty("Controllers")[0].GetProperty("Actions").EnumerateObject())
            {
                if (action.Value.GetProperty("UUID").GetString() != "com.nlebel.starcitizen.command") continue;
                var settings = action.Value.GetProperty("Settings");
                keys[settings.GetProperty("label").GetString()!] = settings.Clone();
            }
        }
        Assert.Equal("gear", keys["Landing Gear"].GetProperty("icon").GetString());
        Assert.Equal("rctrl+n", keys["Landing Gear"].GetProperty("keyOverride").GetString());
        Assert.Equal("warning", keys["Self Destruct"].GetProperty("icon").GetString());
        Assert.Equal(0, keys["Self Destruct"].GetProperty("holdMs").GetInt32());
        Assert.Equal("backspace", keys["Self Destruct"].GetProperty("keyOverride").GetString());
    }
    [Fact] public void Mining_wheel_presets_use_the_games_keyboard_field_but_respect_removal()
    {
        var action = new ActionInfo("spaceship_mining", "v_increase_mining_throttle", "Mining power", "", "maxis_z", "", "", "", "press", "");
        var catalogue = new ControlCatalogue([], [action]);
        var wheel = StreamDeckProfiles.Commands(catalogue,null).Single(c => c.Id == "preset/Mining/mining_power_up");
        Assert.Equal("mwheel_up", wheel.Key); Assert.Null(wheel.Problem);
        var profile = new ControlProfile("default",null,[],[new(action.ActionMap,action.Name,ControlInput.Parse("kb1_ "),null,null)]);
        Assert.NotNull(StreamDeckProfiles.Commands(catalogue,profile).Single(c => c.Id == wheel.Id).Problem);
    }
    [Fact] public void Unsupported_inputs_and_activation_modes_are_explained()
    {
        // A stick is nothing the app can press; nor is a key it has no code for.
        foreach (var input in new[] { "js1_button2", "kb1_unknown" })
        {
            var odd = Catalogue with { Actions = [Catalogue.Actions[0] with { Keyboard = "" }] };
            var bound = new ControlProfile("default", null, [], [new("ship", "gear", ControlInput.Parse(input), null, null)]);
            Assert.Equal("", StreamDeckProfiles.Commands(odd, bound)[0].Key);
            Assert.NotNull(StreamDeckProfiles.Commands(odd, bound)[0].Problem);
        }
        var catalogue = Catalogue with { Actions = [Catalogue.Actions[0] with { ActivationMode = "double_tap" }], Modes = Modes };
        Assert.NotNull(StreamDeckProfiles.Commands(catalogue,null)[0].Problem);
    }

    // The rules as defaultProfile.xml defines them on this install (Alpha 4.10).
    private static readonly Dictionary<string, ActivationRule> Modes = new()
    {
        ["double_tap"] = new(true, false, false, MultiTap: 2),
        ["delayed_press_medium"] = new(true, false, false, PressTriggerThreshold: 0.5),
        ["tap"] = new(false, false, true, ReleaseTriggerThreshold: 0.25),
        ["hold"] = new(true, false, true),
    };

    [Fact] public void Delayed_actions_say_how_long_to_hold_rather_than_firing_on_a_touch()
    {
        ActionInfo Act(string name, string mode, ActivationRule? inline = null) =>
            new("ship", name, name, "", "n", "", "", "", mode, "", inline);
        var catalogue = new ControlCatalogue([new("ship", "Ship", "FLIGHT")], [
            Act("destruct", "delayed_press_medium"),
            // Decoy: launches on a press, sets and launches the burst after 0.25 s.
            Act("decoy", "", new ActivationRule(true, true, true, HoldTriggerDelay: 0.25)),
            // Shields - Set to Max (Hold): nothing until 0.25 s.
            Act("shields", "", new ActivationRule(false, true, false, HoldTriggerDelay: 0.25)),
            Act("pip", "tap"),
            Act("boost", "hold"),
        ], Modes);
        var commands = StreamDeckProfiles.Commands(catalogue, null).Where(c => !c.Preset).ToDictionary(c => c.Id.Split('/')[1]);

        Assert.Equal((0.5, false), (commands["destruct"].HoldFor, commands["destruct"].TapOrHold));
        Assert.Equal((0.25, true), (commands["decoy"].HoldFor, commands["decoy"].TapOrHold));
        Assert.Equal((0.25, false), (commands["shields"].HoldFor, commands["shields"].TapOrHold));
        Assert.Equal(0, commands["pip"].HoldFor);
        Assert.Equal(0, commands["boost"].HoldFor);
        // Nothing is stretched: the finger still decides, as on the keyboard.
        Assert.All(commands.Values, c => Assert.Equal(0, c.Hold));
        Assert.All(commands.Values, c => Assert.Null(c.Problem));
    }

    [Fact] public void A_preset_keeps_the_hold_note_unless_it_already_holds_or_taps()
    {
        var destruct = new ActionInfo("spaceship_general", "v_self_destruct", "Self Destruct", "", "backspace", "", "", "", "delayed_press_medium", "");
        var catalogue = new ControlCatalogue([new("spaceship_general", "General", "FLIGHT")], [destruct], Modes);
        var preset = StreamDeckProfiles.Commands(catalogue, null).Single(c => c.Id == "preset/Ship & Utilities/self_destruct");
        Assert.Equal(0.5, preset.HoldFor);
    }

    /// <summary>
    /// Opening a jump point and undocking (a command module, a snub) are one
    /// key each in the game: Request Jump, and the docking key, whose own
    /// labels are Initiate, Cancel and Undock - there is no separate undock
    /// action in 4.10.3 or on the 5.0 PTU. Both fire on a tap, so the keys tap.
    /// </summary>
    [Fact] public void Flight_has_keys_to_request_a_jump_and_to_dock_or_undock()
    {
        var jump = new ActionInfo("spaceship_movement", "v_toggle_jump_request", "Jump Drive - Request Jump", "", "ralt+f9", "", "", "", "tap", "");
        var dock = new ActionInfo("spaceship_docking", "v_toggle_docking_request", "Docking (Initiate)", "", "ralt+n", "", "", "", "tap", "");
        var catalogue = new ControlCatalogue(
            [new("spaceship_movement", "Flight - Movement", "FLIGHT"), new("spaceship_docking", "Flight - Docking", "FLIGHT")], [jump, dock], Modes);
        var commands = StreamDeckProfiles.Commands(catalogue, null).Where(c => c.Preset).ToDictionary(c => c.Id);

        var request = commands["preset/Flight/jump"];
        var undock = commands["preset/Flight/dock"];

        Assert.Equal("spaceship_movement/v_toggle_jump_request", request.Action);
        Assert.Equal("ralt+f9", request.Key);
        Assert.Equal("spaceship_docking/v_toggle_docking_request", undock.Action);
        Assert.Equal("ralt+n", undock.Key);
        Assert.All([request, undock], c =>
        {
            Assert.True(c.Tap);
            Assert.Null(c.Problem);
            Assert.Equal("Flight", c.Group);
            Assert.Equal("1.2.133", c.Since);
        });
    }

    /// <summary>
    /// The server ships the packed .streamDeckPlugin, not the source beside it,
    /// so an edit to press.js that was never repacked would ship the old presses
    /// without a word. Line endings are compared loosely: git checks text out
    /// as CRLF here and the pack was made from LF.
    /// </summary>
    [Fact] public void The_packed_plugin_is_built_from_the_source_beside_it()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        var deck = Path.Combine(dir!.FullName, "integrations", "streamdeck");
        var source = Path.Combine(deck, "com.nlebel.starcitizen.sdPlugin");
        using var zip = ZipFile.OpenRead(Path.Combine(deck, "com.nlebel.starcitizen.streamDeckPlugin"));
        static byte[] Text(byte[] bytes) => System.Text.Encoding.UTF8.GetBytes(System.Text.Encoding.UTF8.GetString(bytes).Replace("\r\n", "\n"));

        var packed = zip.Entries.Where(e => e.Length > 0 && !e.FullName.Contains("node_modules")).ToDictionary(e => e.FullName.Replace('\\', '/'));
        var files = Directory.GetFiles(source, "*", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "node_modules" + Path.DirectorySeparatorChar)).ToList();
        Assert.Equal(packed.Keys.Order(), files.Select(f => "com.nlebel.starcitizen.sdPlugin/" + Path.GetRelativePath(source, f).Replace('\\', '/')).Order());
        foreach (var file in files)
        {
            var entry = packed["com.nlebel.starcitizen.sdPlugin/" + Path.GetRelativePath(source, file).Replace('\\', '/')];
            using var stream = entry.Open(); using var copy = new MemoryStream(); stream.CopyTo(copy);
            var binary = file.EndsWith(".png", StringComparison.OrdinalIgnoreCase);
            Assert.True((binary ? File.ReadAllBytes(file) : Text(File.ReadAllBytes(file))).AsSpan().SequenceEqual(binary ? copy.ToArray() : Text(copy.ToArray())),
                $"{entry.FullName} differs from the source: repack the plugin (integrations/streamdeck/README.md).");
        }

        using var manifest = JsonDocument.Parse(packed["com.nlebel.starcitizen.sdPlugin/manifest.json"].Open());
        Assert.Equal(StreamDeckProfiles.PluginVersion, manifest.RootElement.GetProperty("Version").GetString());
        // Single-file builds serve the embedded renderer. Keeping only the
        // loose browser file current would make the two hosts show different keys.
        foreach (var (resource, file) in new[] { ("art", "bin/key-art.js"), ("appearance", "data/appearance.json") })
        {
            using var embedded = typeof(StreamDeckProfiles).Assembly.GetManifestResourceStream("streamdeck." + resource);
            Assert.NotNull(embedded);
            using var copy = new MemoryStream(); embedded.CopyTo(copy);
            Assert.Equal(Text(File.ReadAllBytes(Path.Combine(source, file))), Text(copy.ToArray()));
        }
    }

    private static string Root()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        return dir!.FullName;
    }

    /// <summary>
    /// A laid-out folder (1.2.115) has to fill the device exactly, keep Back
    /// where every other page has it, and give every preset of the folder a
    /// place: one left out would make the builder fall back to a list.
    /// </summary>
    [Theory] [InlineData("15", 5, 3)] [InlineData("xl", 8, 4)]
    public void Laid_out_folders_fit_the_device_and_place_every_preset_once(string model, int columns, int rows)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "integrations", "streamdeck", "presets.json")));
        var presets = doc.RootElement.EnumerateArray().Select(p => (Id: p.GetProperty("id").GetString()!, Group: p.GetProperty("group").GetString()!)).ToList();
        Assert.Equal(["Doors", "Power", "Shields"], StreamDeckProfiles.Layouts.Keys.Order());
        foreach (var (folder, models) in StreamDeckProfiles.Layouts)
        {
            var grid = models[model];
            Assert.Equal(rows, grid.Length);
            Assert.All(grid, row => Assert.Equal(columns, row.Length));
            Assert.Equal("<", grid[0][0]);
            var cells = grid.SelectMany(r => r).Where(c => c is not ("" or "<")).ToList();
            Assert.Equal(cells.Count, cells.Distinct().Count());
            Assert.All(cells, cell => Assert.Contains(cell, presets.Select(p => p.Id)));
            Assert.All(presets.Where(p => p.Group == folder), p => Assert.Contains(p.Id, cells));
        }
    }

    private static Dictionary<string, string> Slots(byte[] profile, string folder)
    {
        using var zip = new ZipArchive(new MemoryStream(profile));
        foreach (var entry in zip.Entries.Where(e => e.FullName.Contains("/Profiles/") && e.FullName.EndsWith("/manifest.json")))
        {
            using var doc = JsonDocument.Parse(entry.Open());
            if (doc.RootElement.GetProperty("Name").GetString() != folder) continue;
            return doc.RootElement.GetProperty("Controllers")[0].GetProperty("Actions").EnumerateObject().ToDictionary(a => a.Name,
                a => a.Value.GetProperty("UUID").GetString() == "com.nlebel.starcitizen.command"
                    ? a.Value.GetProperty("Settings").GetProperty("label").GetString()! : a.Value.GetProperty("Name").GetString()!);
        }
        throw new InvalidOperationException(folder);
    }

    private static DeckCommand Preset(string id, string group, string label) => new("preset/" + id, group, label, "n", "", null, true);

    [Fact]
    public void Shield_faces_stand_round_balance_the_way_they_sit_on_the_ship()
    {
        var faces = new[] { "front", "back", "left", "right", "top", "bottom", "reset" }.Select(f => Preset("Shields/" + f, "Shields", f)).ToList();
        var slots = Slots(StreamDeckProfiles.Build("15", faces, null), "Shields");

        Assert.Equal("Back", slots["0,0"]);
        Assert.Equal("front", slots["2,0"]);
        Assert.Equal("left", slots["1,1"]);
        Assert.Equal("reset", slots["2,1"]);
        Assert.Equal("right", slots["3,1"]);
        Assert.Equal("back", slots["2,2"]);
        Assert.Equal("top", slots["4,0"]);
        Assert.Equal("bottom", slots["4,2"]);
        // The gaps are the shape: nothing is pulled forward to fill them.
        Assert.Equal(8, slots.Count);
    }

    [Fact]
    public void Pips_stand_in_a_column_per_system_and_shield_power_joins_the_shields_when_picked()
    {
        var picked = new[] { Preset("Power/pip_wpn_up", "Power", "WPN +"), Preset("Power/pip_wpn_max", "Power", "WPN MAX"), Preset("Power/pip_wpn_down", "Power", "WPN -"),
            Preset("Power/pip_shd_up", "Power", "SHD +"), Preset("Shields/front", "Shields", "front"), Preset("Flight/power_shields", "Flight", "Shield Power") };
        var profile = StreamDeckProfiles.Build("15", picked, null);

        var power = Slots(profile, "Power");
        Assert.Equal(["WPN +", "WPN MAX", "WPN -"], new[] { "1,0", "1,1", "1,2" }.Select(s => power[s]));
        Assert.Equal("SHD +", power["3,0"]);
        Assert.Equal("Shield Power", Slots(profile, "Shields")["0,2"]);
        Assert.Equal("Shield Power", Slots(profile, "Flight")["1,0"]);
    }

    [Fact]
    public void A_folder_with_a_key_its_layout_has_no_place_for_falls_back_to_a_list()
    {
        var picked = new[] { Preset("Shields/front", "Shields", "front"), new DeckCommand("x/other", "Shields", "Other", "n", "", null) };
        var slots = Slots(StreamDeckProfiles.Build("15", picked, null), "Shields");
        Assert.Equal(["Back", "front", "Other"], new[] { "0,0", "1,0", "2,0" }.Select(s => slots[s]));
    }

    /// <summary>
    /// Pages arranged in the preview (1.2.127) are built as they were shown;
    /// pages that would lose a key, or put one on Back or More, are not.
    /// </summary>
    [Fact]
    public void Arranged_pages_are_built_as_shown_and_refused_when_they_would_lose_a_key()
    {
        var keys = new[] { "a", "b", "c" }.Select(k => new DeckCommand("x/" + k, "Seats", k.ToUpperInvariant(), "n", "", null)).ToList();
        string[] Page(params (int At, string Id)[] cells) { var p = Enumerable.Repeat("", 15).ToArray(); p[0] = "<"; foreach (var (at, id) in cells) p[at] = id; return p; }

        var pages = new Dictionary<string, string[][]> { ["Seats"] = [Page((5, "x/a"), (10, "x/b"), (3, "x/c"))] };
        var slots = Slots(StreamDeckProfiles.Build("15", keys, null, null, pages), "Seats");
        Assert.Equal(["A", "B", "C"], new[] { "0,1", "0,2", "3,0" }.Select(s => slots[s]));
        Assert.Equal(4, slots.Count);

        // Missing a key: the folder is laid out as before rather than dropping it.
        var short_ = new Dictionary<string, string[][]> { ["Seats"] = [Page((5, "x/a"), (10, "x/b"))] };
        Assert.Equal("A", Slots(StreamDeckProfiles.Build("15", keys, null, null, short_), "Seats")["1,0"]);
        // A key on More of a page that has a next one is refused the same way.
        var more = Page((5, "x/a")); more[14] = "x/b";
        Assert.Null(StreamDeckProfiles.Arranged([more, Page((1, "x/c"))], ["x/a", "x/b", "x/c"], new HashSet<string> { "x/a", "x/b", "x/c" }, 15, true));
        // The deck's first page has no Back: a folder may stand in its corner.
        var home = Enumerable.Repeat("", 15).ToArray(); home[0] = "Seats";
        Assert.NotNull(StreamDeckProfiles.Arranged([home], ["Seats"], new HashSet<string> { "Seats" }, 15, false));
    }

    /// <summary>The Doors folder (1.2.117): the toggles in the middle, open and unlock left of them.</summary>
    [Fact]
    public void Doors_stand_with_their_toggles_between_the_two_ways()
    {
        var keys = new[] { "toggle", "open", "close", "locks", "lock", "unlock" }.Select(k => Preset("Doors/" + k, "Doors", k)).ToList();
        var slots = Slots(StreamDeckProfiles.Build("15", keys, null), "Doors");

        Assert.Equal(["open", "toggle", "close"], new[] { "1,0", "2,0", "3,0" }.Select(s => slots[s]));
        Assert.Equal(["unlock", "locks", "lock"], new[] { "1,1", "2,1", "3,1" }.Select(s => slots[s]));
        Assert.Equal("door", StreamDeckProfiles.GroupAppearance("Doors").Icon);
        Assert.Equal("lock", StreamDeckProfiles.Appearance("preset/Doors/locks", "Doors", "Door\nLocks").Icon);
        Assert.Equal("door", StreamDeckProfiles.Appearance("preset/Doors/toggle", "Doors", "Doors").Icon);
    }

    /// <summary>
    /// Dock / Undock draws its own picture (1.2.143), not the flight arrow it
    /// shared with five other Flight keys; the docking camera stays a camera.
    /// </summary>
    [Fact]
    public void Docking_has_its_own_picture()
    {
        Assert.Equal("dock", StreamDeckProfiles.Appearance("preset/Flight/dock", "Flight", "Dock\nUndock").Icon);
        Assert.Equal("camera", StreamDeckProfiles.Appearance("spaceship_docking/v_dock_toggle_view", "Spaceship - Docking", "Docking Camera Toggle").Icon);
        Assert.NotEqual(StreamDeckProfiles.Appearance("preset/Doors/toggle", "Doors", "Doors").Icon,
            StreamDeckProfiles.Appearance("preset/Flight/dock", "Flight", "Dock\nUndock").Icon);
    }

    /// <summary>
    /// The default deck (1.2.144): seven folders on a 15-key's first page
    /// rather than twelve, the five small ones opening from Ship Systems with
    /// the power toggles that left Flight, and Quantum Jump beside Quantum
    /// Mode in the room that made.
    /// </summary>
    [Fact]
    public void The_default_deck_opens_small_folders_from_ship_systems()
    {
        var presets = StreamDeckProfiles.Commands(new ControlCatalogue([], []), null).Where(c => c.Preset && c.Group != "Extended" && !StreamDeckProfiles.IsLive(c.Group))
            .Select(c => c with { Key = "n", Problem = null }).ToList();
        var (folders, parent) = StreamDeckProfiles.Tree(presets.Select(c => c.InFolder));
        // Points (1.4.63): the marking keys, last, since they press nothing in the game.
        Assert.Equal(["Flight", "Combat", "Ship Systems", "Utilities", "Mining", "Salvage", "Ground Vehicle", "Points"], folders.Where(f => parent[f] == ""));
        Assert.Equal(["Power", "Shields", "Doors", "Scan", "Tractor Beam"], folders.Where(f => parent[f] == "Ship Systems"));
        Assert.Equal("Flight", presets.Single(c => c.Id == "preset/Ship & Utilities/quantum").Group);
        Assert.All(presets.Where(c => c.InFolder == "Flight"), c => Assert.DoesNotContain("power", c.Id));

        var profile = StreamDeckProfiles.Build("15", presets, null);
        var home = Slots(profile, "Star Citizen");
        Assert.Equal(8, home.Count);
        var ship = Slots(profile, "Ship Systems");
        Assert.Equal(["Back", "Power\nAll", "Engines", "Shield\nPower", "Weapon\nPower", "Power", "Shields", "Doors", "Scan", "Tractor Beam"],
            Enumerable.Range(0, 10).Select(i => ship[$"{i % 5},{i / 5}"]));
        Assert.Equal("engine", StreamDeckProfiles.GroupAppearance("Ship Systems").Icon);
        Assert.Equal("utilities", StreamDeckProfiles.GroupAppearance("Utilities").Icon);
        // Every folder a page points to exists, so the deck has no dead folder key.
        using var zip = new ZipArchive(new MemoryStream(profile));
        foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith("/manifest.json") && e.FullName.Contains("/Profiles/")))
        {
            using var doc = JsonDocument.Parse(entry.Open());
            foreach (var action in doc.RootElement.GetProperty("Controllers")[0].GetProperty("Actions").EnumerateObject())
                if (action.Value.GetProperty("UUID").GetString() == "com.elgato.streamdeck.profile.openchild")
                    Assert.Contains(zip.Entries, e => e.FullName.EndsWith("/Profiles/" + action.Value.GetProperty("Settings").GetProperty("ProfileUUID").GetString() + "/manifest.json"));
        }
    }

    /// <summary>
    /// A parent is a folder only when it holds something worth the press: keys
    /// of its own, or two of its children. One child alone stands on the first page.
    /// </summary>
    [Fact]
    public void A_parent_holding_one_folder_steps_aside()
    {
        var (alone, up) = StreamDeckProfiles.Tree(["Flight", "Scan"]);
        Assert.Equal(["Flight", "Scan"], alone);
        Assert.Equal("", up["Scan"]);
        var (two, parent) = StreamDeckProfiles.Tree(["Scan", "Doors"]);
        Assert.Equal(["Ship Systems", "Scan", "Doors"], two);
        Assert.Equal(["", "Ship Systems", "Ship Systems"], two.Select(f => parent[f]));
    }

    /// <summary>
    /// Commands picked from the whole catalogue join the preset folder they
    /// belong beside (1.2.144) instead of a folder per action map, which gave
    /// "Cockpit" and "Seats and Operator Modes" two keys each.
    /// </summary>
    [Theory]
    [InlineData("seat_general/v_set_guns_mode", "Combat")]                     // a preset presses it
    [InlineData("seat_general/v_lock_all_doors", "Doors")]
    [InlineData("spaceship_movement/v_transform_deploy", "Utilities")]          // beside v_transform_cycle
    [InlineData("spaceship_power/v_power_set_weapons_on", "Ship Systems")]      // not into the laid-out pips
    [InlineData("vehicle_general/v_close_all_doors", "Ground Vehicle")]        // vehicle_general is the ground vehicles' map
    [InlineData("unknown_map/v_open_all_doors", "Doors")]                       // a map no preset uses: the same action name
    [InlineData("spaceship_salvage/v_salvage_toggle_beam_spacing_axis", "Salvage")]
    [InlineData("player_choice/pc_focus", null)]                                // nothing like it: its own folder
    public void A_catalogue_pick_joins_the_preset_folder_it_belongs_beside(string action, string? folder)
    {
        using var doc = JsonDocument.Parse(File.ReadAllText(Path.Combine(Root(), "integrations", "streamdeck", "presets.json")));
        var presets = doc.RootElement.EnumerateArray().Select(p => (p.GetProperty("action").GetString()!, p.GetProperty("group").GetString()!)).ToList();
        Assert.Equal(folder, StreamDeckProfiles.FolderFor(action, presets));
    }

    [Fact]
    public void A_catalogue_pick_is_built_into_its_folder_but_listed_under_its_action_map()
    {
        var lockDoors = new ActionInfo("spaceship_general", "v_lock_all_doors", "Lock All Doors", "", "l", "", "", "", "press", "");
        var catalogue = new ControlCatalogue([new("spaceship_general", "Vehicles - Cockpit", "FLIGHT")], [lockDoors]);
        var pick = StreamDeckProfiles.Commands(catalogue, null).Single(c => !c.Preset);
        Assert.Equal(("Vehicles - Cockpit", "Doors"), (pick.Group, pick.InFolder));
        // Listed ahead of the presets, built after them: Flight still leads the first page, Open Doors its folder.
        var profile = StreamDeckProfiles.Build("15", [pick, Preset("Flight/gear", "Flight", "Gear"), Preset("Doors/open", "Doors", "Open")], null);
        Assert.Equal(["Flight", "Doors"], new[] { "0,0", "1,0" }.Select(s => Slots(profile, "Star Citizen")[s]));
        Assert.Equal(["Open", "Lock All Doors"], new[] { "1,0", "2,0" }.Select(s => Slots(profile, "Doors")[s]));
    }
}
