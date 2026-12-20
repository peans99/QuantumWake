using System.Diagnostics;
using System.Net.Http;
using System.Windows;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Quantumwake.Core.Logging;
using Quantumwake.Data;
using Quantumwake.Ocr;
using Quantumwake.Server;

namespace Quantumwake.Overlay;

/// <summary>
/// The whole application: web server, tray icon and overlay window in one
/// process.
/// </summary>
/// <remarks>
/// <para>
/// The overlay used to launch <c>Quantumwake.Server.exe</c> as a child process.
/// Hosting it here instead is what lets the app ship as a single executable -
/// nothing has to locate a second binary beside it, and no orphaned server is
/// left running if the overlay dies badly.
/// </para>
/// <para>
/// Shutdown is explicit rather than tied to the window. Hiding or closing the
/// overlay leaves Quantum Wake in the tray with the dashboard still served,
/// which is the point for anyone on a second monitor. Only <b>Quit</b> ends the
/// process.
/// </para>
/// </remarks>
public partial class App : System.Windows.Application
{
    private const string DashboardUrl = "http://127.0.0.1:31337/";

    private WebApplication? _server;
    private string[] _arguments = [];
    private TrayPresence? _tray;
    private MainWindow? _overlay;
    private MfdController? _mfd;
    private DisplayWindow? _display;
    private string _displayUrl = DashboardUrl + "display.html";
    private Settings _settings = new();

    /// <summary>Set while shutting down, so a closing overlay is not mistaken for the user turning it off.</summary>
    private bool _quitting;

    /// <summary>Set once the missing WebView2 runtime has been explained, so it is said once a run.</summary>
    private bool _runtimeMissingSaid;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        ShutdownMode = ShutdownMode.OnExplicitShutdown;

        // Started by Claude Desktop or another MCP client as its stdio server
        // (1.2.53): only the relay. Before the trace, the tray and the server,
        // because this copy is not the app - it is a pipe to the one running,
        // and a tray icon or a "already running" toast from it would be noise
        // every time the client opened.
        if (McpStdioBridge.Asked(e.Args))
        {
            Shutdown(await McpStdioBridge.RunAsync(e.Args));
            return;
        }

        // Before Settings.Load, so --data moves the whole app - overlay
        // preferences and WebView2 profile included - and not just the server.
        // Kept for Restart: an update replaces the file and starts it again,
        // and it has to come back as the same copy rather than the default one.
        _arguments = e.Args;

        Core.AppPaths.UseFromArguments(e.Args);
        DiagnosticTrace.Start("desktop overlay");
        // Traced and left unhandled, so the process still ends. Marking every
        // exception handled would keep a tray icon up over whatever state the
        // failed handler left half-done - a window half-built, a setting half
        // saved - and the pilot would be flying with an app that looks alive
        // and is not. Failures the app knows how to recover from are caught
        // where they happen, where the code knows what to put back: a window
        // whose WebView2 will not start closes itself and says why
        // (WebViewFailure), rather than being rescued here.
        DispatcherUnhandledException += (_, failure) => DiagnosticTrace.Failed("dispatcher unhandled", failure.Exception);
        AppDomain.CurrentDomain.UnhandledException += (_, failure) =>
        {
            if (failure.ExceptionObject is Exception error) DiagnosticTrace.Failed("appdomain unhandled", error);
            else DiagnosticTrace.Mark("appdomain unhandled", "A non-Exception object reached the unhandled handler.");
        };
        TaskScheduler.UnobservedTaskException += (_, failure) => DiagnosticTrace.Failed("unobserved task", failure.Exception);

        _settings = Settings.Load();

        _tray = new TrayPresence(_settings.ShowOverlay, _settings.ShowDisplay, _settings.DisplayOpacity, _settings.DisplaySeeThrough);
        _tray.OpenDashboardRequested += OpenDashboard;
        _tray.OverlayToggled += SetOverlayVisible;
        _tray.OverlayPinned += pinned => _overlay?.SetPinned(pinned);
        _tray.SetInstallFolderRequested += PickInstallFolder;
        _tray.CheckForUpdatesRequested += CheckForUpdates;
        _tray.QuitRequested += Quit;
        _tray.MfdSetupRequested += () => _mfd?.OpenSetup();
        _tray.DisplayToggled += SetDisplayVisible;
        _tray.DisplayPinned += pinned => _display?.SetPinned(pinned);
        // A window is see-through from the moment it is made or never (WPF
        // fixes AllowsTransparency before the window is shown), so an open
        // display is closed and opened again, where it was left.
        _tray.DisplaySeeThroughChanged += seeThrough =>
        {
            _settings = _settings with { DisplaySeeThrough = seeThrough };
            _settings.Save();
            if (_display is null) return;
            SetDisplayVisible(false);
            SetDisplayVisible(true);
        };
        _tray.DisplayOpacityChosen += percent =>
        {
            _settings = _settings with { DisplayOpacity = percent };
            _settings.Save();
            _display?.SetOpacity(percent);
        };

        await StartServerAsync(e.Args);

        // A copy whose server could not start is a second copy: the port is
        // held by the one already running. It used to stay up anyway - tray,
        // overlay, MFD frames and setup window of its own - and the two looked
        // like one app. A layout saved in one copy's setup window moved the
        // other copy's frames not at all, which read as "the MFD settings do
        // not save"; that is how this was found. The second copy says so and
        // stands down, and the first is opened in its place.
        if (_server is null)
        {
            _tray?.Notify(DesktopText.T("Quantum Wake is already running - opening the one that is. This copy is closing."), OpenDashboard);
            OpenDashboard();
            await Task.Delay(TimeSpan.FromSeconds(4));
            Quit();
            return;
        }

        var mfdRoot = _server?.Urls.FirstOrDefault() is { } address
            ? new UriBuilder(address) { Host = "127.0.0.1" }.Uri.AbsoluteUri
            : DashboardUrl;
        _mfd = new MfdController(mfdRoot, message => _tray?.Notify(message), BrowserFailed);

        // The dashboard's button into MFD setup. On the dispatcher like the
        // other bridges: the request arrives on a server thread.
        _server?.Services.GetRequiredService<ShellBridge>().AttachMfdSetup(
            () => Dispatcher.InvokeAsync(() => _mfd?.OpenSetup()));

        _overlay = CreateOverlay();

        if (_settings.ShowOverlay)
            _overlay.Show();

        // The cockpit display (1.4.18): its own window, its own switch. Off
        // the same address as the MFD frames, which is the one the server
        // actually bound.
        _displayUrl = mfdRoot + "display.html";
        var displayBridge = _server?.Services.GetRequiredService<DisplayBridge>();
        displayBridge?.Attach(_settings.ShowDisplay, visible => Dispatcher.Invoke(() => SetDisplayVisible(visible)));
        displayBridge?.AttachPin(pinned => Dispatcher.Invoke(() => _display?.SetPinned(pinned)));

        if (_settings.ShowDisplay)
            SetDisplayVisible(true);
    }

    /// <summary>
    /// Builds the overlay window and watches for it closing.
    /// </summary>
    /// <remarks>
    /// A closed WPF window cannot be shown again, so the reference has to be
    /// dropped when the user closes the widget from its own ✕ - otherwise
    /// turning the overlay back on from the dashboard or the tray would throw
    /// on a corpse. Closing is also a way of turning the overlay off, so every
    /// surface that reports its state is told.
    /// </remarks>
    private MainWindow CreateOverlay()
    {
        var window = new MainWindow();

        // However it was pinned - the header button, the hotkey, the tray - the
        // menu has to end up saying the same thing, because it is the only
        // control that still works once clicks pass through.
        window.PinnedChanged += pinned => _tray?.SetOverlayPinned(pinned);
        window.BrowserFailed += e => BrowserFailed(DesktopText.T("The overlay is turned off"), e);

        window.Closed += (_, _) =>
        {
            _overlay = null;

            // On the way out of the process nothing needs telling, and the
            // remembered choice must survive to the next launch.
            if (_quitting)
                return;

            _tray?.SetOverlayVisible(false);
            _server?.Services.GetRequiredService<OverlayBridge>().Report(false);

            _settings = _settings with { ShowOverlay = false };
            _settings.Save();
        };

        return window;
    }

    /// <summary>
    /// Runs something on the UI thread and waits for it.
    /// </summary>
    /// <remarks>
    /// The clipboard is single-threaded apartment only and the server's request
    /// threads are not it, so the call has to come back here to be made.
    /// </remarks>
    private static Task<string?> OnUiThread(Func<string?> work) =>
        Current?.Dispatcher is { } dispatcher
            ? dispatcher.InvokeAsync(work).Task
            : Task.FromResult<string?>(null);

    private async Task StartServerAsync(string[] args)
    {
        try
        {
            // The two things only a desktop app can do, handed to the server
            // it hosts. A server started on its own gets neither, and the
            // screen panel says so rather than failing when pressed.
            var screen = new WindowsScreenReader();
            DiagnosticTrace.Mark("desktop", screen.Available ? "Windows OCR is available." : "Windows OCR is unavailable.");

            var joysticks = new WindowsJoystickReader();
            DiagnosticTrace.Mark("desktop", joysticks.Available ? "Windows joystick reader is available." : "Windows joystick reader is unavailable.");
            _server = ServerHost.Build(
                args,
                screen.Available ? screen : null,
                new WindowsClipboardReader(OnUiThread),
                joysticks.Available ? joysticks : null,
                new WindowsGameCapture(),
                new WindowsCalloutVoice(),
                new WindowsSpeechListener(),
                new WindowsGameKeyboard());
            DiagnosticTrace.Mark("desktop", "Server built; starting listener.");
            await _server.StartAsync();
            DiagnosticTrace.Mark("desktop", "Server listener started.");

            // Whatever the last update left behind. Done here rather than at the
            // moment of the swap, because then it was still the file this
            // process was running from and Windows would not part with it.
            SelfUpdate.TidyPreviousVersion();

            // Let the dashboard's Settings page show and hide the overlay. The
            // callback arrives on a request thread; everything WPF happens on
            // the dispatcher.
            _server.Services.GetRequiredService<OverlayBridge>().Attach(
                _settings.ShowOverlay,
                visible => Dispatcher.Invoke(() => SetOverlayVisible(visible)));

            // An update has already replaced the file on disk by the time this
            // is called, so the restart is what makes it take effect. Queued on
            // the dispatcher like the overlay callback, and deferred so the
            // request that asked for it can finish answering first - the page
            // needs to hear "installed" before the server stops.
            _server.Services.GetRequiredService<ShellBridge>().AttachRestart(
                () => Dispatcher.InvokeAsync(
                    Restart, System.Windows.Threading.DispatcherPriority.ApplicationIdle));
        }
        catch (Exception ex)
        {
            // The usual cause is another copy already listening on the port, in
            // which case the dashboard still works and only this instance's
            // server is redundant. Anything else is worth saying out loud.
            _server = null;
            _tray?.Notify(DesktopText.T("The dashboard could not start: {problem}", ("problem", ex.Message)));
            DiagnosticTrace.Failed("desktop server startup", ex);
        }
    }

    /// <summary>
    /// The last resort when detection fails: a folder dialog, because someone
    /// whose game is in an unusual place should not have to type a path or
    /// find a config file.
    /// </summary>
    private void PickInstallFolder()
    {
        using var dialog = new System.Windows.Forms.FolderBrowserDialog
        {
            Description = DesktopText.T("Pick your Star Citizen folder - the one holding Game.log, "
                + "or its parent (usually ...\\StarCitizen\\LIVE)."),
            UseDescriptionForTitle = true,
            SelectedPath = InstallPathStore.Load() ?? ""
        };

        if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
            return;

        var install = InstallPathStore.Save(dialog.SelectedPath);

        _tray?.Notify(install is null
            ? DesktopText.T("No Star Citizen logs in that folder. Look for the one holding Game.log.")
            : DesktopText.T("Found {channel}. Restarting Quantum Wake to read it…", ("channel", install.Channel)));

        // The install is resolved once at startup and held by everything
        // downstream, so the honest way to apply it is to start again.
        if (install is not null)
            Restart();
    }

    /// <summary>
    /// Starts this application again and stands down.
    /// </summary>
    /// <remarks>
    /// The arguments come too. Dropping them looks harmless because most people
    /// pass none, but --data moves every store and --path names the install, so
    /// a restart without them silently points a second copy at the default
    /// folder - somebody else's real data, if this one was deliberately kept
    /// away from it. Found by updating a copy running on --data and watching the
    /// new process come back with none.
    /// </remarks>
    private void Restart()
    {
        var exe = Environment.ProcessPath;

        if (exe is not null)
        {
            var start = new ProcessStartInfo(exe) { UseShellExecute = true };
            foreach (var argument in _arguments)
                start.ArgumentList.Add(argument);

            Process.Start(start);
        }

        Quit();
    }

    /// <summary>
    /// The tray's own update check.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Calls the check directly rather than posting to its own HTTP endpoint:
    /// the server is in this process, and going out through a socket to reach
    /// an object already in memory would only add a way for it to fail.
    /// </para>
    /// <para>
    /// The store is stamped exactly as the endpoint stamps it, so the Settings
    /// page's "last checked" stays true about a check that never touched it.
    /// Installing stays where it was - the dashboard shows the notes and the
    /// size first, and a balloon is no place to agree to ninety megabytes.
    /// </para>
    /// </remarks>
    private async void CheckForUpdates()
    {
        if (_server is null)
        {
            _tray?.Notify(DesktopText.T("The dashboard has not started yet, so there is nothing to ask with."));
            return;
        }

        _tray?.SetCheckingForUpdates(true);

        try
        {
            var check = _server.Services.GetRequiredService<UpdateCheck>();
            var updates = _server.Services.GetRequiredService<UpdateStore>();

            // The same assembly the endpoint reads, so the two can never
            // disagree about what "this version" means.
            var current = typeof(ServerHost).Assembly.GetName().Version?.ToString(3) ?? "0.0.0";

            var result = await check.LookAsync(current);
            updates.Checked(result.Latest);

            if (result.Newer)
            {
                _tray?.Notify(
                    DesktopText.T("Quantum Wake {latest} is out. You have {current} - click here to open the dashboard and read what changed.",
                        ("latest", result.Latest), ("current", result.Current)),
                    OpenDashboard);
            }
            else
            {
                _tray?.Notify(DesktopText.T("Up to date - {current} is the newest there is.", ("current", result.Current)));
            }
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidOperationException)
        {
            // A machine that is offline is the ordinary case, not a fault.
            _tray?.Notify(DesktopText.T("Could not reach GitHub just now. Nothing has changed."));
        }
        finally
        {
            _tray?.SetCheckingForUpdates(false);
        }
    }

    /// <summary>
    /// Tells the pilot that a window could not start its browser, or lost its
    /// page for good (<paramref name="error"/> null). The window has already
    /// closed itself or is about to; this is the telling.
    /// </summary>
    private void BrowserFailed(string what, Exception? error)
    {
        if (error is null)
        {
            _tray?.Notify(WebViewFailure.Crashed(what));
            return;
        }
        if (!WebViewFailure.RuntimeMissing(error))
        {
            _tray?.Notify(WebViewFailure.Explain(what, error), OpenDashboard);
            return;
        }
        if (_runtimeMissingSaid) return;
        _runtimeMissingSaid = true;
        _tray?.Notify(WebViewFailure.Missing(), OpenWebViewDownload);
    }

    private void OpenWebViewDownload()
    {
        try
        {
            Process.Start(new ProcessStartInfo(WebViewFailure.DownloadUrl) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _tray?.Notify(DesktopText.T("Could not open a browser. The WebView2 Runtime is at {url}", ("url", WebViewFailure.DownloadUrl)));
        }
    }

    private void OpenDashboard()
    {
        try
        {
            Process.Start(new ProcessStartInfo(DashboardUrl) { UseShellExecute = true });
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            _tray?.Notify(DesktopText.T("Could not open a browser. The dashboard is at {url}", ("url", DashboardUrl)));
        }
    }

    /// <summary>
    /// Shows or hides the overlay, and remembers the choice. Reached from the
    /// tray menu and from the dashboard's Settings page alike, so it keeps every
    /// surface truthful: the tray checkbox and the bridge both learn of a
    /// change the other one made.
    /// </summary>
    private void SetOverlayVisible(bool visible)
    {
        if (visible)
        {
            var window = _overlay ??= CreateOverlay();
            window.Show();
        }
        else
            _overlay?.Hide();

        _tray?.SetOverlayVisible(visible);

        // An overlay that is not shown cannot be pinned, and one just shown
        // arrives unpinned - so the menu says both, rather than offering a tick
        // that would do nothing.
        _tray?.SetPinAvailable(visible);
        _tray?.SetOverlayPinned(visible && (_overlay?.IsPinned ?? false));
        _server?.Services.GetRequiredService<OverlayBridge>().Report(visible);

        _settings = _settings with { ShowOverlay = visible };
        _settings.Save();
    }

    /// <summary>
    /// Shows or hides the cockpit display's window, and remembers the choice,
    /// keeping the tray and the dashboard in step as the overlay's switch does.
    /// Hidden is closed, not hidden: a WebView2 kept alive off screen would
    /// keep polling the telemetry for a page nobody is looking at.
    /// </summary>
    private void SetDisplayVisible(bool visible)
    {
        if (visible)
        {
            if (_display is null)
            {
                var window = new DisplayWindow(_displayUrl, _settings.DisplayOpacity, _settings.DisplaySeeThrough);
                window.PinnedChanged += pinned =>
                {
                    _tray?.SetDisplayPinned(pinned);
                    _server?.Services.GetRequiredService<DisplayBridge>().ReportPinned(pinned);
                };
                // The window closes itself after this, and the Closed handler
                // below turns the display off and saves it, so a start with no
                // runtime does not fail again on the next launch.
                window.BrowserFailed += e => BrowserFailed(DesktopText.T("The cockpit display is turned off"), e);
                window.Closed += (_, _) =>
                {
                    if (!ReferenceEquals(_display, window)) return;
                    _display = null;
                    if (_quitting) return;
                    // Closed from its own title bar is turned off.
                    _tray?.SetDisplayVisible(false);
                    _server?.Services.GetRequiredService<DisplayBridge>().Report(false);
                    _settings = _settings with { ShowDisplay = false };
                    _settings.Save();
                };
                _display = window;
            }
            _display.Show();
        }
        else if (_display is { } open)
        {
            _display = null;
            open.Close();
        }

        _tray?.SetDisplayVisible(visible);
        _server?.Services.GetRequiredService<DisplayBridge>().Report(visible);
        // A window opens unpinned, and a closed one is not pinned.
        _server?.Services.GetRequiredService<DisplayBridge>().ReportPinned(visible && (_display?.IsPinned ?? false));
        _settings = _settings with { ShowDisplay = visible };
        _settings.Save();
    }

    private async void Quit()
    {
        _quitting = true;
        _tray?.Dispose();

        // Close the window before stopping the server: closing is what saves the
        // overlay's geometry, and it should not race a shutting-down host.
        _overlay?.Close();
        _display?.Close();
        _mfd?.Dispose();

        if (_server is not null)
        {
            try
            {
                using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(3));
                await _server.StopAsync(deadline.Token);
            }
            catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException)
            {
                // Best effort on the way out.
            }
        }

        Shutdown();
    }
}
