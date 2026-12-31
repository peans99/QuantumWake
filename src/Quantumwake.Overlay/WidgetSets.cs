namespace Quantumwake.Overlay;

/// <summary>One widget's place in a drawn-up arrangement, in the arrangement's own units (CSS pixels at 100%).</summary>
internal sealed record WidgetPiece(string Widget, int X, int Y, int Width, int Height);

/// <summary>Widgets drawn up side by side in a box, to be laid on a monitor whole.</summary>
internal sealed record WidgetArrangement(int Width, int Height, WidgetPiece[] Pieces);

/// <summary>A ready-made layout: what is in it, how it is set, and where on a monitor it goes.</summary>
/// <param name="Grow">How far past its drawn size it may be made on a large monitor.</param>
/// <param name="Bottom">Its cluster stands on the bottom of the monitor rather than in the middle.</param>
/// <param name="Spread">Each widget keeps its distance from the nearest side of the monitor, the middle left free.</param>
/// <param name="OverGame">For the monitor the game is on; the others go on a second one when there is one.</param>
internal sealed record WidgetStarter(
    string Id, string Name, string About, WidgetArrangement Arrangement, double Grow = 1, bool Bottom = false,
    bool Spread = false, bool OverGame = false, bool SeeThrough = false, int Opacity = 100, bool Pinned = false, bool OnlyWhenActive = false);

/// <summary>
/// Every arrangement of widgets the app makes by itself: the ready-made
/// layouts, and the one big cockpit broken apart into separate widgets.
/// </summary>
/// <remarks>
/// Drawn in one unit and fitted as a whole, never widget by widget: edges that
/// touch in the drawing are the same number, so they still touch, and still do
/// not overlap, at any scale and after rounding.
/// </remarks>
internal static class WidgetSets
{
    /*
     * The ship and shields opens still wherever the app puts it. Its streaks
     * and engine glow are some 26% of a core for as long as the ship flies,
     * against 1% still (docs/plan-display.md, stage 7), and nobody who pressed
     * one button for a set of widgets asked for that. The switch is on the
     * window, in the tray and on the Cockpit page.
     */
    private const string Moving = "picture";

    public static readonly WidgetStarter[] Starters =
    [
        new("deck", "Flight deck", "Speed, the ship and its shields, protection, gauges and warning lights in one tidy cluster.",
            new(960, 520,
            [
                new("flight", 0, 0, 300, 360), new("picture", 300, 0, 360, 360), new("protection", 660, 0, 300, 360),
                new("gauges", 0, 360, 600, 160), new("alerts", 600, 360, 360, 160)
            ]), Bottom: true),
        new("navigation", "Navigation", "The 3D map beside where you are, the jump and the contract you are tracking.",
            new(900, 480,
            [
                new("map", 0, 0, 480, 480), new("head", 480, 0, 420, 120), new("quantum", 480, 120, 420, 180), new("contract", 480, 300, 420, 180)
            ])),
        // Along the edges, since the middle of the screen is where the flying
        // is. No ship: it is the one widget that costs something to have over
        // a running game.
        new("game", "Over the game", "Small, see-through and pinned along the edges of the game, each there only while it has something to say.",
            new(1200, 470,
            [
                new("contract", 24, 24, 360, 120), new("quantum", 420, 24, 360, 155), new("alerts", 816, 24, 360, 104),
                new("flight", 936, 218, 240, 228)
            ]), Spread: true, OverGame: true, SeeThrough: true, Opacity: 90, Pinned: true, OnlyWhenActive: true),
        new("second", "Second screen", "The larger set, solid, filling a monitor of its own.",
            new(1600, 900,
            [
                new("head", 0, 0, 1000, 136), new("contract", 1000, 0, 600, 136),
                new("flight", 0, 136, 380, 300), new("protection", 0, 436, 380, 256), new("picture", 380, 136, 556, 556), new("map", 936, 136, 664, 556),
                new("gauges", 0, 692, 640, 208), new("quantum", 640, 692, 520, 208), new("alerts", 1160, 692, 440, 208)
            ]), Grow: 2)
    ];

    public static WidgetStarter? Starter(string? id) => Starters.FirstOrDefault(s => s.Id == id);

    /// <summary>
    /// The one big cockpit taken apart, each piece about where the whole
    /// display draws it: headline on top with the contract at its right, speed
    /// left, the ship in the middle, protection right, gauges under and the
    /// warning lights at the foot. The jump has the place under the speed that
    /// the whole display gives it.
    /// </summary>
    /// <remarks>
    /// Three, because the big window is laid out by its shape too
    /// (<c>QwDisplay.shape</c>): a wide one, a square or tall one, a strip.
    /// </remarks>
    private static readonly WidgetArrangement[] Apart =
    [
        new(1280, 720,
        [
            new("head", 0, 0, 760, 108), new("contract", 760, 0, 520, 108),
            new("flight", 0, 108, 430, 260), new("quantum", 0, 368, 430, 160), new("picture", 430, 108, 420, 420), new("protection", 850, 108, 430, 420),
            new("gauges", 0, 528, 1280, 124), new("alerts", 0, 652, 1280, 68)
        ]),
        new(600, 900,
        [
            new("head", 0, 0, 600, 100), new("contract", 0, 100, 600, 100),
            new("picture", 0, 200, 340, 340), new("flight", 340, 200, 260, 170), new("protection", 340, 370, 260, 170),
            new("quantum", 0, 540, 600, 150), new("gauges", 0, 690, 600, 130), new("alerts", 0, 820, 600, 80)
        ]),
        new(1920, 480,
        [
            new("head", 0, 0, 720, 110), new("flight", 0, 110, 360, 230), new("quantum", 360, 110, 360, 230), new("alerts", 0, 340, 720, 140),
            new("picture", 720, 0, 480, 480),
            new("contract", 1200, 0, 720, 110), new("protection", 1200, 110, 720, 230), new("gauges", 1200, 340, 720, 140)
        ])
    ];

    /// <summary>
    /// The monitor these are for: the largest that is not the main one, which
    /// has the game on it. Not simply the next: the next may be the small
    /// panel behind the MFD frames.
    /// </summary>
    public static WidgetScreen Second(IReadOnlyList<WidgetScreen> screens) =>
        screens.Where(s => !s.Primary).OrderByDescending(s => (long)s.Work.Width * s.Work.Height).ThenBy(s => s.Bounds.X).FirstOrDefault() ?? screens[0];

    public static WidgetScreen ScreenFor(WidgetStarter starter, IReadOnlyList<WidgetScreen> screens) =>
        starter.OverGame ? screens.FirstOrDefault(s => s.Primary) ?? screens[0] : Second(screens);

    /// <summary>A starter laid on a monitor, in the desktop's pixels: inside its work area, in the drawn sizes where they fit.</summary>
    public static (string Widget, PixelRect Rect)[] Lay(WidgetStarter starter, WidgetScreen screen)
    {
        var (box, area) = (starter.Arrangement, screen.Work);
        var fit = Math.Min(screen.Scale * starter.Grow, Fit(box, area));
        if (!starter.Spread)
        {
            var (width, height) = (box.Width * fit, box.Height * fit);
            return Placed(box, fit, area.X + (area.Width - width) / 2, area.Y + (starter.Bottom ? area.Height - height : (area.Height - height) / 2));
        }
        // The room left over goes between the pieces, never over them: a piece
        // is moved outwards by none, half or all of it, in that order across.
        double Along(double middle, double length, double spare) => middle < length / 3 ? 0 : middle > length * 2 / 3 ? spare : spare / 2;
        double spareX = area.Width - box.Width * fit, spareY = area.Height - box.Height * fit;
        return [.. box.Pieces.Select(p => (p.Widget, Edges(p, fit,
            area.X + Along(p.X + p.Width / 2.0, box.Width, spareX), area.Y + Along(p.Y + p.Height / 2.0, box.Height, spareY))))];
    }

    /// <summary>
    /// The big window broken apart where it stands: the arrangement that
    /// covers most of it, over its middle. Larger than the window only where
    /// the widgets would otherwise be under their smallest size.
    /// </summary>
    public static (string Widget, PixelRect Rect)[] Break(PixelRect big, WidgetScreen screen)
    {
        big = WidgetPlace.Within(big, screen.Work);
        var best = Apart.Where(a => Least(a) * screen.Scale <= Fit(a, screen.Work))
            .OrderByDescending(a => Fit(a, big) * Fit(a, big) * a.Width * a.Height).FirstOrDefault() ?? Apart[0];
        var fit = Math.Min(Math.Max(Fit(best, big), Least(best) * screen.Scale), Fit(best, screen.Work));
        double width = best.Width * fit, height = best.Height * fit;
        return Placed(best, fit,
            Math.Clamp(big.X + (big.Width - width) / 2, screen.Work.X, screen.Work.Right - width),
            Math.Clamp(big.Y + (big.Height - height) / 2, screen.Work.Y, screen.Work.Bottom - height));
    }

    /// <summary>
    /// The one window over what the separate ones cover, on the monitor
    /// holding most of them: two monitors' worth in one window would have the
    /// bezel through the ship.
    /// </summary>
    public static PixelRect Gather(IReadOnlyList<PixelRect> pieces, IReadOnlyList<WidgetScreen> screens)
    {
        if (pieces.Count == 0) return Whole(Second(screens));
        var most = pieces.GroupBy(p => WidgetPlace.On(p, screens)).OrderByDescending(g => g.Sum(p => (long)p.Width * p.Height)).First();
        int x = most.Min(p => p.X), y = most.Min(p => p.Y);
        var full = DisplayWidgets.All[0];
        var over = new PixelRect(x, y,
            Math.Max(most.Max(p => p.Right) - x, (int)(full.MinWidth * most.Key.Scale)),
            Math.Max(most.Max(p => p.Bottom) - y, (int)(full.MinHeight * most.Key.Scale)));
        return WidgetPlace.Within(over, most.Key.Work);
    }

    /// <summary>Where the big window goes when it has never been anywhere: the middle of the monitor, at its own size.</summary>
    public static PixelRect Whole(WidgetScreen screen)
    {
        var full = DisplayWidgets.All[0];
        int width = Math.Min((int)Math.Round(full.Width * screen.Scale), screen.Work.Width), height = Math.Min((int)Math.Round(full.Height * screen.Scale), screen.Work.Height);
        return new(screen.Work.X + (screen.Work.Width - width) / 2, screen.Work.Y + (screen.Work.Height - height) / 2, width, height);
    }

    /// <summary>Whether the app opens this widget without its motion.</summary>
    public static bool Still(string widget) => widget == Moving;

    private static double Fit(WidgetArrangement a, PixelRect area) => Math.Min((double)area.Width / a.Width, (double)area.Height / a.Height);

    /// <summary>The smallest an arrangement can be drawn with every widget at or over its own least size.</summary>
    private static double Least(WidgetArrangement a) => a.Pieces.Max(p =>
    {
        var widget = DisplayWidgets.Find(p.Widget)!;
        return Math.Max((double)widget.MinWidth / p.Width, (double)widget.MinHeight / p.Height);
    });

    private static (string, PixelRect)[] Placed(WidgetArrangement a, double fit, double x, double y) =>
        [.. a.Pieces.Select(p => (p.Widget, Edges(p, fit, x, y)))];

    /// <summary>Edges rounded, not sizes: two pieces sharing an edge round it to the same pixel. Down at the far side, so nothing passes the work area.</summary>
    private static PixelRect Edges(WidgetPiece p, double fit, double x, double y)
    {
        static int At(double v) => (int)Math.Floor(v + 1e-6);
        int left = At(x + p.X * fit), top = At(y + p.Y * fit);
        return new(left, top, At(x + (p.X + p.Width) * fit) - left, At(y + (p.Y + p.Height) * fit) - top);
    }
}
