using Quantumwake.Core.Telemetry;

namespace Quantumwake.Data;

/// <summary>
/// Whether the screen is worth reading for mining now: the fracture bar and
/// the radar's ping figure, from the operator mode the game reports and, where
/// that settles nothing, from the rule used without a stream.
/// </summary>
/// <remarks>
/// <para>
/// MINING, SALVAGE and SCANNING are names in the game's schema that no real
/// recording has held yet. The one evening recorded (2026-12-19) sent COMBAT
/// in 18,572 frames and QUANTUM_NAVIGATION in 14,061, which is nearly all of
/// it: COMBAT is what ordinary flying says, so it may well be what a miner
/// says too. A mode that says "not mining" is therefore believed only in a
/// ship that has said MINING since the app started. Until then it changes
/// nothing, and a Prospector whose mode never says MINING keeps its callouts.
/// </para>
/// <para>
/// MINING itself is believed at once, in any ship and on foot: it can only add
/// a read. Whether the game says MINING for a multi-tool on foot is not known,
/// and neither is whether the hand-held bar is one the reader can find.
/// </para>
/// </remarks>
public sealed class MiningGate
{
    /// <param name="Read">Whether to read.</param>
    /// <param name="Why">Which rule decided, for the frame log: the game's words and the app's, never the screen's.</param>
    public sealed record Answer(bool Read, string Why);

    private readonly HashSet<string> _saidMining = new(StringComparer.Ordinal), _saidLooking = new(StringComparer.Ordinal);

    /// <summary>The fracture bar: the pixel search and taking a bar up.</summary>
    /// <param name="frame">The newest frame while it is fresh, else null.</param>
    /// <param name="hull">What the ship's hull says, the rule without a stream.</param>
    public Answer Fracture(TelemetryFrame? frame, bool hull) =>
        Decide(frame, hull, "the hull", _saidMining, m => m == "MINING", _ => false);

    /// <summary>The radar's ping figure.</summary>
    /// <remarks>
    /// Read in any ship without a stream, as it always was. FLIGHT and COMBAT
    /// never stop it: the ping has a key of its own in the game's radar map
    /// (<c>v_invoke_ping</c>, not one of the scanning mode's), so a figure can
    /// be on the glass in plain flight.
    /// </remarks>
    public Answer Ping(TelemetryFrame? frame) =>
        Decide(frame, true, "always read", _saidLooking, m => m is "MINING" or "SCANNING", m => m is "FLIGHT" or "COMBAT");

    private static Answer Decide(TelemetryFrame? frame, bool otherwise, string rule, HashSet<string> said,
        Func<string, bool> wanted, Func<string, bool> settlesNothing)
    {
        if (frame is null) return new Answer(otherwise, $"{rule}; no stream");

        // Per ship: one hull's mode being right says nothing about the next.
        // The stream can keep the last ship after the pilot has left it.
        var ship = frame.Text("actor.state.locomotion") is "ON_FOOT" or "EVA" ? "" : frame.Text("vehicle.state.class_name") ?? "";
        var mode = frame.Text("actor.state.operator_mode");

        if (mode is not null && wanted(mode))
        {
            said.Add(ship);
            return new Answer(true, $"the stream says {mode}");
        }

        if (!Known(mode)) return new Answer(otherwise, $"{rule}; the stream gives no mode");
        if (settlesNothing(mode!)) return new Answer(otherwise, $"{rule}; the stream says {mode}");
        return said.Contains(ship)
            ? new Answer(false, $"the stream says {mode}")
            : new Answer(otherwise, $"{rule}; the stream says {mode}, not yet trusted in this ship");
    }

    /// <summary>A mode that names a job. INACTIVE names none, and a number is one this build's table lacks.</summary>
    private static bool Known(string? mode) =>
        mode is "FLIGHT" or "COMBAT" or "TURRET" or "MISSILE" or "SCANNING" or "MINING" or "QUANTUM_NAVIGATION" or "REFUEL" or "SALVAGE";
}
