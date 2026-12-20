namespace Quantumwake.Data;

/// <summary>
/// A folder of keys that is not one of Quantum Wake's own (1.4.39): one of the
/// app's suggested groupings brings several, and the pilot can make his own.
/// The Stream Deck page builds it as a folder key that opens a page; the
/// Actions page shows it as a deck, or as a folder key inside one. One shape
/// for both, so a suggestion or a pilot's folder reads the same on each.
/// </summary>
/// <param name="Name">What the folder key says. Never one of Quantum Wake's own folder names.</param>
/// <param name="Look">The picture and colour, one of <see cref="DeckSections.Looks"/>: the icons the deck already ships.</param>
/// <param name="Parent">"" or null to stand on the first page; else the top-level folder it opens from.</param>
/// <param name="Keys">Command ids, in the order they stand. A key is in one folder only.</param>
/// <param name="Follow">The situations (Follow Me's ids) the Actions page opens this folder for while following the game.</param>
public sealed record DeckSection(string Name, string Look, string? Parent = null, IReadOnlyList<string>? Keys = null, IReadOnlyList<string>? Follow = null);

public static class DeckSections
{
    public const int MaxSections = 24;
    public const int MaxName = 24;
    public const int MaxKeys = 64;
    private const int MaxId = 160;

    /// <summary>
    /// The pictures a folder can wear: the folder icons the plugin already
    /// carries as PNGs for every profile, so a new folder needs no new art and
    /// draws the same on the deck as in the preview.
    /// </summary>
    public static readonly IReadOnlyList<string> Looks =
        ["flight", "engine", "power", "shield", "door", "combat", "scan", "tractor", "mining", "salvage", "ground", "utilities", "extended", "command"];

    /// <summary>The situations a folder can follow: Follow Me's own ids (StreamDeckSituation).</summary>
    public static readonly IReadOnlySet<string> Situations = new HashSet<string>(StringComparer.Ordinal)
        { "flight", "combat", "mining", "salvage", "scan", "ground", "foot" };

    /// <summary>
    /// What is worth keeping: a plain name no other folder has, a look from
    /// the list, keys that are plain ids and in this folder only (the first
    /// folder to name a key keeps it), and a parent one level up at most.
    /// </summary>
    /// <param name="reserved">Folder names the app already uses; a folder by one of those names is dropped,
    /// since the deck would build two folders as one.</param>
    /// <param name="notParents">Folders that open from another, which a folder cannot open from:
    /// one level below the first page is as deep as the deck and the preview build.</param>
    public static IReadOnlyList<DeckSection> Tidy(IEnumerable<DeckSection?>? sections, ISet<string>? reserved = null, ISet<string>? notParents = null)
    {
        var kept = new List<DeckSection>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var taken = new HashSet<string>(StringComparer.Ordinal);
        foreach (var section in sections ?? [])
        {
            if (section is null) continue;
            var name = Clean(section.Name, MaxName);
            if (name is null || reserved?.Contains(name) == true || !names.Add(name)) continue;
            var look = Looks.Contains(section.Look) ? section.Look : "command";
            var keys = (section.Keys ?? []).Where(k => IsId(k)).Select(k => k!).Where(taken.Add).Take(MaxKeys).ToList();
            var follow = (section.Follow ?? []).Where(f => f is not null && Situations.Contains(f)).Distinct(StringComparer.Ordinal).ToList();
            kept.Add(new DeckSection(name, look, Clean(section.Parent, 60) ?? "", keys, follow));
            if (kept.Count == MaxSections) break;
        }
        // Parents once every name is known: a folder cannot open from itself, from
        // a folder that opens from another, or from one of the app's own children.
        var top = kept.Where(s => s.Parent!.Length == 0).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var nested = kept.Where(s => s.Parent!.Length > 0).Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        return kept.Select(s =>
        {
            var parent = s.Parent!;
            var bad = parent.Length > 0 && (parent == s.Name || nested.Contains(parent) || notParents?.Contains(parent) == true
                || names.Contains(parent) && !top.Contains(parent));
            return bad ? s with { Parent = "" } : s;
        }).ToList();
    }

    private static string? Clean(string? text, int max)
    {
        var value = (text ?? "").Trim();
        if (value.Length == 0 || value.Any(char.IsControl)) return null;
        return value.Length > max ? value[..max].TrimEnd() : value;
    }

    private static bool IsId(string? text) => !string.IsNullOrWhiteSpace(text) && text.Length <= MaxId && !text.Any(char.IsControl);
}
