using System.Globalization;

namespace Quantumwake.Core.Telemetry;

/// <summary>
/// The parts of a frame worth keeping a history of (1.4.2), each composed
/// into one line of text: what the logbook writes when it changes.
/// <see cref="TelemetryCheck"/> says more about the same fields - ids, the
/// contract's revision, a jump's ETA - because it is for checking a
/// recording; this is for reading back an evening.
/// </summary>
/// <remarks>
/// <para>
/// Only things that change a few times an evening: the ship, the seat, the
/// activity, the place, the law, quantum travel, the tracked contract, the
/// crime stat, the warning lights and the countermeasures left. Gauges that
/// move every frame (speed, fuel, temperatures) are not here - they would
/// make a log of noise - and a quantum jump's ETA rides with nothing.
/// </para>
/// <para>
/// A topic the frame does not carry is null, and a change to null is a
/// change: leaving the seat clears the ship, and the logbook says so.
/// </para>
/// </remarks>
public static class TelemetryTopics
{
    public const string Ship = "ship";
    public const string Seat = "seat";
    public const string Mode = "mode";
    public const string Place = "place";
    public const string Law = "law";
    public const string Quantum = "quantum";
    public const string Contract = "contract";
    public const string Crime = "crime";
    public const string Lights = "lights";
    public const string Countermeasures = "countermeasures";

    /// <summary>The topics in the order they are written.</summary>
    public static readonly string[] All = [Ship, Seat, Mode, Place, Law, Quantum, Contract, Crime, Lights, Countermeasures];

    private static readonly string[] AnnunciatorNames = ["misl", "hit", "prox", "radr", "shld", "pwr", "thr", "wpn", "cool", "qdrv"];

    /// <summary>Every topic's current value in the frame.</summary>
    public static Dictionary<string, string?> Read(TelemetryFrame frame) => new(StringComparer.Ordinal)
    {
        [Ship] = frame.Text("vehicle.state.class_name"),
        [Seat] = SeatOf(frame),
        [Mode] = frame.Text("actor.state.operator_mode"),
        [Place] = PlaceOf(frame),
        [Law] = LawOf(frame),
        [Quantum] = QuantumOf(frame),
        [Contract] = ContractOf(frame),
        [Crime] = frame.Long("actor.state.crime_stat")?.ToString(CultureInfo.InvariantCulture),
        [Lights] = LightsOf(frame),
        [Countermeasures] = CountermeasuresOf(frame),
    };

    /// <summary>The events in this frame: death, downed, spawn and the rest.</summary>
    public static IEnumerable<string> Events(TelemetryFrame frame)
    {
        for (var e = 0; frame.Text($"events.events[{e}].type") is { } type; e++)
            yield return type;
    }

    private static string? SeatOf(TelemetryFrame frame)
    {
        var locomotion = frame.Text("actor.state.locomotion");
        var role = frame.Text("actor.state.crew_role");
        if (locomotion is null && role is null) return null;
        return string.Join(" · ", new[] { locomotion, role }.Where(s => s is not null));
    }

    /// <summary>The location hierarchy, outermost first: "Stanton > Port Tressler".</summary>
    public static string? PlaceOf(TelemetryFrame frame)
    {
        var names = new List<string>();
        for (var h = 0; frame.Has($"actor.state.location.hierarchy[{h}]"); h++)
        {
            var name = frame.Text($"actor.state.location.hierarchy[{h}].display_name");
            var id = frame.Text($"actor.state.location.hierarchy[{h}].id");
            names.Add(name ?? id ?? "?");
        }
        return names.Count > 0 ? string.Join(" > ", names) : null;
    }

    private static string? LawOf(TelemetryFrame frame)
    {
        var law = frame.Text("actor.state.location.jurisdiction.display_name") ?? frame.Text("actor.state.location.jurisdiction.id");
        var armistice = frame.Bool("actor.state.location.armistice_zone");
        if (law is null && !armistice) return null;
        return (law ?? "?") + (armistice ? " · armistice" : "");
    }

    public static string? QuantumOf(TelemetryFrame frame)
    {
        if (!frame.Has("vehicle.state.quantum_travel")) return null;
        var state = frame.Text("vehicle.state.quantum_travel.state") ?? "UNSPECIFIED";
        var to = frame.Text("vehicle.state.quantum_travel.destination.display_name") ?? frame.Text("vehicle.state.quantum_travel.destination.id");
        return to is null ? state : $"{state} to {to}";
    }

    public static string? ContractOf(TelemetryFrame frame)
    {
        if (!frame.Has("actor.state.tracked_contract")) return null;
        const string d = "actor.state.tracked_contract.details.";
        var title = frame.Text(d + "title") ?? "(no title)";
        var giver = frame.Text(d + "giver_name");
        var objective = frame.Text(d + "current_objective.text");
        var done = frame.Long(d + "objectives_completed") ?? 0;
        var total = frame.Long(d + "objectives_total");
        var ends = frame.Long(d + "ends_at_unix_ms") is { } ms and > 0
            ? " · ends " + DateTimeOffset.FromUnixTimeMilliseconds(ms).UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC"
            : "";
        return $"{title}{(giver is null ? "" : $" ({giver})")}{(total is null ? "" : $" · {done}/{total}")}"
            + $"{(objective is null ? "" : $" · \"{objective}\"")}{ends}";
    }

    /// <summary>The lights that are lit - anything but off or nominal - as "misl MAJOR_FLASHING, hit MINOR".</summary>
    private static string? LightsOf(TelemetryFrame frame)
    {
        var lit = AnnunciatorNames
            .Select(n => (Name: n, State: frame.Text($"vehicle.state.annunciators.{n}")))
            .Where(x => x.State is not null and not "OFF" and not "NOMINAL" and not "UNSPECIFIED")
            .Select(x => $"{x.Name} {x.State}")
            .ToList();
        if (lit.Count > 0) return string.Join(", ", lit);
        return frame.Has("vehicle.state.annunciators") ? "none" : null;
    }

    /// <summary>Countermeasures left by type: "DECOY 8 · NOISE 4". A drop is a launch, a rise a rearm.</summary>
    private static string? CountermeasuresOf(TelemetryFrame frame)
    {
        var parts = new List<string>();
        for (var i = 0; frame.Has($"weapons.countermeasures[{i}]"); i++)
            parts.Add($"{frame.Text($"weapons.countermeasures[{i}].type") ?? "?"} {frame.Long($"weapons.countermeasures[{i}].amount") ?? 0}");
        return parts.Count > 0 ? string.Join(" · ", parts) : null;
    }
}
