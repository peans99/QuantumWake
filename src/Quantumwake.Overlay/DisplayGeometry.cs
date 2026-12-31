using System.IO;
using System.Text.Json;

namespace Quantumwake.Overlay;

/// <summary>
/// Where the one cockpit display window was left, up to 1.4.84
/// (<c>display-window.json</c>, in WPF's units). Read once, to carry it into
/// the first widget layout.
/// </summary>
/// <remarks>
/// Never written now and never deleted: a pilot who goes back to an older
/// version finds the display where that version left it.
/// </remarks>
internal sealed record DisplayGeometry(double Left, double Top, double Width, double Height)
{
    public static DisplayGeometry? Load()
    {
        try
        {
            var path = Path.Combine(Core.AppPaths.Root, "display-window.json");
            if (!File.Exists(path)) return null;
            var geometry = JsonSerializer.Deserialize<DisplayGeometry>(File.ReadAllText(path));
            return geometry is null || geometry.Width < 200 || geometry.Height < 100 ? null : geometry;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }
}
