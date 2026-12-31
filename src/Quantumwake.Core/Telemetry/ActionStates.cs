namespace Quantumwake.Core.Telemetry;

/// <summary>How the stream says a switch stands.</summary>
public enum StateKind
{
    /// <summary>A bool. proto3 leaves a false out, so it reads off when the message holding it arrived without it.</summary>
    Switch,

    /// <summary>DEPLOYED, RETRACTED, and DEPLOYING or RETRACTING on the way.</summary>
    Travel,

    /// <summary>One of two words; anything else, UNSPECIFIED above all, is unknown.</summary>
    Pair,
}

/// <summary>A game action, and the telemetry value that shows what it did.</summary>
/// <param name="What">The thing it moves, in a word: "gear".</param>
/// <param name="Path">The value.</param>
/// <param name="Section">The message that has to be there for the value, or its absence, to mean anything.</param>
/// <param name="Asks">True for an action that only ever switches on, false for only off, null for a toggle.</param>
/// <param name="On">For a pair, the word for on.</param>
/// <param name="Off">For a pair, the word for off.</param>
/// <param name="Inverted">The value is true when the thing the key names is off: Decouple, from <c>ifcs_coupled</c>.</param>
/// <param name="Lamp">Whether a deck key or an MFD button is lit from it.</param>
public sealed record ActionState(string Action, string What, string Path, string Section, StateKind Kind = StateKind.Switch,
    bool? Asks = null, string On = "", string Off = "", bool Inverted = false, bool Lamp = true)
{
    /// <summary>
    /// On or off, with moving counted as arriving: a gear that is DEPLOYING is
    /// down as far as a second press is concerned. Null when the frame does not say.
    /// </summary>
    public bool? Heading(TelemetryFrame? frame)
    {
        if (frame is null || !frame.Sections.Contains(Section)) return null;
        return Kind switch
        {
            StateKind.Switch => frame.Bool(Path) != Inverted,
            StateKind.Travel => frame.Text(Path) switch { "DEPLOYED" or "DEPLOYING" => true, "RETRACTED" or "RETRACTING" => false, _ => null },
            _ => frame.Text(Path) is { } word ? word == On ? true : word == Off ? false : null : null,
        };
    }

    /// <summary>The same as a lamp: "on", "off", "moving", or null.</summary>
    public string? Read(TelemetryFrame? frame) => Heading(frame) is not { } on ? null
        : Kind == StateKind.Travel && frame!.Text(Path) is "DEPLOYING" or "RETRACTING" ? "moving"
        : on ? "on" : "off";
}

/// <summary>
/// The one table of which value shows what an action did. The deck and the MFD
/// light keys from it, voice asks it whether a command is already so, and the
/// test bench reads it backwards to move its made-up ship.
/// </summary>
/// <remarks>
/// What has been seen moving in a real stream is in docs/telemetry.md: the gear
/// and the VTOL. The rest are taken at the field's name, so one that turns out
/// the wrong way round shows a wrong colour, never a wrong press.
/// </remarks>
public static class ActionStates
{
    private const string Vehicle = "vehicle.state", Flight = Vehicle + ".flight", Settings = Flight + ".settings",
        Power = Vehicle + ".power", Doors = Vehicle + ".doors", Weapons = "weapons.settings";

    public const string Gear = Flight + ".state.gear", Shields = Power + ".shield_generators";

    public static IReadOnlyList<ActionState> All { get; } =
    [
        new("spaceship_movement/v_toggle_landing_system", "gear", Gear, Flight, StateKind.Travel),
        new("spaceship_movement/v_deploy_landing_system", "gear", Gear, Flight, StateKind.Travel, Asks: true),
        new("spaceship_movement/v_retract_landing_system", "gear", Gear, Flight, StateKind.Travel, Asks: false),
        new("spaceship_movement/v_vtol_toggle", "VTOL", Flight + ".state.vtol", Flight, StateKind.Travel),
        // "Decouple" lit means decoupled: the key's own word, not the IFCS mode's.
        new("spaceship_movement/v_ifcs_vector_decoupling_toggle", "decoupled", Settings + ".ifcs_coupled.active", Settings, Inverted: true),
        new("lights_controller/v_lights", "lights", Vehicle + ".lights_enabled", Vehicle),
        new("spaceship_weapons/v_weapon_gimbals_state_toggle", "gimbals", Weapons + ".gimbals_locked", Weapons),
        new("spaceship_weapons/v_weapon_staggered_fire_toggle", "staggered fire", Weapons + ".staggered_fire", Weapons),
        new("spaceship_power/v_power_toggle", "power", Power + ".powerplants", Power),
        new("spaceship_power/v_power_toggle_thrusters", "engines", Power + ".engines", Power),
        new("spaceship_power/v_power_toggle_shields", "shields", Shields, Power),
        // Voice asks after these two; no key is lit from them, as before.
        new("spaceship_power/v_power_set_shields_on", "shields", Shields, Power, Asks: true, Lamp: false),
        new("spaceship_power/v_power_set_shields_off", "shields", Shields, Power, Asks: false, Lamp: false),
        new("spaceship_power/v_power_toggle_weapons", "weapons", Power + ".weapons", Power),
        new("seat_general/v_light_amplification_toggle", "night vision", Settings + ".flight_light_amplification", Settings),
        // The flight assists (1.2.83), for the MFD's FLIGHT page and the deck.
        // Each is an {enabled, active} pair; enabled is read as the pilot's
        // switch. A Hull B on 4.10.3 sent proximity assist enabled with no
        // active at all, sitting on a pad, and G-safe carries its own "disabled
        // by boost" flag - both say active is the assist acting at that moment,
        // which a switch's lamp should not follow.
        new("spaceship_movement/v_ifcs_toggle_gforce_safety", "G-safe", Settings + ".ifcs_g_safe.enabled", Settings),
        new("spaceship_movement/v_ifcs_toggle_esp", "ESP", Settings + ".ifcs_esp.enabled", Settings),
        new("spaceship_movement/v_ifcs_speed_limiter_toggle", "speed limiter", Settings + ".ifcs_speed_limiter.enabled", Settings),
        new("spaceship_movement/v_ifcs_proximity_assist_toggle", "proximity assist", Settings + ".ifcs_proximity_assist.enabled", Settings),
        // The doors (1.2.117): lit when they stand open, and the lock keys
        // when locked. One state for the whole ship, as the stream sends it.
        new("seat_general/v_toggle_all_doors", "doors", Doors + ".open_state", Doors, StateKind.Pair, On: "OPENED", Off: "CLOSED"),
        new("seat_general/v_open_all_doors", "doors", Doors + ".open_state", Doors, StateKind.Pair, true, "OPENED", "CLOSED"),
        new("seat_general/v_close_all_doors", "doors", Doors + ".open_state", Doors, StateKind.Pair, false, "OPENED", "CLOSED"),
        new("seat_general/v_toggle_all_doorlocks", "doors", Doors + ".lock_state", Doors, StateKind.Pair, On: "LOCKED", Off: "UNLOCKED"),
        new("seat_general/v_lock_all_doors", "doors", Doors + ".lock_state", Doors, StateKind.Pair, true, "LOCKED", "UNLOCKED"),
        new("seat_general/v_unlock_all_doors", "doors", Doors + ".lock_state", Doors, StateKind.Pair, false, "LOCKED", "UNLOCKED"),
    ];

    private static readonly Dictionary<string, ActionState> ById = All.ToDictionary(a => a.Action, StringComparer.Ordinal);

    /// <summary>The state an action moves, by its id now or before (<see cref="Controls.CommandCatalogue"/>).</summary>
    public static ActionState? Find(string action) => ById.GetValueOrDefault(Controls.CommandCatalogue.Current(action));

    /// <summary>The action that flips the same thing either way.</summary>
    public static ActionState Toggle(ActionState state) => state.Asks is null ? state : All.First(a => a.Path == state.Path && a.Asks is null);
}
