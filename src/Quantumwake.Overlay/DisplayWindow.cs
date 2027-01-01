using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Brushes = System.Windows.Media.Brushes;

namespace Quantumwake.Overlay;

/// <summary>
/// One of the cockpit display's windows: <c>/display.html</c> asked for one
/// widget, or for the whole display, which until 1.4.84 was the only one.
/// <see cref="DisplayController"/> opens as many as the layout holds.
/// </summary>
/// <remarks>
/// <para>
/// The whole display is an ordinary window while it is being placed - title bar, borders, in the
/// taskbar - because the page lays itself out by the window's shape and the
/// pilot has to be able to drag that shape. Pinned, it becomes what the
/// overlay is when pinned: borderless, clicks passing through to whatever is
/// under it. On top either way, as the overlay and the MFD frames are. The
/// way back is the tray or Settings, since a pinned window cannot be clicked.
/// </para>
/// <para>
/// A widget has no title bar in either build, pinned or not. On a window 90
/// pixels high the bar and borders are a third of it, the page would be laid
/// out again at every pin, and two stacked against each other would each hide
/// the other's readings behind a bar. It is moved and sized by the handle
/// that comes up under the mouse instead (<see cref="WidgetHandle"/>), and
/// stays out of the taskbar and Alt+Tab, where ten of them would be the list.
/// </para>
/// <para>
/// Opaque unless pinned, then at the opacity chosen in the tray: translucency
/// is for something sitting over the game, and a display being dragged into
/// place should be seen as it will look. The alpha is the whole window's,
/// the overlay's own mechanism (<see cref="NativeWindowStyles.SetWindowAlpha"/>).
/// </para>
/// <para>
/// See-through (1.4.35, off unless ticked in the tray) is the other build of
/// the window: <c>AllowsTransparency</c> with the visual-hosting
/// <see cref="WebView2CompositionControl"/>, the page asked for a clear
/// background, and the game showing between the readings. A probe on
/// 2026-12-19 (WebView2 SDK 1.0.4370.26) found this the one combination that
/// does it all: transparent pixels show what is behind and let clicks
/// through, drawn ones take clicks, and the window's opacity applies. The
/// ordinary <see cref="WebView2"/> in the same window also showed through,
/// but no click reached the page anywhere and the opacity did nothing to
/// it. The price is CPU in the app's own process - about an eighth of a
/// core more than opaque on the same page and stream - which is why it is
/// an option (docs/plan-display.md, stage 5). WPF allows no title bar with
/// <c>AllowsTransparency</c>, so the whole display see-through is moved by
/// the same handle as the widgets.
/// </para>
/// </remarks>
internal sealed class DisplayWindow : Window
{
    private readonly IWebView2 _browser;
    private readonly FrameworkElement _view;
    private readonly bool _seeThrough;
    private readonly bool _framed;
    private readonly string _url;
    private bool _closed;
    private bool _pinned;
    private int _opacity;
    private bool _onlyWhenActive;
    private bool _active = true;

    /// <summary>
    /// Shown although the page is idle: unpinning is the pilot wanting to get
    /// at the window, and one that stays away because there is no jump on
    /// cannot be put anywhere. Until the page next goes quiet, or the pin.
    /// </summary>
    private bool _heldInView;
    private bool _moving;
    private (int X, int Y) _grabbed;
    private PixelRect _grabbedRect;
    private DateTime _reloadedAt = DateTime.MinValue;

    /// <summary>The pilot let go of the window after moving or sizing it.</summary>
    public event Action? Moved;

    /// <summary>Moved or sized by its own title bar: where it should go instead, in the window's own units.</summary>
    public Func<PixelRect, (bool Left, bool Top, bool Right, bool Bottom)?, PixelRect>? Snap { get; set; }

    /// <summary>
    /// Raised, just before the window closes itself, when its browser could
    /// not start (the exception) or its page died and could not be brought
    /// back (null). The window closing is what turns the display off; this
    /// is for telling the pilot why.
    /// </summary>
    public event Action<Exception?>? BrowserFailed;

    /// <summary>
    /// Its browser has been made, or could not be: either way the window it
    /// stands in for need not be kept any longer (see the rebuild in
    /// <c>DisplayController.Apply</c>).
    /// </summary>
    public event Action? Settled;

    /// <summary>What it is showing and how, as it was last told.</summary>
    public WidgetWindow State { get; private set; }

    /// <summary>What the page last said, or true while it has said nothing: a page that never says is always worth showing.</summary>
    public bool Active => _active;

    /// <summary>Has a title bar while it is unpinned, so needs no handle.</summary>
    public bool Framed => _framed;

    /// <summary>On its saved monitor's stand-in, so where it is now is not where it belongs.</summary>
    public bool Displaced { get; private set; }

    /// <param name="url">The display's page, with no query.</param>
    /// <param name="state">Which widget, which build, and how it is set.</param>
    /// <param name="rect">Where it goes, in the desktop's pixels.</param>
    /// <param name="displaced">Whether that is a stand-in for a monitor that is gone.</param>
    public DisplayWindow(string url, WidgetWindow state, PixelRect rect, bool displaced)
    {
        var widget = DisplayWidgets.Find(state.Widget) ?? DisplayWidgets.All[0];
        State = state;
        Displaced = displaced;
        var seeThrough = _seeThrough = state.SeeThrough;
        _framed = widget.Id == DisplayWidgets.Full && !seeThrough;
        _url = $"{url}?widget={widget.Id}&key={state.Id}{(seeThrough ? "&clear=1" : "")}{(state.Still ? "&still=1" : "")}";
        _opacity = WidgetWindow.ClampOpacity(state.Opacity);
        _pinned = state.Pinned;
        _onlyWhenActive = state.OnlyWhenActive;
        Title = "Quantum Wake · " + DisplayWidgets.NameOf(state);
        if (seeThrough)
        {
            var composed = new WebView2CompositionControl { DefaultBackgroundColor = System.Drawing.Color.Transparent };
            _browser = composed;
            _view = composed;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
        }
        else
        {
            var plain = new WebView2();
            _browser = plain;
            _view = plain;
            Background = Brushes.Black;
        }
        Content = _view;
        if (_framed)
        {
            MinWidth = widget.MinWidth;
            MinHeight = widget.MinHeight;
        }
        else
        {
            WindowStyle = WindowStyle.None;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = widget.Id == DisplayWidgets.Full;
        }
        // Only for WPF to have something to make the window with; the real
        // place is given in pixels once there is a handle, before it shows.
        Left = rect.X;
        Top = rect.Y;
        Width = rect.Width;
        Height = rect.Height;
        WindowStartupLocation = WindowStartupLocation.Manual;
        // On top from the start, as the overlay and the MFD frames are. Asked
        // for later, at the pin, it never took: WS_EX_TOPMOST stayed off after
        // Topmost = true, and after SetWindowPos(HWND_TOPMOST) from another
        // process too, while a plain WinForms window on the same desktop took
        // both (2026-12-19). Set before the window exists, it holds.
        Topmost = true;
        // Not activated when shown: it opens with the app and again when
        // see-through is switched, both moments the game may be in front, and
        // a topmost window taking the focus takes it off the game - keys and
        // mouse included. The MFD frames do the same. Only the first showing:
        // a click still activates it, which is what moving and sizing it from
        // the title bar or the handle, and the page's settings, need.
        ShowActivated = false;

        SourceInitialized += (_, _) =>
        {
            if (_framed) HwndSource.FromHwnd(DisplayNative.Handle(this))?.AddHook(FrameMessage);
            if (!_seeThrough) DisplayNative.LayeredWhilePinned(this);
            Apply();
            DisplayNative.Place(this, rect);
        };
        Loaded += async (_, _) =>
        {
            try
            {
                var environment = await SharedWebView.EnvironmentAsync();
                if (_closed) return;
                await _browser.EnsureCoreWebView2Async(environment);
                if (_closed) return;
                _browser.CoreWebView2.Settings.AreDefaultContextMenusEnabled = false;
                _browser.CoreWebView2.Settings.IsStatusBarEnabled = false;
                // The page and nothing else: it has no links, and a window
                // pinned over the game is no place for a browser.
                _browser.CoreWebView2.NavigationStarting += (_, e) =>
                {
                    if (!string.Equals(e.Uri, _url, StringComparison.OrdinalIgnoreCase)) e.Cancel = true;
                };
                _browser.CoreWebView2.NewWindowRequested += (_, e) => e.Handled = true;
                _browser.CoreWebView2.WebMessageReceived += (_, e) => Hear(e);
                _browser.CoreWebView2.ProcessFailed += (_, e) => Revive(e.ProcessFailedKind);
                _browser.Source = new Uri(_url);
            }
            catch (Exception e)
            {
                // Every exception, not a list: see WebViewFailure.RuntimeMissing.
                // It used to show the error in place of the page, which a
                // missing runtime never reached - it is not one of the three
                // exceptions this caught, and it ended the app.
                Quantumwake.Data.DiagnosticTrace.Failed("webview display", e);
                GiveUp(e);
            }
            finally
            {
                Settled?.Invoke();
            }
        };
        Closed += (_, _) => { _closed = true; ((IDisposable)_browser).Dispose(); };
    }

    /// <summary>
    /// A page whose renderer died or hung is reloaded once, in place and
    /// still pinned where it was; without this a crash left a blank window
    /// over the game. Not in a loop: a renderer that dies again within a
    /// minute of that reload, or a browser process gone (that WebView2 cannot
    /// be used again), closes the window. One that hangs again within the
    /// minute is left to come back by itself - a game loading can starve it
    /// for a while, and that is no reason to turn the display off.
    /// </summary>
    private void Revive(CoreWebView2ProcessFailedKind kind)
    {
        Quantumwake.Data.DiagnosticTrace.Mark("webview", $"Cockpit display process failed: {kind}.");
        if (_closed) return;
        if (kind == CoreWebView2ProcessFailedKind.BrowserProcessExited)
        {
            SharedWebView.Forget();
            GiveUp(null);
            return;
        }
        var exited = kind == CoreWebView2ProcessFailedKind.RenderProcessExited;
        // A frame, a utility or a GPU process: the page itself carries on.
        if (!exited && kind != CoreWebView2ProcessFailedKind.RenderProcessUnresponsive) return;
        if (DateTime.UtcNow - _reloadedAt < TimeSpan.FromMinutes(1))
        {
            if (exited) GiveUp(null);
            return;
        }
        _reloadedAt = DateTime.UtcNow;
        try
        {
            _browser.CoreWebView2?.Reload();
            // A page starting over has said nothing yet.
            SetActive(true);
        }
        catch (Exception e) when (e is InvalidOperationException or COMException)
        {
            Quantumwake.Data.DiagnosticTrace.Failed("webview display reload", e);
            GiveUp(null);
        }
    }

    /// <summary>
    /// Says why and closes. Deferred, so the window is never closed from
    /// inside its own showing: a browser that fails at once can fail before
    /// Show() has returned.
    /// </summary>
    private void GiveUp(Exception? error) => Dispatcher.BeginInvoke(() =>
    {
        if (_closed) return;
        BrowserFailed?.Invoke(error);
        Close();
    });

    /// <summary>
    /// The page saying it has something to show, or has not any more:
    /// <c>{ type: 'qw-widget', widget, active }</c>.
    /// </summary>
    private void Hear(CoreWebView2WebMessageReceivedEventArgs e)
    {
        if (!string.Equals(e.Source, _url, StringComparison.OrdinalIgnoreCase)) return;
        try
        {
            using var json = JsonDocument.Parse(e.WebMessageAsJson);
            var root = json.RootElement;
            if (root.ValueKind != JsonValueKind.Object
                || !root.TryGetProperty("type", out var type) || type.ValueKind != JsonValueKind.String || type.GetString() != "qw-widget"
                || !root.TryGetProperty("widget", out var widget) || widget.ValueKind != JsonValueKind.String || widget.GetString() != State.Widget
                || !root.TryGetProperty("active", out var active) || active.ValueKind is not (JsonValueKind.True or JsonValueKind.False)) return;
            SetActive(active.GetBoolean());
        }
        catch (JsonException) { }
    }

    /// <summary>
    /// The panel's page told what it holds now: <c>{ type: 'qw-cells', cells }</c>.
    /// One that has not loaded yet misses it and loses nothing, since a page
    /// starting asks the server for its window's cells by its key. That is
    /// also why they are not in its address: reloaded after a crash, it would
    /// come back as it was first opened.
    /// </summary>
    private void Tell(PanelCells cells)
    {
        Title = "Quantum Wake · " + DisplayWidgets.NameOf(State);
        try
        {
            _browser.CoreWebView2?.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "qw-cells", cells }, JsonSerializerOptions.Web));
        }
        catch (Exception e) when (e is InvalidOperationException or COMException)
        {
            // A browser on its way out; Revive or GiveUp deals with it.
        }
    }

    private void SetActive(bool active)
    {
        if (_active == active) return;
        _active = active;
        _heldInView = false;
        Settle();
    }

    /// <summary>
    /// Out of the way while it has nothing to show, and back when it has. Not
    /// under the pilot's hand: a window that went while being dragged would
    /// take the drag with it, so that waits for the button to come up.
    /// </summary>
    private void Settle()
    {
        if (_closed || _moving || !IsVisible) return;
        var hide = _onlyWhenActive && !_active && !_heldInView;
        // Asked of the window rather than remembered: WPF puts a window's
        // styles back as it knows them, visible among them.
        if (DisplayNative.IsOnScreen(this) == hide) DisplayNative.ShowQuietly(this, !hide);
    }

    /// <summary>
    /// Everything about it that can change while it is open. The widget and
    /// the build cannot (<see cref="WidgetLayouts.Compare"/>).
    /// </summary>
    /// <param name="rect">Where to put it, or null to leave it where it is.</param>
    public void Set(WidgetWindow state, PixelRect? rect, bool displaced)
    {
        var unpinned = _pinned && !state.Pinned;
        var refilled = state.Cells is not null && !state.Cells.Equals(State.Cells);
        State = state;
        if (refilled) Tell(state.Cells!);
        _pinned = state.Pinned;
        _opacity = WidgetWindow.ClampOpacity(state.Opacity);
        _onlyWhenActive = state.OnlyWhenActive;
        if (unpinned) _heldInView = true;
        else if (_pinned) _heldInView = false;
        Apply();
        if (rect is { } to)
        {
            Displaced = displaced;
            DisplayNative.Place(this, to);
        }
        Settle();
    }

    /// <summary>Its place was read back and saved, with nothing else to do about it.</summary>
    public void Remember(WidgetWindow state)
    {
        State = state;
        Displaced = false;
    }

    /// <summary>
    /// Put away, all of them at once, or brought back. WPF's own hiding, so
    /// the page is told and stops asking for what nobody is looking at; kept
    /// rather than closed, so ten come back at a key press and not after ten
    /// pages have loaded.
    /// </summary>
    public void SetPutAway(bool away)
    {
        if (away)
        {
            if (IsVisible) Hide();
            return;
        }
        if (IsVisible) return;
        Show();
        Settle();
    }

    /// <summary>The handle has hold of it.</summary>
    public void SetMoving(bool moving)
    {
        _moving = moving;
        if (moving) return;
        Settle();
        Moved?.Invoke();
    }

    /// <summary>
    /// Snapping under the ordinary title bar and borders. Worked out from
    /// where the mouse took hold: Windows offers the next rectangle from the
    /// last one given back, and a window pulled a few pixels to an edge each
    /// time could then never be dragged off it slowly.
    /// </summary>
    private IntPtr FrameMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int enterSizeMove = 0x0231, exitSizeMove = 0x0232, sizing = 0x0214, moving = 0x0216;
        switch (msg)
        {
            case enterSizeMove:
                _moving = true;
                _grabbed = DisplayNative.Cursor(physical: false);
                _grabbedRect = DisplayNative.Rect(this, physical: false) ?? default;
                break;
            case exitSizeMove:
                SetMoving(false);
                break;
            case moving when Snap is not null && _moving:
            {
                var (x, y) = DisplayNative.Cursor(physical: false);
                var asked = Marshal.PtrToStructure<DisplayNative.NativeRect>(lParam).AsPixels();
                var free = asked with { X = _grabbedRect.X + x - _grabbed.X, Y = _grabbedRect.Y + y - _grabbed.Y };
                // Dragged off maximised it changes size under the mouse, and
                // where it was held no longer says where it should be.
                if (asked.Width != _grabbedRect.Width || asked.Height != _grabbedRect.Height) break;
                Marshal.StructureToPtr(DisplayNative.NativeRect.From(Snap(free, null)), lParam, false);
                handled = true;
                return 1;
            }
            case sizing when Snap is not null && _moving:
            {
                // 1 left, 2 right, 3 top, 6 bottom, and the corners between.
                var edge = wParam.ToInt32();
                var asked = Marshal.PtrToStructure<DisplayNative.NativeRect>(lParam).AsPixels();
                var snapped = Snap(asked, (edge is 1 or 4 or 7, edge is 3 or 4 or 5, edge is 2 or 5 or 8, edge is 6 or 7 or 8));
                Marshal.StructureToPtr(DisplayNative.NativeRect.From(snapped), lParam, false);
                handled = true;
                return 1;
            }
        }
        return IntPtr.Zero;
    }

    private void Apply()
    {
        if (_seeThrough)
        {
            // WPF owns the layering here (it draws the window with per-pixel
            // alpha), so the opacity is its Opacity rather than the layered
            // alpha the opaque build sets, which would fight it.
            Opacity = _pinned ? _opacity / 100.0 : 1;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () =>
            {
                if (!_closed) ApplyStyles();
            });
            return;
        }
        if (_framed)
        {
            WindowStyle = _pinned ? WindowStyle.None : WindowStyle.SingleBorderWindow;
            ResizeMode = _pinned ? ResizeMode.NoResize : ResizeMode.CanResize;
        }
        // Layered and click-through after WPF has finished with its own
        // styles: it rewrites the extended style when WindowStyle changes.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () =>
        {
            if (_closed) return;
            ApplyStyles();
            NativeWindowStyles.SetWindowAlpha(this, _pinned ? (byte)Math.Round(_opacity * 2.55) : (byte)255);
        });
    }

    /// <remarks>
    /// A pinned window with keys in it (1.4.89) is held in place and drawn at
    /// its opacity like any other, but keeps the mouse: click-through would
    /// switch its keys off, and so would the no-activate style that goes with
    /// it, since a WebView2 in a window that cannot activate is given no
    /// clicks at all (<see cref="NativeWindowStyles.SetClickThrough"/>). The
    /// cost is the one every key on this PC has: the click takes the front
    /// from the game, so only what the game runs itself is pressed from here.
    /// </remarks>
    private void ApplyStyles()
    {
        NativeWindowStyles.SetClickThrough(this, _pinned && State.Cells?.HasKeys != true);
        if (State.Widget != DisplayWidgets.Full) NativeWindowStyles.MakeToolWindow(this);
    }
}
