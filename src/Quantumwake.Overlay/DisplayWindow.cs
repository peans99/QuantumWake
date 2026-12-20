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
/// the overlay's own mechanism (<see cref="NativeWindowStyles.SetWindowAlpha"/>);
/// WebView2 cannot be given per-pixel transparency through a WPF window.
/// </para>
/// </remarks>
internal sealed class DisplayWindow : Window
{
    private readonly WebView2 _browser = new();
    private readonly string _url;
    private bool _closed;
    private bool _pinned;
    private int _opacity;

    /// <summary>Raised when the window is pinned or unpinned, so the tray's tick can follow.</summary>
    public event Action<bool>? PinnedChanged;

    public bool IsPinned => _pinned;

    public DisplayWindow(string url, int opacityPercent)
    {
        _url = url;
        _opacity = DisplayGeometry.ClampOpacity(opacityPercent);
        Title = "Quantum Wake · Cockpit display";
        Background = Brushes.Black;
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

        // Where it was left, if that monitor is still there.
        if (DisplayGeometry.Load() is { } saved && saved.IsOnScreen())
        {
            WindowStartupLocation = WindowStartupLocation.Manual;
            Left = saved.Left;
            Top = saved.Top;
            Width = saved.Width;
            Height = saved.Height;
        }

        Content = _browser;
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
                _browser.Source = new Uri(_url);
            }
            catch (Exception e) when (e is InvalidOperationException or COMException or IOException)
            {
                if (!_closed) Content = new System.Windows.Controls.TextBlock
                {
                    Text = "The cockpit display could not load. Close it and show it again from the tray, or open "
                        + _url + " in a browser.\n" + e.Message,
                    Foreground = Brushes.White, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(24)
                };
            }
        };
        Closed += (_, _) => { _closed = true; _browser.Dispose(); };
    }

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
