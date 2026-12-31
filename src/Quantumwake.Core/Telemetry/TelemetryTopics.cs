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
/// Only things that change a few times an evening: the game's own state
/// (menu, loading, in game, and the mode, from 1.4.6), the ship, the seat, the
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
    /// <summary>Main menu, loading or in game, the mode and the pause menu (1.4.6), from 5.0's game block.</summary>
    public const string Game = "game";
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
    public static readonly string[] All = [Game, Ship, Seat, Mode, Place, Law, Quantum, Contract, Crime, Lights, Countermeasures];

    private static readonly string[] AnnunciatorNames = ["misl", "hit", "prox", "radr", "shld", "pwr", "thr", "wpn", "cool", "qdrv"];

    /// <summary>Every topic's current value in the frame.</summary>
    public static Dictionary<string, string?> Read(TelemetryFrame frame, TrackedContract? contract) => new(StringComparer.Ordinal)
    {
        [Game] = GamePhase.Of(frame)?.Describe(),
        [Ship] = frame.Text("vehicle.state.class_name"),
        [Seat] = SeatOf(frame),
        [Mode] = frame.Text("actor.state.operator_mode"),
        [Place] = PlaceOf(frame),
        [Law] = LawOf(frame),
        [Quantum] = QuantumOf(frame),
        [Contract] = ContractOf(contract),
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

    /// <summary>Whether the frame carries an event of any kind, one the schema cannot name included.</summary>
    public static bool HasEvents(TelemetryFrame frame) =>
        frame.Sections.Any(s => s.StartsWith("events.events", StringComparison.Ordinal));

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

    /// <summary>The tracked contract in one line; from <see cref="ContractMemory"/>, since a frame alone rarely carries it.</summary>
    public static string? ContractOf(TrackedContract? contract)
    {
        if (contract is null) return null;
        var ends = contract.EndsAt is { } at
            ? " · ends " + at.UtcDateTime.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture) + " UTC"
            : "";
        return $"{contract.Title ?? "(no title)"}{(contract.Giver is null ? "" : $" ({contract.Giver})")}"
            + $"{(contract.Total is null ? "" : $" · {contract.Done ?? 0}/{contract.Total}")}"
            + $"{(contract.Objective is null ? "" : $" · \"{contract.Objective}\"")}{ends}";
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
