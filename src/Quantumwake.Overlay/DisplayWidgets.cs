namespace Quantumwake.Overlay;

/// <summary>One thing the cockpit display can draw in a window of its own, and the window it fits.</summary>
/// <param name="Id">What the page is asked for: <c>/display.html?widget=</c><c>Id</c>.</param>
/// <param name="Width">Default width in CSS pixels, so in pixels on a monitor at 100% scale.</param>
/// <param name="MinWidth">
/// The least it can be sized to, the page's own figure for it. Under that the page has no room for its own figures, and a
/// window sized down to a sliver by a slipped mouse is one the pilot cannot
/// find again.
/// </param>
/// <param name="Aspect">Width over height it is kept to while sized, for one drawn in a square; null for one that fits any shape.</param>
internal sealed record DisplayWidget(string Id, string Name, int Width, int Height, int MinWidth, int MinHeight, double? Aspect = null);

/// <summary>
/// The cockpit display's widgets, as the shell knows them.
/// </summary>
/// <remarks>
/// The page's own list is <c>WIDGETS</c> in <c>web/display-core.js</c>, and it
/// decides what each one draws; this is a copy because a window needs its name
/// and its size before the page has loaded. One table, ids and sizes as plain
/// literals, so a test can read the page's and hold the two together.
/// </remarks>
internal static class DisplayWidgets
{
    /// <summary>The display as it was when it was one window: every module, laid out by the window's shape.</summary>
    public const string Full = "full";

    public static readonly DisplayWidget[] All =
    [
        // The size that window could always be dragged down to; somebody has it there.
        new(Full, "One big cockpit", 1280, 720, 320, 180),
        new("head", "Headline", 520, 120, 200, 60),
        new("contract", "Tracked contract", 420, 140, 200, 70),
        new("flight", "Flight", 300, 260, 110, 60),
        new("quantum", "Quantum travel", 420, 180, 200, 86),
        new("picture", "Ship and shields", 360, 360, 140, 140, 1),
        new("protection", "Protection", 300, 260, 130, 60),
        new("body", "Vitals", 300, 260, 150, 60),
        new("suit", "Suit", 300, 100, 140, 50),
        new("gauges", "Gauges", 520, 160, 120, 80),
        new("alerts", "Warning lights", 360, 104, 130, 44),
        new("target", "Target", 320, 220, 160, 80),
        new("guns", "Guns", 300, 190, 150, 80),
        new("power", "Power", 300, 220, 150, 80),
        new("map", "3D map", 480, 480, 220, 200),
    ];

    /// <summary>
    /// A window of several widgets, arranged by the pilot (<see cref="PanelCells"/>).
    /// Not in the table: it is no reading, and everything that lists the
    /// widgets would have to leave it out again.
    /// </summary>
    public static readonly DisplayWidget Panel = new("panel", "Panel", 960, 540, 160, 60);

    public static DisplayWidget? Find(string? id) => id == Panel.Id ? Panel : All.FirstOrDefault(w => w.Id == id);

    /// <summary>
    /// What a window is called in the tray, on its handle and on the page: a
    /// panel by what was put in it first, or ten would have one name. Keys are
    /// counted, not named: which command a key is, only the page knows.
    /// </summary>
    public static string NameOf(WidgetWindow window) => window.Cells switch
    {
        null => Find(window.Widget)?.Name ?? "",
        { Count: 0 } => "Empty window",
        var cells when cells.Select(c => Find(c.Widget)?.Name).FirstOrDefault(n => n is not null) is { } first => first + (cells.Count == 1 ? "" : $" and {cells.Count - 1} more"),
        var cells when cells.Count(c => PanelCells.IsKey(c.Widget)) is > 0 and var keys => (keys == 1 ? "1 key" : $"{keys} keys") + (keys == cells.Count ? "" : $" and {cells.Count - keys} more"),
        _ => "Something newer"
    };
}
