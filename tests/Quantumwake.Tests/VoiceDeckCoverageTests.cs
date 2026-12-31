using System.Text.Json;
using Quantumwake.Core.Controls;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// Voice says what the Stream Deck presses (1.4.61). Until then the copilot
/// had the 48 commands of the 1.2 line while the deck grew to 163 keys, and
/// nothing noticed the two lists drifting apart. These read the deck's own
/// lists - presets.json, the On foot situation and the suggested sets - so a
/// key added there fails here until it has a phrase or a written reason.
/// </summary>
public class VoiceDeckCoverageTests
{
    private static string Repo()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        return dir!.FullName;
    }

    private sealed record Preset(string Id, string Action, string Group, string Label);

    /// <summary>Every key the deck can be given, as (key, deck folder, label, game action map/name).</summary>
    internal static List<(string Key, string Group, string Label, string Action)> DeckKeys()
    {
        var root = Path.Combine(Repo(), "integrations", "streamdeck");
        var keys = JsonSerializer.Deserialize<List<Preset>>(File.ReadAllText(Path.Combine(root, "presets.json")),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!
            .Select(p => ("preset/" + p.Id, p.Group, p.Label.Replace('\n', ' '), p.Action)).ToList();
        foreach (var id in StreamDeckSituation.All.SelectMany(s => s.Commands).Where(id => !id.StartsWith("preset/", StringComparison.Ordinal)))
            keys.Add((id, "On foot", "", id));
        // The suggested sets also name game actions outright.
        using var sections = JsonDocument.Parse(File.ReadAllText(Path.Combine(root, "sections.json")));
        foreach (var suggestion in sections.RootElement.GetProperty("suggestions").EnumerateArray())
            foreach (var section in suggestion.GetProperty("sections").EnumerateArray())
                foreach (var key in section.GetProperty("keys").EnumerateArray().Select(k => k.GetString()!))
                    if (key.Contains('/') && !key.StartsWith("preset/", StringComparison.Ordinal) && !key.StartsWith("live/", StringComparison.Ordinal))
                        keys.Add((key, "Suggested", "", key));
        return [.. keys.DistinctBy(k => k.Item1)];
    }

    private static string Name(string action) => action[(action.IndexOf('/') + 1)..];

    /// <summary>
    /// By action name, not map: CIG moves actions between maps (the doors went
    /// to seat_general in 5.0), and the same name in the on-foot map is the
    /// same command said where the pilot stands (<see cref="VoiceCommand.MapIn"/>).
    /// </summary>
    [Fact]
    public void Every_deck_key_has_a_phrase_or_a_written_reason()
    {
        var keys = DeckKeys();
        var said = VoiceCommands.All.Select(c => c.Action).ToHashSet();
        var missing = keys.Where(k => !said.Contains(Name(k.Action)) && !VoiceCommands.Unspoken.ContainsKey(Name(k.Action)) && !VoiceCommands.SaidAs.ContainsKey(Name(k.Action)))
            // What a phrase could start from: the deck's own label, as the
            // key shows it. It still has to be measured (tools/voice-check).
            .Select(k => $"{k.Key} ({k.Action}): new(\"{Name(k.Action).ToLowerInvariant()}\", \"{(k.Label.Length > 0 ? k.Label : Name(k.Action).Replace('_', ' ')).ToLowerInvariant()}\", [], " +
                $"\"{k.Action[..k.Action.IndexOf('/')]}\", \"{Name(k.Action)}\", \"{k.Label}\")")
            .ToList();
        Assert.True(missing.Count == 0, "Deck keys with no phrase and no reason in VoiceCommands.Unspoken:" + Environment.NewLine + string.Join(Environment.NewLine, missing));

        // A reason or a stand-in is for a key the deck really has, and a key
        // is either said or explained, not both.
        var onDeck = keys.Select(k => Name(k.Action)).ToHashSet();
        Assert.All(VoiceCommands.Unspoken.Keys, a => Assert.True(onDeck.Contains(a), $"{a} is not on the deck"));
        Assert.All(VoiceCommands.Unspoken.Keys, a => Assert.DoesNotContain(a, said));
        Assert.All(VoiceCommands.SaidAs, s => Assert.True(onDeck.Contains(s.Key) && VoiceCommands.Find(s.Value) is not null, s.Key));
        Assert.All(VoiceCommands.Unspoken.Values, why => Assert.True(why.Length > 20, why));

        // The counts docs/voice-commands.md gives.
        Assert.Equal(163, keys.Count);
        Assert.Equal(145, onDeck.Count);
        Assert.Equal(8, VoiceCommands.Unspoken.Count);
        Assert.Equal(142, VoiceCommands.All.Count);
    }

    /// <summary>
    /// Every wording of the 48 commands as they were in 1.4.59 - each pattern
    /// spelled out in full - still reaches the same command and the same game
    /// action. A pilot's habits are the one thing a bigger vocabulary must not
    /// break.
    /// </summary>
    [Fact]
    public void Every_wording_from_before_still_presses_what_it_pressed()
    {
        var lines = File.ReadAllLines(Path.Combine(AppContext.BaseDirectory, "Fixtures", "voice-commands-1.4.59.tsv"));
        Assert.Equal(158, lines.Length);
        var wordings = 0;
        var wrong = new List<string>();
        foreach (var line in lines)
        {
            var (id, action, pattern) = line.Split('\t') switch { var p => (p[0], p[1], p[2]) };
            var command = VoiceCommands.Find(id);
            Assert.NotNull(command);
            // Where the game keeps it now: 5.0 moved the doors.
            Assert.Equal(CommandCatalogue.Current(action), $"{command!.ActionMap}/{command.Action}");
            Assert.Contains(pattern, command.Phrases);
            foreach (var wording in PhrasePattern.Parse(pattern).Expand())
            {
                wordings++;
                if (VoiceCommands.ForPhrase(wording)?.Id != id && wrong.Count < 20) wrong.Add($"'{wording}' is {VoiceCommands.ForPhrase(wording)?.Id ?? "nothing"}, was {id}");
            }
        }
        Assert.True(wrong.Count == 0, string.Join(Environment.NewLine, wrong));
        Assert.Equal(48, lines.Select(l => l.Split('\t')[0]).Distinct().Count());
        Assert.True(wordings > 5_000, $"only {wordings} wordings");
    }

    /// <summary>
    /// What is hard to undo waits for "confirm": a misheard phrase must not
    /// leave the pilot outside the ship, the ship without power, or the hold
    /// empty. Shields off is on the list because on and off are a sound apart.
    /// </summary>
    [Theory]
    [InlineData("selfdestruct", "Confirm self destruct?")]
    [InlineData("jettison", "Confirm jettison?")]
    [InlineData("shieldsoff", "Confirm shields off?")]
    [InlineData("eject", "Confirm eject?")]
    [InlineData("emergencyexit", "Confirm emergency exit?")]
    [InlineData("exitseat", "Confirm exit seat?")]
    [InlineData("power", "Confirm power toggle?")]
    public void Commands_that_are_hard_to_undo_wait_on_confirm(string id, string prompt)
    {
        var command = VoiceCommands.Find(id)!;
        Assert.True(command.Confirm);
        Assert.Equal(prompt, command.Prompt);

        var copilot = new VoiceCopilot();
        var on = new VoiceCommandSettings(Enabled: true);
        var at = new DateTimeOffset(2026, 12, 20, 20, 0, 0, TimeSpan.Zero);
        copilot.Hear(new HeardPhrase(VoiceCommands.WakePhrase, 0.99, at), on);
        var asked = copilot.Hear(new HeardPhrase(command.Phrase, 0.95, at.AddSeconds(1)), on);
        Assert.Null(asked.Press);
        Assert.Equal(prompt, asked.Say);
        Assert.Equal(id, copilot.Hear(new HeardPhrase(VoiceCommands.ConfirmPhrase, 0.95, at.AddSeconds(2)), on).Press?.Id);
    }

    [Fact]
    public void Only_those_ask_and_every_command_that_asks_has_its_question()
    {
        Assert.Equal(["selfdestruct", "jettison", "shieldsoff", "eject", "emergencyexit", "exitseat", "power"],
            VoiceCommands.All.Where(c => c.Confirm).Select(c => c.Id).OrderBy(PromptOrder));
        Assert.All(VoiceCommands.All.Where(c => c.Confirm), c => Assert.NotNull(c.Prompt));

        static int PromptOrder(string id) => Array.IndexOf(["selfdestruct", "jettison", "shieldsoff", "eject", "emergencyexit", "exitseat", "power"], id);
    }

    [Theory]
    [InlineData("lights on", "lights")]
    [InlineData("turn off the headlights", "lights")]
    [InlineData("launch decoy", "decoy")]
    [InlineData("flares", "decoy")]
    [InlineData("chaff", "noise")]
    [InlineData("toggle G safe", "gsafe")]
    [InlineData("speed limiter off", "speedlimiter")]
    [InlineData("quantum jump", "quantumjump")]
    [InlineData("spool the quantum drive", "quantumjump")]
    [InlineData("request jump", "jumprequest")]
    [InlineData("undock", "dock")]
    [InlineData("target the enemy", "targethostile")]
    [InlineData("next target", "targetall")]
    [InlineData("unlock the target", "targetunlock")]
    [InlineData("open my mobi glass", "mobiglas")]
    [InlineData("open the star map", "starmap")]
    [InlineData("fire the left head", "salvageleft")]
    [InlineData("focus on the fracture tool", "focusfracture")]
    [InlineData("put my helmet on", "helmet")]
    [InlineData("holster my weapon", "holster")]
    [InlineData("call for a medic", "rescue")]
    [InlineData("copilot, flight ready, please", "flightready")]
    [InlineData("start the vehicle", "flightready")]
    [InlineData("lock all the doors", "lockdoors")]
    [InlineData("previous contact", "prevcontact")]
    [InlineData("widen the scan angle", "scanwider")]
    public void The_deck_commands_are_heard_the_way_a_pilot_says_them(string said, string id) =>
        Assert.Equal(id, VoiceCommands.ForPhrase(said)?.Id);

    /// <summary>
    /// Bare words that come up in chatter stay out: "doors" or "fire" on comms
    /// must not press anything. The countermeasures are the exception the
    /// copilot makes on purpose - "flares" is what a pilot says with a missile
    /// inbound.
    /// </summary>
    [Theory]
    [InlineData("doors")]
    [InlineData("lights")]
    [InlineData("target")]
    [InlineData("next")]
    [InlineData("fire")]
    [InlineData("jump")]
    [InlineData("mode")]
    [InlineData("lock")]
    [InlineData("dock")]
    [InlineData("map")]
    public void Chatter_words_are_no_command(string said) => Assert.Null(VoiceCommands.ForPhrase(said));

    [Fact]
    public void Each_command_stands_in_a_deck_folder()
    {
        var folders = DeckKeys().Select(k => k.Group).Where(g => g is not ("Extended" or "Suggested")).ToHashSet();
        Assert.All(VoiceCommands.All, c => Assert.Contains(c.Group, folders));
    }

    /// <summary>
    /// mobiGlas, the star map, the visor and start-up are one action name in a
    /// seat's map and another in the on-foot or vehicle map. The words press
    /// the map for where the pilot is, so the game's route is asked for one it
    /// can run there.
    /// </summary>
    [Fact]
    public void The_same_words_press_the_on_foot_or_vehicle_map_where_the_pilot_is()
    {
        var mobiglas = VoiceCommands.Find("mobiglas")!;
        Assert.Equal("spaceship_hud", mobiglas.In(null).ActionMap);
        Assert.Equal("spaceship_hud", mobiglas.In("flight").ActionMap);
        Assert.Equal("player", mobiglas.In("foot").ActionMap);
        Assert.Equal("vehicle_general", mobiglas.In("ground").ActionMap);
        Assert.Equal("vehicle_general", VoiceCommands.Find("flightready")!.In("ground").ActionMap);
        Assert.Equal("player", VoiceCommands.Find("visorwipe")!.In("foot").ActionMap);
        Assert.Same(VoiceCommands.Find("lights"), VoiceCommands.Find("lights")!.In("foot"));

        // Each of those maps is one the deck presses the same action from.
        var deck = DeckKeys().Select(k => k.Action).ToHashSet();
        foreach (var c in VoiceCommands.All.Where(c => c.MapIn is not null))
            foreach (var map in c.MapIn!.Values)
                Assert.Contains($"{map}/{c.Action}", deck);
    }

    /// <summary>
    /// Decoy launches a burst on a tap and sets the burst size on a hold past
    /// 0.25 s. The game's rule alone would have voice hold it 0.45 s, which is
    /// the hold; the command asks for a tap.
    /// </summary>
    [Fact]
    public void Decoy_is_tapped_not_held()
    {
        var rule = new Quantumwake.Core.Controls.ActivationRule(OnPress: true, OnHold: true, OnRelease: true, MultiTap: 1,
            PressTriggerThreshold: -1, ReleaseTriggerThreshold: -1, HoldTriggerDelay: 0.25);
        Assert.Equal(0.45, VoiceBinding.Timing(rule).Hold, 3);
        Assert.Equal(VoiceBinding.TapSeconds, VoiceBinding.Timing(rule, VoiceCommands.Find("decoy")!.HoldSeconds).Hold);
    }
}
