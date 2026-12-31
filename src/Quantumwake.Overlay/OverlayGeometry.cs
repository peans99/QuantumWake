using System.IO;
using System.Text.Json;

namespace Quantumwake.Overlay;

/// <summary>
/// Remembers how the overlay was left - where, how big, strip or widget, and
/// whether it was pinned - so all of it survives a restart.
/// </summary>
/// <remarks>
/// Stored beside the session cache in local app data. Nothing is written to the
/// game directory - the overlay's read-only stance covers its own settings too.
/// </remarks>
internal sealed record OverlayGeometry(
    double Left,
    double Top,
    double Width,
    double Height,
    bool Glance = false,
    double? ExpandedWidth = null,
    double? ExpandedHeight = null,
    bool Pinned = false)
{
    /// <summary>The strip's floor, which the window goes down to as well.</summary>
    public const double StripMinHeight = 36;

    private static string Path_ =>
        System.IO.Path.Combine(Quantumwake.Core.AppPaths.Root, "overlay.json");

    public static OverlayGeometry? Load(string? path = null)
    {
        try
        {
            path ??= Path_;
            if (!File.Exists(path))
                return null;

            var geometry = JsonSerializer.Deserialize<OverlayGeometry>(File.ReadAllText(path));

            // Guard against a corrupt or stale file leaving the window invisible.
            // A strip is two or three lines and well under the widget's floor;
            // held to that floor it was thrown away at every restart, and its
            // place with it.
            if (geometry is null || geometry.Width < 200
                || geometry.Height < (geometry.Glance ? StripMinHeight : 140))
                return null;

            return geometry;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public void Save(string? path = null)
    {
        try
        {
            path ??= Path_;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Losing the saved position is not worth interrupting the user over.
        }
    }

    /// <summary>
    /// True when the window would land on a screen that still exists. Monitors
    /// get unplugged, and a remembered position on a missing one is invisible.
    /// </summary>
    /// <remarks>The desktop is handed in, so this file needs no WPF and can be tested.</remarks>
    public bool IsOnScreen(double left, double top, double width, double height)
    {
        // Require a reasonable slice of the title area to be reachable.
        const double margin = 80;

        return Left + margin < left + width
            && Left + Width - margin > left
            && Top + margin < top + height
            && Top + 30 > top;
    }
}
