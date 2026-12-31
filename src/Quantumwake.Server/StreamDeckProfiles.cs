using System.IO.Compression;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Quantumwake.Core.Controls;
using Quantumwake.Core.Logging;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>A press from the plugin (1.3.54): the key's action, its fixed hold and whether it is a tap key.</summary>
/// <param name="Press">The plugin's own name for this press, from 1.2.13.0: the app presses the key and is told
/// under this name when the finger lifts. Absent from an older plugin, which presses the key itself.</param>
/// <param name="Phase">Null as the finger goes down, "held" while it stays, "up" when it lifts, and "gone" when the
/// key left the deck under it.</param>
/// <param name="Key">The key as written into the profile. Read only for what the action cannot say: which way the
/// wheel turns, and what to press when there is no action or the game's list has not been read.</param>
/// <param name="Own">The pilot typed <paramref name="Key"/> into this key's settings, so it is the one to press.</param>
/// <param name="Typed">Letters by what the layout prints rather than by place, the plugin's own setting.</param>
public sealed record DeckPressBody(string? Action, int? HoldMs = null, bool Tap = false,
    string? Press = null, string? Phase = null, string? Key = null, bool Own = false, bool Typed = false);

/// <param name="Hold">Milliseconds the plugin keeps the key down at least, whatever the finger does.</param>
/// <param name="HoldFor">Seconds the game wants the key held before the action fires; 0 when a touch does it.</param>
/// <param name="TapOrHold">A tap fires the action and holding for <paramref name="HoldFor"/> fires its hold version.</param>
/// <param name="Since">For a preset added after choices were remembered, the version that added it.</param>
/// <param name="Action">The game action a preset presses; a catalogue command's id already is one.</param>
/// <param name="Folder">For a command picked from the whole catalogue, the preset folder it joins on the deck
/// (1.2.144); null keeps it in a folder named for its <paramref name="Group"/>, as before.</param>

public sealed record DeckCommand(string Id, string Group, string Label, string Key, string Activation, string? Problem, bool Preset = false, int Hold = 0, bool? Tap = null,
    double HoldFor = 0, bool TapOrHold = false, string? Since = null, string? Action = null, string? Folder = null, bool Game = false,
    string? Live = null, string? Style = null, bool GameOnceOn = false)
{
    public DeckAppearance Appearance => StreamDeckProfiles.Appearance(Id, Group, Label);

    /// <summary>
    /// The deck folder the key stands in. Group stays the game's action map, so
    /// the list of every command still reads under the game's own headings.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string InFolder => Folder ?? Group;

    /// <summary>
    /// What telemetry knows the key by. A preset's own id is "preset/Flight/gear",
    /// which no light is keyed on, so until 1.2.115 the presets - the keys
    /// nearly every profile is made of - were built without lamps or figures.
    /// </summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public string GameAction => Action ?? Id;
}
public sealed record DeckAppearance(string Icon, string Color);
/// <param name="Lamps">Whether keys ask this app what the game's telemetry says (1.2.116). Off builds a deck
/// that never asks: the pilot who wants nothing to do with telemetry gets keys that only press.</param>
/// <param name="Pages">The pages the preview showed (1.2.127), by folder, "" for the deck's first: what the
/// pilot dragged into place is what is built. Absent, or not a fit for the keys picked, and the folder is laid out as before.</param>
/// <param name="Follow">Whether the deck gets the Follow Me folder (1.3.71), whose keys change with what the
/// pilot is doing. Needs <paramref name="Lamps"/>: the keys learn the situation from the same telemetry.</param>
/// <param name="Situations">What the pilot put in each Follow Me slot, by situation; null in a slot for none.
/// A situation not sent gets its defaults.</param>
/// <param name="Sections">Folders that are not the app's own (1.4.39): a suggestion's, or ones the pilot made.
/// Each key named in one stands there instead of in its own folder.</param>
/// <param name="Pictures">Each of those folders' key face as the page drew it (1.4.46): its picture in its
/// category's colour, a PNG data URL by folder name. A folder without one wears the nearest folder icon.</param>
public sealed record DeckExport(string Model, string[] Actions, bool Defaults = false, bool Lamps = true,
    Dictionary<string, string[][]>? Pages = null, bool Follow = false, Dictionary<string, string?[]>? Situations = null,
    List<DeckSection>? Sections = null, Dictionary<string, string>? Pictures = null);

public static class StreamDeckProfiles
{
    /// <summary>
    /// The bundled plugin's manifest version: profiles name it, and Open in
    /// Stream Deck installs the bundled copy when an older one is in place.
    /// A test holds it to the packed manifest.
    /// </summary>
    public const string PluginVersion = "1.2.13.0";

    /// <summary>The folder of keys that follow the pilot (1.3.71); see <see cref="StreamDeckSituation"/>.</summary>
    public const string FollowFolder = "Follow Me";

    /// <summary>The Follow Me keys a deck has room for: its page, less Back.</summary>
    public static int FollowSlots(string model) => model switch { "15" => 14, "xl" => 31, _ => throw new ArgumentException("model") };

    private sealed record AppearanceRule(string Icon, string? Color, string[] Match);
    private sealed record DeckPalette(DeckAppearance Fallback, AppearanceRule[] Groups, AppearanceRule[] Actions);
    private static readonly DeckPalette Palette = JsonSerializer.Deserialize<DeckPalette>(Resource("appearance"),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    private static bool Matches(string text, AppearanceRule rule) => rule.Match.Any(word => text.Contains(word, StringComparison.OrdinalIgnoreCase));
    public static DeckAppearance GroupAppearance(string group)
    {
        var rule = Palette.Groups.FirstOrDefault(rule => Matches(group, rule));
        return rule is null ? Palette.Fallback : new DeckAppearance(rule.Icon, rule.Color!);
    }
    /// <summary>A folder of the pilot's own (1.4.39) wears the picture he chose, in the colour the app's folder with that picture has.</summary>
    public static DeckAppearance LookAppearance(string look)
    {
        var rule = Palette.Groups.FirstOrDefault(rule => rule.Icon == look);
        return rule is null ? Palette.Fallback : new DeckAppearance(rule.Icon, rule.Color!);
    }
    public static DeckAppearance Appearance(string id, string group, string label)
    {
        var baseLook = GroupAppearance(group);
        // A preset id contains its category. Matching that would give Flight
        // commands a lamp ("light" inside "flight"), and every Mining key a pick.
        var text = id.Split('/')[^1] + " " + label.Replace('\n', ' ');
        var action = Palette.Actions.FirstOrDefault(rule => Matches(text, rule));
        return action is null ? baseLook : new DeckAppearance(action.Icon, action.Color ?? baseLook.Color);
    }

    public static string FolderTitle(string text) => FolderLabel(text).Text;

    /// <summary>A folder key's title and the size it is drawn at.</summary>
    public sealed record FolderName(string Text, int Size);

    /// <summary>
    /// A folder's name as the Stream Deck app draws it under the emblem (1.3.69).
    /// </summary>
    /// <remarks>
    /// The app draws a title itself and clips it at the key's edges rather than
    /// wrapping it, so the lines have to fit before they get there. They used
    /// to break at 12 characters, which is no measure of width: in bold at
    /// 14, "Tractor Beam" is 87 px and "Live Combat" 80 on a 72 px key, and 17
    /// of the 67 folders ran off both sides. Now each line is measured in Arial
    /// Bold, which the profile names (<see cref="FolderFont"/>) so the device
    /// draws in the face that was measured instead of a default nobody chose,
    /// and the name takes the largest size that fits: one line at 14, two at
    /// 12, three at 10, then 9.
    /// </remarks>
    public static FolderName FolderLabel(string text)
    {
        // Countermeasures is 80 px even at 9; its own seam is the place to break it.
        var words = Readable(text.Replace("Vehicles - ", "").Replace("Flight - ", "").Replace("Countermeasures", "Counter-measures"))
            .Split(' ', StringSplitOptions.RemoveEmptyEntries);
        foreach (var (size, most) in new[] { (14, 1), (12, 2), (10, 3), (9, 3) })
        {
            var lines = WrapTitle(words, size, false);
            if (lines.Count <= most && lines.All(l => TitleWidth(l, size) <= TitleRoom))
                return new(string.Join('\n', lines), size);
        }
        // Too long even at 9 on three lines: break inside words, said with a
        // hyphen, and end on an ellipsis rather than off the key.
        var cut = WrapTitle(words, 9, true);
        if (cut.Count > 3)
        {
            cut = cut.Take(3).ToList();
            var last = cut[2].TrimEnd('-');
            while (last.Length > 1 && TitleWidth(last + "…", 9) > TitleRoom) last = last[..^1];
            cut[2] = last + "…";
        }
        return new(string.Join('\n', cut), 9);
    }

    /// <summary>The face folder titles are drawn in, named in the profile so it is the one measured.</summary>
    public const string FolderFont = "Arial";

    // Of the key's 72: the app keeps a margin either side, and a title flush
    // to the edge reads as clipped even when it is not.
    private const double TitleRoom = 60;

    // Arial Bold advances per em for ' ' to '~', measured in Chrome (1.3.69).
    private static readonly double[] TitleAdvances = [0.278,0.333,0.474,0.556,0.556,0.889,0.722,0.238,0.333,0.333,0.389,0.584,0.278,0.333,0.278,0.278,0.556,0.556,0.556,0.556,0.556,0.556,0.556,0.556,0.556,0.556,0.333,0.333,0.584,0.584,0.584,0.611,0.975,0.722,0.722,0.722,0.722,0.667,0.611,0.778,0.722,0.278,0.556,0.722,0.611,0.833,0.722,0.778,0.667,0.778,0.722,0.667,0.611,0.722,0.667,0.944,0.667,0.667,0.611,0.333,0.278,0.333,0.584,0.556,0.333,0.556,0.611,0.556,0.611,0.556,0.333,0.611,0.611,0.278,0.278,0.556,0.278,0.889,0.611,0.611,0.611,0.611,0.389,0.556,0.333,0.611,0.556,0.778,0.556,0.556,0.5,0.389,0.28,0.389,0.584];

    internal static double TitleWidth(string line, int size) =>
        line.Sum(ch => size * (ch is >= ' ' and <= '~' ? TitleAdvances[ch - ' '] : 1.0));

    private static List<string> WrapTitle(string[] words, int size, bool hyphenate)
    {
        var lines = new List<string>(); var line = "";
        // A word with a hyphen inside (Counter-measures, Zero-G) may wrap after
        // it, and its pieces join without a space when they share a line.
        var parts = words.SelectMany(w => w.Length > 1 && w.Trim('-').Contains('-')
            ? System.Text.RegularExpressions.Regex.Split(w, "(?<=-)(?=.)").Select((p, i) => (p, glued: i > 0))
            : [(w, false)]);
        foreach (var (whole, glued) in parts)
        {
            var word = whole;
            while (hyphenate && TitleWidth(word, size) > TitleRoom && word.Length > 3)
            {
                var take = 2;
                while (take < word.Length - 2 && TitleWidth(word[..(take + 1)] + "-", size) <= TitleRoom) take++;
                if (line.Length > 0) { lines.Add(line); line = ""; }
                lines.Add(word[..take] + "-"); word = word[take..];
            }
            var joined = line.Length > 0 ? line + (glued ? "" : " ") + word : word;
            if (line.Length > 0 && TitleWidth(joined, size) > TitleRoom) { lines.Add(line); line = word; }
            else line = joined;
        }
        if (line.Length > 0) lines.Add(line);
        return lines;
    }

    /// <summary>
    /// Game ids the files never gave a name (character_customizer,
    /// RemoteRigidEntityController) as words, so they can wrap at all: as one
    /// word, the 190 px of RemoteRigidEntityController had nowhere to break.
    /// </summary>
    internal static string Readable(string name)
    {
        if (name.Contains(' ') || !(name.Contains('_') || System.Text.RegularExpressions.Regex.IsMatch(name, "[a-z][A-Z]")))
            return name;
        var spaced = System.Text.RegularExpressions.Regex.Replace(name.Replace('_', ' '), "(?<=[a-z])(?=[A-Z])", " ");
        return string.Join(' ', spaced.Split(' ', StringSplitOptions.RemoveEmptyEntries).Select(w =>
            Acronyms.Contains(w) ? w.ToUpperInvariant() : char.ToUpperInvariant(w[0]) + w[1..]));
    }

    private static readonly HashSet<string> Acronyms = new(["ui", "ifcs", "hud", "eva", "voip", "mfd"], StringComparer.OrdinalIgnoreCase);

    /// <summary>A plan's keys as the profile and the plugin write them: <c>lalt+f7</c>, or nothing.</summary>
    private static string Combo(KeyPlan plan) => string.Join('+', plan.Keys.Select(k => GameKeys.Canonical(k.ToLowerInvariant())));

    /// <summary>The deck folder live keys stand in, and the prefix their ids carry.</summary>
    public const string LiveGroup = "Live", LivePrefix = "live/";

    /// <summary>Live or one of its folders (1.3.65): off unless picked, as Live always was.</summary>
    public static bool IsLive(string group) => group == LiveGroup || Parents.TryGetValue(group, out var parent) && parent == LiveGroup;

    public static List<DeckCommand> Commands(ControlCatalogue catalogue, ControlProfile? profile)
    {
        var commands = catalogue.Actions.Select(action =>
        {
            // The same resolver the press uses, so the page cannot show one key
            // and the app press another. What is written into the profile is a
            // picture of it, for the key's hint and for an older plugin.
            var plan = VoiceBinding.Plan(new VoiceCommand(action.Name, action.Label, [], action.ActionMap, action.Name, ""), catalogue, profile, wheel: true);
            var activation = plan.Binding?.ActivationMode ?? action.ActivationMode;
            // The game's own rule for the mode, as voice commands read it, rather
            // than a list of mode names: the game defines 18, and 260 actions name
            // none and spell their rule out inline.
            var rule = catalogue.RuleFor(action, plan.Binding?.ActivationMode);
            // The plugin mirrors the finger, as the keyboard does, so a mode that
            // waits for a held key keeps waiting. That is deliberate: self destruct's
            // half second is its safety catch, and Decoy fires one thing on a tap and
            // another after 0.25 s. Stretching every touch to the threshold would make
            // a brushed button fire the first and take the tap away from the second,
            // so the page says how long to hold instead (1.2.9).
            var holdFor = rule.PressTriggerThreshold > 0 ? rule.PressTriggerThreshold
                : rule.OnHold && rule.HoldTriggerDelay > 0 ? rule.HoldTriggerDelay : 0;
            var tapOrHold = rule.PressTriggerThreshold <= 0 && holdFor > 0 && (rule.OnPress || rule.OnRelease);
            var problem = !plan.CanPress ? "No supported keyboard or mouse binding. Bind this action in Star Citizen, then refresh."
                : plan.Taps > 1 ? "Multi-tap bindings are not supported by the Stream Deck sender." : null;
            return new DeckCommand(action.ActionMap + "/" + action.Name,
                catalogue.ActionMaps.FirstOrDefault(m => m.Name == action.ActionMap)?.Label ?? action.ActionMap,
                action.Label, Combo(plan), activation, problem, HoldFor: holdFor, TapOrHold: tapOrHold);
        }).ToList();
        var presets = JsonSerializer.Deserialize<List<PresetCommand>>(Resource("presets"), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
        // A preset names the action where the game kept it when the preset was
        // written. CIG moves actions between maps: the six door actions went
        // from spaceship_general to seat_general, and every Doors key read
        // "could not be matched" and was offered no key (Nicolas, 2026-12-18:
        // "I cant map door anymore on stream deck"). So an action missing from
        // its map is looked for by name, when exactly one map has that name.
        string Moved(string id)
        {
            var slash = id.IndexOf('/');
            if (slash <= 0) return id;
            var name = id[(slash + 1)..];
            var found = catalogue.Actions.Where(a => a.Name == name).Take(2).ToList();
            return found.Count == 1 ? $"{found[0].ActionMap}/{found[0].Name}" : id;
        }
        presets = presets.Select(p => commands.Any(c => c.Id == p.Action) ? p : p with { Action = Moved(p.Action) }).ToList();
        foreach (var preset in presets)
        {
            var action = commands.FirstOrDefault(c => c.Id == preset.Action);
            if (preset.WheelDirection != 0 && action is not null)
            {
                var parts = preset.Action.Split('/');
                if (VoiceBinding.Wheel(catalogue, profile, parts[0], parts[1], preset.WheelDirection > 0) is { CanPress: true } notch)
                    action = action with { Key = Combo(notch), Problem = null, Activation = "press", HoldFor = 0, TapOrHold = false };
            }
            // A preset that taps, or already holds past the threshold, fires the same
            // way whatever the finger does, so there is nothing left to tell.
            var settled = action is not null && (preset.Tap || preset.Hold >= action.HoldFor * 1000);
            commands.Add(action is null ? new DeckCommand("preset/" + preset.Id, preset.Group, preset.Label, "", "", "This command could not be matched to a supported game action.", true, Since: preset.Since)
                : action with { Id = "preset/" + preset.Id, Action = action.Id, Group = preset.Group, Label = preset.Label, Preset = true, Hold = preset.Hold, Tap = preset.Tap,
                    HoldFor = settled ? 0 : action.HoldFor, TapOrHold = !settled && action.TapOrHold, Since = preset.Since });
        }
        var places = presets.Select(p => (p.Action, p.Group)).ToList();
        for (var i = 0; i < commands.Count; i++)
            if (!commands[i].Preset && FolderFor(commands[i].Id, places) is { } folder) commands[i] = commands[i] with { Folder = folder };
        // Live keys (1.3.55): a folder of their own, picked one by one. One
        // with an action presses it with that action's key, as its command
        // key would; one without presses nothing, and needs no key.
        // In folder order: the deck lays folders out as their first key comes.
        foreach (var item in StreamDeckLive.Items.OrderBy(i => (uint)Array.IndexOf(StreamDeckLive.FolderOrder, StreamDeckLive.FolderOf(i.Id))))
        {
            var pressed = item.Action is null ? null : commands.FirstOrDefault(c => c.Id == item.Action);
            commands.Add(new DeckCommand(LivePrefix + item.Id, StreamDeckLive.FolderOf(item.Id), item.Title, pressed?.Key ?? "", pressed?.Activation ?? "press", null,
                Preset: true, HoldFor: pressed?.HoldFor ?? 0, TapOrHold: pressed?.TapOrHold ?? false, Action: item.Action, Live: item.Id, Style: item.Style));
        }
        // Points (1.4.63): the app's own keys, which type /showlocation and keep
        // or measure the spot. No game key - the press goes to the app.
        foreach (var mark in VoiceCommands.Marks)
            commands.Add(new DeckCommand(PointsPrefix + mark.Command.Id, PointsGroup, PointsLabel(mark), "", "press", null,
                Preset: true, Action: $"{VoiceCommands.AppMap}/{mark.Command.Id}", Since: "1.4.63"));
        return commands;
    }

    /// <summary>The deck folder the marking keys stand in, and the prefix their ids carry (1.4.63).</summary>
    public const string PointsGroup = "Points", PointsPrefix = "points/";

    /// <summary>A marking key's face: two short lines, as the presets write theirs.</summary>
    internal static string PointsLabel(MarkCommand mark) => (mark.Measure, mark.Label) switch
    {
        (false, null) => "Mark\nHere",
        (false, "Mothership") => "Mark\nMother",
        (false, "Meet point") => "Mark\nMeet",
        (false, "Mining spot") => "Mark\nMining",
        (false, { } label) => "Mark\n" + label,
        (true, null) => "Last\nMark",
        (true, "Mothership") => "To\nMother",
        (true, "Meet point") => "To\nMeet",
        (true, { } label) => "To\n" + label,
    };

    /// <summary>
    /// The preset folder a command picked from the whole catalogue joins
    /// (1.2.144), or null to keep the folder named for its action map. Each
    /// action map used to become a folder of its own, and the picks that make
    /// people reach for the catalogue are the ones next to a preset: Lock All
    /// Doors and Set Guns Mode came out as "Cockpit" and "Seats and Operator
    /// Modes", two keys each, beside a Doors and a Combat that already had them.
    /// In order: the preset that presses the same action; then, within the same
    /// action map, the folder whose action name shares the longest start
    /// (v_transform_deploy goes where v_transform_cycle is, not where landing
    /// gear is), more presets from the map breaking a tie; then, from a map no
    /// preset uses, a preset with the same action name. A laid-out
    /// folder only takes its own action: a stranger has no place in the
    /// shape, and the whole folder would fall back to a list for it. Extended
    /// takes nothing but its own either, since it is off unless picked and a
    /// pick would open it for one key.
    /// </summary>
    public static string? FolderFor(string action, IReadOnlyList<(string Action, string Group)> presets)
    {
        var exact = presets.FirstOrDefault(p => p.Action == action).Group;
        if (exact is not null) return exact;
        static (string Map, string Name) Split(string id) { var at = id.IndexOf('/'); return at < 0 ? ("", id) : (id[..at], id[(at + 1)..]); }
        var (map, name) = Split(action);
        var open = presets.Where(p => p.Group != "Extended" && !Layouts.ContainsKey(p.Group)).ToList();
        static int Shared(string a, string b) { var n = 0; while (n < a.Length && n < b.Length && a[n] == b[n]) n++; return n; }
        var sameMap = open.Where(p => Split(p.Action).Map == map).ToList();
        if (sameMap.Count > 0)
            return sameMap.GroupBy(p => p.Group).OrderByDescending(g => g.Max(p => Shared(Split(p.Action).Name, name))).ThenByDescending(g => g.Count()).First().Key;
        return presets.FirstOrDefault(p => p.Group != "Extended" && Split(p.Action).Name == name).Group;
    }

    /// <summary>Folders that open from inside another (1.2.144), child to parent, from folders.json.</summary>
    public static readonly IReadOnlyDictionary<string, string> Parents = ReadParents();

    private static IReadOnlyDictionary<string, string> ReadParents()
    {
        using var doc = JsonDocument.Parse(Resource("folders"));
        return doc.RootElement.GetProperty("parents").EnumerateObject().ToDictionary(p => p.Name, p => p.Value.GetString()!, StringComparer.Ordinal);
    }

    /// <summary>
    /// The folders a deck holds, in the order they first appear, and the one
    /// each opens from (<see cref="HomePages"/> for the deck's first page).
    /// A parent is there when it has keys of its own or two of the folders
    /// inside it are; otherwise its one child stands where the parent would
    /// have, since a folder that holds a single folder is a press for
    /// nothing. As deep as the parents go (1.4.51): the pilot's folders can
    /// open from his own, and <see cref="DeckSections.Tidy"/> keeps that to
    /// <see cref="DeckSections.MaxLevel"/>. The preview builds the same tree
    /// from the same map (deckTree), so what it shows is what is built.
    /// </summary>
    public static (List<string> Folders, Dictionary<string, string> Parent) Tree(IEnumerable<string> groups,
        IReadOnlyDictionary<string, string>? parents = null)
    {
        var Parents = parents ?? StreamDeckProfiles.Parents;
        var present = groups.Distinct().ToList();
        // A ring in a map nobody tidied stops where it comes round, as does anything past eight.
        List<string> Above(string group)
        {
            var above = new List<string>();
            for (var at = group; Parents.TryGetValue(at, out var up) && up.Length > 0 && up != group && !above.Contains(up) && above.Count < 8; at = up) above.Add(up);
            return above;
        }
        var known = present.SelectMany(g => Above(g).Prepend(g)).Distinct().ToList();
        var held = new Dictionary<string, bool>(StringComparer.Ordinal);
        bool Holds(string folder)
        {
            if (held.TryGetValue(folder, out var yes)) return yes;
            held[folder] = false;
            yes = present.Contains(folder)
                || known.Count(k => k != folder && Parents.TryGetValue(k, out var p) && p == folder && (present.Contains(k) || Holds(k))) >= 2;
            return held[folder] = yes;
        }
        var folders = new List<string>(); var parentOf = new Dictionary<string, string>(StringComparer.Ordinal);
        var placing = new HashSet<string>(StringComparer.Ordinal);
        void Place(string group)
        {
            if (parentOf.ContainsKey(group) || !placing.Add(group)) return;
            var at = Above(group).FirstOrDefault(Holds) ?? HomePages;
            if (at != HomePages) { Place(at); if (!parentOf.ContainsKey(at)) at = HomePages; }
            parentOf[group] = at;
            folders.Add(group);
        }
        foreach (var group in present) Place(group);
        return (folders, parentOf);
    }
    /// <summary>
    /// Folders laid out the way they act (1.2.115): the shield faces round the
    /// ship, the pips in a column per system. Rows of preset ids per model,
    /// "&lt;" for Back and "" for a blank key, from layouts.json.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, IReadOnlyDictionary<string, string[][]>> Layouts = ReadLayouts();

    private static IReadOnlyDictionary<string, IReadOnlyDictionary<string, string[][]>> ReadLayouts()
    {
        using var doc = JsonDocument.Parse(Resource("layouts"));
        var layouts = new Dictionary<string, IReadOnlyDictionary<string, string[][]>>(StringComparer.Ordinal);
        foreach (var folder in doc.RootElement.EnumerateObject().Where(p => p.Value.ValueKind == JsonValueKind.Object))
            layouts[folder.Name] = folder.Value.EnumerateObject().ToDictionary(m => m.Name,
                m => m.Value.EnumerateArray().Select(row => row.EnumerateArray().Select(cell => cell.GetString() ?? "").ToArray()).ToArray());
        return layouts;
    }

    /// <summary>
    /// The grid a folder's page follows on this model, or null to fill it in
    /// order. Only when every key picked for the folder has a place in it: a
    /// key left over would otherwise vanish from the deck without a word.
    /// </summary>
    public static string[][]? LayoutFor(string group, string model, IEnumerable<DeckCommand> inGroup)
    {
        if (!Layouts.TryGetValue(group, out var models) || !models.TryGetValue(model, out var grid)) return null;
        var placed = grid.SelectMany(row => row).Where(cell => cell is not ("" or "<")).Select(cell => "preset/" + cell).ToHashSet(StringComparer.Ordinal);
        return inGroup.All(c => placed.Contains(c.Id)) ? grid : null;
    }

    /// <summary>The key the deck's own first page goes by among <see cref="DeckExport.Pages"/>.</summary>
    public const string HomePages = "";

    /// <summary>
    /// A folder's pages as the preview arranged them (1.2.127), or null to lay
    /// it out as before. Every page is a full grid; cell 0 is Back on every
    /// page but the deck's first and the last cell is More on every page but
    /// the last, so those two are the app's and a key there is refused. Every
    /// key the folder holds has to be on them once: a key dropped here would
    /// vanish from the deck without a word. One from another folder is
    /// allowed when it was picked, as Shield Power stands in Shields.
    /// </summary>
    public static string[][]? Arranged(string[][]? pages, IEnumerable<string> folder, ISet<string> picked, int capacity, bool backFirst)
    {
        if (pages is not { Length: > 0 }) return null;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        for (var p = 0; p < pages.Length; p++)
        {
            if (pages[p] is not { } page || page.Length != capacity) return null;
            for (var i = 0; i < capacity; i++)
            {
                var cell = page[i] ?? "";
                if (i == 0 && (p > 0 || backFirst)) { if (cell is not ("" or "<")) return null; continue; }
                if (i == capacity - 1 && p < pages.Length - 1) { if (cell is not ("" or ">")) return null; continue; }
                if (cell.Length == 0) continue;
                if (!picked.Contains(cell) || !seen.Add(cell)) return null;
            }
        }
        return folder.All(seen.Contains) ? pages : null;
    }

    private sealed record PresetCommand(string Id, string Action, string Group, string Label, int Hold, bool Tap, int WheelDirection = 0, string? Since = null);

    private static ControlProfile? Profile(GameInstall? install)
    {
        var path = install is null ? null : ControlsWatchService.ProfilePath(install);
        if (path is null || !File.Exists(path)) return null;
        // A partially written profile must fail the request rather than silently export defaults.
        return ControlProfile.Parse(File.ReadAllBytes(path));
    }

    public static void Map(WebApplication app, GameInstall? install)
    {
        app.MapGet("/api/streamdeck/art.js", () => Results.Bytes(Resource("art"), "text/javascript; charset=utf-8"));
        app.MapGet("/api/streamdeck", (LogLibrary lib, bool? defaults, GameRoute route) =>
        {
            try
            {
                var profile = defaults == true ? null : Profile(install);
                var commands = Routed(Commands(lib.GameCommodities.Controls.Catalogue, profile), route);
                // The version goes back with a remembered choice, so presets added
                // after it was saved can be ticked when it is restored (1.2.66).
                return Results.Ok(new { ready = !lib.GameCommodities.Controls.Catalogue.IsEmpty, profileFound = profile is not null,
                    version = typeof(StreamDeckProfiles).Assembly.GetName().Version?.ToString(3),
                    commands, layouts = Layouts, parents = Parents,
                    // The Follow Me situations (1.3.71), each with the keys it gets until the pilot chooses.
                    situations = StreamDeckSituation.All.Select(s => new { s.Id, s.Title, s.Tag, defaults = StreamDeckSituation.Defaults(s, commands) }),
                    followSlots = new { fifteen = FollowSlots("15"), xl = FollowSlots("xl") },
                    groups = commands.SelectMany(c => new[] { c.Group, c.InFolder }).Concat(Parents.Values).Distinct()
                        .Select(name => new { name, title = FolderTitle(name), appearance = GroupAppearance(name) }),
                    // Folders that are not the app's own (1.4.39): the pictures one can wear, and the
                    // suggested groupings, read against this install's commands. Both pages read these.
                    looks = StreamDeckSections.Looks, categories = StreamDeckSections.Categories, suggestions = StreamDeckSections.Resolve(commands),
                    // What DeckSections.Tidy keeps, so the pages refuse the folder or key past it
                    // rather than show an arrangement that saves as something smaller.
                    sectionLimits = new { folders = DeckSections.MaxSections, keys = DeckSections.MaxKeys } });
            }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or InvalidDataException or System.Xml.XmlException)
            { return Results.BadRequest(new { message = "The current keybindings could not be read. Try again after the game finishes saving them." }); }
        });
        app.MapPost("/api/streamdeck/profile", (DeckExport request, LogLibrary lib, HttpContext http, GameRoute route) =>
        {
            try
            {
                var commands = Routed(Commands(lib.GameCommodities.Controls.Catalogue, request.Defaults ? null : Profile(install)), route);
                var sections = StreamDeckSections.ForDeck(request.Sections, commands);
                commands = StreamDeckSections.Apply(commands, sections);
                var ids = request.Actions?.ToHashSet(StringComparer.Ordinal) ?? [];
                var selected = commands.Where(c => ids.Contains(c.Id)).ToList();
                if (ids.Count == 0 || selected.Count != ids.Count || selected.Any(c => c.Problem is not null))
                    return Results.BadRequest(new { message = "Select commands with supported bindings. Refresh if your bindings have changed." });
                return Results.File(Build(request.Model, selected, install is null ? null : Path.Combine(install.RootPath, "Bin64", "StarCitizen.exe"), request.Lamps ? StateUrl(http) : null, request.Pages, PressUrl(http), StateUrl(http),
                    Follow(request, commands), sections, SectionPictures(request.Pictures, sections)),
                    "application/octet-stream", $"QuantumWake-StarCitizen-{request.Model}.streamDeckProfile");
            }
            catch (ArgumentException) { return Results.BadRequest(new { message = "Choose a 15-key or XL Stream Deck." }); }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or InvalidDataException or System.Xml.XmlException)
            { return Results.BadRequest(new { message = "The current keybindings could not be read. Refresh and try again." }); }
        });
        app.MapPost("/api/streamdeck/open", (DeckExport request, LogLibrary lib, HttpContext http, GameRoute route) =>
        {
            if (!OperatingSystem.IsWindows()) return Results.BadRequest(new { message = "Opening Stream Deck is available on Windows only. Download the profile instead." });
            try
            {
                var commands = Routed(Commands(lib.GameCommodities.Controls.Catalogue, request.Defaults ? null : Profile(install)), route);
                var sections = StreamDeckSections.ForDeck(request.Sections, commands);
                commands = StreamDeckSections.Apply(commands, sections);
                var ids = request.Actions?.ToHashSet(StringComparer.Ordinal) ?? [];
                var selected = commands.Where(c => ids.Contains(c.Id)).ToList();
                if (ids.Count == 0 || selected.Count != ids.Count || selected.Any(c => c.Problem is not null))
                    return Results.BadRequest(new { message = "Select commands with supported bindings. Refresh if your bindings have changed." });
                var bytes = Build(request.Model, selected, install is null ? null : Path.Combine(install.RootPath, "Bin64", "StarCitizen.exe"), request.Lamps ? StateUrl(http) : null, request.Pages, PressUrl(http), StateUrl(http),
                    Follow(request, commands), sections, SectionPictures(request.Pictures, sections));
                var manifest = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Elgato", "StreamDeck", "Plugins", "com.nlebel.starcitizen.sdPlugin", "manifest.json");
                var pluginReady = false;
                if (File.Exists(manifest))
                {
                    try { using var doc = JsonDocument.Parse(File.ReadAllBytes(manifest)); pluginReady = Version.TryParse(doc.RootElement.GetProperty("Version").GetString(), out var version) && version >= new Version(PluginVersion); }
                    catch (Exception e) when (e is JsonException or KeyNotFoundException) { }
                }
                var folder = Path.Combine(Path.GetTempPath(), "QuantumWake-StreamDeck"); Directory.CreateDirectory(folder);
                if (!pluginReady)
                {
                    var installer = Path.Combine(folder, "com.nlebel.starcitizen.streamDeckPlugin"); File.WriteAllBytes(installer, Resource("plugin"));
                    Process.Start(new ProcessStartInfo(installer) { UseShellExecute = true });
                    return Results.Ok(new { message = "Plugin installer opened in Stream Deck. Finish installing it, then click Open in Stream Deck again to import your profile." });
                }
                var file = Path.Combine(folder, "QuantumWake-" + Guid.NewGuid().ToString("N") + ".streamDeckProfile");
                File.WriteAllBytes(file, bytes);
                Process.Start(new ProcessStartInfo(file) { UseShellExecute = true });
                return Results.Ok(new { message = "Profile sent to Stream Deck. Complete its import prompt to choose your device." });
            }
            catch (ArgumentException) { return Results.BadRequest(new { message = "Choose a 15-key or XL Stream Deck." }); }
            catch (Exception e) when (e is UnauthorizedAccessException or IOException or InvalidDataException or System.Xml.XmlException or System.ComponentModel.Win32Exception)
            { return Results.BadRequest(new { message = "Stream Deck could not open the profile. Install Stream Deck and its companion plugin, or use Download profile." }); }
        });
        // The lit keys (1.2.73): the plugin asks this about twice a second while
        // a key that can be lit is on screen. Nothing while telemetry is off or
        // stale, so every key goes back to how it looked before.
        // Live keys (1.3.55) read the same answer: every live key's face from
        // the last frame, fresh or not, and the state they are drawn in.
        app.MapGet("/api/streamdeck/state", (TelemetryService telemetry, TelemetryStore store, StreamDeckLive live, LiveScreenService screen) =>
        {
            var frame = telemetry.Fresh();
            var now = DateTimeOffset.UtcNow;
            var (last, at) = telemetry.Latest();
            var status = LiveStatus(store.Current.Enabled, telemetry.Link, last is null ? null : now - at);
            // The power screen's pips (1.3.56): the screen reader's last
            // answer, never a read of its own - one reader, for the MFD and
            // the deck alike. They carry their own status.
            var power = screen.PowerNow();
            var values = StreamDeckState.Values(frame);
            StreamDeckPips.AddValues(values, power, now);
            var faces = status == "offline" ? new Dictionary<string, LiveFace>() : live.Faces(last, now);
            foreach (var (id, face) in StreamDeckPips.Faces(power, now))
                faces[id] = face;
            return Results.Ok(new
            {
                fresh = frame is not null, lit = StreamDeckState.Read(frame), values,
                status,
                live = faces,
                dead = status == "live" && (telemetry.DownedSince() is not null || Dead(last)),
                // What the Follow Me keys show (1.3.71); null, and they show Flying, without a fresh frame.
                situation = StreamDeckSituation.Of(frame),
            });
        });
        // The live keys there are, with what each looks like on a made-up
        // ship, for the deck page's list and preview.
        app.MapGet("/api/streamdeck/live", () => Results.Ok(new { items = StreamDeckLive.Items, samples = StreamDeckLive.Samples() }));
        // A press from the plugin (1.3.54): run by the game when it can, else
        // the pilot's key as it is bound now. From plugin 1.2.13.0 the app
        // presses that key too, and holds it for as long as the finger stays;
        // an older plugin is answered "key" and presses the one in its profile.
        // A POST from the plugin's own process carries no Origin, which the
        // guard lets through on loopback, as it does for the lit-key reads.
        // Every key up before the app goes, which is the one end the lease cannot see to.
        app.Lifetime.ApplicationStopping.Register(() => app.Services.GetRequiredService<HeldKeys>().Dispose());
        app.MapPost("/api/streamdeck/press", async (DeckPressBody body, LogLibrary lib, GamePress press, HeldKeys held, LocationMarker marker, HttpContext http) =>
        {
            if (body.Press is { Length: > 64 } || body.Key is { Length: > 100 })
                return Results.BadRequest(new { route = "none", why = "That is not a press." });
            if (body is { Press: { Length: > 0 } holding, Phase: { } phase })
            {
                if (phase == "held") return Results.Ok(new { held = held.Still(holding) });
                await held.UpAsync(holding, now: phase == "gone");
                return Results.Ok(new { held = false });
            }

            var action = GamePress.Split(body.Action);
            var ours = body.Press is { Length: > 0 };
            if ((action is null && !(ours && body.Key is { Length: > 0 })) || body.Action is { Length: > 200 })
                return Results.BadRequest(new { route = "key", why = "Name one game action, as actionmap/action." });
            // The app's own keys (1.4.63) press nothing the game binds: answered
            // "game" so the plugin presses no key of its own, and the outcome is
            // said out loud once the game has copied.
            if (action?.Map == VoiceCommands.AppMap)
            {
                if (VoiceCommands.Marks.FirstOrDefault(m => m.Command.Id == action.Value.Name) is not { } mark)
                    return Results.Ok(new { route = "game", why = "This key is from a newer copy of the app.", ok = false, word = "unknown" });
                return Results.Ok(marker.Start(mark)
                    ? new { route = "game", why = "Typing /showlocation.", ok = true, word = mark.Measure ? "measuring" : "marking" }
                    : new { route = "game", why = "Still marking the last one.", ok = false, word = "busy" });
            }
            var holdingNow = false;
            KeyPress Send(KeyPlan plan)
            {
                var (sent, holds) = held.Down(body.Press!, plan, TimeSpan.FromMilliseconds(Math.Clamp(body.HoldMs ?? 0, 0, 10_000)), body.Tap);
                holdingNow = holds;
                return sent;
            }
            PressResult done;
            if (action is not { } named)
                done = await press.RunKeyAsync(body.Key!, VoiceBinding.Written(body.Key, body.Typed), Send, http.RequestAborted);
            else
            {
                var command = new VoiceCommand("deck:" + body.Action, body.Action!, [], named.Map, named.Name, "");
                var catalogue = lib.GameCommodities.Controls.Catalogue;
                var how = DeckPress(body, ours ? Send : null, catalogue, press.Profile);
                done = await press.RunAsync(command, how, http.RequestAborted);
            }
            // The plugin stopped waiting while the key was going down: it will
            // never say the finger lifted, so do not wait for the lease.
            if (holdingNow && http.RequestAborted.IsCancellationRequested) await held.UpAsync(body.Press!, now: true);
            return done.End switch
            {
                PressEnd.Ran or PressEnd.Refused => Results.Ok(new { route = "game", why = done.Why, ok = done.Sent, word = done.Word }),
                PressEnd.LeftToPlugin => Results.Ok(new { route = "key", why = done.Why, ok = false, word = (string?)null }),
                _ => Results.Ok(new { route = "app", why = done.Why ?? done.GameWhy, ok = done.Sent, word = done.Word, held = holdingNow, key = done.Plan?.Shown }),
            };
        });

        app.MapGet("/api/streamdeck/plugin", () => Results.File(Resource("plugin"), "application/octet-stream", "com.nlebel.starcitizen.streamDeckPlugin"));
    }

    /// <summary>
    /// The Follow Me row for an export, or null for none: not asked for, or
    /// asked for on a deck that never reads telemetry, where the keys would
    /// stay on Flying for ever and say nothing about why.
    /// </summary>
    private static Dictionary<string, DeckCommand?[]>? Follow(DeckExport request, List<DeckCommand> commands) =>
        request.Follow && request.Lamps ? StreamDeckSituation.Row(request.Situations, commands, FollowSlots(request.Model)) : null;

    /// <summary>
    /// A Follow Me key's settings (1.3.71): for each situation, the settings
    /// its command key would have, or null where the slot is empty; and the
    /// state address, where the plugin learns the situation.
    /// </summary>
    internal static Dictionary<string, object?> SituationSettings(IReadOnlyDictionary<string, DeckCommand?[]> row, int slot,
        string? stateUrl, string? pressUrl, string liveUrl) => new()
    {
        ["stateUrl"] = liveUrl, ["fallback"] = StreamDeckSituation.Fallback,
        ["tags"] = StreamDeckSituation.All.ToDictionary(s => s.Id, s => s.Tag),
        ["situations"] = row.ToDictionary(r => r.Key, r => r.Value[slot] is { } c ? KeySettings(c, stateUrl, pressUrl) : null),
    };

    internal static byte[] Resource(string name)
    {
        using var stream = typeof(StreamDeckProfiles).Assembly.GetManifestResourceStream("streamdeck." + name)!;
        using var memory = new MemoryStream(); stream.CopyTo(memory); return memory.ToArray();
    }

    /// <summary>
    /// Where the plugin asks for key states: this server, on loopback, at the
    /// port the page that built the profile came in on. The plugin runs on
    /// this PC, so a LAN address would only be a longer way round.
    /// </summary>
    private static string StateUrl(HttpContext http) => $"http://127.0.0.1:{http.Connection.LocalPort}/api/streamdeck/state";

    /// <summary>A STALE key keeps its last reading, greyed, for this long.</summary>
    public static readonly TimeSpan LiveForgetAfter = TimeSpan.FromMinutes(1);

    /// <summary>
    /// How live keys are drawn (1.3.55): "live" on a frame still
    /// fresh (<see cref="Freshness.Frame"/>, 1.4.74: five seconds
    /// before, so a key read as live for three seconds after the MFD and Now
    /// had let the same frame go); "stale" past that while the game is still connected (frames
    /// stopped: a menu, a load, a stall), keeping the last reading greyed for
    /// a minute; "offline" with telemetry off, no frame yet, the game gone, or
    /// a reading older than that - greyed for ten minutes, it reads as now.
    /// Connecting is offline: with the game closed the link cycles through
    /// it every few seconds, and counting it made the keys flicker.
    /// </summary>
    public static string LiveStatus(bool enabled, TelemetryLink link, TimeSpan? age)
    {
        if (!enabled || age is null) return "offline";
        if (Freshness.FrameIsFresh(age.Value)) return "live";
        return age <= LiveForgetAfter && link is TelemetryLink.Streaming or TelemetryLink.Stalled or TelemetryLink.Quiet ? "stale" : "offline";
    }

    /// <summary>
    /// Health at nothing: the red tint on every live key. Only with the max
    /// beside it, so a health message carrying neither figure is not read as
    /// a zero; with the max there, a missing current is proto3's zero.
    /// </summary>
    internal static bool Dead(Quantumwake.Core.Telemetry.TelemetryFrame? frame)
    {
        if (frame is null || !frame.Values.ContainsKey("actor.vitals.health.max")) return false;
        return !frame.Values.TryGetValue("actor.vitals.health.current", out var v) || v is float f && f <= 0;
    }

    /// <summary>Where the plugin sends a press to be run by the game (1.3.54), on the same port.</summary>
    private static string PressUrl(HttpContext http) => $"http://127.0.0.1:{http.Connection.LocalPort}/api/streamdeck/press";

    /// <summary>
    /// A command key's settings. <c>action</c> and <c>stateUrl</c> (1.2.73) go
    /// only on keys the stream can light, so the plugin polls only for those;
    /// <c>action</c> and <c>pressUrl</c> (1.3.54) on every key, so a press can
    /// ask the app to have the game run it. A plugin before 1.2 ignores all
    /// three, and one before 1.2.5 ignores <c>pressUrl</c> and presses the key.
    /// <c>keyOverride</c> stays while a plugin before 1.2.13.0 may be reading
    /// it: that one presses it. The current one draws it as the key's hint and
    /// sends it back for the wheel.
    /// </summary>
    internal static Dictionary<string, object?> KeySettings(DeckCommand c, string? stateUrl, string? pressUrl)
    {
        var settings = new Dictionary<string, object?>
        {
            ["command"] = "flight_ready", ["keyOverride"] = c.Key, ["label"] = c.Label, ["holdMs"] = c.Hold,
            ["tap"] = c.Tap ?? (c.Activation == "tap"), ["color"] = c.Appearance.Color, ["icon"] = c.Appearance.Icon,
        };
        var lights = StreamDeckState.CanLight(c.GameAction) && stateUrl is not null;
        if (lights || pressUrl is not null) settings["action"] = c.GameAction;
        if (lights) settings["stateUrl"] = stateUrl;
        if (pressUrl is not null) settings["pressUrl"] = pressUrl;
        return settings;
    }

    /// <summary>
    /// A live key's settings (1.3.55): which reading, its style and where to
    /// read it; with an action, the same press settings as a command key.
    /// </summary>
    internal static Dictionary<string, object?> LiveSettings(DeckCommand c, string? liveUrl, string? pressUrl)
    {
        var settings = new Dictionary<string, object?> { ["live"] = c.Live, ["style"] = c.Style, ["stateUrl"] = liveUrl };
        if (c.Action is not null)
        {
            settings["action"] = c.Action;
            settings["keyOverride"] = c.Key;
            settings["holdMs"] = c.Hold;
            settings["tap"] = c.Tap ?? (c.Activation == "tap");
            if (pressUrl is not null) settings["pressUrl"] = pressUrl;
        }
        return settings;
    }

    /// <param name="stateUrl">Where the plugin asks which keys are lit; null builds keys that never light.</param>
    /// <param name="pressUrl">Where the plugin asks the app to have the game run a key (1.3.54); null builds keys that only press.</param>
    /// <param name="pages">What the preview arranged, by folder; see <see cref="DeckExport.Pages"/>.</param>
    private static List<DeckCommand> Routed(List<DeckCommand> commands, GameRoute route) =>
        Routed(commands, (map, name, hold) => route.Offer(map, name, hold).Game, route.Proven);

    /// <summary>What a command with no key says while the game lists it but has not run a press yet (1.4.21).</summary>
    public const string NotYetRun =
        "No key yet. Star Citizen lists this, but has not run a press for the app on this build: Game Telemetry Actions is probably off. Give it a key, or turn that option on in the game (Options, Comms, FOIP, VR & Head Tracking) and press it once.";

    /// <summary>
    /// The commands with the game's route marked (1.3.54): <see cref="DeckCommand.Game"/>
    /// on each the game's list runs as its key would be pressed, and an action
    /// with no key made usable by that alone. A key it has is kept, for when
    /// the game is not running or has Game Telemetry Actions off.
    /// </summary>
    /// <remarks>
    /// Only once the game has run a press on this build (<paramref name="proven"/>,
    /// 1.4.21). Before that a listed command is <see cref="DeckCommand.GameOnceOn"/>:
    /// one with no key keeps a problem, in words that name both ways out, so
    /// the page still offers it a key. The real list came whole with the
    /// game's actions switched off, and the doors had neither.
    /// </remarks>
    internal static List<DeckCommand> Routed(List<DeckCommand> commands, Func<string, string, double, bool> offers, bool proven) =>
        commands.Select(c =>
        {
            var slash = c.GameAction.IndexOf('/');
            if (slash <= 0 || slash == c.GameAction.Length - 1) return c;
            var hold = DeckHold(new DeckPressBody(c.GameAction, c.Hold, c.Tap ?? (c.Activation == "tap")), c.HoldFor);
            if (hold is null || !offers(c.GameAction[..slash], c.GameAction[(slash + 1)..], hold.Value)) return c;
            if (!proven) return c with { GameOnceOn = true, Problem = c.Key.Length == 0 ? NotYetRun : c.Problem };
            return c with { Game = true, Problem = c.Key.Length == 0 ? null : c.Problem };
        }).ToList();

    /// <summary>
    /// The hold a deck key asks the game for, in seconds: none on a tap key, the
    /// key's own fixed hold when it has one, and null - press the key - when
    /// the action waits for a held key and this key has no fixed hold.
    /// </summary>
    /// <remarks>
    /// The plugin mirrors the finger on a key with no fixed hold (1.2.9): a
    /// brushed button does not fire self destruct, whose half second is its
    /// safety catch. The game's call takes one hold, fixed when it is sent, so
    /// such a key keeps the keyboard. A fixed hold already presses for that
    /// long however briefly the key is touched, and goes to the game as it is.
    /// </remarks>
    public static double? DeckHold(DeckPressBody body, double needed)
    {
        if (body.Tap) return 0;
        var fixedHold = Math.Max(0, body.HoldMs ?? 0) / 1000.0;
        if (fixedHold > 0) return Math.Max(fixedHold, needed);
        return needed > 0 ? null : 0;
    }

    /// <summary>
    /// How the pipeline takes a deck key: the game asked for the key's own hold,
    /// and the pilot's key as it is bound now.
    /// </summary>
    /// <param name="send">Puts the key down; null for a plugin that presses it itself.</param>
    internal static PressAs DeckPress(DeckPressBody body, Func<KeyPlan, KeyPress>? send, ControlCatalogue catalogue, Func<ControlProfile?> profile)
    {
        // Laser power up and down are one action turned two ways, so the game's
        // route, which takes a name, would turn both the same way.
        var notch = body.Key?.Split('+')[^1].ToLowerInvariant() is { } last && GameKeys.IsWheel(last) && !body.Own ? last : null;
        return new PressAs
        {
            GameHold = needed => notch is null ? DeckHold(body, needed) : null,
            AppPressesKey = send is not null,
            Wheel = true,
            Send = send,
            Key = plan =>
            {
                if (body.Own) return VoiceBinding.Written(body.Key, body.Typed) with { Action = body.Action };
                if (plan.CanPress) return plan with { Typed = body.Typed };
                var (map, name) = GamePress.Split(body.Action)!.Value;
                if (notch is not null && VoiceBinding.Wheel(catalogue, profile(), map, name, notch == "mwheel_up") is { CanPress: true } wheel)
                    return wheel with { Action = body.Action };
                // The key in the profile stands in only where the app does not
                // know better: the game's list not read yet, or an action it no
                // longer has. A key the pilot cleared stays cleared.
                return body.Key is { Length: > 0 } && catalogue.Find(map, name) is null
                    ? VoiceBinding.Written(body.Key, body.Typed) with { Action = body.Action } : plan;
            },
        };
    }

    /// <summary>
    /// The folder faces a request carries (1.4.46), kept only when each is
    /// what the page draws: a square PNG of a key's size, for a folder of
    /// this deck, and small. Anything else is dropped and that folder wears
    /// the nearest folder icon, so a bad picture costs a picture, not the
    /// profile.
    /// </summary>
    public static Dictionary<string, byte[]> SectionPictures(IReadOnlyDictionary<string, string>? pictures, IReadOnlyList<DeckSection> sections)
    {
        const string Prefix = "data:image/png;base64,";
        var kept = new Dictionary<string, byte[]>(StringComparer.Ordinal);
        if (pictures is null) return kept;
        foreach (var section in sections)
        {
            if (!pictures.TryGetValue(section.Name, out var url) || url is null || !url.StartsWith(Prefix, StringComparison.Ordinal)
                || url.Length > Prefix.Length + MaxPicture * 4 / 3 + 4) continue;
            byte[] bytes;
            try { bytes = Convert.FromBase64String(url[Prefix.Length..]); } catch (FormatException) { continue; }
            if (IsKeyPng(bytes)) kept[section.Name] = bytes;
        }
        return kept;
    }

    private const int MaxPicture = 96 * 1024;

    /// <summary>A PNG whose header says square, 72 to 288 pixels: the sizes a Stream Deck key face comes in.</summary>
    internal static bool IsKeyPng(byte[] bytes)
    {
        ReadOnlySpan<byte> signature = [0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A];
        if (bytes.Length < 33 || bytes.Length > MaxPicture || !bytes.AsSpan(0, 8).SequenceEqual(signature)
            || !bytes.AsSpan(12, 4).SequenceEqual("IHDR"u8)) return false;
        var width = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(16, 4));
        var height = System.Buffers.Binary.BinaryPrimitives.ReadInt32BigEndian(bytes.AsSpan(20, 4));
        return width == height && width is >= 72 and <= 288;
    }

    /// <param name="liveUrl">Where live keys read their faces (1.3.55): the state address, whether or not switch keys light.</param>
    /// <param name="follow">The Follow Me keys by situation and slot (1.3.71); null builds no Follow Me folder.</param>
    /// <param name="sections">Folders that are not the app's own (1.4.39), already tidied; the commands
    /// passed already stand in them (<see cref="StreamDeckSections.Apply"/>).</param>
    /// <param name="pictures">Their key faces as the page drew them (1.4.46), already checked (<see cref="SectionPictures"/>).</param>
    public static byte[] Build(string model, IReadOnlyList<DeckCommand> commands, string? executable, string? stateUrl = null,
        IReadOnlyDictionary<string, string[][]>? pages = null, string? pressUrl = null, string? liveUrl = null,
        IReadOnlyDictionary<string, DeckCommand?[]>? follow = null, IReadOnlyList<DeckSection>? sections = null,
        IReadOnlyDictionary<string, byte[]>? pictures = null)
    {
        var (columns, rows, device) = model switch { "15" => (5, 3, "20GAA9902"), "xl" => (8, 4, "20GAT9901"), _ => throw new ArgumentException("model") };
        // Each category's folders together (1.4.46), as the pages show them.
        sections = DeckSections.InOrder(sections ?? []);
        // The pilot's folders lead, in his order and each key where he put it
        // (1.4.39); then presets first (1.2.144): the catalogue comes ahead of
        // them in the list, and once its picks joined preset folders, Utilities
        // led the first page and a borrowed Close All Doors led Ground Vehicle.
        // The preview sorts the same way.
        var folderRank = sections.Select((s, i) => (s.Name, i)).ToDictionary(p => p.Name, p => p.i, StringComparer.Ordinal);
        var keyRank = sections.SelectMany(s => s.Keys ?? []).Select((k, i) => (k, i)).ToDictionary(p => p.k, p => p.i, StringComparer.Ordinal);
        commands = commands.OrderBy(c => folderRank.TryGetValue(c.InFolder, out var r) ? r : int.MaxValue)
            .ThenBy(c => keyRank.TryGetValue(c.Id, out var r) ? r : 0).ThenBy(c => c.Preset ? 0 : 1).ToList();
        var looks = sections.ToDictionary(s => s.Name, StreamDeckSections.Appearance, StringComparer.Ordinal);
        // A picture the page drew is written beside each page that shows its folder key,
        // under a name of its own: only those pages need it, and one folder's
        // face is a few kilobytes against 24 folders on every page.
        var drawn = sections.Select((s, i) => (s.Name, i)).Where(p => pictures?.ContainsKey(p.Name) == true)
            .ToDictionary(p => p.Name, p => (Path: $"Images/own{p.i}.png", Bytes: pictures![p.Name]), StringComparer.Ordinal);
        var faces = new Dictionary<object, (string Path, byte[] Bytes)>(ReferenceEqualityComparer.Instance);
        var capacity = columns * rows;
        using var memory = new MemoryStream();
        using (var zip = new ZipArchive(memory, ZipArchiveMode.Create, true))
        {
            var identity = SHA256.HashData(Encoding.UTF8.GetBytes("QuantumWake-StarCitizen-" + model));
            var root = new Guid(identity.AsSpan(0, 16)).ToString("D").ToUpperInvariant() + ".sdProfile/";
            string Id() => Guid.NewGuid().ToString("D").ToUpperInvariant();
            var byId = commands.GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
            void Bytes(string path, byte[] bytes) { using var s = zip.CreateEntry(root + path).Open(); s.Write(bytes); }
            void Json(string path, object value) => Bytes(path, JsonSerializer.SerializeToUtf8Bytes(value));
            object Command(DeckCommand c) => c.Live is not null ? Live(c) : new { ActionID = Id(), LinkedTitle = true, Name = "SC Command",
                Plugin = new { Name = "Star Citizen Commands", UUID = "com.nlebel.starcitizen", Version = PluginVersion },
                Settings = KeySettings(c, stateUrl, pressUrl),
                State = 0, States = new[] { new { ShowTitle = false } }, UUID = "com.nlebel.starcitizen.command" };
            object Live(DeckCommand c) => new { ActionID = Id(), LinkedTitle = true, Name = "SC Live",
                Plugin = new { Name = "Star Citizen Commands", UUID = "com.nlebel.starcitizen", Version = PluginVersion },
                Settings = LiveSettings(c, liveUrl, pressUrl),
                State = 0, States = new[] { new { ShowTitle = false } }, UUID = "com.nlebel.starcitizen.live" };
            // The art carries no words: the first folder.png had "Ship & Utilities"
            // drawn into it, and every folder's own title landed on top of that,
            // two labels over each other on every folder key (1.2.10). The emblem
            // fills the top half, so the title sits below it.
            object Folder(string child, string title, bool back = false, bool more = false)
            {
                var (shown, size) = FolderLabel(title);
                var appearance = looks.TryGetValue(title, out var look) ? look : GroupAppearance(title);
                var face = !back && !more && drawn.TryGetValue(title, out var own) ? own : default;
                var image = back ? "Images/back.png" : more ? "Images/next.png" : face.Path ?? $"Images/{appearance.Icon}.png";
                object folder = new { ActionID = Id(), LinkedTitle = true, Name = title,
                    Settings = back ? (object)new { } : new { ProfileUUID = child }, State = 0,
                    States = new[] { new { Image = image, ShowTitle = true, Title = shown,
                        TitleColor = "#ffffff", FontFamily = FolderFont, FontSize = size, FontStyle = "Bold", TitleAlignment = "bottom" } },
                    UUID = back ? "com.elgato.streamdeck.profile.backtoparent" : "com.elgato.streamdeck.profile.openchild" };
                if (face.Path is not null) faces[folder] = face;
                return folder;
            }
            void Page(string id, string title, List<object> items, bool back)
            {
                var actions = new Dictionary<string, object>(); var at = 0;
                string Slot(int n) => $"{n % columns},{n / columns}";
                if (back) actions[Slot(at++)] = Folder("", "Back", true);
                var take = capacity - at;
                if (items.Count > take) take--;
                foreach (var item in items.Take(take)) actions[Slot(at++)] = item;
                if (items.Count > take) { var next = Id(); actions[Slot(capacity - 1)] = Folder(next, "More", more: true); Page(next, title, items.Skip(take).ToList(), true); }
                Write(id, title, actions);
            }
            void Write(string id, string title, Dictionary<string, object> actions)
            {
                Json($"Profiles/{id}/manifest.json", new { Controllers = new[] { new { Actions = actions, Type = "Keypad" } }, Icon = "", Name = title });
                foreach (var image in new[] { "folder", "back", "next" })
                    Bytes($"Profiles/{id}/Images/{image}.png", Resource(image));
                foreach (var icon in Palette.Groups.Select(g => g.Icon).Append(Palette.Fallback.Icon).Distinct())
                    Bytes($"Profiles/{id}/Images/{icon}.png", Resource("icon." + icon));
                foreach (var face in actions.Values.Where(faces.ContainsKey).Select(a => faces[a]).DistinctBy(f => f.Path))
                    Bytes($"Profiles/{id}/{face.Path}", face.Bytes);
            }
            // A laid-out folder puts each key in its own place and leaves the
            // rest blank: the gap is what makes the shape read as one.
            void LaidOut(string id, string title, string[][] grid)
            {
                var actions = new Dictionary<string, object>();
                for (var row = 0; row < grid.Length; row++)
                    for (var column = 0; column < grid[row].Length; column++)
                    {
                        var cell = grid[row][column];
                        if (cell == "<") actions[$"{column},{row}"] = Folder("", "Back", true);
                        else if (cell.Length > 0 && byId.TryGetValue("preset/" + cell, out var command)) actions[$"{column},{row}"] = Command(command);
                    }
                Write(id, title, actions);
            }
            // Pages the pilot arranged (1.2.127): each cell where the preview
            // showed it, the gaps left as gaps, Back and More where the app keeps them.
            void Arrange(string id, string title, string[][] arranged, Func<string, object> item, bool backFirst)
            {
                var ids = arranged.Select((_, p) => p == 0 ? id : Id()).ToArray();
                for (var p = 0; p < arranged.Length; p++)
                {
                    var actions = new Dictionary<string, object>();
                    for (var i = 0; i < capacity; i++)
                    {
                        var slot = $"{i % columns},{i / columns}";
                        if (i == 0 && (p > 0 || backFirst)) actions[slot] = Folder("", "Back", true);
                        else if (i == capacity - 1 && p < arranged.Length - 1) actions[slot] = Folder(ids[p + 1], "More", more: true);
                        else if (arranged[p][i] is { Length: > 0 } cell) actions[slot] = item(cell);
                    }
                    Write(ids[p], title, actions);
                }
            }
            // Every folder's page id first: a parent's page names its children's (1.2.144).
            // A folder the pilot made stands even before it holds a key, as the preview shows it.
            var (tree, parentOf) = Tree(sections.Select(s => s.Name).Concat(commands.Select(c => c.InFolder)), StreamDeckSections.Parents(sections));
            var folderPage = tree.ToDictionary(name => name, _ => Id(), StringComparer.Ordinal);
            var picked = byId.Keys.Concat(tree).ToHashSet(StringComparer.Ordinal);
            object Item(string cell) => byId.TryGetValue(cell, out var command) ? Command(command) : Folder(folderPage[cell], cell);
            var home = Id(); var template = Id();
            foreach (var name in tree)
            {
                var page = folderPage[name];
                var own = commands.Where(c => c.InFolder == name).ToList();
                var children = tree.Where(f => parentOf[f] == name).ToList();
                if (pages is not null && pages.TryGetValue(name, out var mine)
                    && Arranged(mine, own.Select(c => c.Id).Concat(children), picked, capacity, true) is { } arranged)
                    Arrange(page, name, arranged, Item, true);
                else if (children.Count == 0 && LayoutFor(name, model, own) is { } grid) LaidOut(page, name, grid);
                else Page(page, name, own.Select(Command).Concat(children.Select(child => Folder(folderPage[child], child))).ToList(), true);
            }
            var top = tree.Where(f => parentOf[f] == HomePages).ToList();
            // Follow Me leads the first page: it is the folder a pilot opens
            // once and leaves open, so it sits where the hand finds it.
            if (follow is not null && liveUrl is not null)
            {
                var followPage = folderPage[FollowFolder] = Id();
                var slots = FollowSlots(model);
                var actions = new Dictionary<string, object> { ["0,0"] = Folder("", "Back", true) };
                for (var slot = 0; slot < slots; slot++)
                    actions[$"{(slot + 1) % columns},{(slot + 1) / columns}"] = new { ActionID = Id(), LinkedTitle = true, Name = "SC Situation",
                        Plugin = new { Name = "Star Citizen Commands", UUID = "com.nlebel.starcitizen", Version = PluginVersion },
                        Settings = SituationSettings(follow, slot, stateUrl, pressUrl, liveUrl),
                        State = 0, States = new[] { new { ShowTitle = false } }, UUID = "com.nlebel.starcitizen.situation" };
                Write(followPage, FollowFolder, actions);
                top.Insert(0, FollowFolder);
            }
            var names = top.ToHashSet(StringComparer.Ordinal);
            if (pages is not null && pages.TryGetValue(HomePages, out var front)
                && Arranged(front, top, names, capacity, false) is { } shelf)
                Arrange(home, "Star Citizen", shelf, name => Folder(folderPage[name], name), false);
            else Page(home, "Star Citizen", top.Select(name => Folder(folderPage[name], name)).ToList(), false);
            Page(template, "", [], false);
            Json("manifest.json", new { AppIdentifier = executable ?? "", Device = new { Model = device, UUID = "" }, Name = "Quantum Wake · Star Citizen", Pages = new { Current = home, Default = template, Pages = new[] { home } }, Version = "3.0" });
        }
        return memory.ToArray();
    }
}
