namespace Quantumwake.Core.Telemetry;

/// <summary>The contract the pilot tracks, as the game's telemetry names it (5.0).</summary>
/// <param name="Id">The contract definition's id, the same across accepts of one contract; null when it has none.</param>
public sealed record TrackedContract(long Revision, string? Id, string? Title, string? Giver, string? Objective,
    long? Done, long? Total, DateTimeOffset? EndsAt);

/// <summary>
/// The tracked contract across frames (1.4.5). The game sends
/// <c>ActorContract.details</c> once per revision, "in the first frame of that
/// revision or shortly after", and every other frame carries the revision
/// alone: "keep the last details received" (types.proto, SDK 5.0.4). Read
/// frame by frame, as the logbook (1.4.2) and the console (1.4.4) did, the
/// contract is there for one frame in twenty a second and gone the next.
/// One of these per reader that sees every frame; it is not thread-safe.
/// </summary>
public sealed class ContractMemory
{
    private const string Contract = "actor.state.tracked_contract";
    private TrackedContract? _kept;

    /// <summary>The contract as of this frame: null when the pilot tracks none.</summary>
    public TrackedContract? Take(TelemetryFrame frame)
    {
        // No pilot in the frame says nothing about the contract either way.
        if (!frame.Sections.Contains("actor.state")) return _kept;
        if (!frame.Has(Contract)) return _kept = null;
        const string d = Contract + ".details.";
        if (frame.Sections.Contains(Contract + ".details"))
        {
            DateTimeOffset? ends = frame.Long(d + "ends_at_unix_ms") is { } ms and > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
            _kept = new TrackedContract(frame.Long(Contract + ".revision") ?? 0, Blank(frame.Text(d + "contract_id")), Blank(frame.Text(d + "title")),
                Blank(frame.Text(d + "giver_name")), Blank(frame.Text(d + "current_objective.text")),
                frame.Long(d + "objectives_completed"), frame.Long(d + "objectives_total"), ends);
        }
        // A new revision whose details have not arrived keeps the last ones,
        // as the SDK says to: they follow within frames.
        return _kept;
    }

    /// <summary>A new connection is sent the details again, so nothing is carried across one.</summary>
    public void Forget() => _kept = null;

    private static string? Blank(string? text) => string.IsNullOrEmpty(text) ? null : text;
}
