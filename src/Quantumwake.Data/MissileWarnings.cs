namespace Quantumwake.Data;

/// <summary>
/// One missile, one "Missile inbound", whichever of the two watches sees it
/// first: the game's MISL light (<see cref="TelemetryWatch"/>) or the warning
/// read off the screen (<see cref="HudWatch"/>).
/// </summary>
/// <remarks>
/// The two take turns rather than work together: the screen is read only while
/// no fresh frame carries the light. A turn can change in the middle of a
/// missile, and each watch's own re-arm knows nothing of what the other said,
/// so the stream stopping would have the same missile called again. Each look
/// that has the warning is noted here, and a watch about to call one asks
/// whether the other had it moments ago.
/// </remarks>
public sealed class MissileWarnings
{
    /// <summary>
    /// The other watch had the warning this lately, so it is the same missile.
    /// The longer of the two re-arms: a whole-frame read is up to two seconds
    /// after the stream is given up on.
    /// </summary>
    public static readonly TimeSpan SameFor = TelemetryWatch.MissileRearm;

    private readonly Lock _gate = new();
    private DateTimeOffset? _stream, _screen;

    /// <summary>The MISL light is lit; true when the screen had this missile already.</summary>
    public bool OnStream(DateTimeOffset at)
    {
        lock (_gate)
        {
            _stream = at;
            return Same(_screen, at);
        }
    }

    /// <summary>The warning was read off the screen; true when the stream had this missile already.</summary>
    public bool OnScreen(DateTimeOffset at)
    {
        lock (_gate)
        {
            _screen = at;
            return Same(_stream, at);
        }
    }

    // Either way round: a frame copied before the light was looked at can be read after it.
    private static bool Same(DateTimeOffset? other, DateTimeOffset at) => other is { } seen && (at - seen).Duration() < SameFor;
}
