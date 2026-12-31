using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Quantumwake.Core.Locations;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>
/// The guns in a frame by the names the game shows (1.2.141), for the POWER
/// page's gun row.
/// </summary>
/// <remarks>
/// The stream names each weapon by its entity, <c>AMRS_LaserCannon_S3_&lt;id&gt;</c>
/// on the Hull B recorded on 2026-11-29 (docs/telemetry.md): the item's class
/// with the entity number on the end. With the number off, the class is the
/// same one the install's catalogue is keyed on, so the page can say what the
/// pilot would read in a shop rather than a record name. One lookup per class
/// for the life of the app: the stream sends the same guns sixteen times a
/// second, and a renamed item only comes with a patch, which means a restart.
/// </remarks>
public sealed partial class TelemetryGuns
{
    private readonly ConcurrentDictionary<string, string> _names = new(StringComparer.OrdinalIgnoreCase);

    // Six digits at least, as LiveSessionService's entity rule: a class that
    // itself ends in a number (_01) keeps it. Entity ids run to twelve.
    [GeneratedRegex(@"_\d{6,}$")]
    private static partial Regex EntityNumber();

    /// <summary>The item class under a weapon's entity name.</summary>
    public static string ClassOf(string entity) => EntityNumber().Replace(entity, "");

    /// <summary>Class to shown name, for every gun the frame lists; empty without a frame or a resolver.</summary>
    public IReadOnlyDictionary<string, string> Names(TelemetryFrame? frame, Func<string, string>? itemName)
    {
        var names = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        if (frame is null || itemName is null) return names;
        for (var i = 0; frame.Text($"weapons.weapons[{i}].name") is { Length: > 0 } entity; i++)
        {
            var cls = ClassOf(entity);
            if (names.ContainsKey(cls)) continue;
            var name = _names.GetOrAdd(cls, c => itemName(c) is { Length: > 0 } n ? n : c);
            // A name that is only the class again tells the page nothing it
            // could not work out itself; leave it to say the class plainly.
            if (!name.Equals(cls, StringComparison.OrdinalIgnoreCase)) names[cls] = name;
        }
        return names;
    }
}

/// <summary>
/// Whether the pilot is down (1.2.141), from the stream's own events.
/// </summary>
/// <remarks>
/// <para>
/// The stream carries <c>ACTOR_DOWNED</c> as an event, not a state: by its
/// shape a single frame says it happened, and nothing in the actor's state
/// says it is still so. The page polls a few times a second and would miss a
/// one-frame event, so it is held here: down from the event until the pilot
/// spawns, respawns, dies or takes a seat - a downed pilot cannot sit, so a
/// seat means a medic got there - or <see cref="HoldFor"/> passes, which
/// keeps a revive nobody announced from holding the page for ever.
/// </para>
/// <para>
/// None of the events has been seen in a real stream yet: the 2026-11-29
/// evening sent no <c>events</c> section at all, and nobody was downed.
/// Until one is, this is the field's name taken at its word.
/// </para>
/// </remarks>
public sealed class TelemetryDowned
{
    public static readonly TimeSpan HoldFor = TimeSpan.FromMinutes(5);
    private DateTimeOffset? _at;

    public void See(TelemetryFrame frame, DateTimeOffset now)
    {
        for (var i = 0; frame.Text($"events.events[{i}].type") is { } type; i++)
        {
            if (type == "ACTOR_DOWNED") _at = now;
            else if (type is "ACTOR_SPAWN" or "ACTOR_RESPAWN" or "ACTOR_DEAD" or "ACTOR_ENTER_SEAT") _at = null;
        }
    }

    /// <summary>When the pilot went down, while that still stands.</summary>
    public DateTimeOffset? Since(DateTimeOffset now) => _at is { } at && now - at < HoldFor ? at : null;

    public void Clear() => _at = null;
}

/// <summary>
/// The quantum jump in hand, or the last one (1.4.65), for the MFD's QUANTUM
/// page: where it started, where it goes, how far it was and how it ended.
/// </summary>
/// <remarks>
/// <para>
/// The stream says where the drive is going and how far and how long is left,
/// fifteen times a second, but never where the jump began. Worse, once the
/// ship is travelling the pilot's location shrinks to the system alone: on
/// 2026-12-29 a jump from the Stanton Gateway read "Nyx System" five seconds
/// in. So the start is the place last seen before the drive spooled, held
/// from then on. A location of the system and its star only is open space,
/// and is kept as no place rather than as the star.
/// </para>
/// <para>
/// The distance at the start is the largest seen this jump, so a bar drawn
/// from it starts at nothing however late the first figure arrives. One jump
/// that evening, to the Nyx Gateway, came with no destination at all; the
/// place the ship arrives at names it instead, once the location says where.
/// A jump given up with more than <see cref="TelemetryWatch.ArrivalEtaSeconds"/>
/// still to go stopped short, as one did at 04:17 with 138 s left.
/// </para>
/// </remarks>
public sealed class TelemetryQuantumLeg
{
    /// <summary>How long a drive gone silent mid-jump is believed, before the jump is called over.</summary>
    public static readonly TimeSpan LostAfter = TimeSpan.FromSeconds(30);

    /// <summary>How soon after arriving the location may still name a jump that came unnamed: it took 2.5 s on 2026-12-29.</summary>
    public static readonly TimeSpan NamedWithin = TimeSpan.FromSeconds(20);

    /// <summary>A jump as the page draws it. Times are this PC's.</summary>
    public sealed record Leg(
        string? From, string? System, string? To, DateTimeOffset StartedAt,
        DateTimeOffset? TravelledAt = null, double? StartMetres = null, double? StartEta = null,
        DateTimeOffset? EndedAt = null, bool? Arrived = null);

    private string? _place, _system;
    private Leg? _leg, _before;
    private double? _lastEta;
    private DateTimeOffset _heardAt;

    public void See(TelemetryFrame frame, DateTimeOffset now)
    {
        var travelling = _leg is { EndedAt: null };
        if (frame.Sections.Contains("actor.state"))
            Where(frame, travelling, now);

        var state = frame.Text("vehicle.state.quantum_travel.state");
        if (state is null)
        {
            // A frame without the drive is no news, unless the silence lasts.
            if (travelling && now - _heardAt > LostAfter)
            {
                if (_leg!.TravelledAt is null) _leg = _before;
                else End(now);
            }
            return;
        }
        _heardAt = now;
        var to = frame.Text("vehicle.state.quantum_travel.destination.display_name");

        if (state is "ALIGNING" or "TRAVELING")
        {
            if (!travelling)
            {
                _before = _leg;
                _leg = new Leg(_place, _system, to, now);
                _lastEta = null;
            }
            if (to is not null && _leg!.To != to) _leg = _leg with { To = to };
            if (state != "TRAVELING") return;

            var eta = Number(frame, "vehicle.state.quantum_travel.eta_seconds");
            var left = Number(frame, "vehicle.state.quantum_travel.remaining_distance_m");
            _leg = _leg! with
            {
                TravelledAt = _leg.TravelledAt ?? now,
                StartMetres = left > 0 ? Math.Max(_leg.StartMetres ?? 0, left.Value) : _leg.StartMetres,
                StartEta = eta > 0 ? Math.Max(_leg.StartEta ?? 0, eta.Value) : _leg.StartEta,
            };
            if (eta is not null) _lastEta = eta;
            return;
        }

        if (!travelling) return;
        // Lined up and let go without travelling is no jump at all: the
        // last real one is still the last jump.
        if (_leg!.TravelledAt is null) { _leg = _before; return; }
        End(now);
    }

    /// <summary>The jump in hand, or the last one; null before the first.</summary>
    public Leg? Now() => _leg;

    /// <summary>
    /// Whether the pilot is in a jump and where to (1.4.73): the drive's own
    /// word over the log's. The log only knows a route was picked, and holds
    /// that until an inventory is opened, so the page said "in quantum" to
    /// somebody parked at the station; and it gives the target as a number.
    /// </summary>
    /// <param name="routeAt">When the log's route was picked; an arrival before it ends nothing.</param>
    /// <param name="driveSaid">The current frame has the drive's state, so no jump in hand means no jump.</param>
    public static (bool Travelling, string? To, string? ToId) Travel(
        bool logTravelling, string? logTo, string? logToId, DateTimeOffset? routeAt, bool driveSaid, Leg? leg)
    {
        if (LocationResolver.IsNumbered(logToId)) (logTo, logToId) = (null, null);
        // The leg's name is this hop's, which on a route of several is not
        // the log's destination, so the log's id does not go with it.
        if (leg is { EndedAt: null })
            return leg.To is null || leg.To == logTo ? (true, logTo, logToId) : (true, leg.To, null);
        var arrived = leg is { Arrived: true, EndedAt: { } ended } && (routeAt is null || ended > routeAt);
        return !logTravelling || driveSaid || arrived ? (false, null, null) : (true, logTo, logToId);
    }

    public void Clear() { _leg = null; _before = null; _place = null; _system = null; _lastEta = null; }

    private void End(DateTimeOffset now)
    {
        _leg = _leg! with { EndedAt = now, Arrived = _lastEta is <= TelemetryWatch.ArrivalEtaSeconds };
        _lastEta = null;
    }

    private void Where(TelemetryFrame frame, bool travelling, DateTimeOffset now)
    {
        var names = new List<string>();
        for (var h = 0; frame.Text($"actor.state.location.hierarchy[{h}].display_name") is { Length: > 0 } name; h++)
            names.Add(name);
        if (names.Count == 0) return;
        // Held through the jump: the hierarchy shrinks to the system in flight.
        if (travelling) return;
        var system = names[0].EndsWith(" System", StringComparison.Ordinal) ? names[0][..^" System".Length] : names[0];
        // System and star only: open space, by the page's own rule.
        var (kind, chain) = NowWhere.Read(names);
        var place = kind == NowWhere.InSpace ? null : chain[^1];
        // A jump that came with no destination is named by where it ended,
        // if the location says so soon after: later, the pilot has moved on.
        if (_leg is { EndedAt: { } ended, To: null, Arrived: true } && now - ended <= NamedWithin && place is not null && place != _leg.From)
            _leg = _leg with { To = place };
        (_place, _system) = (place, system);
    }

    private static double? Number(TelemetryFrame frame, string path) =>
        frame.Values.TryGetValue(path, out var v) ? v switch { float f => f, double d => d, _ => null } : null;
}
