using System.IO;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Brushes = System.Windows.Media.Brushes;

namespace Quantumwake.Overlay;

/// <summary>
/// The cockpit display (1.4.18) in a window of its own: <c>/display.html</c>,
/// for a second monitor or a strip screen, beside or instead of the overlay.
/// </summary>
/// <remarks>
/// <para>
/// An ordinary window while it is being placed - title bar, borders, in the
/// taskbar - because the page lays itself out by the window's shape and the
/// pilot has to be able to drag that shape. Pinned, it becomes what the
/// overlay is when pinned: borderless, clicks passing through to whatever is
/// under it. On top either way, as the overlay and the MFD frames are. The
/// way back is the tray or Settings, since a pinned window cannot be clicked.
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
/// an option (docs/plan-display.md, stage 5). It has no title bar (WPF allows none with
/// <c>AllowsTransparency</c>), so unpinned it carries its own handle to
/// drag and a grip to size it.
/// </para>
/// </remarks>
internal sealed class DisplayWindow : Window
{
    private readonly IWebView2 _browser;
    private readonly FrameworkElement _view;
    private readonly bool _seeThrough;
    private readonly System.Windows.Controls.Border? _handle;
    private readonly string _url;
    private bool _closed;
    private bool _pinned;
    private int _opacity;
    private DateTime _reloadedAt = DateTime.MinValue;

    /// <summary>Raised when the window is pinned or unpinned, so the tray's tick can follow.</summary>
    public event Action<bool>? PinnedChanged;

    /// <summary>
    /// Raised, just before the window closes itself, when its browser could
    /// not start (the exception) or its page died and could not be brought
    /// back (null). The window closing is what turns the display off; this
    /// is for telling the pilot why.
    /// </summary>
    public event Action<Exception?>? BrowserFailed;

    public bool IsPinned => _pinned;

    public DisplayWindow(string url, int opacityPercent, bool seeThrough = false)
    {
        _seeThrough = seeThrough;
        _url = seeThrough ? url + (url.Contains('?') ? "&" : "?") + "clear=1" : url;
        _opacity = DisplayGeometry.ClampOpacity(opacityPercent);
        Title = "Quantum Wake · Cockpit display";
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
        MinWidth = 320;
        MinHeight = 180;
        Width = 1280;
        Height = 720;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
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

        // Where it was left, if that monitor is still there.
        if (DisplayGeometry.Load() is { } saved && saved.IsOnScreen())
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = saved.Left;
            Top = saved.Top;
            Width = saved.Width;
            Height = saved.Height;
        }

        if (seeThrough)
        {
            // Its own handle, since there is no title bar to drag: a strip
            // across the top, gone while pinned.
            _handle = new System.Windows.Controls.Border
            {
                Height = 24,
                Background = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(0xE0, 0x0A, 0x18, 0x20)),
                BorderBrush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x23, 0x49, 0x5A)),
                BorderThickness = new Thickness(1),
                Cursor = System.Windows.Input.Cursors.SizeAll,
                Child = new System.Windows.Controls.TextBlock
                {
                    Text = "Cockpit display - drag here to move, size from the corner, pin from the tray",
                    Foreground = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromRgb(0x9F, 0xB8, 0xC4)),
                    FontSize = 12, Margin = new Thickness(8, 3, 8, 0), TextTrimming = TextTrimming.CharacterEllipsis
                }
            };
            _handle.MouseLeftButtonDown += (_, e) => { if (e.ButtonState == System.Windows.Input.MouseButtonState.Pressed) DragMove(); };
            var grid = new System.Windows.Controls.Grid();
            grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition { Height = GridLength.Auto });
            grid.RowDefinitions.Add(new System.Windows.Controls.RowDefinition());
            System.Windows.Controls.Grid.SetRow(_view, 1);
            grid.Children.Add(_handle);
            grid.Children.Add(_view);
            Content = grid;
        }
        else
        {
            Content = _view;
        }
        SourceInitialized += (_, _) => Apply();
        Loaded += async (_, _) =>
        {
            try
            {
                var environment = await CoreWebView2Environment.CreateAsync(null, Core.AppPaths.In("WebView2"));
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

    /// <summary>Pins it out of the way, or takes it back.</summary>
    public void SetPinned(bool pinned)
    {
        if (_pinned == pinned) return;
        _pinned = pinned;
        Apply();
        PinnedChanged?.Invoke(pinned);
    }

    /// <summary>How much of it shows while pinned, in percent.</summary>
    public void SetOpacity(int percent)
    {
        _opacity = DisplayGeometry.ClampOpacity(percent);
        Apply();
    }

    private void Apply()
    {
        if (_seeThrough)
        {
            // WPF owns the layering here (it draws the window with per-pixel
            // alpha), so the opacity is its Opacity rather than the layered
            // alpha the opaque build sets, which would fight it.
            if (_handle is not null) _handle.Visibility = _pinned ? Visibility.Collapsed : Visibility.Visible;
            ResizeMode = _pinned ? ResizeMode.NoResize : ResizeMode.CanResizeWithGrip;
            Opacity = _pinned ? _opacity / 100.0 : 1;
            Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () =>
            {
                if (!_closed) NativeWindowStyles.SetClickThrough(this, _pinned);
            });
            return;
        }
        WindowStyle = _pinned ? WindowStyle.None : WindowStyle.SingleBorderWindow;
        ResizeMode = _pinned ? ResizeMode.NoResize : ResizeMode.CanResize;
        // Layered and click-through after WPF has finished with its own
        // styles: it rewrites the extended style when WindowStyle changes.
        Dispatcher.BeginInvoke(System.Windows.Threading.DispatcherPriority.ContextIdle, () =>
        {
            if (_closed) return;
            NativeWindowStyles.MakeLayered(this);
            NativeWindowStyles.SetClickThrough(this, _pinned);
            NativeWindowStyles.SetWindowAlpha(this, _pinned ? (byte)Math.Round(_opacity * 2.55) : (byte)255);
        });
    }

    protected override void OnClosed(EventArgs e)
    {
        // A maximised window is saved as the size it goes back to.
        var bounds = WindowState == WindowState.Normal ? new Rect(Left, Top, Width, Height) : RestoreBounds;
        if (bounds.Width > 0 && bounds.Height > 0)
            new DisplayGeometry(bounds.Left, bounds.Top, bounds.Width, bounds.Height).Save();
        base.OnClosed(e);
    }
}

/// <summary>Where the cockpit display's window was left (<c>display-window.json</c>).</summary>
/// <remarks>Its own file beside <c>overlay.json</c>: written on every close, like the overlay's.</remarks>
internal sealed record DisplayGeometry(double Left, double Top, double Width, double Height)
{
    private static string Path_ =>
        System.IO.Path.Combine(Core.AppPaths.Root, "display-window.json");

    /// <summary>Under 20% a pinned display is a smear; over 100 means nothing.</summary>
    public static int ClampOpacity(int percent) => Math.Clamp(percent, 20, 100);

    public static DisplayGeometry? Load()
    {
        try
        {
            if (!File.Exists(Path_)) return null;
            var geometry = JsonSerializer.Deserialize<DisplayGeometry>(File.ReadAllText(Path_));
            return geometry is null || geometry.Width < 200 || geometry.Height < 100 ? null : geometry;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Save()
    {
        try
        {
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path_)!);
            File.WriteAllText(Path_, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Losing the saved position is not worth interrupting the user over.
        }
    }

    public bool IsOnScreen() => OverlayGeometry.Reachable(Left, Top, Width);
}
