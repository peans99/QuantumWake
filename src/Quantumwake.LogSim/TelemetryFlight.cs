namespace Quantumwake.LogSim;

/// <summary>
/// A 130-second loop of one sortie: menu, spawn, walk, seat, power, take-off
/// from a planet pad, out to space, a missile and hits, decoupled for a few
/// seconds, back down to the pad, out of the seat, paid.
/// </summary>
/// <remarks>
/// <para>
/// A pure function of time, so a test can seek to a second and know what it
/// will get. The shapes follow what the real stream showed (docs/telemetry.md):
/// the surface instruments (altitude, radar altitude, heading, vertical speed)
/// turn into <c>float.MaxValue</c> or stop arriving in space, quantum fuel is
/// never sent, hydrogen is a fraction, oxygen runs 0 to 1, and the weapons and
/// countermeasures come in every seated frame.
/// </para>
/// <para>
/// The ship is a Hornet F7C Mk II with made-up entity numbers. Nothing here
/// was measured on a Hornet; it is a plausible ship, not a recorded one.
/// </para>
/// </remarks>
public sealed class TelemetryFlight : ITelemetryScript
{
    public const double Length = 130;

    /// <summary>Where each part of the loop starts, for tests and the control page.</summary>
    public const double Spawn = 8, Seat = 30, PowerOn = 33, LiftOff = 42, GearUp = 50, Space = 62,
        Missile = 75, Hits = 82, Decoupled = 90, Recoupled = 96, Approach = 105, GearDown = 108,
        Touchdown = 118, LeaveSeat = 124, Paid = 126;

    public const long Balance = 1_250_000;
    public const long Payout = 45_000;

    public string Name => "flight (130 s loop)";

    public TelemetryMoment At(double previous, double seconds)
    {
        var t = Loop(seconds);
        var values = new Dictionary<string, object>(StringComparer.Ordinal);
        var sections = new List<string>();
        var events = new List<string>();

        foreach (var (at, type) in Events)
            if (Crossed(previous, seconds, at))
                events.Add(type);

        if (t < Spawn)
            return new TelemetryMoment(false, values, sections, events);

        Actor(t, values);
        if (t >= Seat && t < LeaveSeat)
            Ship(t, values, sections);

        return new TelemetryMoment(true, values, sections, events);
    }

    private static readonly (double At, string Type)[] Events =
    [
        (Spawn, "ACTOR_SPAWN"), (Seat, "ACTOR_ENTER_SEAT"), (LeaveSeat, "ACTOR_LEAVE_SEAT"),
    ];

    private static double Loop(double seconds) => ((seconds % Length) + Length) % Length;

    /// <summary>Whether <paramref name="at"/> (a loop time) fell in (previous, now], counting wraps.</summary>
    private static bool Crossed(double previous, double now, double at)
    {
        if (now <= previous) return false;
        var start = Math.Floor(previous / Length) * Length + at;
        for (var mark = start; mark <= now; mark += Length)
            if (mark > previous) return true;
        return false;
    }

    private static void Actor(double t, Dictionary<string, object> v)
    {
        var seated = t >= Seat && t < LeaveSeat;
        var fighting = t >= Missile && t < Recoupled;
        v["actor.vitals.health.current"] = 100f;
        v["actor.vitals.health.max"] = 100f;
        v["actor.vitals.oxygen.current"] = 1f;
        v["actor.vitals.oxygen.max"] = 1f;
        v["actor.vitals.hunger.current"] = (float)(90 - t * 0.02);
        v["actor.vitals.hunger.max"] = 100f;
        v["actor.vitals.thirst.current"] = (float)(96 - t * 0.015);
        v["actor.vitals.thirst.max"] = 100f;
        v["actor.vitals.body_temperature.current"] = 36.5f;
        v["actor.vitals.body_temperature.max"] = 100f;
        v["actor.vitals.heart_rate"] = (float)((fighting ? 112 : 68) + 2 * Math.Sin(t));
        v["actor.vitals.gravity"] = 1f;
        v["actor.vitals.pressure"] = 1f;
        v["actor.environment.external_temperature"] = 22f;
        v["actor.environment.breathable_atmosphere"] = true;
        v["actor.state.locomotion"] = seated ? "SEATED" : "ON_FOOT";
        if (seated)
        {
            v["actor.state.crew_role"] = "PILOT";
            v["actor.state.seat_name"] = "ANVL_Hornet_F7C_Mk2_Pilot_Seat_9000000002";
        }
        v["actor.state.uec_balance"] = t >= Paid ? Balance + Payout : Balance;
    }

    private static void Ship(double t, Dictionary<string, object> v, List<string> sections)
    {
        const string s = "vehicle.state.";
        v[s + "name"] = "ANVL_Hornet_F7C_Mk2_9000000001";
        v[s + "class_name"] = "ANVL_Hornet_F7C_Mk2";
        v[s + "type"] = "SPACESHIP";
        sections.Add(s + "flight");

        var powered = t >= PowerOn;
        foreach (var system in new[] { "powerplants", "engines", "weapons", "coolers", "life_support", "gravity_generators", "sensors", "shield_generators", "shield_emitters" })
            v[s + "power." + system] = powered;
        sections.Add(s + "power");

        // Annunciators: off until power, then nominal, with the warnings the
        // real stream showed - prox near the ground, thr while the gear moves.
        string Lamp(bool warn, string level = "MAJOR_ON") => !powered ? "OFF" : warn ? level : "NOMINAL";
        v[s + "annunciators.pwr"] = Lamp(false);
        v[s + "annunciators.wpn"] = Lamp(false);
        v[s + "annunciators.cool"] = Lamp(false);
        v[s + "annunciators.radr"] = Lamp(false);
        v[s + "annunciators.qdrv"] = Lamp(false);
        v[s + "annunciators.thr"] = Lamp(In(t, GearUp, GearUp + 6) || In(t, GearDown, GearDown + 5));
        v[s + "annunciators.prox"] = Lamp(In(t, LiftOff, LiftOff + 4) || In(t, Touchdown - 4, Touchdown));
        v[s + "annunciators.misl"] = Lamp(In(t, Missile, Hits), "MAJOR_FLASHING");
        v[s + "annunciators.hit"] = Lamp(In(t, Hits, Hits + 4));
        v[s + "annunciators.shld"] = Lamp(In(t, Hits, Decoupled), "MINOR_ON");

        const string f = s + "flight.";
        v[f + "state.is_landed"] = t < LiftOff || t >= Touchdown;
        v[f + "state.gear"] = t < GearUp ? "DEPLOYED"
            : t < GearUp + 6 ? "RETRACTING"
            : t < GearDown ? "RETRACTED"
            : t < GearDown + 5 ? "DEPLOYING"
            : "DEPLOYED";

        foreach (var ifcs in new[] { "ifcs_core", "ifcs_esp", "ifcs_gravity_compensation", "ifcs_g_safe", "ifcs_stability", "ifcs_speed_limiter", "ifcs_proximity_assist", "ifcs_wind_compensation" })
        {
            v[f + "settings." + ifcs + ".enabled"] = true;
            v[f + "settings." + ifcs + ".active"] = powered;
        }
        v[f + "settings.ifcs_coupled.enabled"] = true;
        v[f + "settings.ifcs_coupled.active"] = powered && !In(t, Decoupled, Recoupled);
        v[f + "settings.course_prediction"] = true;
        v[f + "settings.ifcs_spacebreak_enables_boost"] = true;
        v[s + "lights_enabled"] = powered && (t < Space || t >= Approach);
        // Open while boarding, shut from power-on; made up, like the rest.
        v[s + "doors.open_state"] = t < PowerOn ? "OPENED" : "CLOSED";
        v[s + "doors.lock_state"] = "UNLOCKED";

        var speed = Speed(t);
        v[f + "instruments.speed"] = (float)speed;
        v[f + "instruments.hydrogen_fuel"] = (float)Math.Max(0, 1 - Math.Max(0, t - PowerOn) * 0.0008);
        v[f + "instruments.boost.reserves"] = 1f;
        v[f + "instruments.g_meter.current"] = (float)(t >= LiftOff && t < Touchdown ? 1.2 + 0.6 * Math.Abs(Math.Sin(t / 3)) : 1);
        v[f + "instruments.g_meter.max"] = 9f;

        var height = Height(t);
        if (height is { } h)
        {
            v[f + "instruments.altitude"] = (float)(1250 + h);
            v[f + "instruments.radar_altitude"] = h < 1500 ? (float)h : float.MaxValue;
            v[f + "instruments.heading"] = (float)((140 + t * 0.7) % 360);
            v[f + "instruments.vertical_speed_indicator"] = (float)Climb(t);
            v[f + "instruments.atmospheric_density"] = (float)Math.Max(0, 1.15 * Math.Exp(-h / 8000));
        }
        else
        {
            v[f + "instruments.altitude"] = float.MaxValue;
            v[f + "instruments.radar_altitude"] = float.MaxValue;
        }

        const string w = "weapons.";
        v[w + "settings.gimbals_locked"] = false;
        for (var i = 0; i < 4; i++)
        {
            v[$"{w}weapons[{i}].name"] = $"BEHR_LaserCannon_S2_90000000{10 + i}";
            v[$"{w}weapons[{i}].is_powered"] = powered;
            v[$"{w}weapons[{i}].ready_to_fire"] = powered;
            v[$"{w}weapons[{i}].contained_in_preset"] = true;
        }
        v[w + "countermeasures[0].type"] = "DECOY";
        v[w + "countermeasures[0].amount"] = t >= Missile + 4 ? 46 : t >= Missile + 3 ? 47 : 48;
        v[w + "countermeasures[1].type"] = "NOISE";
        v[w + "countermeasures[1].amount"] = 5;
        sections.Add("weapons");
    }

    private static bool In(double t, double from, double to) => t >= from && t < to;

    /// <summary>Metres above the pad, or null once out of the atmosphere.</summary>
    private static double? Height(double t)
    {
        if (t < LiftOff || t >= Touchdown) return 0;
        if (t < Space) return Math.Pow(t - LiftOff, 2.6) * 2;
        if (t < Approach) return null;
        return Math.Pow(Touchdown - t, 2.6) * 2;
    }

    private static double Climb(double t) =>
        t < LiftOff || t >= Touchdown ? 0
        : t < Space ? 2.6 * 2 * Math.Pow(t - LiftOff, 1.6)
        : -2.6 * 2 * Math.Pow(Touchdown - t, 1.6);

    private static double Speed(double t)
    {
        if (t < LiftOff || t >= Touchdown) return 0;
        if (t < Space) return 4 + (t - LiftOff) * 11;
        if (t < Missile) return 220 + (t - Space) * 70;
        if (t < Recoupled) return 600 + 80 * Math.Sin(t);
        if (t < Approach) return 900;
        return 9 * (Touchdown - t);
    }
}
