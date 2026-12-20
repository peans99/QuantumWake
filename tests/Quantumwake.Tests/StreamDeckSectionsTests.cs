using System.Text;
using System.IO.Compression;
using System.Text.Json;
using Quantumwake.Core.Controls;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// Folders that are not Quantum Wake's own (1.4.39): the suggested groupings
/// both pages offer, and the folders a pilot makes, built onto the deck.
/// </summary>
public sealed class StreamDeckSectionsTests
{
    private static List<DeckCommand> Presets() => StreamDeckProfiles.Commands(new ControlCatalogue([], []), null);

    private static DeckCommand Key(string id, string group, string label) => new(id, group, label, "n", "", null);

    [Fact]
    public void Every_key_a_suggestion_names_is_a_preset_a_reading_an_action_or_a_whole_folder()
    {
        var commands = Presets();
        var presets = commands.Where(c => c.Preset && c.Live is null).ToList();
        foreach (var (id, keys) in StreamDeckSections.Written)
            foreach (var key in keys)
            {
                var known = key.StartsWith("folder:") ? presets.Any(p => p.Group == key["folder:".Length..])
                    : key.StartsWith("preset/") || key.StartsWith("live/") ? commands.Any(c => c.Id == key)
                    : key.Count(ch => ch == '/') == 1;
                Assert.True(known, $"{id}: {key}");
            }
    }

    [Fact]
    public void Five_suggestions_each_unlike_the_others_and_each_with_a_reason()
    {
        var suggestions = StreamDeckSections.Resolve(Presets());
        Assert.Equal(["run", "fight", "essentials", "mining", "salvage"], suggestions.Select(s => s.Id));
        Assert.All(suggestions, s => Assert.False(string.IsNullOrWhiteSpace(s.Why)));
        // No two group the keys the same way.
        var shapes = suggestions.Select(s => string.Join("|", s.Sections.Select(x => x.Name))).ToList();
        Assert.Equal(shapes.Count, shapes.Distinct().Count());
        // Dogfight keeps the two folders laid out as the game's own screens.
        Assert.Equal(["Power", "Shields"], suggestions.Single(s => s.Id == "fight").Keep);
    }

    [Fact]
    public void The_mining_and_salvage_runs_are_whole_jobs_and_say_where_they_come_from()
    {
        // Every preset given a key, as an install where all of them are bound.
        var commands = Presets().Select(c => c with { Key = "n", Problem = null }).ToList();
        var suggestions = StreamDeckSections.Resolve(commands);
        foreach (var (id, folder, mode, work) in new[]
        {
            ("mining", "Mining", "preset/Mining/mining_mode", new[] { "preset/Mining/mining_fire", "preset/Mining/mining_power_up", "preset/Mining/mining_mod1" }),
            ("salvage", "Salvage", "preset/Salvage/salvage_mode", new[] { "preset/Salvage/salvage_fire_left", "preset/Salvage/salvage_fire_fracture", "preset/Tractor Beam/ship_distance_up" }),
        })
        {
            var run = suggestions.Single(s => s.Id == id);
            var keys = run.Sections.SelectMany(s => s.Keys!).ToList();
            // From arriving to selling: the mode, scanning and ping, the tools, the trip out, and the readings.
            Assert.Contains(mode, keys);
            Assert.Contains($"preset/{folder}/scan_mode", keys);
            Assert.Contains($"preset/{folder}/ping", keys);
            Assert.Contains("preset/Scan/scan", keys);
            Assert.Subset(keys.ToHashSet(), work.ToHashSet());
            Assert.Contains("preset/Ship & Utilities/quantum", keys);
            Assert.Contains("live/modes", keys);
            Assert.Contains("live/balance", keys);
            // Not one of the app's own folder kept whole: the job's own folders hold it all.
            Assert.Empty(run.Keep);
            // The mode folder follows the game's operator mode, the scanning one the scan mode.
            Assert.Contains(run.Sections, s => s.Follow!.Contains(id) && s.Keys!.Contains(mode));
            Assert.Contains(run.Sections, s => s.Follow!.Contains("scan"));
            // Each folder fits a 15-key page beside Back.
            Assert.All(run.Sections, s => Assert.InRange(s.Keys!.Count, 1, 14));
            // Honest about where it comes from: not his history, the game's commands.
            Assert.Contains("not from your own trips", run.Why);
        }
    }

    [Fact]
    public void A_suggestion_loses_only_the_keys_this_install_does_not_have()
    {
        // Presets only: none of the on-foot actions the catalogue would give.
        var run = StreamDeckSections.Resolve(Presets()).Single(s => s.Id == "run");
        var foot = run.Sections.Single(s => s.Name == "On foot");
        Assert.Equal(["live/health", "live/oxygen"], foot.Keys);
        // folder:Doors is every door preset, so one added later joins it.
        var doors = Presets().Where(c => c.Group == "Doors").Select(c => c.Id);
        Assert.Subset(run.Sections.Single(s => s.Name == "Cargo & doors").Keys!.ToHashSet(), doors.ToHashSet());
        // Live readings stand beside the keys.
        Assert.Contains("live/radar-altitude", run.Sections[0].Keys!);
    }

    [Fact]
    public void An_action_the_game_moved_is_found_by_its_name_and_a_gone_one_is_left_out()
    {
        var commands = new List<DeckCommand> { Key("seat_general/v_toggle_all_doors", "Seats", "Doors"), Key("player/mobiglas", "On foot", "mobiGlas") };
        var byId = commands.ToDictionary(c => c.Id);
        Assert.Equal(["seat_general/v_toggle_all_doors"], StreamDeckSections.Expand("spaceship_general/v_toggle_all_doors", commands, byId));
        Assert.Empty(StreamDeckSections.Expand("player/no_such_thing", commands, byId));
        Assert.Equal(["player/mobiglas"], StreamDeckSections.Expand("player/mobiglas", commands, byId));
    }

    [Fact]
    public void A_folder_takes_no_name_the_app_uses_and_a_key_stands_in_one_folder()
    {
        var commands = Presets();
        var sections = StreamDeckSections.ForDeck([
            new DeckSection("Flight", "flight", null, ["preset/Flight/gear"]),
            new DeckSection("Landing", "rocket", null, ["preset/Flight/gear", "preset/Flight/atc"]),
            new DeckSection("landing", "flight", null, ["preset/Flight/dock"]),
            new DeckSection("Approach", "flight", null, ["preset/Flight/gear", "preset/Flight/dock"]),
        ], commands);

        Assert.Equal(["Landing", "Approach"], sections.Select(s => s.Name));
        Assert.Equal("command", sections[0].Look);
        Assert.Equal(["preset/Flight/gear", "preset/Flight/atc"], sections[0].Keys);
        Assert.Equal(["preset/Flight/dock"], sections[1].Keys);
    }

    [Fact]
    public void A_folder_opens_from_his_own_as_deep_as_three_levels_and_no_deeper()
    {
        var sections = StreamDeckSections.ForDeck([
            new DeckSection("Run", "flight", ""),
            new DeckSection("Landing", "flight", "Run"),
            new DeckSection("Deeper", "flight", "Landing"),
            new DeckSection("Too deep", "flight", "Deeper"),
            new DeckSection("In power", "power", "Power"),
            new DeckSection("In flight", "flight", "Flight"),
            new DeckSection("Below flight", "flight", "In flight"),
            new DeckSection("Under that", "flight", "Below flight"),
            new DeckSection("Itself", "flight", "Itself"),
            new DeckSection("Wrong case", "flight", "run"),
        ], Presets());

        // Level 3 stands; the fourth comes up to the first page, and so does a
        // folder inside one of the app's children or itself. The app's Flight
        // stands on the first page, so a folder inside it is level 2.
        Assert.Equal(["", "Run", "Landing", "", "", "Flight", "In flight", "", "", ""], sections.Select(s => s.Parent));
        Assert.Equal(3, DeckSections.MaxLevel);
    }

    [Fact]
    public void A_ring_of_folders_is_broken_where_it_comes_round()
    {
        var sections = DeckSections.Tidy([
            new DeckSection("A", "flight", "B"),
            new DeckSection("B", "flight", "C"),
            new DeckSection("C", "flight", "A"),
        ]);
        Assert.Equal(["B", "C", ""], sections.Select(s => s.Parent));
    }

    [Fact]
    public void A_folder_saved_one_level_down_loads_as_it_was()
    {
        var saved = new[]
        {
            new DeckSection("Fight", "combat", "", ["preset/Combat/decoy"]),
            new DeckSection("Spares", "command", "Fight", ["preset/Combat/noise"]),
            new DeckSection("Approach", "flight", "Flight", ["preset/Flight/atc"]),
        };
        Assert.Equal(["", "Fight", "Flight"], StreamDeckSections.ForDeck(saved, Presets()).Select(s => s.Parent));
    }

    [Fact]
    public void The_tree_places_a_folder_inside_his_folder_inside_the_apps_and_keeps_the_apps_own_as_before()
    {
        var parents = StreamDeckSections.Parents(DeckSections.Tidy([
            new DeckSection("Approach", "flight", "Flight"),
            new DeckSection("Pads", "dock", "Approach"),
        ]));
        var (folders, parent) = StreamDeckProfiles.Tree(["Approach", "Pads", "Flight", "Power", "Shields"], parents);
        Assert.Equal(["Flight", "Approach", "Pads", "Ship Systems", "Power", "Shields"], folders);
        Assert.Equal(["", "Flight", "Approach", "", "Ship Systems", "Ship Systems"], folders.Select(f => parent[f]));

        // Flight with nothing of its own and one folder inside: the folder stands where Flight would have.
        (folders, parent) = StreamDeckProfiles.Tree(["Approach", "Pads"], parents);
        Assert.Equal(["Approach", "Pads"], folders);
        Assert.Equal(["", "Approach"], folders.Select(f => parent[f]));

        // A ring in a map nobody tidied still ends.
        (folders, parent) = StreamDeckProfiles.Tree(["A", "B"], new Dictionary<string, string> { ["A"] = "B", ["B"] = "A" });
        Assert.Equal(2, folders.Count);
        Assert.Contains("", folders.Select(f => parent[f]));
    }

    /// <summary>
    /// The deck as the Stream Deck software reads it: from the first page,
    /// through each folder key to the page it names. Three of his levels
    /// built, on the 15-key and the XL, every page reachable, every page
    /// below the first with Back, no key naming a page that is not there.
    /// </summary>
    [Theory]
    [InlineData("15")]
    [InlineData("xl")]
    public void Three_levels_are_built_as_folders_in_folders_each_with_its_way_back(string model)
    {
        var commands = Presets().Select(c => c with { Key = "n", Problem = null }).ToList();
        var sections = StreamDeckSections.ForDeck([
            new DeckSection("Ore run", "mining", "", ["preset/Mining/mining_fire"], Category: "mining"),
            new DeckSection("Rocks", "scan", "Ore run", ["preset/Scan/ping"], Category: "mining"),
            new DeckSection("Cracking", "warning", "Rocks", ["preset/Combat/decoy"], Category: "mining"),
            new DeckSection("Approach", "flight", "Flight", ["preset/Flight/atc"], Category: "flying"),
            new DeckSection("Pads", "dock", "Approach", ["preset/Flight/gear"], Category: "flying"),
        ], commands);
        Assert.Equal(["", "Ore run", "Rocks", "Flight", "Approach"], sections.Select(s => s.Parent));
        var ids = sections.SelectMany(s => s.Keys!).Append("preset/Flight/dock").ToHashSet();
        var picked = StreamDeckSections.Apply(commands, sections).Where(c => ids.Contains(c.Id)).ToList();

        using var zip = new ZipArchive(new MemoryStream(StreamDeckProfiles.Build(model, picked, null, sections: sections)));
        var pages = new Dictionary<string, JsonElement>(StringComparer.OrdinalIgnoreCase);
        string? first = null;
        foreach (var entry in zip.Entries.Where(e => e.FullName.EndsWith("manifest.json")))
        {
            using var stream = entry.Open();
            var json = JsonDocument.Parse(stream).RootElement.Clone();
            var parts = entry.FullName.Split('/');
            if (parts.Length == 2) first = json.GetProperty("Pages").GetProperty("Pages")[0].GetString();
            else if (parts.Length == 4 && parts[1] == "Profiles") pages[parts[2]] = json;
        }
        Assert.NotNull(first);

        var depth = new Dictionary<string, int>(StringComparer.Ordinal);
        var dangling = 0;
        void Walk(string id, string name, int level, HashSet<string> seen)
        {
            if (!pages.TryGetValue(id, out var page)) { dangling++; return; }
            depth[name] = level;
            var actions = page.GetProperty("Controllers")[0].GetProperty("Actions").EnumerateObject().ToList();
            if (level > 0)
                Assert.Equal("com.elgato.streamdeck.profile.backtoparent", actions.Single(a => a.Name == "0,0").Value.GetProperty("UUID").GetString());
            foreach (var key in actions.Select(a => a.Value).Where(a => a.GetProperty("UUID").GetString() == "com.elgato.streamdeck.profile.openchild"))
            {
                var child = key.GetProperty("Settings").GetProperty("ProfileUUID").GetString()!;
                if (seen.Add(child)) Walk(child, key.GetProperty("Name").GetString()!, level + 1, seen);
            }
        }
        Walk(first!, "Star Citizen", 0, new HashSet<string>(StringComparer.OrdinalIgnoreCase) { first! });

        Assert.Equal(0, dangling);
        Assert.Equal(1, depth["Ore run"]);
        Assert.Equal(2, depth["Rocks"]);
        Assert.Equal(3, depth["Cracking"]);
        Assert.Equal(1, depth["Flight"]);
        Assert.Equal(2, depth["Approach"]);
        Assert.Equal(3, depth["Pads"]);
        Assert.Equal(3, depth.Values.Max());
    }

    [Fact]
    public void A_folder_is_built_with_its_picture_its_keys_in_order_and_a_mix_of_live_and_command_keys()
    {
        var commands = Presets().Select(c => c with { Key = "n", Problem = null }).ToList();
        var sections = StreamDeckSections.ForDeck([
            new DeckSection("Landing", "door", "", ["preset/Flight/gear", "live/radar-altitude", "preset/Flight/atc"]),
            new DeckSection("Ramp", "door", "Landing", ["preset/Doors/open"]),
        ], commands);
        var placed = StreamDeckSections.Apply(commands, sections);
        var picked = placed.Where(c => c.Id is "preset/Flight/gear" or "live/radar-altitude" or "preset/Flight/atc" or "preset/Doors/open" or "preset/Combat/decoy").ToList();

        using var zip = new ZipArchive(new MemoryStream(StreamDeckProfiles.Build("15", picked, null, sections: sections)));
        var pages = Pages(zip);
        // The pilot's folder leads the first page, wearing the picture he chose.
        var home = pages["Star Citizen"];
        Assert.Equal("Landing", home["0,0"].Name);
        Assert.Equal("Images/door.png", home["0,0"].Image);
        Assert.Equal("Combat", home["1,0"].Name);
        // Inside: the keys in the order written, the reading among them, then the folder inside it.
        var landing = pages["Landing"];
        Assert.Equal(["Back", "SC Command", "SC Live", "SC Command", "Ramp"], new[] { "0,0", "1,0", "2,0", "3,0", "4,0" }.Select(s => landing[s].Name));
        Assert.Equal("SC Command", pages["Ramp"]["1,0"].Name);
        Assert.DoesNotContain("Doors", pages.Keys);
    }

    [Fact]
    public void Without_folders_of_his_own_the_deck_is_built_as_before()
    {
        var commands = Presets().Where(c => c.Group is "Flight" or "Doors" or "Power").Select(c => c with { Key = "n", Problem = null }).ToList();
        var (before, _) = StreamDeckProfiles.Tree(commands.Select(c => c.InFolder));
        var (after, _) = StreamDeckProfiles.Tree(commands.Select(c => c.InFolder), StreamDeckSections.Parents([]));
        Assert.Equal(before, after);
        Assert.Same(StreamDeckProfiles.Parents, StreamDeckSections.Parents([]));
    }

    [Fact]
    public void A_folder_belongs_to_one_of_a_fixed_list_of_categories_in_the_colours_of_the_apps_own_folders()
    {
        Assert.Equal(DeckSections.Categories, StreamDeckSections.Categories.Select(c => c.Id));
        // Each takes the colour of the app's folder for it, so a pilot's Mining folder looks like the app's Mining.
        var of = new Dictionary<string, string> { ["flying"] = "Flight", ["fighting"] = "Combat", ["systems"] = "Power", ["scanning"] = "Scan",
            ["mining"] = "Mining", ["salvage"] = "Salvage", ["cargo"] = "Doors", ["ground"] = "Ground Vehicle", ["other"] = "Utilities" };
        foreach (var (id, folder) in of)
            Assert.Equal(StreamDeckProfiles.GroupAppearance(folder).Color, StreamDeckSections.Categories.Single(c => c.Id == id).Color);
        // Every colour tells its category apart.
        Assert.Equal(10, StreamDeckSections.Categories.Select(c => c.Color).Distinct().Count());
        // The folder icon a category falls back to is one the profile carries.
        Assert.All(StreamDeckSections.Categories, c => Assert.Equal(c.Folder, StreamDeckProfiles.LookAppearance(c.Folder).Icon));
    }

    [Fact]
    public void Every_picture_is_an_icon_the_deck_keys_are_drawn_with_and_the_first_fourteen_stay()
    {
        var art = Encoding.UTF8.GetString(StreamDeckProfiles.Resource("art"));
        Assert.Equal(DeckSections.Looks.Order(), StreamDeckSections.Looks.Select(l => l.Id).Order());
        Assert.All(StreamDeckSections.Looks, l => Assert.Matches($@"\n\s+{l.Id}: '", art));
        Assert.All(StreamDeckSections.Looks, l => Assert.Contains(l.Category, DeckSections.Categories));
        // The folder icons a folder could wear before 1.4.46 are all still offered, so a saved one keeps its picture.
        Assert.Subset(DeckSections.Looks.ToHashSet(), new HashSet<string> { "flight", "engine", "power", "shield", "door", "combat", "scan", "tractor",
            "mining", "salvage", "ground", "utilities", "extended", "command" });
        Assert.True(DeckSections.Looks.Count > 30);
    }

    [Fact]
    public void A_folder_saved_before_categories_takes_the_one_its_picture_is_offered_under()
    {
        var sections = DeckSections.Tidy([
            new DeckSection("Old shields", "shield"),
            new DeckSection("Old cargo", "tractor"),
            new DeckSection("Scanning", "scan", Category: "mining"),
            new DeckSection("Chatter", "radio", Category: "comms"),
        ]);
        Assert.Equal(["systems", "cargo", "mining", "flying"], sections.Select(s => s.Category));
    }

    [Fact]
    public void Folders_of_one_category_stand_together_on_the_deck_in_the_order_their_first_came()
    {
        var commands = Presets().Select(c => c with { Key = "n", Problem = null }).ToList();
        var sections = StreamDeckSections.ForDeck([
            new DeckSection("Approach", "flight", "", ["preset/Flight/gear"], Category: "flying"),
            new DeckSection("Rocks", "mining", "", ["preset/Mining/mining_fire"], Category: "mining"),
            new DeckSection("Quantum", "quantum", "", ["preset/Ship & Utilities/quantum"], Category: "flying"),
        ], commands);
        var picked = StreamDeckSections.Apply(commands, sections).Where(c => c.Id is "preset/Flight/gear" or "preset/Mining/mining_fire" or "preset/Ship & Utilities/quantum").ToList();

        using var zip = new ZipArchive(new MemoryStream(StreamDeckProfiles.Build("15", picked, null, sections: sections)));
        var home = Pages(zip)["Star Citizen"];
        Assert.Equal(["Approach", "Quantum", "Rocks"], new[] { "0,0", "1,0", "2,0" }.Select(s => home[s].Name));
        // A key icon with no folder picture of its own, and no face from the page: its category's folder icon.
        Assert.Equal("Images/flight.png", home["1,0"].Image);
        // Stored as written: only where they stand changes.
        Assert.Equal(["Approach", "Rocks", "Quantum"], sections.Select(s => s.Name));
        Assert.Equal(["Approach", "Quantum", "Rocks"], DeckSections.InOrder(sections).Select(s => s.Name));
    }

    [Fact]
    public void A_folder_wears_the_face_the_page_drew_and_a_bad_one_costs_only_its_picture()
    {
        var commands = Presets().Select(c => c with { Key = "n", Problem = null }).ToList();
        var sections = StreamDeckSections.ForDeck([
            new DeckSection("Scanning", "scan", "", ["preset/Scan/ping"], Category: "mining"),
            new DeckSection("Odd", "target", "", ["preset/Combat/decoy"], Category: "fighting"),
        ], commands);
        var faces = StreamDeckProfiles.SectionPictures(new Dictionary<string, string>
        {
            ["Scanning"] = "data:image/png;base64," + Convert.ToBase64String(Png(144, 144)),
            ["Odd"] = "data:image/png;base64," + Convert.ToBase64String(Png(144, 90)),
            ["Nobody"] = "data:image/png;base64," + Convert.ToBase64String(Png(144, 144)),
        }, sections);
        Assert.Equal(["Scanning"], faces.Keys);
        Assert.False(StreamDeckProfiles.IsKeyPng("<svg/>"u8.ToArray()));
        Assert.Empty(StreamDeckProfiles.SectionPictures(new Dictionary<string, string> { ["Scanning"] = "data:image/png;base64,***" }, sections));

        var picked = StreamDeckSections.Apply(commands, sections).Where(c => c.Id is "preset/Scan/ping" or "preset/Combat/decoy").ToList();
        using var zip = new ZipArchive(new MemoryStream(StreamDeckProfiles.Build("15", picked, null, sections: sections, pictures: faces)));
        var home = Pages(zip)["Star Citizen"];
        Assert.Equal("Images/own0.png", home["0,0"].Image);
        // The face is written beside the page that shows the folder, and only there.
        var written = zip.Entries.Where(e => e.FullName.EndsWith("/Images/own0.png")).ToList();
        Assert.Single(written);
        Assert.Equal(Png(144, 144), ReadAll(written[0]));
        // The one with a bad face wears its category's folder icon.
        Assert.Equal("Images/combat.png", home["1,0"].Image);
    }

    private static byte[] Png(int width, int height)
    {
        var bytes = new byte[40];
        new byte[] { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A, 0, 0, 0, 13, (byte)'I', (byte)'H', (byte)'D', (byte)'R' }.CopyTo(bytes, 0);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(16), width);
        System.Buffers.Binary.BinaryPrimitives.WriteInt32BigEndian(bytes.AsSpan(20), height);
        return bytes;
    }

    private static byte[] ReadAll(ZipArchiveEntry entry)
    {
        using var stream = entry.Open();
        using var memory = new MemoryStream();
        stream.CopyTo(memory);
        return memory.ToArray();
    }

    private sealed record Slot(string Name, string? Image);

    private static Dictionary<string, Dictionary<string, Slot>> Pages(ZipArchive zip)
    {
        var pages = new Dictionary<string, Dictionary<string, Slot>>();
        foreach (var entry in zip.Entries.Where(e => e.FullName.Contains("/Profiles/") && e.FullName.EndsWith("/manifest.json")))
        {
            using var doc = JsonDocument.Parse(entry.Open());
            var name = doc.RootElement.GetProperty("Name").GetString()!;
            if (name.Length == 0) continue;
            pages[name] = doc.RootElement.GetProperty("Controllers")[0].GetProperty("Actions").EnumerateObject().ToDictionary(a => a.Name, a =>
            {
                var states = a.Value.GetProperty("States")[0];
                return new Slot(a.Value.GetProperty("Name").GetString()!, states.TryGetProperty("Image", out var image) ? image.GetString() : null);
            });
        }
        return pages;
    }
}
