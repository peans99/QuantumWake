using System.Text.Json;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>A picture a folder of the pilot's own can wear, grouped for the picker.</summary>
public sealed record DeckLook(string Id, string Title, string Category, string Color);

/// <summary>
/// One of Quantum Wake's suggested groupings (1.4.39), read against this
/// install's commands: its folders hold the keys that exist here.
/// </summary>
/// <param name="Keep">The app's own folders that stay beside the suggestion's, whole.</param>
public sealed record DeckSuggestion(string Id, string Name, string Why, IReadOnlyList<DeckSection> Sections, IReadOnlyList<string> Keep);

/// <summary>
/// Folders that are not Quantum Wake's own (1.4.39), from sections.json: the
/// pictures one can wear, and the suggested groupings. The Stream Deck page
/// and the Actions page read both from here, so a suggestion is one thing.
/// </summary>
public static class StreamDeckSections
{
    private sealed record LookRow(string Id, string Title, string Category);
    private sealed record SuggestionRow(string Id, string Name, string Why, List<DeckSection>? Sections, List<string>? Keep);
    private sealed record SectionsFile(List<LookRow> Looks, List<SuggestionRow> Suggestions);

    private static readonly SectionsFile File = JsonSerializer.Deserialize<SectionsFile>(StreamDeckProfiles.Resource("sections"),
        new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;

    public static readonly IReadOnlyList<DeckLook> Looks = File.Looks
        .Select(l => new DeckLook(l.Id, l.Title, l.Category, StreamDeckProfiles.LookAppearance(l.Id).Color)).ToList();

    /// <summary>The suggestions as written, before they meet an install's commands; for tests.</summary>
    internal static IEnumerable<(string Id, IEnumerable<string> Keys)> Written =>
        File.Suggestions.Select(s => (s.Id, (s.Sections ?? []).SelectMany(x => x.Keys ?? [])));

    /// <summary>
    /// Each suggestion with its keys found among these commands. Written as
    /// rules and ids rather than a list of today's keys, so a patch that moves
    /// or drops an action costs that key and nothing else: a key the game no
    /// longer has is left out, a folder left empty goes, and one with no
    /// binding stays for the page to show greyed.
    /// </summary>
    public static IReadOnlyList<DeckSuggestion> Resolve(IReadOnlyList<DeckCommand> commands)
    {
        var byId = new Dictionary<string, DeckCommand>(StringComparer.Ordinal);
        foreach (var c in commands) byId.TryAdd(c.Id, c);
        var reserved = Reserved(commands);
        return File.Suggestions.Select(s =>
        {
            var taken = new HashSet<string>(StringComparer.Ordinal);
            var sections = (s.Sections ?? []).Select(section => section with
            {
                Keys = (section.Keys ?? []).SelectMany(k => Expand(k, commands, byId)).Where(taken.Add).ToList(),
            }).Where(section => section.Keys!.Count > 0);
            var keep = (s.Keep ?? []).Where(name => commands.Any(c => c.Preset && c.Live is null && c.Group == name)).ToList();
            return new DeckSuggestion(s.Id, s.Name, s.Why, DeckSections.Tidy(sections, reserved, NotParents), keep);
        }).ToList();
    }

    /// <summary>The ids one written key stands for here: none, one, or a whole folder's presets.</summary>
    internal static IEnumerable<string> Expand(string token, IReadOnlyList<DeckCommand> commands, IReadOnlyDictionary<string, DeckCommand> byId)
    {
        if (token.StartsWith("folder:", StringComparison.Ordinal))
        {
            var folder = token["folder:".Length..];
            return commands.Where(c => c.Preset && c.Live is null && c.Group == folder).Select(c => c.Id);
        }
        if (byId.ContainsKey(token)) return [token];
        // A game action: the preset that presses it, else the action itself,
        // else the one action of that name if the game moved it to another map.
        var preset = commands.FirstOrDefault(c => c.Preset && c.Live is null && c.Action == token);
        if (preset is not null) return [preset.Id];
        var slash = token.IndexOf('/');
        if (slash <= 0) return [];
        var name = token[(slash + 1)..];
        var moved = commands.Where(c => !c.Preset && c.Id.EndsWith("/" + name, StringComparison.Ordinal)).Take(2).ToList();
        return moved.Count == 1 ? [moved[0].Id] : [];
    }

    /// <summary>Every folder name the app already uses: a folder of the pilot's by one of these would merge with it.</summary>
    public static HashSet<string> Reserved(IEnumerable<DeckCommand> commands)
    {
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
            { StreamDeckProfiles.FollowFolder, StreamDeckProfiles.LiveGroup, "Back", "More", "Star Citizen" };
        foreach (var c in commands) { names.Add(c.Group); names.Add(c.InFolder); }
        foreach (var (child, parent) in StreamDeckProfiles.Parents) { names.Add(child); names.Add(parent); }
        return names;
    }

    /// <summary>The app's folders that open from another: one level is as deep as a folder goes.</summary>
    private static readonly HashSet<string> NotParents = new(StreamDeckProfiles.Parents.Keys.Append(StreamDeckProfiles.FollowFolder), StringComparer.Ordinal);

    /// <summary>What a request names, tidied against this install's commands.</summary>
    public static IReadOnlyList<DeckSection> ForDeck(IEnumerable<DeckSection>? sections, IReadOnlyList<DeckCommand> commands) =>
        sections is null ? [] : DeckSections.Tidy(sections, Reserved(commands), NotParents);

    /// <summary>The commands with each key a folder names standing in that folder.</summary>
    public static List<DeckCommand> Apply(IEnumerable<DeckCommand> commands, IReadOnlyList<DeckSection> sections)
    {
        var folderOf = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var s in sections) foreach (var key in s.Keys ?? []) folderOf.TryAdd(key, s.Name);
        return commands.Select(c => folderOf.TryGetValue(c.Id, out var folder) ? c with { Folder = folder } : c).ToList();
    }

    /// <summary>The app's own parents with the pilot's folders added, for <see cref="StreamDeckProfiles.Tree"/>.</summary>
    public static IReadOnlyDictionary<string, string> Parents(IReadOnlyList<DeckSection> sections)
    {
        if (sections.Count == 0) return StreamDeckProfiles.Parents;
        var parents = new Dictionary<string, string>(StreamDeckProfiles.Parents, StringComparer.Ordinal);
        foreach (var s in sections) if (!string.IsNullOrEmpty(s.Parent)) parents[s.Name] = s.Parent;
        return parents;
    }
}
