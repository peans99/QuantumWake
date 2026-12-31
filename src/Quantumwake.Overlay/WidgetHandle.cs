using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using Brushes = System.Windows.Media.Brushes;
using Cursors = System.Windows.Input.Cursors;
using Orientation = System.Windows.Controls.Orientation;
using Color = System.Windows.Media.Color;
using SolidColorBrush = System.Windows.Media.SolidColorBrush;

namespace Quantumwake.Overlay;

/// <summary>
/// What an unpinned widget is moved and sized by: a strip with its name and
/// buttons, and a grip at its corner, there only while the mouse is.
/// </summary>
/// <remarks>
/// <para>
/// Windows of their own, not part of the widget's. An ordinary WebView2 is a
/// child window that draws over anything WPF puts on top of it, so a handle
/// inside the window would have to take a strip away from the page, and on a
/// window 90 pixels high that is a quarter of the readings, with the page laid
/// out again each time it came and went. Beside it, the page never knows.
/// </para>
/// <para>
/// The strip stands on the widget's top edge, outside it, so nothing being
/// read is covered; only a widget against the top of its monitor has it
/// inside. One pair for all the widgets, since there is one mouse.
/// </para>
/// </remarks>
internal sealed class WidgetHandle
{
    private const double StripHeight = 24;
    private const double GripSize = 18;

    /// <summary>Name and three buttons need this much; the narrowest widget is 150.</summary>
    private const double StripMin = 150;
    private const double StripMax = 380;

    private readonly Window _strip;
    private readonly Window _grip;
    private readonly TextBlock _name = new() { FontSize = 12, Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center, TextTrimming = TextTrimming.CharacterEllipsis };
    private readonly TextBlock _build;
    private (int X, int Y) _grabbed;
    private PixelRect _from;
    private bool _sizing;
    private readonly DispatcherTimer _track = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(10) };

    /// <summary>The widget it is on, or null while it is away.</summary>
    public DisplayWindow? On { get; private set; }

    /// <summary>The mouse has hold of the widget.</summary>
    public bool Dragging { get; private set; }

    /// <summary>
    /// Where a drag should put the widget: the rectangle it started from, how
    /// far the mouse has gone, and whether it is being sized.
    /// </summary>
    public Func<DisplayWindow, PixelRect, int, int, bool, PixelRect>? Dragged { get; set; }

    public event Action<DisplayWindow>? SeeThroughAsked;
    public event Action<DisplayWindow>? PinAsked;
    public event Action<DisplayWindow>? CloseAsked;

    public WidgetHandle()
    {
        _track.Tick += (_, _) => Track();
        _name.Foreground = new SolidColorBrush(Color.FromRgb(0x9F, 0xB8, 0xC4));
        _strip = Made("Quantum Wake · Widget handle", StripMin, StripHeight);
        _grip = Made("Quantum Wake · Widget size", GripSize, GripSize);

        var row = new DockPanel { Background = Brushes.Transparent, Cursor = Cursors.SizeAll };
        var buttons = new StackPanel { Orientation = Orientation.Horizontal };
        DockPanel.SetDock(buttons, Dock.Right);
        _build = Button(buttons, "◐", w => SeeThroughAsked?.Invoke(w));
        Button(buttons, "📌", w => PinAsked?.Invoke(w)).ToolTip = DesktopText.T("Pin it: clicks reach the game, and the tray unpins it");
        Button(buttons, "✕", w => CloseAsked?.Invoke(w)).ToolTip = DesktopText.T("Close this widget");
        row.Children.Add(buttons);
        row.Children.Add(_name);
        _strip.Content = Edged(row);
        Drags(row, sizing: false);

        var corner = new System.Windows.Shapes.Polygon
        {
            Points = [new(GripSize - 4, 3), new(GripSize - 4, GripSize - 4), new(3, GripSize - 4)],
            Fill = new SolidColorBrush(Color.FromRgb(0x9F, 0xB8, 0xC4)),
            IsHitTestVisible = false
        };
        var pad = new Grid { Background = Brushes.Transparent, Cursor = Cursors.SizeNWSE };
        pad.Children.Add(corner);
        _grip.Content = Edged(pad);
        Drags(pad, sizing: true);
    }

    private static Window Made(string title, double width, double height)
    {
        var window = new Window
        {
            Title = title, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false,
            ShowActivated = false, Topmost = true, Width = width, Height = height, MinWidth = 0, MinHeight = 0,
            Background = new SolidColorBrush(Color.FromRgb(0x0A, 0x18, 0x20))
        };
        window.SourceInitialized += (_, _) =>
        {
            // Never activated: taking hold of a widget is no reason for the
            // game to lose the keyboard.
            NativeWindowStyles.ApplyOverlayStyles(window);
            NativeWindowStyles.SetWindowAlpha(window, 255);
        };
        return window;
    }

    private static Border Edged(UIElement child) => new()
    {
        BorderBrush = new SolidColorBrush(Color.FromRgb(0x23, 0x49, 0x5A)), BorderThickness = new Thickness(1), Child = child
    };

    private TextBlock Button(StackPanel into, string glyph, Action<DisplayWindow> act)
    {
        var text = new TextBlock
        {
            Text = glyph, FontSize = 12, Width = 24, TextAlignment = TextAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
            Foreground = _name.Foreground
        };
        // A pad behind the glyph, or only its strokes would take the click.
        var pad = new Border { Child = text, Background = Brushes.Transparent, Cursor = Cursors.Hand };
        pad.MouseLeftButtonDown += (_, e) => e.Handled = true;
        pad.MouseLeftButtonUp += (_, e) =>
        {
            e.Handled = true;
            if (On is { } window) act(window);
        };
        into.Children.Add(pad);
        return text;
    }

    private void Drags(FrameworkElement element, bool sizing)
    {
        element.MouseLeftButtonDown += (_, e) =>
        {
            if (On is not { } window || DisplayNative.Rect(window) is not { } rect || !element.CaptureMouse()) return;
            _grabbed = DisplayNative.Cursor();
            _from = rect;
            _sizing = sizing;
            Dragging = true;
            _track.Start();
            window.SetMoving(true);
            e.Handled = true;
        };
        element.MouseLeftButtonUp += (_, _) =>
        {
            // Where the button came up, which may be further than the last look.
            Track();
            element.ReleaseMouseCapture();
        };
        // The end of every drag, the ones Windows ends too.
        element.LostMouseCapture += (_, _) =>
        {
            if (!Dragging) return;
            Dragging = false;
            _track.Stop();
            On?.SetMoving(false);
        };
    }

    /// <summary>
    /// Follows the mouse by looking where it is. Not by its move events: WPF
    /// raises one only when the mouse has moved over the element, and this
    /// element moves with the mouse, so the last part of a drag went missing.
    /// </summary>
    private void Track()
    {
        if (!Dragging || On is not { } window || Dragged is null) return;
        var (x, y) = DisplayNative.Cursor();
        var to = Dragged(window, _from, x - _grabbed.X, y - _grabbed.Y, _sizing);
        if (DisplayNative.Rect(window) == to) return;
        DisplayNative.Place(window, to);
        Follow();
    }

    /// <summary>Comes up on a widget.</summary>
    public void Attach(DisplayWindow window)
    {
        On = window;
        _name.Text = DisplayWidgets.Find(window.State.Widget)?.Name ?? "";
        _build.ToolTip = window.State.SeeThrough
            ? DesktopText.T("Make it solid")
            : DesktopText.T("Make it see-through: the game shows behind it");
        if (!_strip.IsVisible) { _strip.Show(); _grip.Show(); }
        Follow();
    }

    /// <summary>Goes, whatever it was on.</summary>
    public void Leave()
    {
        if (On is null) return;
        On = null;
        _strip.Hide();
        _grip.Hide();
    }

    /// <summary>The ground the mouse can be on without the handle going: the strip and the grip.</summary>
    public bool Holds(int x, int y) =>
        Dragging || On is not null && (DisplayNative.Rect(_strip)?.Contains(x, y) == true || DisplayNative.Rect(_grip)?.Contains(x, y) == true);

    private void Follow()
    {
        if (On is null || DisplayNative.Rect(On) is not { } rect) return;
        var screen = WidgetPlace.On(rect, DisplayNative.Screens());
        int Px(double units) => (int)Math.Round(units * screen.Scale);
        var width = Math.Clamp(rect.Width, Px(StripMin), Px(StripMax));
        var above = rect.Y - Px(StripHeight);
        DisplayNative.Place(_strip, new(rect.X, above >= screen.Bounds.Y ? above : rect.Y, width, Px(StripHeight)));
        DisplayNative.Place(_grip, new(rect.Right - Px(GripSize), rect.Bottom - Px(GripSize), Px(GripSize), Px(GripSize)));
    }

    public void Close()
    {
        On = null;
        _strip.Close();
        _grip.Close();
    }
}
