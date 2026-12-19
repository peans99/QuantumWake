using System.Globalization;

namespace Quantumwake.Core.Telemetry;

/// <summary>One thing that changed in a recording, under the review topic it answers.</summary>
public sealed record TelemetryCheckLine(DateTimeOffset? At, int Frame, string Topic, string Text);

/// <summary>
/// A recording read against docs/telemetry-review.md's "What to check in
/// game" (1.3.82): the 5.0 fields nothing has been built on yet, each said
/// once when it changes, so an evening can be read against Game.log line by
/// line rather than path by path.
/// </summary>
/// <remarks>
/// Values are composed per topic before comparing - the location as its
/// whole hierarchy, quantum travel as state and destination - because what
/// the review asks is "when did the place change", not "when did index 2's
/// id change". The ETA and distance ride along on a quantum line without
/// making one of their own: they change every frame.
/// </remarks>
public static class TelemetryCheck
{
    public const string Schema = "schema";
    public const string Location = "location";
    public const string Quantum = "quantum";
    public const string Event = "event";
    public const string Mode = "mode";
    public const string Contract = "contract";
    public const string Seat = "seat";
    public const string Balance = "balance";

    public static IReadOnlyList<TelemetryCheckLine> Read(IReadOnlyList<TelemetryRecording.Entry> entries)
    {
        var lines = new List<TelemetryCheckLine>();
        var last = new Dictionary<string, string?>(StringComparer.Ordinal);
        var unknown = new HashSet<string>(StringComparer.Ordinal);

        for (var i = 0; i < entries.Count; i++)
        {
            var frame = TelemetryFrame.Decode(entries[i].Message);
            var at = entries[i].At;

            // A field the table lacks means the game moved on: said once each, first, as it decides how far to trust the rest.
            foreach (var path in frame.Unknown)
                if (unknown.Add(path))
                    lines.Add(new(at, i, Schema, $"field not in the table: {path}"));

            Say(Location, LocationOf(frame));
            Say(Quantum, QuantumOf(frame), QuantumDetail(frame));
            Say(Mode, frame.Text("actor.state.operator_mode"));
            Say(Contract, ContractOf(frame));
            Say(Seat, SeatOf(frame));
            Say(Balance, frame.Long("actor.state.uec_balance")?.ToString("N0", CultureInfo.InvariantCulture));
            Say("crime stat", frame.Long("actor.state.crime_stat")?.ToString(CultureInfo.InvariantCulture));
            Say("handle", frame.Text("actor.state.player_name"));

            for (var e = 0; frame.Text($"events.events[{e}].type") is { } type; e++)
                lines.Add(new(at, i, Event, type));

            void Say(string topic, string? value, string? detail = null)
            {
                // The first frame says where things started, absent ones included.
                if (last.TryGetValue(topic, out var was) && was == value) return;
                last[topic] = value;
                lines.Add(new(at, i, topic, (value ?? "(not sent)") + (detail is null ? "" : "  " + detail)));
            }
        }
        return lines;
    }

    private static string? LocationOf(TelemetryFrame frame)
    {
        var names = new List<string>();
        for (var h = 0; frame.Has($"actor.state.location.hierarchy[{h}]"); h++)
        {
            var name = frame.Text($"actor.state.location.hierarchy[{h}].display_name");
            var id = frame.Text($"actor.state.location.hierarchy[{h}].id");
            names.Add(name is null ? id ?? "?" : id is null ? name : $"{name} [{id}]");
        }
        if (names.Count == 0 && !frame.Has("actor.state.location")) return null;
        var place = names.Count > 0 ? string.Join(" > ", names) : "(no hierarchy)";
        var law = frame.Text("actor.state.location.jurisdiction.display_name") ?? frame.Text("actor.state.location.jurisdiction.id");
        var armistice = frame.Bool("actor.state.location.armistice_zone") ? " · armistice" : "";
        return place + (law is null ? "" : $" · {law}") + armistice;
    }

    private static string? QuantumOf(TelemetryFrame frame)
    {
        if (!frame.Has("vehicle.state.quantum_travel")) return null;
        var state = frame.Text("vehicle.state.quantum_travel.state") ?? "UNSPECIFIED";
        var to = frame.Text("vehicle.state.quantum_travel.destination.display_name") ?? frame.Text("vehicle.state.quantum_travel.destination.id");
        return to is null ? state : $"{state} to {to}";
    }

    private static string? QuantumDetail(TelemetryFrame frame)
    {
        var eta = frame.Float("vehicle.state.quantum_travel.eta_seconds");
        var metres = frame.Values.TryGetValue("vehicle.state.quantum_travel.remaining_distance_m", out var d) && d is double m ? m : (double?)null;
        var parts = new List<string>();
        if (eta is { } s) parts.Add($"ETA {s.ToString("0", CultureInfo.InvariantCulture)} s");
        if (metres is { } r) parts.Add($"{(r / 1e9).ToString("0.###", CultureInfo.InvariantCulture)} Gm left");
        return parts.Count == 0 ? null : "(" + string.Join(", ", parts) + ")";
    }

    private static string? ContractOf(TelemetryFrame frame)
    {
        if (!frame.Has("actor.state.tracked_contract")) return null;
        const string d = "actor.state.tracked_contract.details.";
        var title = frame.Text(d + "title") ?? "(no title)";
        var giver = frame.Text(d + "giver_name");
        var objective = frame.Text(d + "current_objective.text");
        var done = frame.Long(d + "objectives_completed") ?? 0;
        var total = frame.Long(d + "objectives_total");
        var ends = frame.Long(d + "ends_at_unix_ms") is { } ms and > 0
            ? " · ends " + DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("HH:mm:ss", CultureInfo.InvariantCulture) + " UTC"
            : "";
        var revision = frame.Long("actor.state.tracked_contract.revision");
        return $"{title}{(giver is null ? "" : $" ({giver})")}{(total is null ? "" : $" · {done}/{total}")}"
            + $"{(objective is null ? "" : $" · \"{objective}\"")}{ends}{(revision is null ? "" : $" · rev {revision}")}";
    }

    private static string? SeatOf(TelemetryFrame frame)
    {
        var locomotion = frame.Text("actor.state.locomotion");
        var role = frame.Text("actor.state.crew_role");
        var ship = frame.Text("vehicle.state.class_name");
        if (locomotion is null && role is null && ship is null) return null;
        return string.Join(" · ", new[] { locomotion, role, ship }.Where(s => s is not null));
    }
}
