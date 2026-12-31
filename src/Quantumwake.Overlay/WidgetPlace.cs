namespace Quantumwake.Overlay;

/// <summary>A rectangle in the desktop's own pixels.</summary>
internal readonly record struct PixelRect(int X, int Y, int Width, int Height)
{
    public int Right => X + Width;
    public int Bottom => Y + Height;

    public bool Contains(int x, int y) => x >= X && y >= Y && x < Right && y < Bottom;

    public bool Overlaps(PixelRect other) =>
        X < other.Right && other.X < Right && Y < other.Bottom && other.Y < Bottom;
}

/// <summary>A monitor: all of it, the part the taskbar leaves, and its scale (1 is 100%).</summary>
internal sealed record WidgetScreen(string Id, PixelRect Bounds, PixelRect Work, bool Primary, double Scale)
{
    public MfdMonitor AsMonitor() => new(Id, Bounds.X, Bounds.Y, Bounds.Width, Bounds.Height, Primary);
}

/// <summary>
/// Where a widget's window goes: back on its monitor, off a monitor that is
/// gone, into a free spot, and against its neighbours' edges.
/// </summary>
/// <remarks>
/// Pixels throughout, never WPF's units: WPF's are the main monitor's scale
/// applied to every monitor, so a place kept in them moves when the scale of a
/// monitor the window is not even on is changed. The MFD frames learned that
/// first (<see cref="MfdLayout"/>), and finding a monitor again after Windows
/// renumbers it is that code, not a copy.
/// </remarks>
internal static class WidgetPlace
{
    /// <summary>
    /// The place a saved window should have on the monitors there are now, and
    /// whether that is not where it was saved.
    /// </summary>
    /// <remarks>
    /// The other way round from the MFD frames, which stay off when their
    /// monitor is gone: a frame belongs behind a bezel and nowhere else, where
    /// a widget is a small window the pilot can drag, and one that is on but
    /// nowhere to be seen reads as broken. The saved place is kept, so the
    /// widget goes back when the monitor does.
    /// </remarks>
    public static (PixelRect Rect, bool Displaced) Resolve(WidgetWindow window, IReadOnlyList<WidgetScreen> screens)
    {
        var widget = DisplayWidgets.Find(window.Widget) ?? DisplayWidgets.All[0];
        if (window.Monitor.Length == 0)
        {
            var main = MainOf(screens);
            var size = Sized(widget, main);
            return (new(main.Work.X + (main.Work.Width - size.Width) / 2, main.Work.Y + (main.Work.Height - size.Height) / 2,
                size.Width, size.Height), false);
        }

        var found = MfdLayout.Locate(
            new MfdPanel { Monitor = window.Monitor, MonitorWidth = window.MonitorWidth, MonitorHeight = window.MonitorHeight },
            [.. screens.Select(s => s.AsMonitor())]);
        var screen = screens.FirstOrDefault(s => s.Id == found?.Id);
        var on = screen ?? screens.FirstOrDefault(s => s.Id == window.Monitor) ?? MainOf(screens);

        // The same size to the eye: a monitor's scale changed since, or
        // another monitor's, makes the same widget a different count of pixels.
        var scale = window.Scale > 0 ? on.Scale / window.Scale : 1;
        var rect = new PixelRect(on.Bounds.X + window.X, on.Bounds.Y + window.Y,
            (int)Math.Round(window.Width * scale), (int)Math.Round(window.Height * scale));
        if (screen is null) return (Within(rect, on.Work), true);

        // Left as it was even where it hangs over an edge or spans two
        // monitors, which is a thing pilots do on purpose - but not where its
        // top, the part that is dragged, is out of reach.
        return Reachable(rect, screens) ? (rect, false) : (Within(rect, screen.Work), true);
    }

    /// <summary>The window as it is saved: on the monitor holding its middle, and from that monitor's corner.</summary>
    public static WidgetWindow Store(WidgetWindow window, PixelRect rect, IReadOnlyList<WidgetScreen> screens)
    {
        var on = On(rect, screens);
        return window with
        {
            Monitor = on.Id, MonitorWidth = on.Bounds.Width, MonitorHeight = on.Bounds.Height, Scale = on.Scale,
            X = rect.X - on.Bounds.X, Y = rect.Y - on.Bounds.Y, Width = rect.Width, Height = rect.Height
        };
    }

    /// <summary>The monitor holding a window's middle, or the nearest one when none does.</summary>
    public static WidgetScreen On(PixelRect rect, IReadOnlyList<WidgetScreen> screens)
    {
        int x = rect.X + rect.Width / 2, y = rect.Y + rect.Height / 2;
        return screens.MinBy(s =>
        {
            long dx = Math.Max(0, Math.Max(s.Bounds.X - x, x - (s.Bounds.Right - 1)));
            long dy = Math.Max(0, Math.Max(s.Bounds.Y - y, y - (s.Bounds.Bottom - 1)));
            return dx * dx + dy * dy;
        })!;
    }

    /// <summary>
    /// A free spot for a new window: tried from the top left against the edges
    /// of what is already there, so widgets added one after another come out
    /// as a tidy cluster. Stepped down from the corner when nothing is free.
    /// </summary>
    public static PixelRect Free(DisplayWidget widget, WidgetScreen screen, IReadOnlyList<PixelRect> taken)
    {
        var size = Sized(widget, screen);
        var area = screen.Work;
        int[] xs = [area.X, .. taken.Select(t => t.Right)];
        int[] ys = [area.Y, .. taken.Select(t => t.Bottom), .. taken.Select(t => t.Y)];
        foreach (var y in ys.Order())
            foreach (var x in xs.Order())
            {
                var spot = size with { X = x, Y = y };
                if (x >= area.X && y >= area.Y && spot.Right <= area.Right && spot.Bottom <= area.Bottom
                    && !taken.Any(spot.Overlaps)) return spot;
            }
        var step = 32 * (taken.Count % 10 + 1);
        return Within(size with { X = area.X + step, Y = area.Y + step }, area);
    }

    /// <summary>Moved, and shrunk only if it has to be, until all of it is inside.</summary>
    public static PixelRect Within(PixelRect rect, PixelRect area)
    {
        int width = Math.Min(rect.Width, area.Width), height = Math.Min(rect.Height, area.Height);
        return new(Math.Clamp(rect.X, area.X, area.Right - width), Math.Clamp(rect.Y, area.Y, area.Bottom - height), width, height);
    }

    /// <summary>Which screen, and which part of it, in words: the tray tells ten windows apart by this.</summary>
    public static string Hint(PixelRect rect, IReadOnlyList<WidgetScreen> screens)
    {
        var on = On(rect, screens);
        static int Third(int middle, int start, int length) => Math.Clamp((middle - start) * 3 / Math.Max(1, length), 0, 2);
        var row = Third(rect.Y + rect.Height / 2, on.Bounds.Y, on.Bounds.Height);
        var column = Third(rect.X + rect.Width / 2, on.Bounds.X, on.Bounds.Width);
        var part = (row, column) switch
        {
            (1, 1) => "middle",
            (1, _) => column == 0 ? "left" : "right",
            (_, 1) => row == 0 ? "top" : "bottom",
            _ => (row == 0 ? "top " : "bottom ") + (column == 0 ? "left" : "right")
        };
        return screens.Count == 1 ? part : $"screen {Number(on, screens)}, {part}";
    }

    /// <summary>
    /// A screen's number counted from the left. Not Windows' own, which is in
    /// a name it hands out afresh: on the desk this was written on, the main
    /// monitor was DISPLAY1 one month and DISPLAY3 the next.
    /// </summary>
    public static int Number(WidgetScreen screen, IReadOnlyList<WidgetScreen> screens) =>
        screens.OrderBy(s => s.Bounds.X).ThenBy(s => s.Bounds.Y).TakeWhile(s => s.Id != screen.Id).Count() + 1;

    /// <summary>
    /// A dragged window, pulled onto the nearest edge within reach: a
    /// neighbour's, or the edge of the monitor's work area.
    /// </summary>
    public static PixelRect SnapMove(PixelRect rect, IReadOnlyList<PixelRect> others, IReadOnlyList<PixelRect> areas, int reach)
    {
        var near = Near(rect, others, reach);
        var x = Pull([rect.X, rect.Right], near.SelectMany(o => new[] { o.X, o.Right }).Concat(Sides(rect, areas, false)), reach);
        var y = Pull([rect.Y, rect.Bottom], near.SelectMany(o => new[] { o.Y, o.Bottom }).Concat(Sides(rect, areas, true)), reach);
        return rect with { X = rect.X + x, Y = rect.Y + y };
    }

    /// <summary>A window being sized: only the edges in the pilot's hand move, and never under the smallest size.</summary>
    public static PixelRect SnapSize(PixelRect rect, bool left, bool top, bool right, bool bottom,
        IReadOnlyList<PixelRect> others, IReadOnlyList<PixelRect> areas, int reach, int minWidth, int minHeight)
    {
        var near = Near(rect, others, reach);
        int[] xs = [.. near.SelectMany(o => new[] { o.X, o.Right }), .. Sides(rect, areas, false)];
        int[] ys = [.. near.SelectMany(o => new[] { o.Y, o.Bottom }), .. Sides(rect, areas, true)];
        int l = rect.X, t = rect.Y, r = rect.Right, b = rect.Bottom;
        if (left) l = Math.Min(l + Pull([l], xs, reach), r - minWidth);
        if (right) r = Math.Max(r + Pull([r], xs, reach), l + minWidth);
        if (top) t = Math.Min(t + Pull([t], ys, reach), b - minHeight);
        if (bottom) b = Math.Max(b + Pull([b], ys, reach), t + minHeight);
        return new(l, t, r - l, b - t);
    }

    /// <summary>
    /// A size in a widget's own proportions: the larger of the two it could
    /// mean, so dragging either edge out grows it, or the smaller where it
    /// must stay within the room given.
    /// </summary>
    public static PixelRect Kept(PixelRect rect, double? aspect, bool within = false)
    {
        if (aspect is not { } a) return rect;
        var byHeight = (int)Math.Round(rect.Height * a);
        var width = within ? Math.Min(rect.Width, byHeight) : Math.Max(rect.Width, byHeight);
        return rect with { Width = width, Height = (int)Math.Round(width / a) };
    }

    /// <summary>
    /// Neighbours touching or nearly so. A window the width of the desk away
    /// lines up with nothing the pilot is looking at, and catching on its edge
    /// feels like the mouse sticking.
    /// </summary>
    private static PixelRect[] Near(PixelRect rect, IReadOnlyList<PixelRect> others, int reach)
    {
        var grown = new PixelRect(rect.X - reach, rect.Y - reach, rect.Width + 2 * reach, rect.Height + 2 * reach);
        return [.. others.Where(grown.Overlaps)];
    }

    private static IEnumerable<int> Sides(PixelRect rect, IReadOnlyList<PixelRect> areas, bool vertical) =>
        areas.Where(rect.Overlaps).SelectMany(a => vertical ? new[] { a.Y, a.Bottom } : [a.X, a.Right]);

    private static int Pull(int[] edges, IEnumerable<int> onto, int reach)
    {
        int? best = null;
        foreach (var target in onto)
            foreach (var edge in edges)
            {
                var by = target - edge;
                if (Math.Abs(by) <= reach && (best is not { } b || Math.Abs(by) < Math.Abs(b))) best = by;
            }
        return best ?? 0;
    }

    private static bool Reachable(PixelRect rect, IReadOnlyList<WidgetScreen> screens)
    {
        int width = Math.Min(80, rect.Width), height = Math.Min(20, rect.Height);
        return screens.Any(s =>
            Math.Min(rect.Right, s.Bounds.Right) - Math.Max(rect.X, s.Bounds.X) >= width
            && Math.Min(rect.Y + height, s.Bounds.Bottom) - Math.Max(rect.Y, s.Bounds.Y) >= height / 2);
    }

    private static PixelRect Sized(DisplayWidget widget, WidgetScreen screen) => new(0, 0,
        Math.Min((int)Math.Round(widget.Width * screen.Scale), screen.Work.Width),
        Math.Min((int)Math.Round(widget.Height * screen.Scale), screen.Work.Height));

    private static WidgetScreen MainOf(IReadOnlyList<WidgetScreen> screens) => screens.FirstOrDefault(s => s.Primary) ?? screens[0];
}
