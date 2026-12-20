using Microsoft.Web.WebView2.Core;

namespace Quantumwake.Overlay;

/// <summary>
/// What the pilot is told when a window's WebView2 cannot start or dies, and
/// which failures those are.
/// </summary>
/// <remarks>
/// <para>
/// Every window the tray app opens - the overlay, the cockpit display, the
/// MFD frames and MFD setup - is a WebView2 and nothing else, so a machine
/// without the runtime fails all of them at once. Until 1.4.55 that failure
/// ended the whole process: <see cref="WebView2RuntimeNotFoundException"/>
/// derives from plain <see cref="Exception"/>, the windows caught only
/// <see cref="InvalidOperationException"/>, COM and IO errors, and it escaped
/// an <c>async void</c> Loaded handler to the dispatcher. With the display's
/// "show" already saved, every later start died the same way before the tray
/// could turn it off.
/// </para>
/// <para>
/// The runtime ships with Windows 11 and most Windows 10 machines, so a
/// missing one is rare, but it is also the one failure the pilot can fix -
/// hence the link. Anything else is said with the runtime's own message.
/// </para>
/// </remarks>
internal static class WebViewFailure
{
    /// <summary>Microsoft's page for the Evergreen runtime, the one an ordinary PC installs.</summary>
    public const string DownloadUrl = "https://developer.microsoft.com/microsoft-edge/webview2/";

    /// <summary>Whether the runtime itself is missing: the one failure the pilot can fix.</summary>
    /// <remarks>
    /// The windows catch every exception on the path that starts their
    /// browser, not a list: the window's whole content is the browser, so
    /// whatever stopped it, there is nothing to show and the answer is the
    /// same - close it and say why. What <c>CreateAsync</c> and
    /// <c>EnsureCoreWebView2Async</c> can throw is not written down anywhere
    /// complete, and the one exception a list missed took the app down. Each
    /// failure is traced, so a bug caught this way is still seen.
    /// </remarks>
    public static bool RuntimeMissing(Exception e) => e is WebView2RuntimeNotFoundException;

    /// <summary>
    /// The balloon's words for a missing runtime, said once a run for every
    /// window: they all fail together, and a balloon replaces the one before.
    /// Under the 255 characters a balloon holds.
    /// </summary>
    public static string Missing() =>
        DesktopText.T("Quantum Wake's overlay, cockpit display and MFD windows need the Microsoft Edge WebView2 Runtime, which is not installed on this PC. Click here to get it from Microsoft. The dashboard still works in your browser.");

    /// <summary>The balloon's words for a window that could not start its browser for another reason.</summary>
    /// <param name="what">The window and what has become of it: "The cockpit display is turned off".</param>
    public static string Explain(string what, Exception e) =>
        DesktopText.T("{what}: its browser could not start ({problem}). The dashboard still works in your browser.", ("what", what), ("problem", e.Message));

    /// <summary>The balloon's words for a window whose page died and could not be brought back.</summary>
    public static string Crashed(string what) =>
        DesktopText.T("{what}: its page stopped and could not be brought back.", ("what", what));
}
