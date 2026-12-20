using System.Text.Json;
using Quantumwake.Core;

namespace Quantumwake.Data;

/// <summary>
/// One Actions deck laid out by hand (1.4.26): a grid of a fixed width, read
/// row by row, where an empty cell is a gap the pilot left on purpose.
/// </summary>
/// <param name="Columns">How many keys a row holds.</param>
/// <param name="Cells">Command ids in reading order, with "" for a gap.</param>
/// <param name="Seen">
/// The deck's own keys when it was arranged. A key the app adds to the deck
/// later is not among them and joins the grid; one the pilot took off is, and
/// stays off.
/// </param>
public sealed record ActionGrid(int Columns, IReadOnlyList<string> Cells, IReadOnlyList<string>? Seen = null);

/// <summary>An Actions page arrangement the pilot saved under a name: a grid per deck it changed.</summary>
/// <param name="Sections">Folders of its own (1.4.39): a deck each, or a folder key inside a deck.</param>
/// <param name="Keep">Which of Quantum Wake's own folders stay beside them. Null keeps every one, as a layout
/// made before 1.4.39 did; a suggested grouping names the few it keeps and its folders hold the rest.</param>
/// <param name="From">The suggestion it was started from, if any; only so the page can say so.</param>
public sealed record ActionLayout(string Name, IReadOnlyDictionary<string, ActionGrid>? Decks,
    IReadOnlyList<DeckSection>? Sections = null, IReadOnlyList<string>? Keep = null, string? From = null);

/// <summary>What the page posts: every saved layout, the one being saved first.</summary>
public sealed record ActionLayoutsBody(IReadOnlyList<ActionLayout>? Layouts);

/// <summary>
/// The Actions page's saved layouts, kept by the app rather than the browser.
/// </summary>
/// <remarks>
/// The same reasoning as the Now page's (<see cref="NowLayoutStore"/>): the
/// page is meant for a tablet or a second screen, so a grid built at the desk
/// should be there on the tablet without building it again. Which layout a
/// screen wears is that browser's own choice. A tablet cannot write here
/// (LanGuard opens only the press to a paired device), so one that arranges
/// for itself keeps that grid in its own browser.
/// </remarks>
public sealed class ActionLayoutStore
{
    public const int MaxLayouts = 24;
    public const int MaxDecks = 40;
    public const int MaxCells = 240;
    public const int MinColumns = 2;
    public const int MaxColumns = 12;
    public const int MaxName = 40;
    private const int MaxId = 160;

    private readonly string _path;
    private readonly Lock _gate = new();
    private IReadOnlyList<ActionLayout> _layouts = [];

    public ActionLayoutStore(string? directory = null)
    {
        _path = Path.Combine(directory ?? AppPaths.Root, "action-layouts.json");
        _layouts = Load();
    }

    public IReadOnlyList<ActionLayout> Layouts
    {
        get { lock (_gate) return _layouts; }
    }

    /// <summary>Replaces the saved layouts with these, tidied, and answers with what was kept.</summary>
    public IReadOnlyList<ActionLayout> Save(IEnumerable<ActionLayout?>? layouts)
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
                // Kept for this run, as the Now layouts are.
            }
        }
        return kept;
    }

    /// <summary>
    /// What is worth keeping: a name, decks and command ids that are plain
    /// text, a width the page can draw. The first of two layouts with one name
    /// wins, since the page sends the one being saved first. Gaps inside a grid
    /// are kept - they are the point - but empty rows at its end are not.
    /// </summary>
    public static IReadOnlyList<ActionLayout> Tidy(IEnumerable<ActionLayout?>? layouts)
    {
        var kept = new List<ActionLayout>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var layout in layouts ?? [])
        {
            if (layout is null) continue;
            var name = (layout.Name ?? "").Trim();
            if (name.Length == 0 || HasControl(name)) continue;
            if (name.Length > MaxName) name = name[..MaxName].TrimEnd();
            if (!names.Add(name)) continue;

            var decks = new Dictionary<string, ActionGrid>(StringComparer.Ordinal);
            foreach (var (deck, grid) in layout.Decks ?? new Dictionary<string, ActionGrid>())
            {
                if (decks.Count == MaxDecks) break;
                if (!IsId(deck, 60) || grid is null) continue;
                decks[deck] = TidyGrid(grid);
            }
            var keep = layout.Keep?.Where(k => IsId(k, 60)).Select(k => k!).Distinct(StringComparer.Ordinal).Take(MaxDecks).ToList();
            var from = IsId(layout.From, 60) ? layout.From : null;
            kept.Add(new ActionLayout(name, decks, DeckSections.Tidy(layout.Sections), keep, from));
            if (kept.Count == MaxLayouts) break;
        }
        return kept;
    }

    private static ActionGrid TidyGrid(ActionGrid grid)
    {
        var columns = Math.Clamp(grid.Columns, MinColumns, MaxColumns);
        var seen = new HashSet<string>(StringComparer.Ordinal);
        // A key stands once; a second copy, or anything that is not an id, is a gap.
        var cells = (grid.Cells ?? []).Take(MaxCells)
            .Select(c => IsId(c, MaxId) && seen.Add(c!) ? c! : "")
            .ToList();
        var used = cells.FindLastIndex(c => c.Length > 0) + 1;
        cells = cells.Take((used + columns - 1) / columns * columns).ToList();
        var known = (grid.Seen ?? []).Where(s => IsId(s, MaxId)).Select(s => s!).Distinct(StringComparer.Ordinal).Take(MaxCells).ToList();
        return new ActionGrid(columns, cells, known);
    }

    private static bool IsId(string? text, int max) =>
        !string.IsNullOrWhiteSpace(text) && text.Length <= max && !HasControl(text);

    private static bool HasControl(string text) => text.Any(char.IsControl);

    private IReadOnlyList<ActionLayout> Load()
    {
        try
        {
            if (!File.Exists(_path)) return [];
            return Tidy(JsonSerializer.Deserialize<List<ActionLayout>>(File.ReadAllText(_path)));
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
}
