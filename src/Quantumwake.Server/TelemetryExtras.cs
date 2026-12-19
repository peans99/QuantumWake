using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using Quantumwake.Core.Telemetry;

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
