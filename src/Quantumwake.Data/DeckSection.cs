namespace Quantumwake.Data;

/// <summary>
/// A folder of keys that is not one of Quantum Wake's own (1.4.39): one of the
/// app's suggested groupings brings several, and the pilot can make his own.
/// The Stream Deck page builds it as a folder key that opens a page; the
/// Actions page shows it as a deck, or as a folder key inside one. One shape
/// for both, so a suggestion or a pilot's folder reads the same on each.
/// </summary>
/// <param name="Name">What the folder key says. Never one of Quantum Wake's own folder names.</param>
/// <param name="Look">The picture, one of <see cref="DeckSections.Looks"/>: the icons the deck's keys are drawn with.</param>
/// <param name="Parent">"" or null to stand on the first page; else the folder it opens from: one of the app's top-level
/// folders, or one of the pilot's no deeper than <see cref="DeckSections.MaxLevel"/> allows.</param>
/// <param name="Keys">Command ids, in the order they stand. A key is in one folder only.</param>
/// <param name="Follow">The situations (Follow Me's ids) the Actions page opens this folder for while following the game.</param>
/// <param name="Category">One of <see cref="DeckSections.Categories"/> (1.4.46): its colour, and the folders it stands with.
/// Null in a folder saved before 1.4.46, which takes the one its picture belongs to.</param>
public sealed record DeckSection(string Name, string Look, string? Parent = null, IReadOnlyList<string>? Keys = null, IReadOnlyList<string>? Follow = null,
    string? Category = null);

public static class DeckSections
{
    public const int MaxSections = 24;
    public const int MaxName = 24;
    public const int MaxKeys = 64;
    private const int MaxId = 160;

    /// <summary>
    /// How deep a folder of the pilot's can stand (1.4.51): 1 on the deck's
    /// first page, 2 inside a top-level folder (the app's or his), 3 inside
    /// one of those. The Stream Deck software opens folders inside folders
    /// as deep as anyone has nested them - a profile on this machine goes
    /// seven deep (docs/stream-deck.md) - so the limit is ours: two of his
    /// own levels is the "sub section" asked for, and every level costs a
    /// Back press in the middle of a fight.
    /// </summary>
    public const int MaxLevel = 3;

    /// <summary>
    /// The categories a folder can belong to (1.4.46), the way the app
    /// already divides its own folders and Follow Me's situations. There is
    /// no comms category because the app has no comms folder: the game's
    /// VOIP and social actions are Utilities. sections.json gives each its
    /// title and colour; a test holds the two lists together.
    /// </summary>
    public static readonly IReadOnlyList<string> Categories =
        ["flying", "fighting", "systems", "scanning", "mining", "salvage", "cargo", "ground", "foot", "other"];

    /// <summary>
    /// The pictures a folder can wear, each in the category it is offered
    /// under. Since 1.4.46 every icon the deck's keys are drawn with
    /// (key-art.js), not only the 14 with a folder PNG: a folder called
    /// Scanning can wear the scanner. The first 14 are the folder icons of
    /// 1.4.39, so a folder saved then keeps its picture.
    /// </summary>
    private static readonly (string Look, string Category)[] Pictures =
    [
        ("flight", "flying"), ("engine", "flying"), ("power", "systems"), ("shield", "systems"), ("door", "cargo"), ("combat", "fighting"),
        ("scan", "scanning"), ("tractor", "cargo"), ("mining", "mining"), ("salvage", "salvage"), ("ground", "ground"), ("utilities", "other"),
        ("extended", "other"), ("command", "other"),
        ("navigation", "flying"), ("quantum", "flying"), ("gear", "flying"), ("cruise", "flying"), ("brake", "flying"), ("dock", "flying"),
        ("radio", "flying"), ("target", "fighting"), ("weapons", "fighting"), ("missile", "fighting"), ("countermeasures", "fighting"),
        ("warning", "fighting"), ("shield_balance", "systems"), ("lock", "cargo"), ("inventory", "cargo"), ("seat", "foot"),
        ("camera", "foot"), ("lights", "other"),
    ];

    public static readonly IReadOnlyList<string> Looks = Pictures.Select(p => p.Look).ToList();

    /// <summary>The category a picture is offered under: what a folder saved before 1.4.46 belongs to.</summary>
    public static string CategoryOf(string? look) => Pictures.FirstOrDefault(p => p.Look == look).Category ?? "other";

    /// <summary>
    /// The folders in the order they stand: each category together, the
    /// categories in the order their first folder comes, and the written
    /// order inside each. A suggestion written in its order (Cargo run:
    /// take-off, quantum, cargo, trouble, on foot) is unchanged by it.
    /// </summary>
    public static IReadOnlyList<DeckSection> InOrder(IReadOnlyList<DeckSection> sections)
    {
        var first = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var s in sections) first.TryAdd(s.Category ?? CategoryOf(s.Look), first.Count);
        return sections.Select((s, i) => (s, i)).OrderBy(p => first[p.s.Category ?? CategoryOf(p.s.Look)]).ThenBy(p => p.i).Select(p => p.s).ToList();
    }

    /// <summary>The situations a folder can follow: Follow Me's own ids (StreamDeckSituation).</summary>
    public static readonly IReadOnlySet<string> Situations = new HashSet<string>(StringComparer.Ordinal)
        { "flight", "combat", "mining", "salvage", "scan", "ground", "foot" };

    /// <summary>
    /// What is worth keeping: a plain name no other folder has, a look from
    /// the list, keys that are plain ids and in this folder only (the first
    /// folder to name a key keeps it), and a parent no deeper than
    /// <see cref="MaxLevel"/>.
    /// </summary>
    /// <param name="reserved">Folder names the app already uses; a folder by one of those names is dropped,
    /// since the deck would build two folders as one.</param>
    /// <param name="notParents">The app's folders that open from another, which a folder cannot open from:
    /// they are the app's, laid out as the app lays them.</param>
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
            var category = section.Category is { } c && Categories.Contains(c) ? c : CategoryOf(look);
            kept.Add(new DeckSection(name, look, Clean(section.Parent, 60) ?? "", keys, follow, category));
            if (kept.Count == MaxSections) break;
        }
        // Parents once every name is known. A folder cannot open from itself,
        // from one of the app's children, from one of his by the wrong case,
        // round a ring, or deeper than MaxLevel: any of those stands on the
        // first page instead, and the folders inside it come up with it.
        var mine = kept.Select(s => s.Name).ToHashSet(StringComparer.Ordinal);
        var parentOf = kept.ToDictionary(s => s.Name, s =>
        {
            var parent = s.Parent!;
            var bad = parent.Length > 0 && (parent == s.Name || notParents?.Contains(parent) == true || names.Contains(parent) && !mine.Contains(parent));
            return bad ? "" : parent;
        }, StringComparer.Ordinal);
        var level = new Dictionary<string, int>(StringComparer.Ordinal);
        int Level(string name, HashSet<string> path)
        {
            if (level.TryGetValue(name, out var known)) return known;
            var parent = parentOf[name];
            int at;
            if (parent.Length == 0) at = 1;
            // One of the app's folders: it stands on the first page, so this one is a level down.
            else if (!mine.Contains(parent)) at = 2;
            else if (!path.Add(parent)) { parentOf[name] = ""; at = 1; }
            else at = Level(parent, path) + 1;
            if (at > MaxLevel) { parentOf[name] = ""; at = 1; }
            return level[name] = at;
        }
        foreach (var s in kept) Level(s.Name, new HashSet<string>(StringComparer.Ordinal) { s.Name });
        return kept.Select(s => s.Parent == parentOf[s.Name] ? s : s with { Parent = parentOf[s.Name] }).ToList();
    }

    private static string? Clean(string? text, int max)
    {
        var value = (text ?? "").Trim();
        if (value.Length == 0 || value.Any(char.IsControl)) return null;
        return value.Length > max ? value[..max].TrimEnd() : value;
    }

    private static bool IsId(string? text) => !string.IsNullOrWhiteSpace(text) && text.Length <= MaxId && !text.Any(char.IsControl);
}
