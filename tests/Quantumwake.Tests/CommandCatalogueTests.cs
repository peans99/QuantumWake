using System.Text.Json;
using System.Text.RegularExpressions;
using Quantumwake.Core.Controls;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// Every list of commands says which entry of commands.json each of its lines
/// is. An id nobody else has is a typo, or a key the game has moved.
/// </summary>
public class CommandCatalogueTests
{
    private static string Read(params string[] path)
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        return File.ReadAllText(Path.Combine([dir!.FullName, .. path])).Replace("\r\n", "\n");
    }

    private static string PluginList => Read("integrations", "streamdeck", "com.nlebel.starcitizen.sdPlugin", "data", "commands.js");

    private static Dictionary<string, HashSet<string>> Lists()
    {
        using var presets = JsonDocument.Parse(Read("integrations", "streamdeck", "presets.json"));
        var sections = Regex.Matches(Read("integrations", "streamdeck", "sections.json"), "\"([a-z_]+/[A-Za-z0-9_]+)\"")
            .Select(m => m.Groups[1].Value).Where(id => !id.StartsWith("live/") && !id.StartsWith("preset/"));
        return new()
        {
            ["presets.json"] = [.. presets.RootElement.EnumerateArray().Select(p => p.GetProperty("action").GetString()!)],
            ["sections.json"] = [.. sections],
            ["the Follow Me situations"] = [.. StreamDeckSituation.All.SelectMany(s => s.Commands).Where(id => !id.StartsWith("preset/"))],
            ["VoiceCommands"] = [.. VoiceCommands.All.SelectMany(c => (c.MapIn?.Values ?? []).Append(c.ActionMap).Select(map => $"{map}/{c.Action}"))],
            ["mfd-core.js"] = [.. Regex.Matches(Read("web", "mfd-core.js"), "(?:^    \\[|g\\()'([a-z_]+/[a-z0-9_]+)'", RegexOptions.Multiline).Select(m => m.Groups[1].Value)],
            ["the plugin's commands.js"] = [.. Regex.Matches(PluginList, "action: \"([^\"]+)\"").Select(m => m.Groups[1].Value)],
            ["ActionStates"] = [.. ActionStates.All.Select(a => a.Action)],
        };
    }

    [Fact]
    public void Every_list_names_commands_the_catalogue_has_where_the_game_keeps_them_now()
    {
        var ids = CommandCatalogue.All.Select(c => c.Id).ToHashSet();
        Assert.Equal(CommandCatalogue.All.Count, ids.Count);
        var lists = Lists();
        Assert.All(lists, l => Assert.NotEmpty(l.Value));
        var wrong = lists.SelectMany(l => l.Value.Where(id => !ids.Contains(id))
            .Select(id => $"{l.Key}: {id}" + (CommandCatalogue.Find(id) is { } moved ? $" is {moved.Id} now" : " is not in commands.json"))).ToList();
        Assert.True(wrong.Count == 0, string.Join('\n', wrong));

        // And nothing is listed that nothing presses.
        var used = lists.Values.SelectMany(l => l).ToHashSet();
        Assert.Empty(ids.Except(used));
    }

    [Fact]
    public void The_mfds_buttons_are_the_ones_the_catalogue_gives_it()
    {
        static string Text(string js) => js.Replace("\\'", "'").Replace("\\\\", "\\");
        var written = Regex.Matches(Read("web", "mfd-core.js"), @"^    \[((?:'(?:[^'\\]|\\.)*'(?:, )?){5})\],$", RegexOptions.Multiline)
            .Select(m => string.Join('|', Regex.Matches(m.Groups[1].Value, @"'((?:[^'\\]|\\.)*)'").Select(s => Text(s.Groups[1].Value)))).ToList();
        var wanted = CommandCatalogue.All.Where(c => c.Mfd is not null)
            .Select(c => string.Join('|', c.Id, c.Mfd!.Label, c.Mfd.Caption, c.Mfd.Short, c.Mfd.Icon)).ToList();
        Assert.True(wanted.SequenceEqual(written), "web/mfd-core.js is not what commands.json says: run node tools/sync-commands.mjs");
    }

    /// <summary>The list a key placed by hand is picked from. "Custom" is the one with no action: the pilot types its key.</summary>
    [Fact]
    public void Every_command_in_the_plugins_own_list_says_which_action_it_is()
    {
        var lines = Regex.Matches(PluginList, "^  \\{ id: \"([^\"]+)\",(.*)$", RegexOptions.Multiline);
        Assert.Equal(99, lines.Count);
        Assert.Equal(["custom"], lines.Where(l => !l.Groups[2].Value.Contains("action: \"")).Select(l => l.Groups[1].Value));
    }

    [Fact]
    public void An_id_from_before_the_doors_moved_still_finds_them()
    {
        Assert.Equal("seat_general/v_lock_all_doors", CommandCatalogue.Current("spaceship_general/v_lock_all_doors"));
        Assert.Equal("nowhere/nothing", CommandCatalogue.Current("nowhere/nothing"));
        Assert.NotNull(ActionStates.Find("spaceship_general/v_open_all_doors"));
        Assert.True(StreamDeckState.CanLight("spaceship_general/v_open_all_doors") && StreamDeckState.CanLight("seat_general/v_open_all_doors"));
    }

    [Fact]
    public void Every_action_that_asks_for_a_state_has_the_toggle_that_undoes_it()
    {
        foreach (var state in ActionStates.All)
        {
            var toggle = ActionStates.Toggle(state);
            Assert.Null(toggle.Asks);
            Assert.Equal((state.Path, state.Kind, state.On, state.Inverted), (toggle.Path, toggle.Kind, toggle.On, toggle.Inverted));
        }
    }
}
