using Quantumwake.Core.Telemetry;

namespace Quantumwake.Data;

/// <summary>The contract the pilot tracks, as the game's telemetry names it (5.0).</summary>
public sealed record TrackedContract(string? Title, string? Giver, string? Objective, long? Done, long? Total, DateTimeOffset? EndsAt);

/// <summary>
/// What Star Citizen 5.0's telemetry says outright about where the pilot is
/// and what they are doing (1.4.4), for the Now page to show instead of what
/// the logs let it infer. Every field is null when the stream did not send
/// it - 5.0's location, law, crime stat and tracked contract have not been
/// seen in a real stream yet, so the page keeps the logs' reading, with its
/// confidence, until they are.
/// </summary>
/// <param name="Place">Outermost first: "Stanton", "ArcCorp", "Area18".</param>
/// <param name="Mode">The operator mode as sent: MINING, SALVAGE, SCANNING, COMBAT, ...</param>
public sealed record GameSays(
    IReadOnlyList<string> Place,
    string? Law,
    bool? Armistice,
    long? CrimeStat,
    string? Mode,
    TrackedContract? Contract)
{
    public static GameSays? From(TelemetryFrame? frame)
    {
        if (frame is null || !frame.Sections.Contains("actor")) return null;
        var place = new List<string>();
        for (var h = 0; frame.Has($"actor.state.location.hierarchy[{h}]"); h++)
            if ((frame.Text($"actor.state.location.hierarchy[{h}].display_name") ?? frame.Text($"actor.state.location.hierarchy[{h}].id")) is { Length: > 0 } name)
                place.Add(name);
        const string at = "actor.state.location.";
        var law = frame.Text(at + "jurisdiction.display_name") ?? frame.Text(at + "jurisdiction.id");
        // Protobuf never sends a false, so outside a zone looks exactly like
        // a stream that does not say: only "inside" can be stated.
        bool? armistice = frame.Bool(at + "armistice_zone") ? true : null;
        var mode = frame.Text("actor.state.operator_mode") is { Length: > 0 } m and not "UNSPECIFIED" ? m : null;
        var says = new GameSays(place, law, armistice, frame.Long("actor.state.crime_stat"), mode, ContractOf(frame));
        return says.Place.Count == 0 && says.Law is null && says.Armistice is null && says.CrimeStat is null && says.Mode is null && says.Contract is null
            ? null : says;
    }

    private static TrackedContract? ContractOf(TelemetryFrame frame)
    {
        const string d = "actor.state.tracked_contract.details.";
        if (!frame.Has("actor.state.tracked_contract") || frame.Text(d + "title") is not { Length: > 0 } title) return null;
        DateTimeOffset? ends = frame.Long(d + "ends_at_unix_ms") is { } ms and > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : null;
        return new TrackedContract(title, frame.Text(d + "giver_name"), frame.Text(d + "current_objective.text"),
            frame.Long(d + "objectives_completed"), frame.Long(d + "objectives_total"), ends);
    }
}
