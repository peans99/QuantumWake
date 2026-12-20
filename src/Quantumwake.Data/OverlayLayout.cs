using Quantumwake.Core;
using System.Text.Json;

namespace Quantumwake.Data;

/// <summary>
/// What the overlay widget shows: which views it offers, which Now cards it
/// carries, and how tightly it draws them.
/// </summary>
/// <param name="Density">"normal", "compact" or "tiny" - a type scale.</param>
/// <param name="HighContrast">Uses brighter type and rules for the in-game widget.</param>
/// <param name="Known">
/// The cards the app offered when this layout was saved. Without it a card
/// added in a later version is simply absent from <paramref name="Cards"/>,
/// which reads as "the user switched it off" - so anyone who had ever touched
/// these settings would silently never see a new card, with no reason to go
/// looking for a switch they did not know existed. Null on layouts written
/// before this was recorded.
/// </param>
/// <param name="TelemetryOffered">
/// Whether the build that saved it offered game telemetry (1.2.117). From
/// 1.2.112 to 1.2.116 a build could leave telemetry out, and then the
/// Instruments card's tick was hidden while the layout still recorded the
/// card as offered: a pilot saving their layout then had it switched off
/// without ever seeing it. A layout saved without telemetry, or before this
/// was recorded, has not really been offered the card.
/// </param>
public sealed record OverlayLayout(
    IReadOnlyList<string> Tabs,
    IReadOnlyList<string> Cards,
    string Density,
    IReadOnlyList<string>? Known = null,
    bool HighContrast = false,
    bool PopTarget = true,
    bool TelemetryOffered = false,
    IReadOnlyList<string>? KnownTabs = null)
{
    /// <summary>Cards that exist only with game telemetry, and so are offered only with it.</summary>
    public static readonly IReadOnlyList<string> TelemetryCards = ["instruments"];

    /// <summary>Views that exist only with game telemetry (1.2.118).</summary>
    public static readonly IReadOnlyList<string> TelemetryTabs = ["telemetry"];

    /// <summary>The views worth having over a game, and the order they sit in.</summary>
    public static readonly IReadOnlyList<string> SelectableTabs =
        ["now", "telemetry", "jobs", "map", "commodities", "market", "loadout", "stash", "logbook", "fleet", "places"];

    /// <summary>The Now page's cards, by their data-card name.</summary>
    public static readonly IReadOnlyList<string> SelectableCards =
        ["console", "contract", "gauges", "tonight", "money", "perf", "location", "briefing", "ship", "session", "handle", "feed", "stats", "party", "respawn", "job", "checklist", "trip", "trade", "refinery", "event", "target", "fracture", "instruments"];

    /// <summary>
    /// The tracked contract and the gauge groups rode with the console until
    /// 1.4.19, so a layout that showed the console showed them: they arrive
    /// on exactly where the console is on, and nowhere else.
    /// </summary>
    public static readonly IReadOnlyList<string> SplitFromConsole = ["contract", "gauges"];

    /// <summary>
    /// The Now page's cards the overlay never showed before 1.4.19 - Tonight
    /// so far, Money tonight, Performance. Offered, but they arrive off, in a
    /// fresh layout as in a saved one: three more cards in everyone's overlay
    /// overnight is the opposite of what it needed. The ship panel is not
    /// offered at all: the widget has no room for it (app.css hides it there
    /// since 1.3.75), and the cockpit display is that panel for a screen of
    /// its own.
    /// </summary>
    public static readonly IReadOnlyList<string> ArriveOff = ["tonight", "money", "perf"];

    public static OverlayLayout Default => new(
        ["now", "telemetry", "map", "commodities", "market", "loadout", "stash"],
        [.. SelectableCards.Where(c => !ArriveOff.Contains(c))],
        "normal",
        [.. SelectableCards],
        false,
        true,
        false,
        [.. SelectableTabs]);
}

/// <summary>
/// Stores the overlay's layout where both halves of the app can see it.
/// </summary>
/// <remarks>
/// It has to be server-side rather than in browser storage: the overlay runs
/// in its own WebView2 profile, so a choice made in the user's browser would
/// never reach the widget it was made for.
/// </remarks>
public sealed class OverlayLayoutStore
{
    /// <summary>
    /// The cards the app offered before it began recording the offer. A layout
    /// file with no <see cref="OverlayLayout.Known"/> list was written by a
    /// build showing exactly these, so anything outside them is genuinely new.
    /// </summary>
    private static readonly IReadOnlyList<string> CardsBeforeKnownWasRecorded =
        ["location", "ship", "session", "handle", "feed", "stats", "respawn", "job", "trade"];

    /// <summary>
    /// The views offered before <see cref="OverlayLayout.KnownTabs"/> was
    /// recorded (1.2.118): the Telemetry view is the first tab added since,
    /// and without the list it would arrive switched off, like a card did.
    /// </summary>
    private static readonly IReadOnlyList<string> TabsBeforeKnownWasRecorded =
        ["now", "jobs", "map", "commodities", "market", "loadout", "stash", "logbook", "fleet", "places"];

    private readonly string _path;
    private readonly Lock _gate = new();

    private OverlayLayout _layout = OverlayLayout.Default;

    public OverlayLayoutStore(string? directory = null)
    {
        var folder = directory ?? AppPaths.Root;

        _path = Path.Combine(folder, "overlay-layout.json");

        try
        {
            if (File.Exists(_path))
                _layout = WithNewCards(
                    JsonSerializer.Deserialize<OverlayLayout>(File.ReadAllText(_path))
                        ?? OverlayLayout.Default);
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            _layout = OverlayLayout.Default;
        }
    }

    public OverlayLayout Current
    {
        get { lock (_gate) return _layout; }
    }

    /// <summary>
    /// Switches on cards that did not exist when this layout was saved.
    /// </summary>
    /// <remarks>
    /// Only cards the saved layout never had the chance to refuse are added,
    /// so switching one off still sticks - which is why a file with no
    /// <see cref="OverlayLayout.Known"/> list falls back to
    /// <see cref="CardsBeforeKnownWasRecorded"/> rather than to its own
    /// selection. Reading the selection as the offer would switch back on
    /// every card the user had ever turned off.
    /// </remarks>
    private static OverlayLayout WithNewCards(OverlayLayout saved)
    {
        var offered = (saved.Known ?? CardsBeforeKnownWasRecorded).ToHashSet(StringComparer.Ordinal);
        var offeredTabs = (saved.KnownTabs ?? TabsBeforeKnownWasRecorded).ToHashSet(StringComparer.Ordinal);
        if (!saved.TelemetryOffered)
        {
            offered.ExceptWith(OverlayLayout.TelemetryCards);
            offeredTabs.ExceptWith(OverlayLayout.TelemetryTabs);
        }
        var added = OverlayLayout.SelectableCards.Where(c => !offered.Contains(c)).ToList();
        var addedTabs = OverlayLayout.SelectableTabs.Where(t => !offeredTabs.Contains(t)).ToList();

        if (added.Count == 0 && addedTabs.Count == 0)
            return saved;

        var console = saved.Cards.Contains("console");
        var wanted = saved.Cards.Concat(added.Where(c => !OverlayLayout.ArriveOff.Contains(c)
                && (!OverlayLayout.SplitFromConsole.Contains(c) || console)))
            .ToHashSet(StringComparer.Ordinal);
        var wantedTabs = saved.Tabs.Concat(addedTabs).ToHashSet(StringComparer.Ordinal);

        return saved with
        {
            Tabs = [.. OverlayLayout.SelectableTabs.Where(wantedTabs.Contains)],
            Cards = [.. OverlayLayout.SelectableCards.Where(wanted.Contains)],
            Known = [.. OverlayLayout.SelectableCards],
            KnownTabs = [.. OverlayLayout.SelectableTabs],
        };
    }

    /// <summary>
    /// Bumped when someone asks a running widget to reload itself. The overlay
    /// polls this alongside the layout, so anything a page load would pick up -
    /// a newly enabled dataset, a fresh build - can be pushed without hunting
    /// for the window. In memory only: a server restart is itself a change
    /// worth reloading for.
    /// </summary>
    public long ReloadToken { get; private set; }

    public long RequestReload()
    {
        lock (_gate)
            return ++ReloadToken;
    }

    /// <summary>
    /// Saves a layout, keeping only names the app knows and never leaving the
    /// widget with no tabs at all - an overlay you cannot navigate is worse
    /// than one showing too much.
    /// </summary>
    public OverlayLayout Save(OverlayLayout layout)
    {
        var tabs = layout.Tabs
            .Where(OverlayLayout.SelectableTabs.Contains)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        if (tabs.Count == 0)
            tabs = ["now"];

        var cards = layout.Cards
            .Where(OverlayLayout.SelectableCards.Contains)
            .Distinct(StringComparer.Ordinal)
            .ToList();

        var density = layout.Density is "compact" or "tiny" ? layout.Density : "normal";
        var cleaned = new OverlayLayout(
            tabs, cards, density, [.. OverlayLayout.SelectableCards], layout.HighContrast, layout.PopTarget,
            Quantumwake.Core.Telemetry.TelemetryFeature.Available, [.. OverlayLayout.SelectableTabs]);

        lock (_gate)
        {
            _layout = cleaned;
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(cleaned));
        }

        return cleaned;
    }
}
