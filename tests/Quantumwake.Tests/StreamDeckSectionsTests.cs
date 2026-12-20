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
    public void Three_suggestions_each_unlike_the_others_and_each_with_a_reason()
    {
        var suggestions = StreamDeckSections.Resolve(Presets());
        Assert.Equal(["run", "fight", "essentials"], suggestions.Select(s => s.Id));
        Assert.All(suggestions, s => Assert.False(string.IsNullOrWhiteSpace(s.Why)));
        // No two group the keys the same way.
        var shapes = suggestions.Select(s => string.Join("|", s.Sections.Select(x => x.Name))).ToList();
        Assert.Equal(shapes.Count, shapes.Distinct().Count());
        // Dogfight keeps the two folders laid out as the game's own screens.
        Assert.Equal(["Power", "Shields"], suggestions.Single(s => s.Id == "fight").Keep);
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
    public void A_folder_opens_one_level_down_at_most()
    {
        var sections = StreamDeckSections.ForDeck([
            new DeckSection("Run", "flight", ""),
            new DeckSection("Landing", "flight", "Run"),
            new DeckSection("Deeper", "flight", "Landing"),
            new DeckSection("In power", "power", "Power"),
            new DeckSection("In flight", "flight", "Flight"),
            new DeckSection("Itself", "flight", "Itself"),
        ], Presets());

        Assert.Equal(["", "Run", "", "", "Flight", ""], sections.Select(s => s.Parent));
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
    public void Every_picture_a_folder_can_wear_is_one_the_profile_already_carries()
    {
        Assert.Equal(DeckSections.Looks, StreamDeckSections.Looks.Select(l => l.Id));
        Assert.All(StreamDeckSections.Looks, l => Assert.Equal(l.Id, StreamDeckProfiles.LookAppearance(l.Id).Icon));
        Assert.All(StreamDeckSections.Looks, l => Assert.False(string.IsNullOrWhiteSpace(l.Category)));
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
