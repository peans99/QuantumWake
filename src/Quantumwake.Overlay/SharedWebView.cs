using System.IO;
using Microsoft.Web.WebView2.Core;

namespace Quantumwake.Overlay;

/// <summary>
/// The one WebView2 environment behind every window the app opens.
/// </summary>
/// <remarks>
/// Each window used to make its own over the same profile folder. WebView2
/// already ran those in one browser process, since that goes by the folder,
/// but only for as long as every window asked with the same options; a second
/// set of options over the same folder is refused outright, and the window
/// that asked last is the one that fails. One place to ask from keeps them the
/// same. A failure is not kept: the runtime can be installed while the app runs.
/// </remarks>
internal static class SharedWebView
{
    private static Task<CoreWebView2Environment>? _environment;

    /// <summary>For the UI thread only, as WebView2 is.</summary>
    public static async Task<CoreWebView2Environment> EnvironmentAsync()
    {
        var asked = _environment ??= CreateAsync();
        try
        {
            return await asked;
        }
        catch
        {
            if (ReferenceEquals(_environment, asked)) _environment = null;
            throw;
        }
    }

    /// <summary>The browser process has gone, and what was made from it with it: the next window starts a new one.</summary>
    public static void Forget() => _environment = null;

    private static Task<CoreWebView2Environment> CreateAsync()
    {
        // Out of Program Files, and out of an unpacked single-file exe.
        var profile = Core.AppPaths.In("WebView2");
        Directory.CreateDirectory(profile);
        return CoreWebView2Environment.CreateAsync(null, profile);
    }
}
