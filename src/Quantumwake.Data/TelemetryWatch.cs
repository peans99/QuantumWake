using Quantumwake.Core.Telemetry;

namespace Quantumwake.Data;

/// <summary>
/// Callouts from the game's telemetry stream (1.2.74): warnings the game
/// itself reports, so they need no screen reading.
/// </summary>
/// <remarks>
/// <para>
/// Each callout is said once when its condition starts, and again only after
/// the condition has gone away and come back. A missile warning that flashes
/// for ten seconds is one "Missile inbound", and hydrogen hovering at 20% is
/// one "Hydrogen low", not one a frame. The re-arm points sit apart from the
/// trigger points so a value wobbling across a line does not repeat it.
/// </para>
/// <para>
/// What is known about the values (docs/telemetry.md): the annunciators run
/// NOMINAL / OFF / MINOR / MAJOR, on or flashing, and on a quiet Hull B
/// take-off HIT and MISL never left NOMINAL. Which level the game shows for a
/// real lock or a real hit has not been seen yet, so any lit level counts.
/// Hydrogen is a fraction (1 down to 0.999 was measured), oxygen runs 0 to 1
/// out of a max of 1.
/// </para>
/// <para>
/// A stale or missing frame says nothing and changes nothing; a different ship
/// starts its own hydrogen count, so a fresh ship at 15% still gets its call.
/// </para>
/// </remarks>
public sealed class TelemetryWatch
{
    public const string HitKind = "hit";
    public const string FuelKind = "fuel";
    public const string OxygenKind = "oxygen";
    public const string MissileKind = "missile";
    public const string SuitKind = "suit";

    public const string MissileText = "Missile inbound";
    public const string HitText = "Taking hits";
    public const string FuelText = "Hydrogen low";
    public const string OxygenText = "Oxygen low";
    public const string SuitText = "Outside suit range";

    /// <summary>How long the air must be back within the suit's range before leaving it again is said again.</summary>
    public static readonly TimeSpan SuitRearm = TimeSpan.FromSeconds(20);

    /// <summary>Below this fraction, hydrogen is low; it re-arms above <see cref="FuelRearm"/>.</summary>
    public const double FuelLow = 0.20, FuelRearm = 0.30;

    /// <summary>Below this fraction of max, oxygen is low; it re-arms above <see cref="OxygenRearm"/>.</summary>
    public const double OxygenLow = 0.25, OxygenRearm = 0.50;

    /// <summary>How long a warning light must stay dark before it may be said again.</summary>
    public static readonly TimeSpan MissileRearm = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan HitRearm = TimeSpan.FromSeconds(15);

    private readonly Lamp _missile = new(MissileKind, MissileText, MissileRearm);
    private readonly Lamp _hit = new(HitKind, HitText, HitRearm);
    private bool _fuelSaid, _oxygenSaid, _suitSaid;
    private DateTimeOffset? _suitOkSince;
    private string? _ship;

    public IReadOnlyList<CombatCallout> See(TelemetryFrame? frame, DateTimeOffset at)
    {
        if (frame is null)
            return [];

        var said = new List<CombatCallout>();
        var ship = frame.Text("vehicle.state.name");
        if (ship != _ship)
        {
            _ship = ship;
            _fuelSaid = false;
        }

        if (ship is not null)
        {
            _missile.See(Lit(frame.Text("vehicle.state.annunciators.misl")), at, said);
            _hit.See(Lit(frame.Text("vehicle.state.annunciators.hit")), at, said);

            // Only from a value that arrived. A missing one could be an empty
            // tank the game left out as 0, but it is as likely a vehicle with
            // no hydrogen at all, and a false "Hydrogen low" in every ground
            // vehicle would teach the pilot to ignore the real one. An empty
            // tank was said at 20% on its way down.
            if (frame.Float("vehicle.state.flight.instruments.hydrogen_fuel") is { } hydrogen)
            {
                if (!_fuelSaid && hydrogen < FuelLow)
                {
                    _fuelSaid = true;
                    said.Add(new CombatCallout(at, FuelKind, FuelText));
                }
                else if (_fuelSaid && hydrogen > FuelRearm)
                {
                    _fuelSaid = false;
                }
            }
        }

        if (frame.Float("actor.vitals.oxygen.max") is > 0f and var max)
        {
            var oxygen = (frame.Float("actor.vitals.oxygen.current") ?? 0f) / max;
            if (!_oxygenSaid && oxygen < OxygenLow)
            {
                _oxygenSaid = true;
                said.Add(new CombatCallout(at, OxygenKind, OxygenText));
            }
            else if (_oxygenSaid && oxygen > OxygenRearm)
            {
                _oxygenSaid = false;
            }
        }

        return said;
    }

    /// <summary>
    /// The suit check from the live snapshot (1.2.78): "cold" or "hot" is said
    /// once, and again only after the air has been back within range for
    /// <see cref="SuitRearm"/>, so stepping in and out of a doorway is one call.
    /// No verdict (no suit known, no reading) changes nothing.
    /// </summary>
    public IReadOnlyList<CombatCallout> SeeSuit(string? verdict, DateTimeOffset at)
    {
        if (verdict is "cold" or "hot")
        {
            _suitOkSince = null;
            if (_suitSaid) return [];
            _suitSaid = true;
            return [new CombatCallout(at, SuitKind, SuitText)];
        }
        if (verdict == "ok")
        {
            _suitOkSince ??= at;
            if (_suitSaid && at - _suitOkSince >= SuitRearm) _suitSaid = false;
        }
        return [];
    }

    /// <summary>Any lit level, steady or flashing, minor or major.</summary>
    public static bool Lit(string? state) => state is not null && state.StartsWith("MINOR", StringComparison.Ordinal)
        || state is not null && state.StartsWith("MAJOR", StringComparison.Ordinal);

    /// <summary>A warning light: said when it comes on, re-armed once it has been dark for a while.</summary>
    private sealed class Lamp(string kind, string text, TimeSpan rearm)
    {
        private bool _said;
        private DateTimeOffset? _darkSince;

        public void See(bool lit, DateTimeOffset at, List<CombatCallout> said)
        {
            if (lit)
            {
                _darkSince = null;
                if (_said) return;
                _said = true;
                said.Add(new CombatCallout(at, kind, text));
                return;
            }

            _darkSince ??= at;
            if (_said && at - _darkSince >= rearm)
                _said = false;
        }
    }
}
