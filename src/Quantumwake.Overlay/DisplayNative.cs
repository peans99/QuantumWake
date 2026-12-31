using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Quantumwake.Overlay;

/// <summary>
/// The Win32 the widget windows need: places in real pixels, and showing or
/// hiding a window without telling WPF or the game.
/// </summary>
/// <remarks>
/// The process is system-DPI aware, so asked plainly Windows answers in the
/// main monitor's units on every monitor. The calls marked
/// <c>physical</c> ask as a per-monitor aware thread for the length of the
/// call, as <see cref="MfdWindow.Place"/> does, and get the pixels there are.
/// </remarks>
internal static class DisplayNative
{
    private static readonly IntPtr PerMonitorV2 = new(-4);
    private static readonly IntPtr HwndTopmost = new(-1);
    private const uint SwpNoActivate = 0x10;

    public static IntPtr Handle(Window window) => new WindowInteropHelper(window).Handle;

    private static T Physical<T>(Func<T> ask)
    {
        var previous = SetThreadDpiAwarenessContext(PerMonitorV2);
        try { return ask(); }
        finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
    }

    /// <summary>
    /// Puts a window somewhere, on top of the others and without the focus.
    /// Asked twice, because the first can carry it onto a monitor of another
    /// scale, and a window crossing over is handed a new size on the way.
    /// </summary>
    public static void Place(Window window, PixelRect rect)
    {
        var handle = Handle(window);
        if (handle == IntPtr.Zero) return;
        Physical(() =>
        {
            SetWindowPos(handle, HwndTopmost, rect.X, rect.Y, rect.Width, rect.Height, SwpNoActivate);
            if (GetWindowRect(handle, out var now) && now.AsPixels() != rect)
                SetWindowPos(handle, HwndTopmost, rect.X, rect.Y, rect.Width, rect.Height, SwpNoActivate);
            return true;
        });
    }

    /// <param name="physical">False for a window's own units, which is what its move and size messages are in.</param>
    public static PixelRect? Rect(Window window, bool physical = true)
    {
        var handle = Handle(window);
        if (handle == IntPtr.Zero) return null;
        PixelRect? Ask() => GetWindowRect(handle, out var rect) ? rect.AsPixels() : null;
        return physical ? Physical(Ask) : Ask();
    }

    /// <summary>
    /// How far the edges that can be seen are inside a window's rectangle: a
    /// window with a title bar has some seven invisible pixels of border to
    /// each side, and snapped by those it would stop short of its neighbour.
    /// </summary>
    public static (int Left, int Top, int Right, int Bottom) Unseen(Window window)
    {
        if (Rect(window) is not { } rect || DwmGetWindowAttribute(Handle(window), 9, out var seen, Marshal.SizeOf<NativeRect>()) != 0) return default;
        var unseen = (Left: seen.Left - rect.X, Top: seen.Top - rect.Y, Right: rect.Right - seen.Right, Bottom: rect.Bottom - seen.Bottom);
        // Something else entirely, such as a window the desktop has not drawn yet.
        return unseen is { Left: >= 0 and < 30, Top: >= 0 and < 30, Right: >= 0 and < 30, Bottom: >= 0 and < 30 } ? unseen : default;
    }

    public static (int X, int Y) Cursor(bool physical = true)
    {
        static (int, int) Ask() => GetCursorPos(out var p) ? (p.X, p.Y) : (int.MinValue / 2, int.MinValue / 2);
        return physical ? Physical(Ask) : Ask();
    }

    /// <summary>Every monitor, its work area and its scale.</summary>
    public static WidgetScreen[] Screens(bool physical = true)
    {
        static WidgetScreen[] Ask()
        {
            var screens = new List<WidgetScreen>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, (IntPtr monitor, IntPtr _, IntPtr _, IntPtr _) =>
            {
                var info = new MonitorInfo { Size = Marshal.SizeOf<MonitorInfo>() };
                if (!GetMonitorInfo(monitor, ref info)) return true;
                var scale = GetDpiForMonitor(monitor, 0, out var dpi, out _) == 0 && dpi > 0 ? dpi / 96.0 : 1;
                screens.Add(new(info.Name, info.Bounds.AsPixels(), info.Work.AsPixels(), (info.Flags & 1) != 0, scale));
                return true;
            }, IntPtr.Zero);
            return [.. screens];
        }
        return physical ? Physical(Ask) : Ask();
    }

    public static bool AltHeld => GetAsyncKeyState(0x12) < 0;

    /// <summary>
    /// Takes a window off the screen, or puts it back, with neither WPF nor
    /// the page hearing of it.
    /// </summary>
    /// <remarks>
    /// WPF's own Hide is passed on to WebView2, the page becomes
    /// <c>document.hidden</c> and stops reading the telemetry - which is right
    /// for a display put away and wrong for one waiting for something to
    /// show, since the page is what has to say that it has. Put back with
    /// SW_SHOWNA: where it was, and the game keeps the focus.
    /// </remarks>
    public static void ShowQuietly(Window window, bool shown)
    {
        var handle = Handle(window);
        if (handle != IntPtr.Zero) ShowWindow(handle, shown ? 8 : 0);
    }

    public static bool IsOnScreen(Window window) => Handle(window) is var handle && handle != IntPtr.Zero && IsWindowVisible(handle);

    private delegate IntPtr SubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam, nuint id, IntPtr data);

    /// <summary>Kept, or the runtime would collect what Windows is still calling.</summary>
    private static readonly SubclassProc KeepLayered = (hwnd, msg, wParam, lParam, _, _) =>
    {
        const uint styleChanging = 0x007C;
        const int exStyle = -20, transparent = 0x20, layered = 0x80000;
        var answer = DefSubclassProc(hwnd, msg, wParam, lParam);
        if (msg != styleChanging || wParam.ToInt64() != exStyle || lParam == IntPtr.Zero) return answer;
        // STYLESTRUCT: the old styles, then the new.
        var wanted = Marshal.ReadInt32(lParam, 4);
        if ((wanted & transparent) != 0) Marshal.WriteInt32(lParam, 4, wanted | layered);
        return answer;
    };

    /// <summary>
    /// Makes a pinned solid window one that clicks really go through: a widget,
    /// the overlay and an MFD frame, which is always so.
    /// </summary>
    /// <remarks>
    /// Windows passes the mouse through a window only when it is transparent
    /// to it <i>and</i> layered, and WPF takes the layered bit out of every
    /// style change of a window it does not draw with per-pixel alpha itself:
    /// it answers WM_STYLECHANGING, after any hook of ours. So up to 1.4.84 a
    /// pinned opaque display had neither its opacity nor its click-through -
    /// the window under the mouse was still the page (WindowFromPoint,
    /// 2026-12-31). This answers after WPF, and only while the window is
    /// click-through: unpinned it is the plain window it was. A window that
    /// has just become layered is not drawn until it is given an alpha, so
    /// <see cref="NativeWindowStyles.SetWindowAlpha"/> goes after the
    /// click-through, never before.
    /// </remarks>
    public static void LayeredWhilePinned(Window window)
    {
        var handle = Handle(window);
        if (handle != IntPtr.Zero) SetWindowSubclass(handle, KeepLayered, 1, IntPtr.Zero);
    }

    [DllImport("comctl32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowSubclass(IntPtr hwnd, SubclassProc proc, nuint id, IntPtr data);
    [DllImport("comctl32.dll")]
    private static extern IntPtr DefSubclassProc(IntPtr hwnd, uint msg, IntPtr wParam, IntPtr lParam);
    [DllImport("user32.dll")]
    private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out NativePoint point);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(IntPtr hwnd, int command);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(IntPtr hwnd);
    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int key);
    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorEnum each, IntPtr data);
    [DllImport("user32.dll", CharSet = CharSet.Unicode, EntryPoint = "GetMonitorInfoW")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
    [DllImport("dwmapi.dll")]
    private static extern int DwmGetWindowAttribute(IntPtr hwnd, int attribute, out NativeRect rect, int size);
    [DllImport("shcore.dll")]
    private static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);

    private delegate bool MonitorEnum(IntPtr monitor, IntPtr dc, IntPtr rect, IntPtr data);

    [StructLayout(LayoutKind.Sequential)]
    internal struct NativeRect
    {
        public int Left, Top, Right, Bottom;
        public readonly PixelRect AsPixels() => new(Left, Top, Right - Left, Bottom - Top);
        public static NativeRect From(PixelRect r) => new() { Left = r.X, Top = r.Y, Right = r.Right, Bottom = r.Bottom };
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct NativePoint { public int X, Y; }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct MonitorInfo
    {
        public int Size;
        public NativeRect Bounds, Work;
        public int Flags;
        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 32)]
        public string Name;
    }
}
