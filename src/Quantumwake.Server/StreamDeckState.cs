using Quantumwake.Core.Telemetry;

namespace Quantumwake.Server;

/// <summary>
/// Which deck keys the game's telemetry can light, and how they stand now
/// (1.2.73).
/// </summary>
/// <remarks>
/// <para>
/// A key is lit "on" when the thing it switches is on, "off" when it is off,
/// and "moving" while gear or VTOL is on its way. A key whose state is not in
/// the frame (no ship, telemetry off, a value not sent) gets no entry, and the
/// plugin draws it exactly as before: no light is better than a wrong one.
/// </para>
/// <para>
/// What has been seen in a real stream (docs/telemetry.md): the gear and the
/// VTOL moving on a Hull B take-off, and every other value here sitting still
/// at "on". The meanings below are the stream's own field names, so a light
/// that turns out the wrong way round shows a wrong colour, never a wrong
/// press - the key presses its key exactly as it did without a light.
/// </para>
/// <para>
/// proto3 leaves a false out, so a value missing from a message that did
/// arrive is "off"; a value missing because its message is missing is unknown.
/// That is why each entry names the section that has to be there.
/// </para>
/// </remarks>
public static class StreamDeckState
{
    private sealed record Light(string Section, Func<TelemetryFrame, string?> Read);

    private static string? Deployment(TelemetryFrame f, string path) => f.Text(path) switch
    {
        "DEPLOYED" => "on",
        "RETRACTED" => "off",
        "DEPLOYING" or "RETRACTING" => "moving",
        _ => null,
    };

    private static string OnOff(bool on) => on ? "on" : "off";

    private const string Flight = "vehicle.state.flight";
    private const string Power = "vehicle.state.power";

    private static readonly Light Gear = new(Flight, f => Deployment(f, "vehicle.state.flight.state.gear"));
    private static readonly Light PowerPlant = new(Power, f => OnOff(f.Bool("vehicle.state.power.powerplants")));

    // Declared before the table: a static field below it is still null there.
    private const string Doors = "vehicle.state.doors";

    /// <summary>UNSPECIFIED, the proto3 default left out, is unknown rather than either.</summary>
    private static string? Either(TelemetryFrame f, string path, string on, string off) =>
        f.Text(path) is { } value && value == on ? "on" : f.Text(path) == off ? "off" : null;

    private static readonly Light DoorsOpen = new(Doors, f => Either(f, Doors + ".open_state", "OPENED", "CLOSED"));
    private static readonly Light DoorsLocked = new(Doors, f => Either(f, Doors + ".lock_state", "LOCKED", "UNLOCKED"));
    private static readonly IReadOnlyDictionary<string, Light> Lights = new Dictionary<string, Light>(StringComparer.Ordinal)
    {
        ["spaceship_movement/v_toggle_landing_system"] = Gear,
        ["spaceship_movement/v_deploy_landing_system"] = Gear,
        ["spaceship_movement/v_retract_landing_system"] = Gear,
        ["spaceship_movement/v_vtol_toggle"] = new(Flight, f => Deployment(f, "vehicle.state.flight.state.vtol")),
        // "Decouple" lit means decoupled: the key's own word, not the IFCS mode's.
        ["spaceship_movement/v_ifcs_vector_decoupling_toggle"] = new("vehicle.state.flight.settings",
            f => OnOff(!f.Bool("vehicle.state.flight.settings.ifcs_coupled.active"))),
        ["lights_controller/v_lights"] = new("vehicle.state", f => OnOff(f.Bool("vehicle.state.lights_enabled"))),
        ["spaceship_weapons/v_weapon_gimbals_state_toggle"] = new("weapons.settings", f => OnOff(f.Bool("weapons.settings.gimbals_locked"))),
        ["spaceship_weapons/v_weapon_staggered_fire_toggle"] = new("weapons.settings", f => OnOff(f.Bool("weapons.settings.staggered_fire"))),
        ["spaceship_power/v_power_toggle"] = PowerPlant,
        ["spaceship_power/v_power_toggle_thrusters"] = new(Power, f => OnOff(f.Bool("vehicle.state.power.engines"))),
        ["spaceship_power/v_power_toggle_shields"] = new(Power, f => OnOff(f.Bool("vehicle.state.power.shield_generators"))),
        ["spaceship_power/v_power_toggle_weapons"] = new(Power, f => OnOff(f.Bool("vehicle.state.power.weapons"))),
        ["seat_general/v_light_amplification_toggle"] = new("vehicle.state.flight.settings",
            f => OnOff(f.Bool("vehicle.state.flight.settings.flight_light_amplification"))),
        // The flight assists (1.2.83), for the MFD's FLIGHT page and the deck.
        // Each is an {enabled, active} pair; enabled is read as the pilot's
        // switch. A Hull B on 4.10.3 sent proximity assist enabled with no
        // active at all, sitting on a pad, and G-safe carries its own "disabled
        // by boost" flag - both say active is the assist acting at that moment,
        // which a switch's lamp should not follow.
        ["spaceship_movement/v_ifcs_toggle_gforce_safety"] = Assist("ifcs_g_safe"),
        ["spaceship_movement/v_ifcs_toggle_esp"] = Assist("ifcs_esp"),
        ["spaceship_movement/v_ifcs_speed_limiter_toggle"] = Assist("ifcs_speed_limiter"),
        ["spaceship_movement/v_ifcs_proximity_assist_toggle"] = Assist("ifcs_proximity_assist"),
        // The doors (1.2.117): lit when they stand open, and the lock keys
        // when locked. One state for the whole ship, as the stream sends it;
        // not yet seen changing in a real stream, so taken at the field names.
        ["spaceship_general/v_toggle_all_doors"] = DoorsOpen,
        ["spaceship_general/v_open_all_doors"] = DoorsOpen,
        ["spaceship_general/v_close_all_doors"] = DoorsOpen,
        ["spaceship_general/v_toggle_all_doorlocks"] = DoorsLocked,
        ["spaceship_general/v_lock_all_doors"] = DoorsLocked,
        ["spaceship_general/v_unlock_all_doors"] = DoorsLocked,
        // Where the game keeps them now (1.3.64): the same six moved to
        // seat_general, and a key is lit by the action it was matched to.
        ["seat_general/v_toggle_all_doors"] = DoorsOpen,
        ["seat_general/v_open_all_doors"] = DoorsOpen,
        ["seat_general/v_close_all_doors"] = DoorsOpen,
        ["seat_general/v_toggle_all_doorlocks"] = DoorsLocked,
        ["seat_general/v_lock_all_doors"] = DoorsLocked,
        ["seat_general/v_unlock_all_doors"] = DoorsLocked,
    };


    private static Light Assist(string name) => new("vehicle.state.flight.settings",
        f => OnOff(f.Bool($"vehicle.state.flight.settings.{name}.enabled")));

    /// <summary>A figure a key shows (1.2.82), and whether it is low.</summary>
    public sealed record KeyValue(string Text, bool Warn);

    /// <summary>At or below this many, a countermeasure key turns amber.</summary>
    public const int CountermeasuresLow = 3;

    /// <summary>
    /// Figures for keys whose action has one in the stream: how many decoys
    /// and noise are left on their launch keys, and the boost reserve on the
    /// boost key. Only from a message that arrived: a count missing from the
    /// countermeasure list it belongs to is a 0 the game left out, but no
    /// weapons message says nothing.
    /// </summary>
    public static Dictionary<string, KeyValue> Values(TelemetryFrame? frame)
    {
        var values = new Dictionary<string, KeyValue>(StringComparer.Ordinal);
        if (frame is null) return values;
        for (var i = 0; frame.Sections.Contains($"weapons.countermeasures[{i}]"); i++)
        {
            var count = frame.Long($"weapons.countermeasures[{i}].amount") ?? 0;
            var action = frame.Text($"weapons.countermeasures[{i}].type") switch
            {
                "DECOY" => "spaceship_defensive/v_weapon_countermeasure_decoy_launch",
                "NOISE" => "spaceship_defensive/v_weapon_countermeasure_noise_launch",
                _ => null,
            };
            if (action is not null)
                values[action] = new KeyValue(count.ToString(System.Globalization.CultureInfo.InvariantCulture), count <= CountermeasuresLow);
        }
        if (frame.Sections.Contains("vehicle.state.flight.instruments.boost"))
        {
            var reserve = frame.Float("vehicle.state.flight.instruments.boost.reserves") ?? 0f;
            values["vehicle_driver/v_boost"] = new KeyValue($"{Math.Round(reserve * 100)}%", reserve < 0.2f);
        }
        // A pip or a shield face put into a system that has no power does
        // nothing the pilot can see, so those keys say OFF (1.2.115). The game
        // sends no pip counts and no face strengths, on LIVE or in the 5.0 PTU
        // table, so OFF is the one thing these keys can honestly carry.
        if (frame.Sections.Contains(Power))
            foreach (var (system, actions) in Unpowered)
                if (!frame.Bool($"{Power}.{system}"))
                    foreach (var action in actions)
                        values[action] = new KeyValue("OFF", true);
        return values;
    }

    private const string Pip = "spaceship_power/v_engineering_assignment_";
    private const string Face = "spaceship_defensive/v_shield_";

    /// <summary>Power-state field to the keys that only act while it is on.</summary>
    private static readonly (string System, string[] Actions)[] Unpowered =
    [
        ("weapons", [Pip + "weapons_increase", Pip + "weapons_decrease", Pip + "weapons_max"]),
        ("engines", [Pip + "engine_increase", Pip + "engine_decrease", Pip + "engine_max"]),
        ("shield_generators", [Pip + "shields_increase", Pip + "shields_decrease", Pip + "shields_max",
            Face + "raise_level_forward", Face + "raise_level_back", Face + "raise_level_left",
            Face + "raise_level_right", Face + "raise_level_up", Face + "raise_level_down", Face + "reset_level"]),
    ];

    /// <summary>The actions a key can be lit for or show a figure on.</summary>
    public static IEnumerable<string> Actions => Lights.Keys;

    public static bool CanLight(string action) => Lights.ContainsKey(action) || ValueActions.Contains(action)
        || Unpowered.Any(u => u.Actions.Contains(action));

    private static readonly HashSet<string> ValueActions =
    [
        "spaceship_defensive/v_weapon_countermeasure_decoy_launch",
        "spaceship_defensive/v_weapon_countermeasure_noise_launch",
        "vehicle_driver/v_boost",
    ];

    /// <summary>Action id to "on", "off" or "moving", for the keys the frame can speak for.</summary>
    public static Dictionary<string, string> Read(TelemetryFrame? frame)
    {
        var lit = new Dictionary<string, string>(StringComparer.Ordinal);
        if (frame is null)
            return lit;
        foreach (var (action, light) in Lights)
            if (frame.Sections.Contains(light.Section) && light.Read(frame) is { } state)
                lit[action] = state;
        return lit;
    }
}
