using Quantumwake.Core.Controls;

namespace Quantumwake.Data;

/// <summary>
/// One thing the copilot can be told to do: the words, and the game action
/// they press.
/// </summary>
/// <param name="Id">Stable, for the settings file and the page - <c>mining</c>.</param>
/// <param name="Phrase">The words shown first, and the commonest way to say it.</param>
/// <param name="Also">
/// Other ways to say the same thing, as <see cref="PhrasePattern"/>s - one
/// pattern can stand for hundreds of wordings.
/// </param>
/// <param name="ActionMap">The action map the game files the action under.</param>
/// <param name="Action">The game's action id - <c>v_toggle_mining_mode</c>.</param>
/// <param name="Reply">What the copilot says once the key is pressed.</param>
/// <param name="Confirm">True when a spoken "confirm" has to follow before the key is pressed.</param>
/// <param name="Prompt">What the copilot asks when the command waits on "confirm" - "Confirm self destruct?" - or null for none.</param>
/// <param name="HoldSeconds">
/// How long to hold the key when the action keeps working for as long as it is
/// held - a scan runs while its key is down - rather than firing once. Null for
/// an action that fires on its own rule.
/// </param>
public sealed record VoiceCommand(
    string Id,
    string Phrase,
    IReadOnlyList<string> Also,
    string ActionMap,
    string Action,
    string Reply,
    bool Confirm = false,
    double? HoldSeconds = null,
    string? Prompt = null)
{
    /// <summary>Every pattern it is listened for, the main phrase first.</summary>
    public IEnumerable<string> Phrases => Also.Prepend(Phrase);

    /// <summary>
    /// The Stream Deck folder the command stands in (1.4.61), so the Voice page
    /// lists it where a pilot who uses the deck already looks for it.
    /// </summary>
    public string Group { get; init; } = "";

    /// <summary>
    /// The same action filed under another action map in another situation
    /// (1.4.61): mobiGlas is <c>spaceship_hud/mobiglas</c> in a seat and
    /// <c>player/mobiglas</c> on foot. Keyed by situation, as the deck's Follow
    /// Me reads it from telemetry - <c>foot</c>, <c>ground</c>. The key is the
    /// same in every map by default, so only the game's own route needs to be
    /// told which one: it is asked by map, and the seat's mobiGlas is not one
    /// it runs for a pilot standing in a hangar.
    /// </summary>
    public IReadOnlyDictionary<string, string>? MapIn { get; init; }

    /// <summary>This command as it is pressed where the pilot is; itself when the situation is unknown or the same.</summary>
    public VoiceCommand In(string? situation) =>
        situation is not null && MapIn is not null && MapIn.TryGetValue(situation, out var map) && map != ActionMap
            ? this with { ActionMap = map }
            : this;

    /// <summary>A few of the wordings it understands, for the page; the main phrase is not among them.</summary>
    public IReadOnlyList<string> Examples(int count = 4) =>
        [.. Phrases.Skip(1).SelectMany(p => PhrasePattern.Parse(p).Examples(2))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Where(e => !string.Equals(e, Phrase, StringComparison.OrdinalIgnoreCase))
            .Take(count)];
}

/// <summary>
/// What the copilot listens for. A closed vocabulary on purpose: a
/// recogniser told the phrases it may hear is right far more often than one
/// taking dictation, and it needs no network. Since 1.2.5 each command is
/// patterns rather than a sentence or two, so the usual ways of saying a
/// thing all work, and any command may open with "copilot" and end with
/// "please".
/// </summary>
/// <remarks>
/// The actions are the ones named in <c>defaultProfile.xml</c> on this install
/// (Alpha 4.10). Mining and salvage mode are both on <c>m</c> by default up to
/// 4.10.2; the game picks by the ship you sit in, so both phrases press the
/// same key there. The 4.10.3 PTU (4.10.200, 2026-11-10) takes <c>m</c> off
/// both and gives it to <c>v_cycle_industrial_mode</c>, which steps through
/// the operator modes: "next mode" presses that, and on a build without the
/// action it says so rather than pressing anything.
/// </remarks>
public static class VoiceCommands
{
    /// <summary>Wakes the copilot: commands are acted on until it is put to sleep.</summary>
    public const string WakePhrase = "quantum wake copilot on";

    /// <summary>Puts it to sleep; only the wake phrase is acted on after this.</summary>
    public const string SleepPhrase = "quantum wake copilot off";

    /// <summary>A shorter way to put it to sleep. Waking needs the full phrase, so a stray "on" cannot.</summary>
    public const string SleepShort = "copilot off";

    public const string ConfirmPhrase = "confirm";
    public const string CancelPhrase = "cancel";

    /// <summary>How long a command waiting on "confirm" waits.</summary>
    public static readonly TimeSpan ConfirmWindow = TimeSpan.FromSeconds(6);

    // The words a command is built from, written once so every command that
    // names shields hears them the same way (1.2.5).
    private const string Shield = "(shield|shields)";
    private const string Switch = "[switch to|go to|enter|set|engage]";
    private const string FaceVerb = "[raise|boost|increase|reinforce|full|max|maximum|more|divert|angle|shift|focus|move]";

    // A toggle said either way (1.4.61): "lights on" and "lights off" both
    // press the one key, which only flips. The words say what the pilot
    // usually means; the game keeps the state, as with the mining laser.
    private const string OnOff = "(on|off)";

    /// <summary>
    /// Raising one shield face, said either way round: "boost the rear
    /// shields", "full power to the front shields", "shields to the right",
    /// "full shield back". Up and down are left out of the directions on
    /// purpose - "shields up" and "lower shields" are power, not a face.
    /// </summary>
    private static VoiceCommand Face(string id, string phrase, string direction, string action, string reply) =>
        new(id, phrase,
            [$"{FaceVerb} [power to] [the] {direction} {Shield}", $"{FaceVerb} {Shield} [power] [to] [the] {direction}"],
            "spaceship_defensive", action, reply);

    /// <summary>Commands standing in one deck folder.</summary>
    private static IEnumerable<VoiceCommand> In(string group, params VoiceCommand[] commands) =>
        commands.Select(c => c with { Group = group });

    // The same action in another seat's map, by situation (VoiceCommand.MapIn).
    private static readonly Dictionary<string, string> OnFoot = new() { ["foot"] = "player" };
    private static readonly Dictionary<string, string> OnFootOrDriving = new() { ["foot"] = "player", ["ground"] = "vehicle_general" };
    private static readonly Dictionary<string, string> Driving = new() { ["ground"] = "vehicle_general" };

    /// <summary>
    /// Every command, by the Stream Deck folder it stands in. The 48 from the
    /// 1.2 line keep every wording they had (a test holds them to the 1.4.59
    /// list); 1.4.61 added the rest of what the deck presses, so a command on
    /// a key can be said as well. What the deck has and voice does not is in
    /// <see cref="Unspoken"/>, each with its reason, and a test fails when a
    /// deck key is in neither.
    /// </summary>
    public static readonly IReadOnlyList<VoiceCommand> All =
    [
        .. In("Flight",
            new("flightready", "flight ready", ["[set|go] flight ready", "systems ready", "(power|start) up [the] (ship|vehicle)", "start [the] (vehicle|engine|engines)"],
                "spaceship_general", "v_flightready", "Flight ready") { MapIn = Driving },
            // Landing gear: deploy and retract are separate actions with no key
            // by default, so they need the spare keys; the toggle is on N.
            new("geardown", "gear down", ["[landing] gear down", "(deploy|lower|drop) [the] [landing] gear"], "spaceship_movement", "v_deploy_landing_system", "Gear down"),
            new("gearup", "gear up", ["[landing] gear up", "(retract|raise) [the] [landing] gear"], "spaceship_movement", "v_retract_landing_system", "Gear up"),
            new("geartoggle", "toggle landing gear", ["toggle [the] [landing] gear"], "spaceship_movement", "v_toggle_landing_system", "Landing gear"),
            new("mastermode", "cycle master mode", ["(switch|change|toggle|next) [the] master mode", "master mode"], "spaceship_movement", "v_master_mode_cycle_long", "Master mode"),
            new("combat", "combat mode", [$"{Switch} (combat|S C M) mode", "switch to (combat|S C M)", "S C M"], "spaceship_movement", "v_master_mode_set_scm", "Combat mode"),
            new("nav", "nav mode", [$"{Switch} (nav|navigation) mode", "switch to (nav|navigation)"], "spaceship_movement", "v_master_mode_set_nav", "Nav mode"),
            new("quantum", "quantum mode", [$"{Switch} quantum [drive] mode", "switch to quantum"], "seat_general", "v_toggle_quantum_mode", "Quantum mode"),
            new("quantumjump", "quantum jump", ["(engage|activate|spool|start) [the] quantum drive", "(engage|start) [a] quantum jump", "jump to quantum"],
                "spaceship_quantum", "v_toggle_qdrive_engagement", "Quantum jump"),
            new("atc", "request landing", ["request (landing|departure|takeoff|take off|clearance|landing clearance|permission to land)", "(call|contact|hail) [the] tower"], "spaceship_movement", "v_atc_request", "Requesting clearance"),
            new("jumprequest", "request jump", ["request [a] jump [point|tunnel]", "open [a|the] jump (point|tunnel)"], "spaceship_movement", "v_toggle_jump_request", "Requesting jump"),
            new("dock", "request docking", ["(request|start|begin|initiate) docking", "undock [the] [ship]"], "spaceship_docking", "v_toggle_docking_request", "Docking"),
            // Out of the pilot's seat in flight the ship flies on without
            // anyone in it, so leaving waits on "confirm" (1.4.61). Parked, the
            // confirm is one word more; telemetry could tell the two apart,
            // but a guard that is wrong once leaves a ship in the black.
            new("exitseat", "exit seat", ["(exit|leave) [the|my] (seat|cockpit|vehicle)", "get out of [the|my] (seat|vehicle)"],
                "default", "pl_exit", "Exiting seat", Confirm: true, Prompt: "Confirm exit seat?"),
            new("speedlimiter", "toggle speed limiter", ["toggle [the] speed (limiter|limit)", $"speed limiter {OnOff}"], "spaceship_movement", "v_ifcs_speed_limiter_toggle", "Speed limiter"),
            new("accelup", "acceleration limit up", ["(raise|increase) [the] acceleration (limit|limiter)"], "spaceship_movement", "v_accel_range_increment", "Acceleration up"),
            new("acceldown", "acceleration limit down", ["(lower|decrease|reduce) [the] acceleration (limit|limiter)"], "spaceship_movement", "v_accel_range_decrement", "Acceleration down"),
            new("gsafe", "toggle G safe", ["toggle [the] (G safe|G safety|G force safety)"], "spaceship_movement", "v_ifcs_toggle_gforce_safety", "G safe"),
            new("esp", "toggle E S P", ["toggle [the] stick precision", $"stick precision {OnOff}"], "spaceship_movement", "v_ifcs_toggle_esp", "Stick precision"),
            new("proximity", "toggle proximity assist", [$"proximity assist {OnOff}", "toggle [the] proximity (assist|assistant)"], "spaceship_movement", "v_ifcs_proximity_assist_toggle", "Proximity assist")),

        .. In("Combat",
            new("guns", "gun mode", [$"{Switch} (gun|guns|gunnery|weapon|weapons) mode", "weapons hot"], "seat_general", "v_toggle_guns_mode", "Guns"),
            new("missilemode", "missile mode", [$"{Switch} (missile|missiles) mode", "switch to missiles"], "seat_general", "v_set_missile_mode", "Missile mode"),
            // Next Operator Mode, which the deck labels Guns / Missile. "Next
            // operator mode" was already the industrial cycle's (1.2.25).
            new("operatorcycle", "guns or missiles", ["(swap|switch|toggle|cycle) [between] (guns|weapons) and missiles"], "seat_general", "v_operator_mode_cycle_forward", "Next mode"),
            new("gimbal", "toggle gimbals", ["toggle [the] (gimbal|gimbals)", "(lock|unlock) [the] (gimbal|gimbals)"], "spaceship_weapons", "v_weapon_gimbals_state_toggle", "Gimbals"),
            new("targetall", "next target", ["(cycle|change|switch) [the] (target|targets)", "target next"], "spaceship_targeting_advanced", "v_target_cycle_all_fwd", "Next target"),
            new("targetview", "target in view", ["(next|cycle) target in view", "target (ahead|in front)"], "spaceship_targeting_advanced", "v_target_cycle_in_view_fwd", "Target in view"),
            new("targethostile", "target hostile", ["(next|target) [the] (hostile|hostiles|enemy|bandit)", "(cycle|next) hostile target"], "spaceship_targeting_advanced", "v_target_cycle_hostile_fwd", "Hostile targeted"),
            new("targetattacker", "target attacker", ["target [the|my] (attacker|attackers)", "next attacker", "target whoever is shooting [at] (me|us)"], "spaceship_targeting_advanced", "v_target_cycle_attacker_fwd", "Attacker targeted"),
            new("targetfriendly", "target friendly", ["(next|target) [the] (friendly|friendlies)", "(cycle|next) friendly target"], "spaceship_targeting_advanced", "v_target_cycle_friendly_fwd", "Friendly targeted"),
            new("targetsub", "next subtarget", ["target [the] (subcomponent|subcomponents|subsystem|subsystems|component|components)", "(cycle|next) (subcomponent|subcomponents|subsystem|subsystems|component|components)"],
                "spaceship_targeting_advanced", "v_target_cycle_subitem_fwd", "Next component"),
            new("targetunlock", "unlock target", ["(unlock|drop|clear|release) [the] target", "target unlock"], "spaceship_targeting", "v_target_unlock", "Target unlocked"),
            new("unpin", "clear pins", ["(clear|remove) [all] [the] (pin|pins|pinned targets)", "unpin all [targets]"], "spaceship_targeting", "v_target_remove_all_pins", "Pins cleared"),
            new("hail", "hail target", ["hail [the|that] (target|ship|contact)"], "spaceship_target_hailing", "v_target_hail", "Hailing"),
            // A tap launches a burst and a hold sets its size first: the game's
            // rule would have the key held past 0.25 s, so voice taps instead.
            new("decoy", "launch decoy", ["(launch|fire|drop|deploy|pop) [a|the] (decoy|decoys|flare|flares)", "(decoy|decoys|flares)"],
                "spaceship_defensive", "v_weapon_countermeasure_decoy_launch", "Decoy", HoldSeconds: VoiceBinding.TapSeconds),
            new("noise", "launch noise", ["(launch|fire|drop|deploy|pop) [the] (noise|chaff)", "chaff"], "spaceship_defensive", "v_weapon_countermeasure_noise_launch", "Noise"),
            new("decoupled", "decoupled mode", [$"(toggle|engage|enter) decoupled [mode]", "go decoupled", "decouple", $"decoupled {OnOff}", "coupled mode"], "spaceship_movement", "v_ifcs_vector_decoupling_toggle", "Decoupled"),
            new("missilesup", "arm missile", ["arm [another|one more|a] missile", "increase [armed] missiles", "add [a] missile"], "spaceship_missiles", "v_weapon_increase_max_missiles", "Missile armed"),
            new("missilesreset", "reset missiles", ["(reset|disarm|clear) [the] [armed] missiles", "missiles reset"], "spaceship_missiles", "v_weapon_reset_max_missiles", "Missiles reset")),

        .. In("Ship Systems",
            // Power - All is one toggle for the whole ship: a misheard "power
            // on" in flight would switch everything off, so it waits on
            // "confirm" (1.4.61). Flight ready is the usual way to start up.
            new("power", "toggle power", ["(toggle|cycle) [all] [the] power", $"[all] power {OnOff}", $"turn [all] [the] power {OnOff}", $"turn {OnOff} [all] [the] power"],
                "spaceship_power", "v_power_toggle", "Power toggled", Confirm: true, Prompt: "Confirm power toggle?"),
            new("enginestoggle", "toggle engines", ["toggle [the] (engine|engines|thrusters)", $"(engine|engines|thrusters) {OnOff}", $"turn [the] (engines|thrusters) {OnOff}", $"turn {OnOff} [the] (engines|thrusters)"],
                "spaceship_power", "v_power_toggle_thrusters", "Engines toggled"),
            new("weaponstoggle", "toggle weapons", ["toggle [the] (weapon|weapons|guns) [power]", $"(weapon|weapons) power {OnOff}"], "spaceship_power", "v_power_toggle_weapons", "Weapons toggled"),
            // Shield power itself. On and off are a sound apart, so off waits on
            // "confirm": a misheard "on" must not drop them in a fight.
            new("shieldson", "shields on", [$"{Shield} (on|online)", $"turn [the] {Shield} on", $"turn on [the] {Shield}", $"(enable|activate) [the] {Shield}"], "spaceship_power", "v_power_set_shields_on", "Shields on"),
            new("shieldsoff", "shields off", [$"{Shield} (off|offline)", $"turn [the] {Shield} off", $"turn off [the] {Shield}", $"(disable|deactivate|kill|drop) [the] {Shield}"], "spaceship_power", "v_power_set_shields_off", "Shields off", Confirm: true, Prompt: "Confirm shields off?"),
            new("shieldstoggle", "toggle shields", [$"toggle [the] {Shield}"], "spaceship_power", "v_power_toggle_shields", "Shields toggled")),

        // Power to shields: the engineering assignment, F7 and LAlt+F7 by
        // default - a tap moves a pip, a hold goes to the end.
        .. In("Power",
            new("shields", "power to shields", [$"[full|max|maximum|all] power to [the] {Shield}", $"{Shield} to (max|maximum|full)", $"(max|maximum|full|maximize) [the] {Shield}"], "spaceship_power", "v_engineering_assignment_shields_max", "Shields to max"),
            new("shieldsup", "increase shields", [$"(increase|raise|boost) [the] {Shield} [power]", $"more power to [the] {Shield}", $"more {Shield}", $"{Shield} (up|power up)"], "spaceship_power", "v_engineering_assignment_shields_increase", "Shields up"),
            new("shieldsdown", "decrease shields", [$"(decrease|lower|reduce) [the] {Shield} [power]", $"less power to [the] {Shield}", $"less {Shield}", $"{Shield} (down|power down)"], "spaceship_power", "v_engineering_assignment_shields_decrease", "Shields down"),
            new("shieldsmin", "minimum shields", [$"(min|minimum|minimize) [the] {Shield}", $"{Shield} to (min|minimum)", $"minimum power to [the] {Shield}"], "spaceship_power", "v_engineering_assignment_shields_min", "Shields to minimum"),
            new("weapons", "power to weapons", ["[full|max|maximum|all] power to [the] (weapon|weapons|guns)", "(weapon|weapons) to (max|maximum|full)"], "spaceship_power", "v_engineering_assignment_weapons_max", "Weapons to max"),
            new("weaponsup", "more power to weapons", ["more power to [the] (weapon|weapons|guns)", "(increase|boost) [the] (weapon|weapons) power"], "spaceship_power", "v_engineering_assignment_weapons_increase", "Weapons up"),
            new("weaponsdown", "less power to weapons", ["less power to [the] (weapon|weapons|guns)", "(decrease|reduce|lower) [the] (weapon|weapons) power"], "spaceship_power", "v_engineering_assignment_weapons_decrease", "Weapons down"),
            new("engines", "power to engines", ["[full|max|maximum|all] power to [the] (engine|engines|thrusters)", "(engine|engines) to (max|maximum|full)"], "spaceship_power", "v_engineering_assignment_engine_max", "Engines to max"),
            new("enginesup", "more power to engines", ["more power to [the] (engine|engines|thrusters)", "(increase|boost) [the] (engine|engines) power"], "spaceship_power", "v_engineering_assignment_engine_increase", "Engines up"),
            new("enginesdown", "less power to engines", ["less power to [the] (engine|engines|thrusters)", "(decrease|reduce|lower) [the] (engine|engines) power"], "spaceship_power", "v_engineering_assignment_engine_decrease", "Engines down"),
            new("powerreset", "balance power", ["(reset|balance|equalize) [the] power", "reset [the] [power] assignments", "power (reset|balanced)"], "spaceship_power", "v_engineering_assignment_reset", "Power balanced"),
            new("throttleup", "power throttle up", ["(increase|raise) [the] power throttle"], "spaceship_power", "v_power_throttle_up", "Power throttle up"),
            new("throttledown", "power throttle down", ["(decrease|reduce) [the] power throttle"], "spaceship_power", "v_power_throttle_down", "Power throttle down")),

        // Shield faces. In the controls file and unbound by default; whether a
        // given ship still has faces to raise is the game's to say, not ours.
        .. In("Shields",
            Face("shieldfront", "front shields", "(front|forward|fore|nose|frontal)", "v_shield_raise_level_forward", "Front shields"),
            Face("shieldback", "rear shields", "(back|rear|aft|stern)", "v_shield_raise_level_back", "Rear shields"),
            Face("shieldleft", "left shields", "(left|port)", "v_shield_raise_level_left", "Left shields"),
            Face("shieldright", "right shields", "(right|starboard)", "v_shield_raise_level_right", "Right shields"),
            Face("shieldtop", "top shields", "(top|dorsal|upper)", "v_shield_raise_level_up", "Top shields"),
            Face("shieldbottom", "bottom shields", "(bottom|belly|ventral|underside)", "v_shield_raise_level_down", "Bottom shields"),
            new("shieldreset", "balance shields", [$"(reset|balance|equalize|center|centre|level) [the] {Shield} [faces|levels]", $"even out [the] {Shield}", $"{Shield} (reset|balanced|even)"], "spaceship_defensive", "v_shield_reset_level", "Shields balanced")),

        // Where 5.0 keeps them; 4.10 had all nine door and port-lock actions in
        // spaceship_general. Find falls back by action name and the pilot's
        // binding is matched under either group, so both press the same key.
        .. In("Doors",
            new("opendoors", "open all doors", ["open [all] [the] doors", "open all the doors"], "seat_general", "v_open_all_doors", "Doors open"),
            new("closedoors", "close all doors", ["(close|shut) [all] [the] doors", "(close|shut) all the doors"], "seat_general", "v_close_all_doors", "Doors closed"),
            new("doorstoggle", "toggle doors", ["toggle [all] [the] doors"], "seat_general", "v_toggle_all_doors", "Doors toggled"),
            new("lockdoors", "lock doors", ["lock [all] [the] doors"], "seat_general", "v_lock_all_doors", "Doors locked"),
            new("unlockdoors", "unlock doors", ["unlock [all] [the] doors"], "seat_general", "v_unlock_all_doors", "Doors unlocked"),
            new("doorlocks", "toggle door locks", ["toggle [all] [the] door locks"], "seat_general", "v_toggle_all_doorlocks", "Door locks toggled")),

        .. In("Scan",
            new("scanmode", "scan mode", [$"{Switch} (scan|scanning) mode", "switch to scanning"], "seat_general", "v_toggle_scan_mode", "Scan mode"),
            new("ping", "ping", ["[radar] ping", "send [a|out a] [radar] ping", "scan [the] area", "scan"], "spaceship_radar", "v_invoke_ping", "Ping", HoldSeconds: 0.2),
            // Scanning runs while the key is held; three seconds is a first guess
            // at a scan that finishes on a ship close by, not a measured figure.
            new("scanobject", "scan target", ["scan [the|that] (target|object|contact|ship)"], "spaceship_scanning", "v_scanning_trigger_scan", "Scanning", HoldSeconds: 3),
            // One step a phrase, as one notch of the wheel it is on by default.
            new("scanwider", "widen scan angle", ["(widen|increase|raise) [the] (scan|scanning) angle", "scan angle (up|wider)"], "spaceship_scanning", "v_inc_scan_focus_level", "Wider"),
            new("scannarrower", "narrow scan angle", ["(narrow|decrease|lower|reduce) [the] (scan|scanning) angle", "scan angle (down|narrower)"], "spaceship_scanning", "v_dec_scan_focus_level", "Narrower"),
            new("nexttab", "next tab", ["next (scan|scanning) tab"], "spaceship_scanning", "v_ui_next_scan_tab", "Next"),
            new("prevtab", "previous tab", ["previous (scan|scanning) tab"], "spaceship_scanning", "v_ui_prev_scan_tab", "Previous"),
            new("nextpage", "next page", ["next (scan|scanning) page"], "spaceship_scanning", "v_ui_next_scan_page", "Next"),
            new("prevpage", "previous page", ["previous (scan|scanning) page"], "spaceship_scanning", "v_ui_prev_scan_page", "Previous"),
            new("nextcontact", "next contact", ["next (scan|scanning) contact"], "spaceship_scanning", "v_ui_next_contact", "Next"),
            new("prevcontact", "previous contact", ["previous (scan|scanning) contact"], "spaceship_scanning", "v_ui_prev_contact", "Previous")),

        .. In("Tractor Beam",
            new("tractorin", "tractor in", ["(pull|bring) [it|the load] (in|closer)"], "tractor_beam", "tractor_beam_decrease_distance", "Pulling in"),
            new("tractorout", "tractor out", ["push [it|the load] (out|away)"], "tractor_beam", "tractor_beam_increase_distance", "Pushing out"),
            new("tractorreset", "reset rotation", ["reset [the] (load|tractor) rotation"], "tractor_beam", "tractor_beam_reset_rotation", "Rotation reset"),
            new("tractordetach", "detach the load", ["detach [the] (load|beam|tractor beam)", "release [the] load"], "tractor_beam", "tractor_beam_detach", "Detached"),
            new("shipbeamin", "ship tractor in", ["ship (beam|tractor) closer", "pull in [with] [the] (ship|salvage) (beam|tractor)"], "spaceship_salvage", "tractor_beam_vehicle_decrease_distance", "Pulling in"),
            new("shipbeamout", "ship tractor out", ["ship (beam|tractor) (further|away)", "push out [with] [the] (ship|salvage) (beam|tractor)"], "spaceship_salvage", "tractor_beam_vehicle_increase_distance", "Pushing out")),

        .. In("Utilities",
            new("mobiglas", "open mobi glass", ["(open|close|toggle|show) [my|the] mobi glass", "mobi glass"], "spaceship_hud", "mobiglas", "Mobi glass") { MapIn = OnFootOrDriving },
            new("starmap", "open star map", ["(open|close|toggle|show) [the|my] (star map|map)", "star map"], "spaceship_hud", "v_starmap", "Star map") { MapIn = OnFoot },
            new("vtol", "toggle V T O L", [$"V T O L {OnOff}", "(toggle|engage|enter) (vertical|hover) mode", "hover mode"], "spaceship_movement", "v_vtol_toggle", "Vertical mode"),
            new("autoland", "auto land", ["auto landing", "(engage|start|begin|activate) auto (land|landing)"], "spaceship_movement", "v_autoland", "Auto landing"),
            new("loading", "request cargo loading", ["request [a|the] loading (area|bay)", "request [the] cargo loader"], "spaceship_movement", "v_atc_loading_area_request", "Requesting loading"),
            new("lights", "toggle lights", ["toggle [the] (lights|headlights)", $"(lights|headlights) {OnOff}", $"turn [the] (lights|headlights) {OnOff}", $"turn {OnOff} [the] (lights|headlights)"], "lights_controller", "v_lights", "Lights"),
            new("nightvision", "toggle night vision", ["(toggle|switch) [the] night vision"], "seat_general", "v_light_amplification_toggle", "Night vision"),
            new("transform", "cycle configuration", ["(cycle|change|switch) [the] (configuration|config|wings)", "(fold|unfold|stow|deploy) [the] wings", "transform [the] ship"], "spaceship_movement", "v_transform_cycle", "Configuration"),
            new("speedup", "speed limit up", ["(raise|increase) [the] speed (limit|limiter)"], "spaceship_movement", "v_ifcs_speed_limiter_increment", "Speed limit up"),
            new("speeddown", "speed limit down", ["(lower|decrease|reduce) [the] speed (limit|limiter)"], "spaceship_movement", "v_ifcs_speed_limiter_decrement", "Speed limit down"),
            new("visorwipe", "wipe the visor", ["(wipe|clean|clear) [the|my] (visor|helmet)"], "spaceship_hud", "visor_wipe", "Visor wiped") { MapIn = OnFoot },
            // Out of the ship at once, and no getting back in: both wait on "confirm" (1.4.61).
            new("emergencyexit", "emergency exit", ["emergency exit [the] seat"], "seat_general", "v_emergency_exit", "Emergency exit", Confirm: true, Prompt: "Confirm emergency exit?"),
            new("eject", "eject", ["eject eject eject", "punch out", "bail out"], "seat_general", "v_eject", "Ejecting", Confirm: true, Prompt: "Confirm eject?"),
            new("selfdestruct", "self destruct", ["[initiate|start|begin|activate|engage] self destruct [sequence]"], "spaceship_general", "v_self_destruct", "Self destruct", Confirm: true, Prompt: "Confirm self destruct?"),
            // The same key again stops the countdown - and starts one when none is
            // running. So it presses at once only shortly after a self destruct the
            // copilot confirmed itself, and asks for "confirm" otherwise (1.2.5).
            new("abortdestruct", "abort self destruct", ["(abort|stop|cancel|halt) [the] self destruct [sequence]"], "spaceship_general", "v_self_destruct", "Self destruct stopped", Prompt: "Confirm abort self destruct?")),

        // Mining and salvage mode are both on M up to 4.10.2; the game picks by
        // the ship you sit in. The 4.10.3 PTU gives M to the industrial cycle.
        .. In("Mining",
            new("mining", "mining mode", [$"{Switch} mining mode", "switch to mining"], "seat_general", "v_toggle_mining_mode", "Mining mode"),
            new("industrial", "next mode", ["next [industrial|operator] mode", "(cycle|change|switch) [the] (industrial|operator) (mode|modes)", "cycle (mode|modes)", "industrial mode"], "seat_general", "v_cycle_industrial_mode", "Next mode"),
            // Mining, from the mining seat. The laser and its type are toggles the
            // game keeps the state of, so "fire laser" while it is firing stops
            // it: the phrases say what they usually mean, the key only flips.
            new("laser", "toggle laser", ["(toggle|fire|stop|start) [the] [mining] laser", "[mining] laser (on|off)"], "spaceship_mining", "v_toggle_mining_laser_fire", "Laser"),
            new("lasertype", "switch laser", ["switch [the] laser [type|mode]", "(fracture|fracturing|extraction|extract) mode", "switch to (fracture|fracturing|extraction)"], "spaceship_mining", "v_toggle_mining_laser_type", "Switching laser"),
            new("beam", "toggle beam", ["(toggle|switch) [the] beam", "beam (high|low)"], "spaceship_mining", "v_mining_use_permanent_modifier", "Beam switched"),
            new("module1", "module one", ["[activate|use|fire|trigger] [mining] module one", "first module"], "spaceship_mining", "v_mining_use_consumable1", "Module one"),
            new("module2", "module two", ["[activate|use|fire|trigger] [mining] module two", "second module"], "spaceship_mining", "v_mining_use_consumable2", "Module two"),
            new("module3", "module three", ["[activate|use|fire|trigger] [mining] module three", "third module"], "spaceship_mining", "v_mining_use_consumable3", "Module three"),
            new("powerup", "more power", ["(more|increase|raise) [laser|mining] power", "(laser|mining) power up", "increase [the] [laser|mining] throttle"], "spaceship_mining", "v_increase_mining_throttle", "More power"),
            new("powerdown", "less power", ["(less|decrease|reduce) [laser|mining] power", "(laser|mining) power down", "decrease [the] [laser|mining] throttle"], "spaceship_mining", "v_decrease_mining_throttle", "Less power"),
            // Throws the hold's ore away, so it waits for "confirm" like self destruct.
            new("jettison", "jettison cargo", ["(jettison|dump|eject|drop) [the|all|all the|our] cargo"], "spaceship_mining", "v_jettison_volatile_cargo", "Cargo jettisoned", Confirm: true, Prompt: "Confirm jettison?")),

        // The heads fire as toggles, like the mining laser: "stop the left
        // head" presses the same key as "fire the left head".
        .. In("Salvage",
            new("salvage", "salvage mode", [$"{Switch} salvage mode", "switch to salvage"], "seat_general", "v_toggle_salvage_mode", "Salvage mode"),
            new("salvageleft", "fire left head", ["(fire|toggle|start|stop) [the] left (head|scraper)"], "spaceship_salvage", "v_salvage_toggle_fire_left", "Left head"),
            new("salvageright", "fire right head", ["(fire|toggle|start|stop) [the] right (head|scraper)"], "spaceship_salvage", "v_salvage_toggle_fire_right", "Right head"),
            new("salvagefracture", "fire fracture tool", ["(fire|toggle|start|stop) [the] fracture (tool|beam|head)", $"fracture (tool|beam|head) {OnOff}"], "spaceship_salvage", "v_salvage_toggle_fire_fracture", "Fracture"),
            new("salvagedisintegrate", "fire disintegrator", ["(fire|toggle|start|stop) [the] (disintegrator|disintegration tool|disintegration beam)", $"(disintegrator|disintegration) {OnOff}"], "spaceship_salvage", "v_salvage_toggle_fire_disintegrate", "Disintegrator"),
            new("focusall", "focus all heads", ["focus [on] (all|both) [the] heads", "focus all"], "spaceship_salvage", "v_salvage_focus_all_heads", "All heads"),
            new("focusleft", "focus left head", ["focus [on] [the] left (head|scraper)"], "spaceship_salvage", "v_salvage_focus_left", "Left head"),
            new("focusright", "focus right head", ["focus [on] [the] right (head|scraper)"], "spaceship_salvage", "v_salvage_focus_right", "Right head"),
            new("focusfracture", "focus fracture tool", ["focus [on] [the] fracture (tool|beam|head)"], "spaceship_salvage", "v_salvage_focus_fracture", "Fracture"),
            new("focusdisintegrate", "focus disintegrator", ["focus [on] [the] (disintegrator|disintegration tool|disintegration beam)"], "spaceship_salvage", "v_salvage_focus_disintegrate", "Disintegrator"),
            new("salvagegimbal", "salvage gimbal", ["toggle [the] (salvage|head|heads) gimbal [mode]", "(salvage|head) gimbal mode"], "spaceship_salvage", "v_salvage_toggle_gimbal_mode", "Gimbals"),
            new("gimbalreset", "reset gimbal", ["(reset|center|centre) [the] [salvage] gimbal"], "spaceship_salvage", "v_salvage_reset_gimbal", "Gimbal reset"),
            new("beamaxis", "toggle beam axis", ["(switch|rotate|flip) [the] beam axis", "beam axis"], "spaceship_salvage", "v_salvage_toggle_beam_spacing_axis", "Beam axis"),
            new("spacingup", "widen beam spacing", ["(widen|increase|spread) [the] beam spacing", "beam spacing wider"], "spaceship_salvage", "v_salvage_increase_beam_spacing", "Wider"),
            new("spacingdown", "narrow beam spacing", ["(narrow|decrease|tighten) [the] beam spacing", "beam spacing narrower"], "spaceship_salvage", "v_salvage_decrease_beam_spacing", "Narrower"),
            new("structural", "cycle structural mode", ["(cycle|change|next) structural [salvage] (mode|modes)"], "spaceship_salvage", "v_salvage_cycle_modifiers_structural", "Structural mode")),

        .. In("Ground Vehicle",
            // The horn sounds while it is held; half a second is one honk.
            new("horn", "sound the horn", ["(sound|honk|use) [the] horn", "honk"], "vehicle_general", "v_horn", "Honk", HoldSeconds: 0.5),
            new("autobrake", "toggle auto brake", ["toggle [the] (auto|idle) brake", $"(auto|idle) brake {OnOff}", "brake on idle"], "vehicle_driver", "v_mgv_switch_brake_on_idle", "Auto brake"),
            new("camera", "cycle camera", ["(change|switch|cycle) [the] camera [view]", "next camera [view]", "camera view"], "vehicle_general", "v_view_cycle_fwd", "Camera"),
            new("lockrotation", "lock rotation", ["(lock|unlock) [the] (rotation|pitch and yaw)", "toggle [the] rotation lock"], "vehicle_driver", "v_lock_rotation", "Rotation lock")),

        .. In("On foot",
            new("flashlight", "toggle flashlight", ["toggle [the|my] (flashlight|torch)", $"(flashlight|torch) {OnOff}", $"turn [the|my] (flashlight|torch) {OnOff}", $"turn {OnOff} [the|my] (flashlight|torch)"], "player", "toggle_flashlight", "Flashlight"),
            new("helmet", "toggle helmet", ["toggle [my|the] helmet", "(put on|take off|remove|equip) [my|the] helmet", "put [my|the] helmet on", "take [my|the] helmet off"], "player", "toggleEquipHelmet", "Helmet"),
            new("thirdperson", "third person", ["(toggle|switch to) (first|third) person [view|camera]", "(first|third) person (view|camera)", "first person"], "player", "thirdperson", "Camera"),
            new("primary", "primary weapon", ["(select|draw|equip) [my|the] primary [weapon]"], "player", "select_primary_pit", "Primary"),
            new("secondary", "secondary weapon", ["(select|draw|equip) [my|the] secondary [weapon]"], "player", "select_secondary_pit", "Secondary"),
            new("sidearm", "draw sidearm", ["(select|draw|equip) [my|the] (sidearm|pistol)"], "player", "select_sidearm_pit", "Sidearm"),
            new("gadget", "select gadget", ["(select|equip) [my|the] gadget"], "player", "select_gadget_pit", "Gadget"),
            new("holster", "holster weapon", ["holster [my|the] (weapon|gun)", "put away [my|the] (weapon|gun)", "holster"], "player", "holster", "Holstered"),
            new("firemode", "change fire mode", ["(change|switch|cycle|toggle) [the] fire mode", "fire mode"], "player", "weapon_change_firemode", "Fire mode"),
            new("rescue", "request rescue", ["request [a] (rescue|medic)", "call [for] [a] (rescue|medic)"], "player", "downedRevivalRequest", "Rescue requested")),
    ];

    /// <summary>
    /// What the Stream Deck presses that voice does not say, by game action,
    /// with the reason (1.4.61). A test reads the deck's own lists and fails
    /// on a key that is neither said nor here, so a key added to the deck
    /// later gets a phrase or a reason rather than being missed.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Unspoken = new Dictionary<string, string>
    {
        ["v_space_brake"] = "Brakes only while held: a spoken command cannot know how long to hold it.",
        ["v_brake"] = "Brakes only while held: a spoken command cannot know how long to hold it.",
        ["v_boost"] = "Boosts only while held: a spoken command cannot know how long to hold it.",
        ["v_view_freelook_mode"] = "Free look lasts only while held, and the mouse does the looking.",
        ["tractor_beam_rotate"] = "Held while the mouse turns the load; the turning is the mouse's.",
        ["tractor_beam_throw"] = "How far it throws is how long the button is held, which a phrase cannot choose.",
        ["tractor_beam_rotate_z_up"] = "Which way Rotate Z + turns the load has not been checked, and a phrase that names a direction has to name the right one.",
        ["tractor_beam_rotate_z_down"] = "Which way Rotate Z - turns the load has not been checked, and a phrase that names a direction has to name the right one.",
    };

    /// <summary>
    /// Deck keys that voice says through another action of the same meaning
    /// (1.4.61), by game action, with the command that does it. The deck's Set
    /// Guns Mode and voice's Toggle Guns Mode both put the guns up from flight;
    /// voice keeps the toggle it has had since 1.2.0, so a spare key a pilot
    /// gave it then still works.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> SaidAs = new Dictionary<string, string>
    {
        ["v_set_guns_mode"] = "guns",
        ["v_set_mining_mode"] = "mining",
        ["v_set_salvage_mode"] = "salvage",
    };

    public const string SayAwake = "Copilot on";
    public const string SayAsleep = "Copilot off";
    public const string SayCancelled = "Cancelled";
    public const string SayCannotPress = "Can't press that";
    public const string SayNotInFront = "Game not in front";

    /// <summary>
    /// Every sentence the copilot can say. The recorded voice pack has to
    /// cover each one - a test holds it to that - or the reply falls back to
    /// the Windows voice mid-session and sounds like a different copilot.
    /// </summary>
    public static IReadOnlyList<string> Spoken() =>
    [
        SayAwake, SayAsleep, SayCancelled, SayCannotPress, SayNotInFront,
        .. All.Select(c => c.Reply),
        .. All.Where(c => c.Confirm || c.Prompt is not null).Select(c => c.Prompt ?? $"Confirm {c.Phrase}?"),
    ];

    public static VoiceCommand? Find(string id) => All.FirstOrDefault(c => c.Id == id);

    private static readonly Lazy<(VoiceCommand Command, PhrasePattern Pattern)[]> Compiled =
        new(() => [.. All.Concat(Marks.Select(m => m.Command)).SelectMany(c => c.Phrases.Select(p => (c, PhrasePattern.Parse(p))))]);

    /// <summary>The action map the app's own commands carry (1.4.63): nothing in the game is bound to them.</summary>
    public const string AppMap = "quantumwake";

    private const string Spot = "(here|this|this spot|this place|this location|my location|my position|location|position)";
    private const string Mothership = "(mothership|mother ship|carrier)";
    private const string Base = "(base|home|home base|outpost)";
    private const string MeetPoint = "(meet point|meeting point|rendezvous)";

    private static MarkCommand Mark(string id, string phrase, string[] also, string reply, string? label, string category, bool replace) =>
        new(new VoiceCommand(id, phrase, also, AppMap, "mark", reply) { Group = "Points" }, label, category, replace, Measure: false);

    private static MarkCommand HowFar(string id, string phrase, string[] also, string? label) =>
        new(new VoiceCommand(id, phrase, also, AppMap, "measure", "") { Group = "Points" }, label, "", Replace: false, Measure: true);

    /// <summary>
    /// Marking a spot and asking how far it is (1.4.63). The app's own, not
    /// the game's: each types <c>/showlocation</c> into chat and reads what the
    /// game copies, so they live apart from <see cref="All"/>, which the
    /// spare keys and the deck coverage read as game actions.
    /// </summary>
    /// <remarks>
    /// Names are a short fixed list because the recogniser is told every
    /// phrase it may hear: a name made up on the spot cannot be listened for.
    /// A one-of-a-kind place - the mothership, the base, the meet point -
    /// replaces its last mark when marked again, because the thing it names
    /// has moved; a mining spot or a wreck adds another, because there are
    /// many. Anything else is "mark here", renamed on the Points page.
    /// </remarks>
    public static readonly IReadOnlyList<MarkCommand> Marks =
    [
        Mark("markhere", "mark here", [$"mark {Spot}", $"bookmark {Spot}", "bookmark [it]", "(save|drop) [a] (marker|bookmark|waypoint) [here]"], "Marked", null, "General", replace: false),
        Mark("markmothership", "mark mothership", [$"mark [the|our|my] {Mothership}"], "Mothership marked", "Mothership", "Meet point", replace: true),
        Mark("markbase", "mark base", [$"mark [the|our|my] {Base}"], "Base marked", "Base", "General", replace: true),
        Mark("markmeet", "mark meet point", [$"mark [the|a|our] {MeetPoint}"], "Meet point marked", "Meet point", "Meet point", replace: true),
        Mark("markmining", "mark mining spot", ["mark [the|this|a] (mining spot|rock|rocks|deposit|ore)"], "Mining spot marked", "Mining spot", "Mining", replace: false),
        Mark("markwreck", "mark wreck", ["mark [the|this|a] (wreck|wreckage|salvage) [spot]"], "Wreck marked", "Wreck", "Salvage", replace: false),
        HowFar("farmothership", "how far to mothership", [$"how far [away] [is|to] [the|our|my] {Mothership}", $"distance to [the|our|my] {Mothership}"], "Mothership"),
        HowFar("farbase", "how far to base", [$"how far [away] [is|to] [the|our|my] {Base}", $"distance to [the|our|my] {Base}"], "Base"),
        HowFar("farmeet", "how far to meet point", [$"how far [away] [is|to] [the|our] {MeetPoint}", $"distance to [the|our] {MeetPoint}"], "Meet point"),
        HowFar("farlast", "how far to last mark", ["how far [away] [is|to] [the|my] last (mark|marker|bookmark|point)", "distance to [the|my] last (mark|marker|bookmark|point)"], null),
    ];

    /// <summary>The mark a heard command is, or null for a game command.</summary>
    public static MarkCommand? MarkFor(VoiceCommand command) =>
        command.ActionMap == AppMap ? Marks.FirstOrDefault(m => m.Command.Id == command.Id) : null;

    /// <summary>
    /// The command a heard phrase is, or null when it is none of them. A
    /// leading "copilot" and a trailing "please" are manners, not words of
    /// the command.
    /// </summary>
    public static VoiceCommand? ForPhrase(string phrase)
    {
        var text = WithoutManners(phrase);
        return text.Length == 0 ? null : Compiled.Value.FirstOrDefault(x => x.Pattern.Matches(text)).Command;
    }

    /// <summary>The heard words with a leading "copilot" and a trailing "please" taken off.</summary>
    public static string WithoutManners(string phrase)
    {
        var text = PhrasePattern.Normalise(phrase);
        if (text.StartsWith("copilot ", StringComparison.Ordinal)) text = text["copilot ".Length..];
        if (text.EndsWith(" please", StringComparison.Ordinal)) text = text[..^" please".Length];
        return text;
    }

    /// <summary>
    /// Every pattern the recogniser is told to listen for. The wake, sleep,
    /// confirm and cancel words stay bare: they are compared word for word,
    /// and "confirm" is the one word that must never be heard loosely.
    /// </summary>
    public static IReadOnlyList<string> Grammar() =>
        [WakePhrase, SleepPhrase, SleepShort, ConfirmPhrase, CancelPhrase,
            .. All.Concat(Marks.Select(m => m.Command)).SelectMany(c => c.Phrases).Distinct(StringComparer.OrdinalIgnoreCase).Select(p => $"[copilot] {p} [please]")];
}

/// <summary>
/// How a command will be pressed: the keys, how long, how many times - or
/// why it cannot be.
/// </summary>
/// <param name="Keys">The game's key names, modifiers first - <c>lalt</c>, <c>n</c>; empty when it cannot be pressed.</param>
/// <param name="HoldSeconds">How long the last key stays down.</param>
/// <param name="Taps">1, or 2 for an action that fires on a double tap.</param>
/// <param name="Shown">The keys the way the keybinding screen shows them - "LAlt + N".</param>
/// <param name="FromProfile">True when the key is one the pilot bound, false for the game's default.</param>
/// <param name="Why">Why it cannot be pressed, as a sentence the page can show; null when it can.</param>
/// <param name="NeedsKey">True when the reason is that it has no keyboard key at all - the case a spare key fixes.</param>
public sealed record KeyPlan(
    IReadOnlyList<string> Keys,
    double HoldSeconds,
    int Taps,
    string Shown,
    bool FromProfile,
    string? Why = null,
    bool NeedsKey = false)
{
    public bool CanPress => Why is null && Keys.Count > 0;

    /// <summary>
    /// The game action pressed, <c>actionmap/action</c> (1.2.108): only the
    /// test bench reads it, to move its made-up ship the way the game would.
    /// </summary>
    public string? Action { get; init; }

    /// <summary>
    /// The profile's binding the keys came from, or null on a game default:
    /// its activation mode and tap count are part of how the key is pressed.
    /// </summary>
    public ControlBinding? Binding { get; init; }

    /// <summary>
    /// Letters and digits by what the pilot's layout prints rather than by
    /// place: the Stream Deck plugin's "typed letter" setting. Never for a key
    /// read from the game, which binds by place.
    /// </summary>
    public bool Typed { get; init; }

    /// <summary>
    /// Pressed only through the game's own default mouse button (1.2.104):
    /// Request Jump falls back to the left button, which in a pilot seat fires
    /// the guns, so a button that presses it needs a key of its own.
    /// </summary>
    public bool OnDefaultMouse => CanPress && !FromProfile && Keys.Any(GameKeys.IsMouse);

    public static KeyPlan Not(string why, string shown = "", bool needsKey = false) => new([], 0, 0, shown, false, why, needsKey);
}

/// <summary>
/// One of the app's own location commands (1.4.63): mark where the pilot is,
/// or say how far a mark is.
/// </summary>
/// <param name="Label">The name the point is given, or null for "mark here" and "the last mark".</param>
/// <param name="Category">The Points page category a new mark files under.</param>
/// <param name="Replace">True when marking again moves the one point by this name rather than adding another.</param>
/// <param name="Measure">True to say how far the point is rather than mark a new one.</param>
public sealed record MarkCommand(VoiceCommand Command, string? Label, string Category, bool Replace, bool Measure);

/// <summary>A keyboard key the app proposes for a command that has none, in the profile's own spelling - <c>kb1_rctrl+np_1</c>.</summary>
public sealed record SpareKey(VoiceCommand Command, string Input, string Shown);

/// <summary>
/// Works out which key the game expects for an action on this install, and how
/// to press it so the game counts it.
/// </summary>
public static class VoiceBinding
{
    /// <summary>How long a plain press is held: long enough to be seen, short enough to stay a tap (the shortest tap window is 0.15 s).</summary>
    public const double TapSeconds = 0.06;

    /// <summary>Added to a hold threshold, so a frame late on either side still counts.</summary>
    public const double HoldMargin = 0.2;

    /// <summary>
    /// The plan for a command: the pilot's own keyboard binding when the
    /// profile has one, else the game's default unless the pilot cleared it.
    /// </summary>
    /// <param name="wheel">
    /// A notch of the wheel counts as a key: for a deck key, which is pressed
    /// once for one notch. A spoken command or a page button on the wheel is
    /// offered a key instead (1.2.89), so for those it does not.
    /// </param>
    public static KeyPlan Plan(VoiceCommand command, ControlCatalogue catalogue, ControlProfile? profile, bool wheel = false)
    {
        bool Can(string key) => GameKeys.CanPress(key) || (wheel && GameKeys.IsWheel(key));
        bool Sendable(ControlInput i) => Can(i.Name) && i.Modifiers.All(m => GameKeys.CanPress(m.Name.Length > 0 ? m.Name : m.Raw));

        if (catalogue.IsEmpty)
            return KeyPlan.Not("The game's keybinding list has not been read yet.");
        var action = catalogue.Find(command.ActionMap, command.Action);
        if (action is null)
            return KeyPlan.Not($"This version of the game has no {command.Action} action.");

        var mine = (profile?.Bindings ?? [])
            .Where(b => b.Action == command.Action && (b.ActionMap == command.ActionMap || b.ActionMap == action.ActionMap))
            .ToList();
        var keyboard = mine.Where(b => DeviceOf(b.Input) == "kb").ToList();
        var mouse = mine.Where(b => DeviceOf(b.Input) == "mo").ToList();

        ControlInput input;
        ControlBinding? binding = null;
        if (keyboard.FirstOrDefault(b => b.Input.Kind != InputKind.None) is { } bound)
        {
            input = bound.Input;
            binding = bound;
        }
        else if (keyboard.Count == 0 && action.Keyboard.Length > 0)
        {
            input = ControlInput.Parse(action.Keyboard);
        }
        // A mouse button only after the keyboard (1.2.89): the sender has
        // pressed mouse buttons since 1.2.5, but the plan never looked, so an
        // action the pilot keeps on Mouse 4 read as having no key at all.
        // The keyboard still wins, so nothing that pressed a key before
        // presses a button now. Not only buttons are kept there: the pilot this
        // was checked against has Request Jump as mo1_ralt+f9, a keyboard chord
        // in the mouse's column, which the deck pressed and voice called no key.
        else if (mouse.FirstOrDefault(b => b.Input.Kind != InputKind.None && Sendable(b.Input)) is { } clicked)
        {
            input = clicked.Input;
            binding = clicked;
        }
        else if (mouse.Count == 0 && action.Mouse.Length > 0 && Sendable(ControlInput.Parse(action.Mouse)))
        {
            input = ControlInput.Parse(action.Mouse);
        }
        else if (keyboard.Count > 0)
        {
            return KeyPlan.Not("Its keyboard key was cleared in your keybindings, and the app can only press keys and mouse buttons." + StickNote(mine), needsKey: true);
        }
        else
        {
            return KeyPlan.Not("It has no keyboard key or mouse button, and the app can only press those." + StickNote(mine), needsKey: true);
        }

        // The game writes some chords modifier last - Shields Decrease is
        // f7+lalt - and pressing them in that order put F7 down alone first,
        // which is Shields Increase. Modifiers go down first, whatever the
        // spelling (1.2.5).
        var keys = input.Modifiers.Select(m => m.Name.Length > 0 ? m.Name : m.Raw).Append(input.Name)
            .OrderBy(k => GameKeys.IsModifier(k) ? 0 : 1).ToList();
        var shown = string.Join(" + ", keys.Select(GameKeys.Label));
        if (keys.FirstOrDefault(k => !Can(k)) is { } odd)
            return KeyPlan.Not($"It is on {GameKeys.Label(odd)}, which the app cannot press.", shown);

        var rule = catalogue.RuleFor(action, binding?.ActivationMode);
        var (hold, taps) = Timing(rule, command.HoldSeconds);
        // A double tap can be written on the binding itself as well as in the
        // mode; the deck's own resolver knew that and this one did not.
        if (binding?.MultiTap >= 2) taps = 2;
        return new KeyPlan(keys, hold, taps, shown, binding is not null) { Binding = binding };
    }

    /// <summary>
    /// One notch of the wheel for an action the game has on the wheel's axis:
    /// mining laser power is one action, <c>maxis_z</c>, turned either way.
    /// Only while the axis is still what the action is on - rebound to a key,
    /// there is no notch that means more or less. A deck key only: a page's
    /// button and a phrase name an action, and the action has no direction.
    /// </summary>
    public static KeyPlan Wheel(ControlCatalogue catalogue, ControlProfile? profile, string actionMap, string actionName, bool up)
    {
        if (catalogue.Find(actionMap, actionName) is not { } action)
            return KeyPlan.Not($"This version of the game has no {actionName} action.");
        var mine = (profile?.Bindings ?? []).FirstOrDefault(b => b.ActionMap == action.ActionMap && b.Action == action.Name
            && DeviceOf(b.Input) is "kb" or "mo");
        var axis = mine?.Input ?? ControlInput.Parse(string.IsNullOrWhiteSpace(action.Mouse) ? action.Keyboard : action.Mouse);
        var held = axis.Modifiers.Select(m => m.Name.Length > 0 ? m.Name : m.Raw).ToList();
        if (axis.Name != "maxis_z" || !held.All(GameKeys.CanPress))
            return KeyPlan.Not("It is no longer on the mouse wheel in your keybindings.", needsKey: true);
        var keys = held.Append(up ? "mwheel_up" : "mwheel_down").ToList();
        return new KeyPlan(keys, TapSeconds, 1, string.Join(" + ", keys.Select(GameKeys.Label)), mine is not null) { Binding = mine };
    }

    /// <summary>
    /// The plan for a key written out by name - <c>ralt+r</c> - with no game
    /// action behind it: a Stream Deck key placed by hand, or built before
    /// keys carried their action (1.3.54).
    /// </summary>
    public static KeyPlan Written(string? combo, bool typed = false)
    {
        var keys = (combo ?? "").ToLowerInvariant().Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Select(GameKeys.Canonical).OrderBy(k => GameKeys.IsModifier(k) ? 0 : 1).ToList();
        if (keys.Count == 0) return KeyPlan.Not("No key is set on it.", needsKey: true);
        if (keys.Count > 6 || keys.Any(k => !GameKeys.CanPress(k) && !GameKeys.IsWheel(k)))
            return KeyPlan.Not($"The app does not know the key \u201c{combo}\u201d.");
        return new KeyPlan(keys, TapSeconds, 1, string.Join(" + ", keys.Select(GameKeys.Label)), false) { Typed = typed };
    }

    /// <summary>
    /// How long to hold, and how many times, for a rule: past a press
    /// threshold (self destruct waits 0.5 s), past a hold delay (shields to
    /// max, 0.25 s), twice for a double tap, else a quick tap that stays inside
    /// the shortest release window.
    /// </summary>
    public static (double Hold, int Taps) Timing(ActivationRule rule, double? holdFor = null)
    {
        var taps = rule.MultiTap >= 2 ? 2 : 1;
        if (holdFor is { } h) return (h, taps);
        if (rule.PressTriggerThreshold > 0) return (rule.PressTriggerThreshold + HoldMargin, taps);
        if (rule.OnHold && rule.HoldTriggerDelay > 0) return (rule.HoldTriggerDelay + HoldMargin, taps);
        return (TapSeconds, taps);
    }

    /// <summary>
    /// The hold an action needs before it fires, in seconds, or 0 when a plain
    /// press runs it (1.3.54). For the game's own action call, which runs an
    /// action without a key: a hold here is part of what the action means -
    /// self destruct's half second is its safety catch - so the route through
    /// the game must either carry it or leave the press to the key.
    /// </summary>
    /// <remarks>
    /// The mode is the pilot's own when a binding of theirs names one, else the
    /// game's, as <see cref="Plan"/> reads it; an action with no key still has
    /// the game's rule, which is the case the game's route is for.
    /// </remarks>
    public static double HoldNeeded(ControlCatalogue catalogue, ControlProfile? profile, string actionMap, string actionName, double? holdFor = null)
    {
        if (holdFor is > 0) return holdFor.Value;
        var action = catalogue.Find(actionMap, actionName);
        if (action is null) return 0;
        var mode = (profile?.Bindings ?? [])
            .Where(b => b.Action == actionName && (b.ActionMap == actionMap || b.ActionMap == action.ActionMap) && b.Input.Kind != InputKind.None)
            .Select(b => b.ActivationMode)
            .FirstOrDefault(m => !string.IsNullOrEmpty(m));
        var rule = catalogue.RuleFor(action, mode);
        var waits = rule.PressTriggerThreshold > 0 || (rule.OnHold && rule.HoldTriggerDelay > 0);
        return waits ? Timing(rule).Hold : 0;
    }

    /// <summary>
    /// Keys the app offers for commands that have none: a right-hand modifier
    /// with a numpad key or a function key, which the game leaves free by
    /// default. Any key already used - by the pilot's profile or by any of the
    /// game's own defaults, for any action - is skipped, because binding it
    /// would take it off that action. A modifier bound on its own anywhere is
    /// not used at all, since holding it would fire that action too.
    /// Past those 44 (1.2.126) come the rest of the numpad and the navigation
    /// block with the same two modifiers, then RShift with a function key: a
    /// pilot who had given out all 44 was told "no free key left" for every
    /// operator mode still without one. RShift never takes the numpad, because
    /// with Num Lock on Windows turns Shift + Numpad 1 into End.
    /// Promised are import files the app wrote that the game has not loaded
    /// yet (1.2.143). While Star Citizen runs every offer is an import file and
    /// the profile does not change, so without them each page handed out the
    /// same chords again: one install ended with RAlt + F1 on both Doors and
    /// Scan, and RAlt + F5 on both Quantum Jump and Weapons Off.
    /// </summary>
    public static IReadOnlyList<SpareKey> SpareKeys(IEnumerable<VoiceCommand> commands, ControlCatalogue catalogue, ControlProfile? profile,
        IEnumerable<ControlProfile>? promised = null)
    {
        using var pool = FreeChords(catalogue, profile, promised).GetEnumerator();
        var spare = new List<SpareKey>();
        var given = new HashSet<(string, string)>();
        foreach (var command in commands)
        {
            if (!given.Add((command.ActionMap, command.Action))) continue;
            var plan = Plan(command, catalogue, profile);
            if (!plan.NeedsKey && !plan.OnDefaultMouse) continue;
            if (!pool.MoveNext()) break;
            // Bound where this game keeps the action: a key written under the
            // map it had in another version is a key the game never reads.
            spare.Add(Spare(catalogue.Find(command.ActionMap, command.Action) is { } at ? command with { ActionMap = at.ActionMap } : command, pool.Current));
        }
        return spare;
    }

    /// <summary>
    /// The chords <see cref="SpareKeys"/> hands out, in order, less every one
    /// already used. Also the source for moving an action off a key it shares
    /// (1.2.143), which SpareKeys would skip because the action has a key.
    /// </summary>
    public static IEnumerable<string[]> FreeChords(ControlCatalogue catalogue, ControlProfile? profile, IEnumerable<ControlProfile>? promised = null)
    {
        if (catalogue.IsEmpty) yield break;
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var lone = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        void Note(ControlInput input)
        {
            var parts = input.Modifiers.Select(m => m.Name).Append(input.Name).Where(k => k.Length > 0).ToList();
            if (parts.Count == 0) return;
            used.Add(Chord(parts));
            if (parts.Count == 1) lone.Add(parts[0]);
        }
        foreach (var action in catalogue.Actions.Where(a => a.Keyboard.Length > 0)) Note(ControlInput.Parse(action.Keyboard));
        foreach (var b in (profile?.Bindings ?? []).Concat((promised ?? []).SelectMany(p => p.Bindings))
                     .Where(b => DeviceOf(b.Input) == "kb" && b.Input.Kind != InputKind.None)) Note(b.Input);

        // The first 44 keep their order, so a key given before is still the one offered first.
        foreach (var chord in new[] { "rctrl", "ralt" }.Where(m => !lone.Contains(m)).SelectMany(m => SpareTails.Select(t => new[] { m, t }))
                     .Concat(new[] { "rctrl", "ralt" }.Where(m => !lone.Contains(m)).SelectMany(m => SpareMore.Select(t => new[] { m, t })))
                     .Concat(new[] { "rshift" }.Where(m => !lone.Contains(m)).SelectMany(m => SpareTails[10..].Select(t => new[] { m, t })))
                     .Where(c => c.All(GameKeys.CanPress) && !used.Contains(Chord(c))))
            yield return chord;
    }

    /// <summary>A free chord for a command, as SpareKeys gives it.</summary>
    public static SpareKey Spare(VoiceCommand command, string[] chord) =>
        new(command, $"kb1_{string.Join('+', chord)}", string.Join(" + ", chord.Select(GameKeys.Label)));

    private static readonly string[] SpareTails = ["np_1", "np_2", "np_3", "np_4", "np_5", "np_6", "np_7", "np_8", "np_9", "np_0",
        "f1", "f2", "f3", "f4", "f5", "f6", "f7", "f8", "f9", "f10", "f11", "f12"];
    private static readonly string[] SpareMore = ["np_add", "np_subtract", "np_multiply", "np_divide", "np_period",
        "insert", "delete", "home", "end", "pgup", "pgdn"];

    /// <summary>
    /// Keyboard chords from the app's own free-key list that the profile has
    /// on two or more actions (1.2.143), each with its actions in profile
    /// order. Only those chords: the app gave them out, so two actions on one
    /// is the app's doing. A share the pilot made - or the game, like Loading
    /// Area and Dock both on RAlt + N - is left alone.
    /// </summary>
    /// <remarks>
    /// Offers made while the game ran were import files, and each was found
    /// against the same unchanged profile; once the pilot loaded two of them
    /// the game kept both. One install had eight of these, among them Doors
    /// and Scan on RAlt + F1 and Quantum Jump and Weapons Off on RAlt + F5.
    /// </remarks>
    public static IReadOnlyList<(string Chord, IReadOnlyList<ControlBinding> Bindings)> Clashes(ControlProfile? profile)
    {
        return (profile?.Bindings ?? [])
            .Where(OnSpareChord)
            .Select(b => (Chord: ChordOf(b.Input), Binding: b))
            .GroupBy(x => x.Chord, StringComparer.OrdinalIgnoreCase)
            .Select(g => (g.Key, (IReadOnlyList<ControlBinding>)g.Select(x => x.Binding).DistinctBy(b => (b.ActionMap, b.Action)).ToList()))
            .Where(g => g.Item2.Count > 1)
            .ToList();
    }

    private static readonly HashSet<string> SpareSet = new(new[] { "rctrl", "ralt" }.SelectMany(m => SpareTails.Concat(SpareMore).Select(t => Chord([m, t])))
        .Concat(SpareTails[10..].Select(t => Chord(["rshift", t]))), StringComparer.OrdinalIgnoreCase);

    private static string ChordOf(ControlInput input) =>
        Chord(input.Modifiers.Select(m => m.Name).Append(input.Name).Where(k => k.Length > 0));

    /// <summary>
    /// A keyboard binding on one of the chords the app hands out (1.2.143,
    /// 1.4.3). The game's own defaults never use them - <see cref="FreeChords"/>
    /// skips any chord a default has - so one found in a profile was given by
    /// the app or, rarely, typed by the pilot; the pages that act on it ask.
    /// </summary>
    public static bool OnSpareChord(ControlBinding binding) =>
        DeviceOf(binding.Input) == "kb" && binding.Input.Kind != InputKind.None && SpareSet.Contains(ChordOf(binding.Input));

    private static string Chord(IEnumerable<string> keys) =>
        string.Join('+', keys.Select(k => k.ToLowerInvariant()).OrderBy(k => k, StringComparer.Ordinal));

    private static string StickNote(IReadOnlyList<ControlBinding> mine) =>
        mine.FirstOrDefault(b => DeviceOf(b.Input) == "js" && b.Input.Kind != InputKind.None) is { } stick
            ? $" You have it on {stick.Input.Raw.Replace("_", " ")}."
            : "";

    /// <summary>
    /// The device a binding is on. A chord carries the prefix once, on its
    /// first part - <c>kb1_rctrl+np_5</c> - so the key itself reads as
    /// having none.
    /// </summary>
    private static string DeviceOf(ControlInput input) =>
        input.Device.Length > 0 ? input.Device : input.Modifiers.FirstOrDefault()?.Device ?? "";
}

/// <summary>
/// The game's key names and the keyboard scan codes they are, by position on
/// the board rather than by letter: the game binds the physical key, so on an
/// AZERTY board its <c>a</c> is the key printed Q, and pressing by scan code
/// presses the key the game means whatever the layout says.
/// </summary>
public static class GameKeys
{
    /// <summary>A key: its set-1 scan code, and whether it is one of the extended keys that need the E0 prefix.</summary>
    public readonly record struct ScanCode(ushort Code, bool Extended);

    private static readonly Dictionary<string, ScanCode> Codes = Build();

    /// <summary>The mouse buttons the game names, which can be pressed as well.</summary>
    private static readonly HashSet<string> MouseButtons = new(StringComparer.OrdinalIgnoreCase) { "mouse1", "mouse2", "mouse3", "mouse4", "mouse5" };

    public static ScanCode? Code(string key) => Codes.TryGetValue(key, out var code) ? code : null;

    public static bool IsMouse(string key) => MouseButtons.Contains(key);

    /// <summary>A notch of the wheel: sent once, with nothing to hold or let go.</summary>
    public static bool IsWheel(string key) => key.ToLowerInvariant() is "mwheel_up" or "mwheel_down";

    public static bool CanPress(string key) => Codes.ContainsKey(key) || IsMouse(key);

    /// <summary>The game's name for a key a person may have typed another way, in the plugin's key box.</summary>
    public static string Canonical(string key) => key switch
    {
        "esc" => "escape", "return" => "enter", "ctrl" => "lctrl", "alt" => "lalt", "shift" => "lshift", "altgr" => "ralt",
        "del" => "delete", "ins" => "insert", "pageup" => "pgup", "pagedown" => "pgdn", "[" => "lbracket", "]" => "rbracket",
        _ => key,
    };

    /// <summary>True for a key that is held with another rather than pressed for itself.</summary>
    public static bool IsModifier(string key) => key.ToLowerInvariant() is "lalt" or "ralt" or "lctrl" or "rctrl" or "lshift" or "rshift";

    /// <summary>A key the way the keybinding screen writes it: "LAlt", "F7", "Numpad 5".</summary>
    public static string Label(string key) => key.ToLowerInvariant() switch
    {
        "lalt" => "LAlt", "ralt" => "RAlt", "lctrl" => "LCtrl", "rctrl" => "RCtrl", "lshift" => "LShift", "rshift" => "RShift",
        "space" => "Space", "tab" => "Tab", "enter" => "Enter", "backspace" => "Backspace", "escape" => "Esc",
        "pgup" => "Page Up", "pgdn" => "Page Down", "home" => "Home", "end" => "End", "insert" => "Insert", "delete" => "Delete",
        "up" => "Up", "down" => "Down", "left" => "Left", "right" => "Right",
        "mouse1" => "Left mouse", "mouse2" => "Right mouse", "mouse3" => "Middle mouse", "mouse4" => "Mouse 4", "mouse5" => "Mouse 5",
        "maxis_z" or "mwheel_up" or "mwheel_down" => "the mouse wheel",
        var k when k.StartsWith("np_") => "Numpad " + k[3..] switch
        {
            "add" => "+", "subtract" => "-", "multiply" => "*", "divide" => "/", "period" => ".", "enter" => "Enter", var d => d,
        },
        var k when k.Length == 1 => k.ToUpperInvariant(),
        var k when k.Length is 2 or 3 && k[0] == 'f' && char.IsDigit(k[1]) => k.ToUpperInvariant(),
        _ => key,
    };

    private static Dictionary<string, ScanCode> Build()
    {
        var codes = new Dictionary<string, ScanCode>(StringComparer.OrdinalIgnoreCase);
        void Row(ushort start, string keys)
        {
            foreach (var k in keys) codes[k.ToString()] = new ScanCode(start++, false);
        }
        Row(0x02, "123456789");
        codes["0"] = new(0x0B, false);
        Row(0x10, "qwertyuiop");
        Row(0x1E, "asdfghjkl");
        Row(0x2C, "zxcvbnm");
        for (var i = 0; i < 10; i++) codes[$"f{i + 1}"] = new((ushort)(0x3B + i), false);
        codes["f11"] = new(0x57, false);
        codes["f12"] = new(0x58, false);
        // F13 to F24 are on no keyboard, which is why pilots bind them for a deck.
        for (var i = 13; i < 24; i++) codes[$"f{i}"] = new((ushort)(0x64 + i - 13), false);
        codes["f24"] = new(0x76, false);

        (string Name, ushort Code, bool Extended)[] named =
        [
            ("escape", 0x01, false), ("minus", 0x0C, false), ("equals", 0x0D, false), ("backspace", 0x0E, false),
            ("tab", 0x0F, false), ("lbracket", 0x1A, false), ("rbracket", 0x1B, false), ("enter", 0x1C, false),
            ("lctrl", 0x1D, false), ("semicolon", 0x27, false), ("apostrophe", 0x28, false), ("grave", 0x29, false),
            ("lshift", 0x2A, false), ("backslash", 0x2B, false), ("comma", 0x33, false), ("period", 0x34, false),
            ("slash", 0x35, false), ("rshift", 0x36, false), ("np_multiply", 0x37, false), ("lalt", 0x38, false),
            ("space", 0x39, false), ("capslock", 0x3A, false), ("numlock", 0x45, false), ("scrolllock", 0x46, false),
            ("np_7", 0x47, false), ("np_8", 0x48, false), ("np_9", 0x49, false), ("np_subtract", 0x4A, false),
            ("np_4", 0x4B, false), ("np_5", 0x4C, false), ("np_6", 0x4D, false), ("np_add", 0x4E, false),
            ("np_1", 0x4F, false), ("np_2", 0x50, false), ("np_3", 0x51, false), ("np_0", 0x52, false), ("np_period", 0x53, false),
            // The extended keys share a code with a numpad or left-hand key and
            // are told apart only by the E0 prefix; sent without it, Right Alt
            // arrives as Left Alt and the Up arrow as Numpad 8.
            ("np_enter", 0x1C, true), ("rctrl", 0x1D, true), ("np_divide", 0x35, true), ("ralt", 0x38, true),
            ("home", 0x47, true), ("up", 0x48, true), ("pgup", 0x49, true), ("left", 0x4B, true), ("right", 0x4D, true),
            ("end", 0x4F, true), ("down", 0x50, true), ("pgdn", 0x51, true), ("insert", 0x52, true), ("delete", 0x53, true),
        ];
        foreach (var (name, code, extended) in named) codes[name] = new(code, extended);
        // One default on this install writes the bracket itself rather than its name.
        codes["["] = codes["lbracket"];
        codes["]"] = codes["rbracket"];
        return codes;
    }
}
