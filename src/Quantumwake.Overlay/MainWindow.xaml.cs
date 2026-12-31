using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Interop;
using Microsoft.Web.WebView2.Core;

// Hosting the tray icon means UseWindowsForms, which puts System.Drawing and
// System.Windows.Forms into the implicit usings and makes Point, Color and
// Brushes ambiguous. This window is WPF; say so once here rather than
// qualifying every use.
using Point = System.Windows.Point;
using Color = System.Windows.Media.Color;
using Brushes = System.Windows.Media.Brushes;

namespace Quantumwake.Overlay;

/// <summary>
/// Transparent always-on-top shell hosting the shared web UI.
/// </summary>
/// <remarks>
/// The overlay renders nothing itself: it loads the same pages the browser does,
/// with <c>?overlay=1</c> so the stylesheet drops the chrome and paints a
/// translucent background. One UI, three hosts.
/// </remarks>
public partial class MainWindow : Window
{
    private const uint VkO = 0x4F;
    private const uint VkF = 0x46;
    private const uint VkC = 0x43;
    private const uint VkLeft = 0x25;
    private const uint VkRight = 0x27;

    /// <summary>
    /// The server this copy started. It was 31337 whatever --port said, so a
    /// copy on another port showed the other copy's dashboard, or none.
    /// </summary>
    private readonly Uri _server;

    private readonly HttpClient _http = new() { Timeout = TimeSpan.FromSeconds(2) };
    /// <summary>
    /// Whether clicks pass straight through to the game - "pinned".
    /// </summary>
    /// <remarks>
    /// Starts off. It used to start on, which meant the overlay arrived as a
    /// pane that could not be moved, resized or closed, and the only way out
    /// was a hotkey nothing on screen mentioned. Players reported exactly that.
    /// An overlay you can grab is the sane first impression; pinning it out of
    /// the way is the deliberate act, and it has a button. Once pinned it comes
    /// back pinned, from being hidden and from a restart alike.
    /// </remarks>
    private bool _clickThrough;


    /// <summary>The widget-sized bounds to return to when fullscreen ends.</summary>
    private Rect _restoreBounds;
    private bool _isFullscreen;
    private Rect _glanceRestoreBounds;
    private bool _isGlance;

    /// <summary>
    /// The strip view's height until the page says how tall its lines are -
    /// two lines and the frame. The page then sizes it exactly, and again
    /// whenever a line comes or goes (1.2.4).
    /// </summary>
    private const double GlanceHeight = 72;

    /// <summary>
    /// The strip is a band, not a panel: a wider window only stretches lines
    /// that already end in an ellipsis. The full widget's width comes back.
    /// </summary>
    private const double GlanceMaxWidth = 380;

    /// <summary>The full widget's floor; the strip goes well under it.</summary>
    private const double WidgetMinHeight = 150;
    private const double GlanceMinHeight = OverlayGeometry.StripMinHeight;

    /// <summary>
    /// Width of the transparent gutter around the WebView2 that acts as the
    /// resize border. Must match the Grid margin in XAML.
    /// </summary>
    private const double GutterWidth = 8;

    /// <summary>The layout last chosen from the header, so its name is reworded with the rest.</summary>
    private string? _presetName;

    private bool _closed;

    /// <summary>
    /// Raised, just before the overlay closes itself, when its browser could
    /// not start - as the cockpit display's (<see cref="DisplayWindow"/>).
    /// Closing is what turns the overlay off and remembers it.
    /// </summary>
    public event Action<Exception>? BrowserFailed;

    /// <summary>
    /// What each named layout is called on the header button and in the notice
    /// that confirms it; one phrase each, so a translation can agree the noun.
    /// </summary>
    private static readonly Dictionary<string, (string Label, string Layout)> Presets = new()
    {
        ["flight"] = ("Flight", "Flight layout"),
        ["mining"] = ("Mining", "Mining layout"),
        ["combat"] = ("Combat", "Combat layout"),
        ["trading"] = ("Trading", "Trading layout"),
        ["minimal"] = ("Minimal", "Minimal layout"),
        ["full"] = ("Full", "Full layout"),
    };

    /// <summary>
    /// The window's fixed words in the dashboard's language. Run at start and
    /// whenever the header comes back, because the language is picked in the
    /// dashboard and the window only learns of it by asking.
    /// </summary>
    private void ApplyText()
    {
        InteractiveText.Text = DesktopText.T("INTERACTIVE");
        DragHintText.Text = DesktopText.T("DRAG TO MOVE · PIN TO CLICK THROUGH IT");
        ModeButton.Content = _presetName is { } preset && Presets.TryGetValue(preset, out var named)
            ? $"{DesktopText.T(named.Label).ToUpper(CultureInfo.CurrentCulture)} ▾"
            : $"{DesktopText.T("LAYOUT")} ▾";
        ModeButton.ToolTip = DesktopText.T("Choose a focused overlay layout");
        PresetFlight.Header = DesktopText.T("Flight");
        PresetMining.Header = DesktopText.T("Mining");
        PresetCombat.Header = DesktopText.T("Combat");
        PresetTrading.Header = DesktopText.T("Trading");
        PresetMinimal.Header = DesktopText.T("Minimal");
        PresetFull.Header = DesktopText.T("Full layout");
        PinButton.ToolTip = DesktopText.T("Pin it out of the way — clicks reach the game (Ctrl+Alt+O, or the tray icon, brings it back)");
        CloseButton.ToolTip = DesktopText.T("Close the overlay");
        ByText.Text = DesktopText.T("BY NEKRON");
        KeyClickThroughText.Text = DesktopText.T("CTRL + ALT + O   TOGGLE CLICK-THROUGH");
        KeyPageText.Text = DesktopText.T("CTRL + ALT + ← / →   CHANGE PAGE");
        KeyFullscreenText.Text = DesktopText.T("CTRL + ALT + F   FULLSCREEN");
        BorderlessText.Text = DesktopText.T("REQUIRES BORDERLESS WINDOWED");
        FullscreenButton.ToolTip = _isFullscreen
            ? DesktopText.T("Back to widget size (Ctrl+Alt+F)")
            : DesktopText.T("Fullscreen (Ctrl+Alt+F)");
        UpdateGlanceControl();
    }

    /// <param name="server">Where the dashboard is served, as the MFD frames are given it.</param>
    public MainWindow(Uri server)
    {
        _server = server;
        InitializeComponent();
        ApplyText();

        var saved = OverlayGeometry.Load();

        if (saved is not null && saved.IsOnScreen(
                SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenTop,
                SystemParameters.VirtualScreenWidth, SystemParameters.VirtualScreenHeight))
        {
            // Only here: moved off a monitor that is gone, it arrives unpinned,
            // because it has to be put somewhere first.
            _clickThrough = saved.Pinned;
            Left = saved.Left;
            Top = saved.Top;
            Width = saved.Width;
            Height = saved.Height;
            _isGlance = saved.Glance;
            if (_isGlance) MinHeight = GlanceMinHeight;
            _glanceRestoreBounds = new Rect(
                Left,
                Top,
                Math.Max(MinWidth, saved.ExpandedWidth ?? Width),
                Math.Max(WidgetMinHeight, saved.ExpandedHeight ?? 400));
        }
        else
        {
            // Park in the top-right corner of the primary screen by default.
            var work = SystemParameters.WorkArea;
            Left = work.Right - Width - 24;
            Top = work.Top + 24;
            _glanceRestoreBounds = new Rect(Left, Top, Width, Height);
        }

        UpdateGlanceControl();
    }

    protected override async void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);

        // First, or neither the click-through nor the alpha below takes.
        DisplayNative.LayeredWhilePinned(this);
        NativeWindowStyles.ApplyOverlayStyles(this);
        NativeWindowStyles.SetClickThrough(this, _clickThrough);
        ApplyInteractionMode();

        var source = (HwndSource)PresentationSource.FromVisual(this)!;
        source.AddHook(HandleWindowMessage);

        const uint ctrlAlt = NativeWindowStyles.Modifiers.Control | NativeWindowStyles.Modifiers.Alt;

        // Ctrl+Alt+O still pins and unpins, for anyone who wants it, but it is
        // no longer the only way back: the pin button does it while unpinned,
        // and the tray menu does it while pinned.
        if (!NativeWindowStyles.RegisterGlobalHotKey(
                this, OverlayRules.PinHotkey, ctrlAlt | NativeWindowStyles.Modifiers.NoRepeat, VkO))
        {
            SplashText.Text = DesktopText.T("Ctrl+Alt+O is already in use by another app; " +
                              "pin and unpin from the header or the tray icon.");
        }

        // View switching works even while pinned, so the widget can be paged
        // through mid-flight without unpinning. Fullscreen too: a pinned
        // overlay blown up to full size is a HUD over the whole game.
        NativeWindowStyles.RegisterGlobalHotKey(this, OverlayRules.PreviousViewHotkey, ctrlAlt, VkLeft);
        NativeWindowStyles.RegisterGlobalHotKey(this, OverlayRules.NextViewHotkey, ctrlAlt, VkRight);
        NativeWindowStyles.RegisterGlobalHotKey(
            this, OverlayRules.FullscreenHotkey, ctrlAlt | NativeWindowStyles.Modifiers.NoRepeat, VkF);
        NativeWindowStyles.RegisterGlobalHotKey(
            this, OverlayRules.StripHotkey, ctrlAlt | NativeWindowStyles.Modifiers.NoRepeat, VkC);

        await StartAsync();
    }

    private async Task StartAsync()
    {
        // The server runs inside this process now - App starts it before the
        // window appears - so this only waits for it to finish binding.
        SplashText.Text = DesktopText.T("AWAITING LINK…");

        if (!await WaitForServerAsync(TimeSpan.FromSeconds(40)))
        {
            SplashText.Text = DesktopText.T("The server did not respond on {address}.", ("address", _server.Authority));
            return;
        }

        try
        {
            await ShowDashboardAsync();
        }
        catch (Exception e)
        {
            // Every exception, not a list: see WebViewFailure.RuntimeMissing.
            // Nothing caught this at all, and a machine without the runtime
            // lost the whole app - server and tray - to it on every start the
            // overlay was set to show. Deferred so the close is not made
            // from inside the window's own showing.
            Quantumwake.Data.DiagnosticTrace.Failed("webview overlay", e);
            _ = Dispatcher.BeginInvoke(() =>
            {
                if (_closed) return;
                BrowserFailed?.Invoke(e);
                Close();
            });
        }
    }

    private async Task ShowDashboardAsync()
    {
        Quantumwake.Data.DiagnosticTrace.Mark("webview", "WebView2 environment creation began.");
        var environment = await SharedWebView.EnvironmentAsync();
        await Browser.EnsureCoreWebView2Async(environment);
        Quantumwake.Data.DiagnosticTrace.Mark("webview", "WebView2 environment creation completed.");
        Browser.CoreWebView2.ProcessFailed += (_, failure) =>
            Quantumwake.Data.DiagnosticTrace.Mark("webview", $"WebView2 process failed: {failure.ProcessFailedKind}.");

        var settings = Browser.CoreWebView2.Settings;
        settings.AreDefaultContextMenusEnabled = false;
        settings.IsStatusBarEnabled = false;
        settings.AreBrowserAcceleratorKeysEnabled = false;

        // The strip says how tall it is, and asks for the full widget when
        // clicked. Only this server's page is listened to.
        Browser.CoreWebView2.WebMessageReceived += (_, message) =>
        {
            if (!message.Source.StartsWith(_server.AbsoluteUri, StringComparison.OrdinalIgnoreCase)) return;
            try
            {
                using var json = System.Text.Json.JsonDocument.Parse(message.WebMessageAsJson);
                var root = json.RootElement;
                var kind = root.TryGetProperty("kind", out var k) ? k.GetString() : null;
                if (kind == "strip" && root.TryGetProperty("height", out var h) && h.TryGetDouble(out var height))
                    FitStrip(height);
                else if (kind == "expand" && _isGlance && !_isFullscreen)
                    ToggleGlance();
            }
            catch (System.Text.Json.JsonException) { }
            catch (InvalidOperationException) { }
        };

        Browser.Source = OverlayRules.Page(_server, _isGlance);
        Browser.NavigationCompleted += (_, _) =>
        {
            Splash.Visibility = Visibility.Collapsed;
            TellPagePinned();
        };
    }

    private async Task<bool> IsServerUpAsync()
    {
        try
        {
            using var response = await _http.GetAsync(new Uri(_server, "api/install"));
            return response.IsSuccessStatusCode || response.StatusCode == System.Net.HttpStatusCode.NotFound;
        }
        catch
        {
            return false;
        }
    }

    private async Task<bool> WaitForServerAsync(TimeSpan timeout)
    {
        var deadline = DateTime.UtcNow + timeout;

        while (DateTime.UtcNow < deadline)
        {
            if (await IsServerUpAsync())
                return true;

            await Task.Delay(500);
        }

        return false;
    }

    private IntPtr HandleWindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        const int WM_HOTKEY = 0x0312;
        const int WM_NCHITTEST = 0x0084;

        if (msg == WM_HOTKEY)
        {
            switch (OverlayRules.Command(wParam.ToInt32(), IsVisible))
            {
                case OverlayCommand.Pin:
                    ToggleClickThrough();
                    handled = true;
                    return IntPtr.Zero;

                case OverlayCommand.PreviousView:
                    CycleView(-1);
                    handled = true;
                    return IntPtr.Zero;

                case OverlayCommand.NextView:
                    CycleView(1);
                    handled = true;
                    return IntPtr.Zero;

                case OverlayCommand.Fullscreen:
                    ToggleFullscreen();
                    handled = true;
                    return IntPtr.Zero;

                case OverlayCommand.Strip:
                    ToggleGlance();
                    handled = true;
                    return IntPtr.Zero;
            }
        }

        // WebView2 covers the client area and swallows the mouse, so WPF's own
        // resize borders never see it. Claiming the outer gutter here hands the
        // edges back to the system resize loop.
        if (msg == WM_NCHITTEST && !_clickThrough && !_isFullscreen)
        {
            var hit = HitTestGutter(lParam);
            if (hit != HitTest.Client)
            {
                handled = true;
                return new IntPtr((int)hit);
            }
        }

        return IntPtr.Zero;
    }

    /// <summary>Standard Win32 hit-test results for window edges.</summary>
    private enum HitTest
    {
        Client = 1,
        Left = 10,
        Right = 11,
        Top = 12,
        TopLeft = 13,
        TopRight = 14,
        Bottom = 15,
        BottomLeft = 16,
        BottomRight = 17
    }

    /// <summary>Maps a screen point to a resize edge, or Client if it is inside.</summary>
    private HitTest HitTestGutter(IntPtr lParam)
    {
        // Screen coordinates are packed as two signed shorts; they go negative on
        // monitors left of or above the primary one.
        var packed = lParam.ToInt64();
        var screenX = (short)(packed & 0xFFFF);
        var screenY = (short)((packed >> 16) & 0xFFFF);

        Point point;
        try
        {
            point = PointFromScreen(new Point(screenX, screenY));
        }
        catch (InvalidOperationException)
        {
            // No presentation source yet, during teardown.
            return HitTest.Client;
        }

        var onLeft = point.X <= GutterWidth;
        var onRight = point.X >= ActualWidth - GutterWidth;
        var onTop = point.Y <= GutterWidth;
        var onBottom = point.Y >= ActualHeight - GutterWidth;

        return (onLeft, onRight, onTop, onBottom) switch
        {
            (true, _, true, _) => HitTest.TopLeft,
            (_, true, true, _) => HitTest.TopRight,
            (true, _, _, true) => HitTest.BottomLeft,
            (_, true, _, true) => HitTest.BottomRight,
            (true, _, _, _) => HitTest.Left,
            (_, true, _, _) => HitTest.Right,
            (_, _, true, _) => HitTest.Top,
            (_, _, _, true) => HitTest.Bottom,
            _ => HitTest.Client
        };
    }

    /// <summary>
    /// Pages the hosted dashboard forward or back. Driven from the shell rather
    /// than the page so it works while click-through is on and the WebView2
    /// receives no input at all.
    /// </summary>
    private async void CycleView(int delta)
    {
        if (Browser.CoreWebView2 is null)
            return;

        try
        {
            await Browser.ExecuteScriptAsync($"window.scCycleView && window.scCycleView({delta})");
        }
        catch (InvalidOperationException)
        {
            // The browser is still initialising; the hotkey is a no-op until then.
        }
    }

    /// <summary>Confirms a shell command inside the shared surface, including while pinned.</summary>
    private async void ShowOverlayFeedback(string title, string detail)
    {
        if (Browser.CoreWebView2 is null)
            return;

        try
        {
            await Browser.ExecuteScriptAsync(
                $"window.scOverlayFeedback && window.scOverlayFeedback({System.Text.Json.JsonSerializer.Serialize(title)}, {System.Text.Json.JsonSerializer.Serialize(detail)})");
        }
        catch (InvalidOperationException)
        {
            // The browser starts after the shell; the next action will confirm normally.
        }
    }

    /// <summary>
    /// Tells the page whether it is pinned, so it can put its scrollbars away:
    /// a pinned window cannot be scrolled. Said again after every load, since
    /// a page starting over has not heard it.
    /// </summary>
    private async void TellPagePinned()
    {
        if (Browser.CoreWebView2 is null)
            return;

        try
        {
            await Browser.ExecuteScriptAsync(
                $"window.scOverlayPinned && window.scOverlayPinned({(_clickThrough ? "true" : "false")})");
        }
        catch (InvalidOperationException)
        {
            // Still initialising; the page is told when it has loaded.
        }
    }

    private void CloseButton_Click(object sender, RoutedEventArgs e) => Close();
    private void CompactButton_Click(object sender, RoutedEventArgs e) => ToggleGlance();
    private void FullscreenButton_Click(object sender, RoutedEventArgs e) => ToggleFullscreen();

    /// <summary>Opens the layout picker without competing with live readings.</summary>
    private void ModeButton_Click(object sender, RoutedEventArgs e)
    {
        if (ModeButton.ContextMenu is not null)
        {
            ModeButton.ContextMenu.PlacementTarget = ModeButton;
            ModeButton.ContextMenu.IsOpen = true;
        }
    }

    /// <summary>Asks the shared page to save the selected named layout.</summary>
    private async void PresetMenuItem_Click(object sender, RoutedEventArgs e)
    {
        if (sender is not System.Windows.Controls.MenuItem { Tag: string name }
            || Browser.CoreWebView2 is null)
            return;

        try
        {
            await Browser.ExecuteScriptAsync(
                $"window.scOverlayPreset && window.scOverlayPreset({System.Text.Json.JsonSerializer.Serialize(name)})");
            _presetName = name;
            ApplyText();
            var layout = Presets.TryGetValue(name, out var named) ? DesktopText.T(named.Layout) : name;
            ShowOverlayFeedback(layout, DesktopText.T("Widget pages and readings updated"));
        }
        catch (InvalidOperationException)
        {
            // The browser has not finished initialising; the next click can retry.
        }
    }

    /// <summary>
    /// Switches between the resizable widget and a short, status-only readout.
    /// </summary>
    /// <remarks>
    /// The browser can hide cards, but it cannot shrink the native window that
    /// covers the game behind it. The shell owns the bounds while the page owns
    /// the content, so they change together and the larger size is remembered.
    /// </remarks>
    private async void ToggleGlance()
    {
        if (_isFullscreen) return;

        _isGlance = !_isGlance;
        if (_isGlance)
        {
            _glanceRestoreBounds = new Rect(Left, Top, Width, Height);
            MinHeight = GlanceMinHeight;
            Width = Math.Min(Width, GlanceMaxWidth);
            Height = GlanceHeight;
        }
        else
        {
            var left = Left;
            var top = Top;
            MinHeight = WidgetMinHeight;
            Width = _glanceRestoreBounds.Width;
            Height = Math.Max(WidgetMinHeight, _glanceRestoreBounds.Height);
            Left = left;
            Top = top;
        }

        UpdateGlanceControl();
        ShowOverlayFeedback(
            _isGlance ? DesktopText.T("Strip view") : DesktopText.T("Full widget"),
            _isGlance ? DesktopText.T("Where you are, what is next, and any lock or fracture") : DesktopText.T("All chosen cards are back"));

        if (Browser.CoreWebView2 is null) return;

        try
        {
            await Browser.ExecuteScriptAsync(
                $"window.scOverlayGlance && window.scOverlayGlance({(_isGlance ? "true" : "false")})");
        }
        catch (InvalidOperationException)
        {
            // Still initialising; the glance query on the next page load agrees.
        }
    }

    /// <summary>
    /// Sizes the window to the strip the page drew. WebView2 lays out in the
    /// same device-independent units as WPF, so the page's CSS height plus
    /// whatever surrounds the browser - the gutter, and the header while the
    /// widget is unpinned - is the window's height.
    /// </summary>
    private void FitStrip(double pageHeight)
    {
        if (!_isGlance || _isFullscreen || pageHeight <= 0) return;
        var chrome = Math.Max(0, ActualHeight - Browser.ActualHeight);
        Height = Math.Max(GlanceMinHeight, Math.Ceiling(pageHeight + chrome));
    }

    private void UpdateGlanceControl()
    {
        CompactButton.Content = _isGlance ? "▴" : "▾";
        CompactButton.ToolTip = _isGlance
            ? DesktopText.T("Expand widget (Ctrl+Alt+C)")
            : DesktopText.T("Strip view — where you are and what is next (Ctrl+Alt+C)");
        CompactButton.IsEnabled = !_isFullscreen;
    }

    /// <summary>
    /// Grows the widget to cover the monitor it is on, and back. The page is
    /// told, because at full size the six-tab whitelist lifts and the widget
    /// briefly is the whole dashboard; the compact bounds come back on exit
    /// and are the only geometry ever persisted.
    /// </summary>
    private async void ToggleFullscreen()
    {
        _isFullscreen = !_isFullscreen;

        if (_isFullscreen)
        {
            _restoreBounds = new Rect(Left, Top, Width, Height);

            // The monitor under the window, in WPF units. Screen reports device
            // pixels; the presentation source carries the DPI transform.
            var hwnd = new WindowInteropHelper(this).Handle;
            var bounds = System.Windows.Forms.Screen.FromHandle(hwnd).Bounds;
            var transform = ((HwndSource)PresentationSource.FromVisual(this)!)
                .CompositionTarget.TransformFromDevice;

            var topLeft = transform.Transform(new Point(bounds.Left, bounds.Top));
            var bottomRight = transform.Transform(new Point(bounds.Right, bounds.Bottom));

            Left = topLeft.X;
            Top = topLeft.Y;
            Width = bottomRight.X - topLeft.X;
            Height = bottomRight.Y - topLeft.Y;
        }
        else
        {
            Left = _restoreBounds.Left;
            Top = _restoreBounds.Top;
            Width = _restoreBounds.Width;
            Height = _restoreBounds.Height;
        }

        FullscreenButton.ToolTip = _isFullscreen
            ? DesktopText.T("Back to widget size (Ctrl+Alt+F)")
            : DesktopText.T("Fullscreen (Ctrl+Alt+F)");
        UpdateGlanceControl();
        ShowOverlayFeedback(
            _isFullscreen ? DesktopText.T("Fullscreen") : DesktopText.T("Widget size"),
            _isFullscreen ? DesktopText.T("All overlay pages are available") : DesktopText.T("Returned to your focused layout"));

        if (Browser.CoreWebView2 is not null)
        {
            try
            {
                await Browser.ExecuteScriptAsync(
                    $"window.scOverlayExpanded && window.scOverlayExpanded({(_isFullscreen ? "true" : "false")}); " +
                    $"window.scOverlayGlance && window.scOverlayGlance({(!_isFullscreen && _isGlance ? "true" : "false")})");
            }
            catch (InvalidOperationException)
            {
                // Still initialising; the page will simply start compact.
            }
        }
    }

    /// <summary>
    /// Switches between "informational" (clicks reach the game) and
    /// "interactive" (the overlay can be moved and clicked).
    /// </summary>
    private void ToggleClickThrough() => SetPinned(!_clickThrough);

    /// <summary>
    /// Pins the overlay out of the way, or takes it back.
    /// </summary>
    /// <remarks>
    /// A pinned window cannot be clicked at all - that is what pinning means -
    /// so the way back can never be a button on it. The tray menu carries it,
    /// and is told each time so its tick matches what the screen is doing.
    /// </remarks>
    public void SetPinned(bool pinned)
    {
        if (_clickThrough == pinned)
            return;

        _clickThrough = pinned;
        NativeWindowStyles.SetClickThrough(this, _clickThrough);
        ApplyInteractionMode();

        // WebView2 only routes mouse input once the window holds focus, so
        // unpinning, which is asking to use it, claims it. Only here: showing
        // the overlay did the same, and took the keys from the game.
        if (!pinned && IsVisible)
        {
            Activate();
            Browser.Focus();
        }

        TellPagePinned();
        // Now rather than only on closing, so a copy that is ended from
        // outside comes back as it was left.
        SaveGeometry();
        ShowOverlayFeedback(
            pinned ? DesktopText.T("Overlay pinned") : DesktopText.T("Overlay unlocked"),
            pinned ? DesktopText.T("Clicks reach the game · Ctrl+Alt+O or the tray unlocks it") : DesktopText.T("Drag, resize and change the layout here"));
        PinnedChanged?.Invoke(pinned);
    }

    /// <summary>Raised when the overlay is pinned or unpinned, however it happened.</summary>
    public event Action<bool>? PinnedChanged;

    public bool IsPinned => _clickThrough;

    private void PinButton_Click(object sender, RoutedEventArgs e) => SetPinned(true);

    /// <summary>
    /// Makes the current mode unmistakable. In pass-through the overlay is a
    /// clean readout; interactive gains a header, a lit border and a corner grip
    /// so the move and resize affordances are visible rather than guessed at.
    /// </summary>
    private void ApplyInteractionMode()
    {
        var interactive = !_clickThrough;
        if (interactive) ApplyText();

        HeaderBar.Visibility = interactive ? Visibility.Visible : Visibility.Collapsed;
        Grip.Visibility = interactive ? Visibility.Visible : Visibility.Collapsed;

        // A slate frame rather than the dashboard's cyan (1.2.11): the header
        // bar already says the widget is taking clicks, and a bright ring round
        // it was the loudest thing on screen.
        Frame.BorderBrush = interactive
            ? new SolidColorBrush(Color.FromRgb(0x44, 0x62, 0x74))
            : Brushes.Transparent;

        // Translucency is applied at the HWND level. WPF's Window.Opacity needs
        // AllowsTransparency, which cannot be used with WebView2. Pinned, it
        // lets a little more of the game through (235 before 1.2.11).
        NativeWindowStyles.SetWindowAlpha(this, interactive ? (byte)255 : (byte)215);
    }

    /// <summary>Dragging is offered from the header strip only.</summary>
    private void HeaderBar_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
    {
        // A fullscreen overlay has nowhere to be dragged to.
        if (!_isFullscreen && e.ButtonState == MouseButtonState.Pressed)
            DragMove();
    }

    /// <summary>Remembers the place, the size, the strip and the pin for the next launch.</summary>
    private void SaveGeometry()
    {
        // Fullscreen must not turn the saved widget geometry
        // into a monitor-sized window next launch.
        var saved = _isFullscreen
            ? _restoreBounds
            : new Rect(Left, Top, Width, Height);

        var expanded = _isGlance ? _glanceRestoreBounds : saved;
        new OverlayGeometry(
            saved.Left,
            saved.Top,
            saved.Width,
            saved.Height,
            _isGlance,
            expanded.Width,
            expanded.Height,
            _clickThrough).Save();
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        SaveGeometry();

        NativeWindowStyles.UnregisterGlobalHotKey(this, OverlayRules.PinHotkey);
        NativeWindowStyles.UnregisterGlobalHotKey(this, OverlayRules.PreviousViewHotkey);
        NativeWindowStyles.UnregisterGlobalHotKey(this, OverlayRules.NextViewHotkey);
        NativeWindowStyles.UnregisterGlobalHotKey(this, OverlayRules.FullscreenHotkey);
        NativeWindowStyles.UnregisterGlobalHotKey(this, OverlayRules.StripHotkey);

        _http.Dispose();
        base.OnClosed(e);
    }
}
