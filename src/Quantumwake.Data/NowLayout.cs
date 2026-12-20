using System.Text.Json;
using System.Text.RegularExpressions;
using Quantumwake.Core;

namespace Quantumwake.Data;

/// <summary>
/// A Now page arrangement the pilot saved under a name (1.4.13).
/// </summary>
/// <param name="Name">What the pilot called it.</param>
/// <param name="Cards">Every card the page had when it was saved, in the order they stood.</param>
/// <param name="Hidden">The cards it keeps under "Add a card".</param>
/// <param name="Use">The situation it is for when the page follows the game, or empty for any time.</param>
/// <param name="Variants">A card's chosen look, by card name, for cards that have more than one.</param>
public sealed record NowLayout(
    string Name,
    IReadOnlyList<string> Cards,
    IReadOnlyList<string> Hidden,
    string Use = "",
    IReadOnlyDictionary<string, string>? Variants = null);

/// <summary>What the page posts: every saved layout, the one being saved first.</summary>
public sealed record NowLayoutsBody(IReadOnlyList<NowLayout>? Layouts);

/// <summary>
/// The Now page's saved layouts, kept by the app rather than the browser.
/// </summary>
/// <remarks>
/// Nicolas runs the page on a second screen and on tablets as well as the
/// PC. A layout kept in one browser's storage would have to be built again
/// on each; kept here, one built at the desk is there on the tablet. Which
/// layout a screen shows stays with that screen, since a tablet by the
/// stick and a monitor across the desk want different things. A tablet that
/// is not paired can read the layouts but, like every other write from the
/// network, not change them.
/// </remarks>
public sealed partial class NowLayoutStore
{
    /// <summary>The situations a layout can be for, the ones Follow the game reads.</summary>
    public static readonly string[] Situations = ["flight", "combat", "mining", "salvage", "scan", "ground", "foot"];

    public const int MaxLayouts = 24;
    public const int MaxCards = 80;
    public const int MaxName = 40;

    private readonly string _path;
    private readonly Lock _gate = new();
    private IReadOnlyList<NowLayout> _layouts = [];

    public NowLayoutStore(string? directory = null)
    {
        _path = Path.Combine(directory ?? AppPaths.Root, "now-layouts.json");
        _layouts = Load();
    }

    public IReadOnlyList<NowLayout> Layouts
    {
        get { lock (_gate) return _layouts; }
    }

    /// <summary>Replaces the saved layouts with these, tidied, and answers with what was kept.</summary>
    public IReadOnlyList<NowLayout> Save(IEnumerable<NowLayout>? layouts)
    {
        var kept = Tidy(layouts);
        lock (_gate)
        {
            _layouts = kept;
            try
            {
                LayoutFile.Write(_path, JsonSerializer.Serialize(kept));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Kept for this run; a layout that does not reach the disk is
                // rebuilt next time rather than refusing the one being made.
            }
        }
        return kept;
    }

    /// <summary>
    /// What is worth keeping: a name, cards named as the page names them, a
    /// situation the page knows. The first of two layouts with one name wins,
    /// since the page sends the one being saved first.
    /// </summary>
    public static IReadOnlyList<NowLayout> Tidy(IEnumerable<NowLayout?>? layouts)
    {
        var kept = new List<NowLayout>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var layout in layouts ?? [])
        {
            if (layout is null) continue;
            var name = (layout.Name ?? "").Trim();
            if (name.Length == 0) continue;
            if (name.Length > MaxName) name = name[..MaxName].TrimEnd();
            if (!names.Add(name)) continue;

            var cards = Cards(layout.Cards);
            var hidden = Cards(layout.Hidden).Where(cards.Contains).ToList();
            var use = Situations.Contains(layout.Use) ? layout.Use : "";
            var variants = (layout.Variants ?? new Dictionary<string, string>())
                .Where(kv => CardName().IsMatch(kv.Key ?? "") && cards.Contains(kv.Key!) && CardName().IsMatch(kv.Value ?? ""))
                .Take(MaxCards)
                .ToDictionary(kv => kv.Key, kv => kv.Value, StringComparer.Ordinal);
            kept.Add(new NowLayout(name, cards, hidden, use, variants));
            if (kept.Count == MaxLayouts) break;
        }
        return kept;
    }

    private static List<string> Cards(IEnumerable<string?>? names) =>
        [.. (names ?? []).OfType<string>().Where(n => CardName().IsMatch(n)).Distinct(StringComparer.Ordinal).Take(MaxCards)];

    private IReadOnlyList<NowLayout> Load()
    {
        try
        {
            if (!File.Exists(_path)) return [];
            return Tidy(JsonSerializer.Deserialize<List<NowLayout>>(File.ReadAllText(_path)));
        }
        catch (JsonException)
        {
            // Half a file after a crash is still the pilot's work: kept beside, so the next save cannot write over the only copy.
            LayoutFile.SetAside(_path);
            return [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // An unreadable file is no saved layouts, not a broken start.
            return [];
        }
    }

    /// <summary>A card's name as the page writes it in data-card: lower case, digits and dashes.</summary>
    [GeneratedRegex("^[a-z0-9][a-z0-9-]{0,39}$")]
    private static partial Regex CardName();
}
