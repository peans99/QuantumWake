using Quantumwake.Core.GameData;
using Quantumwake.Core.Telemetry;

namespace Quantumwake.Data;

/// <summary>
/// The ship the Now page's headline names and pictures (1.4.11): its record
/// name, the name the game files give it, its maker, whether the files hold a
/// silhouette for it, and what moves it.
/// </summary>
/// <param name="Class">The vehicle record, <c>ANVL_Hornet_F7C_Mk2</c>; what <c>/api/fleet/icons/</c> takes.</param>
/// <param name="Name">The game files' display name, maker included as the game writes it; the stream's when the files have none worth showing.</param>
/// <param name="Maker">The maker's display name, or null when neither source has one.</param>
/// <param name="MakerFrom">"files" when the game files named the maker, "game" when only the stream did.</param>
/// <param name="Picture">The files carry a vehicle icon for this hull.</param>
/// <param name="Kind">The files' movement class: Spaceship, Ground, Gravlev, or empty.</param>
public sealed record NowShip(string Class, string? Name, string? Maker, string? MakerFrom, bool Picture, string Kind)
{
    /// <summary>
    /// Resolves the ship the page already names - the telemetry's class when a
    /// frame has one, else the log's "MAKER Model" - against the game files.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The log's ship text is the record name with spaces for underscores
    /// (<c>DRAK Corsair</c>), and so is the one the live session
    /// builds from the stream, so turning the spaces back gives the class the
    /// files are keyed by. A text that resolves to no vehicle is not guessed
    /// at: the page falls back to a plain outline and the text it already had.
    /// </para>
    /// <para>
    /// The maker comes from the files first, because they are read from this
    /// install and name every hull the same way the Reference pages do. 5.0's
    /// stream also carries <c>vehicle.state.manufacturer</c>, "localized", and
    /// it is used only when the files have nothing - a hull newer than the
    /// files read, or no install to read.
    /// </para>
    /// <para>
    /// The stream's <c>vehicle.state.name</c> stands in the same way for the
    /// name: when the files have no hull, or only the record name with spaces
    /// (GameVehicles' last resort when the text table has no line for it). The
    /// first real 5.0 evening (2026-12-20) sent both in all 31,799 in-ship
    /// frames: "RSI Constellation Mk V Centaurus" by "Roberts Space
    /// Industries", the same words the files give that hull.
    /// </para>
    /// </remarks>
    public static NowShip? Of(
        string? ship, TelemetryFrame? frame,
        Func<string, GameVehicle?> vehicle, Func<string, string?> makerOf)
    {
        var cls = frame?.Text("vehicle.state.class_name") is { Length: > 0 } streamed ? streamed
            : ship is { Length: > 0 } ? ship.Trim().Replace(' ', '_')
            : null;
        if (cls is null) return null;

        var known = vehicle(cls);
        var streamMaker = frame?.Text("vehicle.state.manufacturer") is { Length: > 0 } m ? m.Trim() : null;
        var streamName = frame?.Text("vehicle.state.name") is { Length: > 0 } n && !n.StartsWith('@') ? n.Trim() : null;
        var fileName = known?.Name is { Length: > 0 } named && !named.StartsWith('@')
            && !string.Equals(named, known.Class.Replace('_', ' '), StringComparison.OrdinalIgnoreCase) ? named : null;
        var fileMaker = known is null ? null : Plain(makerOf(known.Class));
        // Only a resolved hull or a stream that names its maker is worth
        // describing; a log text that matches nothing stays plain text.
        if (known is null && streamMaker is null && streamName is null) return null;

        return new NowShip(
            known?.Class ?? cls,
            fileName ?? streamName,
            fileMaker ?? streamMaker,
            fileMaker is not null ? "files" : streamMaker is not null ? "game" : null,
            known?.Icon is not null,
            known?.Kind ?? "");
    }

    /// <summary>A maker name worth printing: not a localisation key, not a bare four-letter code.</summary>
    private static string? Plain(string? maker) =>
        maker is { Length: > 0 } && !maker.StartsWith('@') && !(maker.Length <= 4 && maker.All(char.IsUpper)) ? maker : null;
}
