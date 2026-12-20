using System.Text.Json;
using Quantumwake.Core;

namespace Quantumwake.Data;

/// <summary>
/// A cockpit display arrangement the pilot saved under a name (1.4.41): which
/// modules show in each situation.
/// </summary>
/// <param name="Name">What the pilot called it.</param>
/// <param name="Situations">
/// Module ids by situation (cruise, fight, landing, foot). Only the situations
/// the pilot changed are here; the page draws Quantum Wake's set for the rest,
/// so a layout made for the fight alone does not freeze the others.
/// </param>
public sealed record DisplayLayout(string Name, IReadOnlyDictionary<string, IReadOnlyList<string>>? Situations);

/// <summary>What the page posts: every saved layout, the one being saved first.</summary>
public sealed record DisplayLayoutsBody(IReadOnlyList<DisplayLayout>? Layouts);

/// <summary>
/// The cockpit display's saved layouts, kept by the app rather than the browser.
/// </summary>
/// <remarks>
/// The display is meant for a second monitor, a tablet or a phone, so a set
/// built at the desk should be on the tablet without ticking it again, as the
/// Now page's (<see cref="NowLayoutStore"/>) and the Actions page's
/// (<see cref="ActionLayoutStore"/>) layouts are. Which one a screen wears is
/// that browser's choice. A tablet cannot write here (LanGuard refuses every
/// write from the network but a paired tablet's press), so what it saves is
/// kept in its own browser.
/// <para>
/// The module ids are not checked against a list: the page ignores one it
/// does not draw, and a module added in a later version then needs no change
/// here. They are held to a plain id's shape so a bad post cannot store
/// anything else.
/// </para>
/// </remarks>
public sealed class DisplayLayoutStore
{
    /// <summary>The situations the display tells apart: the MFD's three flight views and on foot.</summary>
    public static readonly string[] Situations = ["cruise", "fight", "landing", "foot"];

    public const int MaxLayouts = 24;
    public const int MaxModules = 32;
    public const int MaxName = 40;
    private const int MaxId = 32;

    private readonly string _path;
    private readonly Lock _gate = new();
    private IReadOnlyList<DisplayLayout> _layouts = [];

    public DisplayLayoutStore(string? directory = null)
    {
        _path = Path.Combine(directory ?? AppPaths.Root, "display-layouts.json");
        _layouts = Load();
    }

    public IReadOnlyList<DisplayLayout> Layouts
    {
        get { lock (_gate) return _layouts; }
    }

    /// <summary>Replaces the saved layouts with these, tidied, and answers with what was kept.</summary>
    public IReadOnlyList<DisplayLayout> Save(IEnumerable<DisplayLayout?>? layouts)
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
                // Kept for this run, as the Now and Actions layouts are.
            }
        }
        return kept;
    }

    /// <summary>
    /// What is worth keeping: a name, the known situations, and module ids that
    /// are plain lower-case ids, each once. The first of two layouts with one
    /// name wins, since the page sends the one being saved first. An empty set
    /// is kept: it is a pilot who unticked everything for that situation.
    /// </summary>
    public static IReadOnlyList<DisplayLayout> Tidy(IEnumerable<DisplayLayout?>? layouts)
    {
        var kept = new List<DisplayLayout>();
        var names = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var layout in layouts ?? [])
        {
            if (layout is null) continue;
            var name = (layout.Name ?? "").Trim();
            if (name.Length == 0 || name.Any(char.IsControl)) continue;
            if (name.Length > MaxName) name = name[..MaxName].TrimEnd();
            if (!names.Add(name)) continue;

            var situations = new Dictionary<string, IReadOnlyList<string>>(StringComparer.Ordinal);
            foreach (var (situation, modules) in layout.Situations ?? new Dictionary<string, IReadOnlyList<string>>())
            {
                if (!Situations.Contains(situation) || modules is null) continue;
                situations[situation] = modules.Where(IsId).Distinct(StringComparer.Ordinal).Take(MaxModules).ToList();
            }
            kept.Add(new DisplayLayout(name, situations));
            if (kept.Count == MaxLayouts) break;
        }
        return kept;
    }

    private static bool IsId(string? id) =>
        !string.IsNullOrEmpty(id) && id.Length <= MaxId && char.IsAsciiLetterLower(id[0])
        && id.All(c => char.IsAsciiLetterLower(c) || char.IsAsciiDigit(c) || c == '-');

    private IReadOnlyList<DisplayLayout> Load()
    {
        try
        {
            if (!File.Exists(_path)) return [];
            return Tidy(JsonSerializer.Deserialize<List<DisplayLayout>>(File.ReadAllText(_path)));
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
