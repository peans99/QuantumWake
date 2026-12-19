namespace Quantumwake.Core.Telemetry;

public enum TelemetryKind { Bool, Float, Int32, Int64, UInt32, String, Enum, Message, Double, UInt64 }

/// <summary>One field of one telemetry message.</summary>
/// <param name="Type">The message or enum name for <see cref="TelemetryKind.Message"/> and <see cref="TelemetryKind.Enum"/>.</param>
public sealed record TelemetryField(int Number, string Name, TelemetryKind Kind, string? Type = null, bool Repeated = false);

/// <summary>
/// The game's local telemetry stream, <c>sc.game.telemetry.v1</c>, as field
/// tables.
/// </summary>
/// <remarks>
/// <para>
/// Copied from the descriptors embedded in the LIVE 4.10.3 <c>StarCitizen.exe</c>
/// (build 13165946, exe dated 2026-11-19): <c>types.proto</c> with 26 messages
/// and 4 top-level enums, <c>api.proto</c> with one service and one call. CIG
/// has not documented any of it. <see cref="TelemetrySchemaCheck"/> reads the
/// descriptors out of whichever exe is installed and lists every difference,
/// which is what the CLI's <c>--telemetry-schema</c> prints after a patch.
/// </para>
/// <para>
/// Field numbers are what travel on the wire, so they are the part that must
/// be right; the names are CIG's own, kept so a decoded path can be read
/// against the .proto. The schema skips numbers in places (response 2,
/// vitals 6), which is deliberate on their side and kept here.
/// </para>
/// </remarks>
public static class TelemetrySchema
{
    public const string Package = "sc.game.telemetry.v1";
    public const string Service = "GameTelemetryService";
    public const string StreamMethod = "TelemetryStream";
    public const string Root = "TelemetryStreamResponse";

    /// <summary>
    /// The service's calls as the exe's descriptors spell them: the stream,
    /// and from 5.0 the two action calls (1.3.52), whose bodies
    /// <see cref="TelemetryActions"/> reads and writes by hand.
    /// </summary>
    public static readonly (string Name, string Request, string Response, bool Streams)[] Calls =
    [
        (StreamMethod, "TelemetryStreamRequest", Root, true),
        (TelemetryActions.TriggerMethod, "TriggerGameActionRequest", "TriggerGameActionResponse", false),
        (TelemetryActions.ListMethod, "ListTriggerableActionsRequest", "ListTriggerableActionsResponse", false),
    ];

    /// <summary>The address community tools use, and the only loopback one the exe holds.</summary>
    public const string DefaultEndpoint = "http://127.0.0.1:2942";

    private static TelemetryField B(int n, string name) => new(n, name, TelemetryKind.Bool);
    private static TelemetryField F(int n, string name, bool repeated = false) => new(n, name, TelemetryKind.Float, Repeated: repeated);
    private static TelemetryField U(int n, string name) => new(n, name, TelemetryKind.UInt32);
    private static TelemetryField S(int n, string name) => new(n, name, TelemetryKind.String);
    private static TelemetryField E(int n, string name, string type) => new(n, name, TelemetryKind.Enum, type);
    private static TelemetryField M(int n, string name, string type, bool repeated = false) => new(n, name, TelemetryKind.Message, type, repeated);

    private const string Deployment = "VehicleComponentDeploymentState";
    private const string Annunciator = "VehicleAnnunciator.AnnunciatorState";

    public static readonly IReadOnlyDictionary<string, TelemetryField[]> Messages = new Dictionary<string, TelemetryField[]>
    {
        ["TelemetryStreamRequest"] = [],
        [Root] =
        [
            M(3, "vehicle", "VehicleFrame"), M(4, "weapons", "WeaponsFrame"), M(5, "events", "EventsFrame"),
            M(6, "actor", "ActorFrame"), M(7, "force_feedback", "ForceFeedbackFrame"), M(8, "turret", "TurretFrame"),
            // 5.0 (1.3.52), from CIG's published api.proto (SDK 5.0.4): the
            // frame's sequence and game time, and the session state, which is
            // in every frame, the menus included.
            M(1, "header", "FrameHeader"), M(9, "game", "GameFrame"),
        ],
        ["FrameHeader"] = [new(1, "sequence", TelemetryKind.UInt64), new(2, "game_time_unix_ms", TelemetryKind.Int64)],
        // debug only while server.game.telemetry.debug.displayinfo is on, refreshed about once a second.
        ["GameFrame"] = [E(1, "state", "GameState"), B(2, "menu_open"), S(3, "game_mode"), M(5, "debug", "GameDebugInfo")],
        ["GameDebugInfo"] =
        [
            F(1, "fps"), F(2, "frame_time_ms"), F(3, "main_thread_ms"), F(4, "render_thread_ms"), F(5, "gpu_ms"),
            M(6, "vram", "VideoMemory"), M(7, "network", "NetworkStats"), M(8, "server", "ServerPerformance"),
            new(9, "universe_time_unix_ms", TelemetryKind.Int64), S(10, "shard_id"), S(11, "shard_name"),
        ],
        ["VideoMemory"] = [U(1, "used_mb"), U(2, "budget_mb")],
        ["NetworkStats"] = [F(1, "ping_ms"), F(2, "packet_loss_percent"), U(3, "bits_per_second_in"), U(4, "bits_per_second_out")],
        ["ServerPerformance"] = [F(1, "fps"), F(2, "min_frame_time_ms"), F(3, "max_frame_time_ms"), U(4, "hitch_count")],
        // The action calls' own messages (api.proto, SDK 5.0.4), here so the
        // schema check notices when CIG changes them.
        ["TriggerGameActionRequest"] = [S(1, "action_name"), U(2, "hold_ms")],
        ["TriggerGameActionResponse"] = [E(1, "status", "TriggerGameActionStatus"), S(2, "message")],
        ["ListTriggerableActionsRequest"] = [],
        ["TriggerableAction"] = [S(1, "action_name"), S(2, "category"), B(3, "holdable")],
        ["ListTriggerableActionsResponse"] = [M(1, "actions", "TriggerableAction", repeated: true)],
        ["Availability"] = [B(1, "enabled"), B(2, "active")],
        ["Gauge"] = [F(1, "current"), F(2, "max")],
        ["VehicleDoorState"] =
        [
            E(1, "open_state", "VehicleDoorState.DoorOpenState"), E(2, "lock_state", "VehicleDoorState.DoorLockState"),
        ],
        ["VehicleFlightSettings"] =
        [
            M(1, "ifcs_coupled", "Availability"), M(2, "ifcs_esp", "Availability"),
            M(3, "ifcs_gravity_compensation", "Availability"), M(4, "ifcs_g_safe", "Availability"),
            M(5, "ifcs_cruise_mode", "Availability"), B(6, "ifcs_spacebreak_enables_boost"),
            M(7, "ifcs_speed_limiter", "Availability"), M(8, "ifcs_proximity_assist", "Availability"),
            M(9, "ifcs_proximity_assist_landing", "Availability"), M(10, "ifcs_stability", "Availability"),
            M(11, "ifcs_core", "Availability"), B(12, "advanced_hud_enabled_scm"), B(13, "advanced_hud_enabled_nav"),
            B(14, "advanced_hud_labels"), B(15, "course_prediction"), M(16, "ifcs_wind_compensation", "Availability"),
            B(17, "ifcs_g_safe_disabled_by_boost"), M(18, "ifcs_command_behaviour", "Availability"),
            B(19, "flight_light_amplification"),
        ],
        ["VehicleFlightState"] =
        [
            B(1, "is_landed"), E(2, "gear", Deployment), E(3, "vtol", Deployment), E(4, "transformation", Deployment),
        ],
        ["VehicleFlight"] =
        [
            M(1, "state", "VehicleFlightState"), M(2, "settings", "VehicleFlightSettings"),
            M(3, "instruments", "VehicleFlightInstruments"),
        ],
        ["VehicleFlightInstruments"] =
        [
            F(1, "speed"), F(2, "hydrogen_fuel"), F(3, "quantum_fuel"), M(4, "g_meter", "Gauge"),
            M(5, "boost", "VehicleThrusterBoost"), F(6, "altitude"), F(7, "radar_altitude"),
            F(8, "vertical_speed_indicator"), F(9, "atmospheric_density"), F(10, "heading"),
        ],
        ["VehicleThrusterBoost"] = [B(1, "engaged"), F(2, "output"), F(3, "reserves"), B(4, "critical")],
        ["VehiclePowerState"] =
        [
            B(1, "powerplants"), B(2, "engines"), B(3, "weapons"), B(4, "coolers"), B(5, "life_support"),
            B(6, "gravity_generators"), B(7, "sensors"), B(8, "shield_generators"), B(9, "shield_emitters"),
        ],
        ["VehicleAnnunciator"] =
        [
            E(1, "pwr", Annunciator), E(2, "wpn", Annunciator), E(3, "thr", Annunciator), E(4, "shld", Annunciator),
            E(5, "cool", Annunciator), E(6, "qdrv", Annunciator), E(7, "radr", Annunciator), E(8, "prox", Annunciator),
            E(9, "hit", Annunciator), E(10, "misl", Annunciator),
        ],
        ["VehicleState"] =
        [
            S(1, "name"), S(2, "class_name"), S(3, "manufacturer"), E(4, "type", "VehicleType"), B(5, "lights_enabled"),
            M(6, "doors", "VehicleDoorState"), M(7, "annunciators", "VehicleAnnunciator"),
            M(8, "flight", "VehicleFlight"), M(9, "power", "VehiclePowerState"),
            // 5.0 (1.3.44), from the PTU exe of 2026-12-11. None of it has been
            // seen in a frame: the PTU stream was off when last tried.
            M(10, "shields", "VehicleShields"), F(11, "health"), M(12, "master_mode", "VehicleMasterModeState"),
            M(13, "quantum_travel", "VehicleQuantumTravel"),
        ],
        ["VehicleShields"] = [F(1, "level"), F(2, "faces", repeated: true)],
        ["VehicleMasterModeState"] = [E(1, "mode", "VehicleMasterMode"), B(2, "spooled")],
        ["VehicleQuantumTravel"] =
        [
            E(1, "state", "QuantumTravelState"), F(2, "spool_ratio"), F(3, "calibration_ratio"),
            M(4, "destination", "LocationName"), F(5, "eta_seconds"), new(6, "remaining_distance_m", TelemetryKind.Double),
        ],
        ["LocationName"] = [S(1, "id"), S(2, "display_name")],
        ["ActorLocation"] = [M(1, "hierarchy", "LocationName", repeated: true), M(2, "jurisdiction", "LocationName"), B(3, "armistice_zone")],
        ["ContractObjective"] = [S(1, "text")],
        ["ContractDetails"] =
        [
            S(1, "contract_id"), S(2, "title"), S(3, "giver_name"), M(4, "current_objective", "ContractObjective"),
            U(5, "objectives_completed"), U(6, "objectives_total"), new(7, "ends_at_unix_ms", TelemetryKind.Int64),
        ],
        ["ActorContract"] = [U(1, "revision"), M(2, "details", "ContractDetails")],
        ["VehicleFrame"] = [M(2, "state", "VehicleState")],
        ["WeaponsSettings"] =
        [
            B(1, "fallback_convergence_distance"), B(2, "magnified_ui"), B(3, "precision_lines"), B(4, "staggered_fire"),
            B(5, "use_lag_pips"), B(6, "use_single_pips"), B(7, "use_fading_pips"), B(8, "gimbals_locked"),
        ],
        ["WeaponState"] = [S(1, "name"), B(2, "is_powered"), B(3, "ready_to_fire"), B(4, "contained_in_preset")],
        ["Countermeasures"] =
        [
            E(1, "type", "Countermeasures.CountermeasureType"), new(2, "amount", TelemetryKind.UInt32),
        ],
        ["WeaponsFrame"] =
        [
            M(1, "settings", "WeaponsSettings"), new(2, "preset_index", TelemetryKind.UInt32), S(3, "preset_name"),
            M(4, "weapons", "WeaponState", repeated: true), M(5, "countermeasures", "Countermeasures", repeated: true),
        ],
        ["GameEvent"] = [E(1, "type", "GameEvent.GameEventType")],
        ["EventsFrame"] = [M(1, "events", "GameEvent", repeated: true)],
        ["AxisFeedback"] = [F(1, "resistance"), F(2, "damping")],
        ["FeedbackAxes"] = [M(1, "x", "AxisFeedback"), M(2, "y", "AxisFeedback"), M(3, "z", "AxisFeedback")],
        ["ForceFeedbackFrame"] =
        [
            M(2, "angular", "FeedbackAxes"), M(3, "linear", "FeedbackAxes"), F(4, "gunfire"), F(5, "stick_shaker"),
        ],
        ["ActorVitals"] =
        [
            M(1, "health", "Gauge"), M(2, "oxygen", "Gauge"), M(3, "hunger", "Gauge"), M(4, "thirst", "Gauge"),
            M(5, "body_temperature", "Gauge"), F(7, "heart_rate"), F(8, "gravity"), F(9, "pressure"),
            new(10, "intoxication_level", TelemetryKind.Int32),
        ],
        ["ActorEnvironment"] = [F(1, "external_temperature"), F(2, "ambient_radiation_rate"), B(3, "breathable_atmosphere")],
        ["ActorState"] =
        [
            E(1, "locomotion", "ActorLocomotionState"), E(2, "crew_role", "ActorCrewRole"), S(3, "seat_name"),
            new(4, "uec_balance", TelemetryKind.Int64),
            // 5.0 (1.3.44).
            E(5, "operator_mode", "ActorOperatorMode"), M(6, "location", "ActorLocation"),
            M(7, "tracked_contract", "ActorContract"), U(8, "crime_stat"), S(9, "player_name"),
        ],
        ["ActorFrame"] =
        [
            M(1, "vitals", "ActorVitals"), M(2, "state", "ActorState"), M(3, "environment", "ActorEnvironment"),
        ],
        ["TurretFrame"] = [B(1, "light_amplification")],
    };

    /// <summary>
    /// Enum values with CIG's prefix taken off: <c>ANNUNCIATOR_STATE_MAJOR_ON</c>
    /// is <c>MAJOR_ON</c>. The prefix is the enum's own name in capitals, so it
    /// carries nothing a reader needs.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string[]> Enums = new Dictionary<string, string[]>
    {
        [Deployment] = ["UNSPECIFIED", "RETRACTED", "DEPLOYING", "DEPLOYED", "RETRACTING"],
        ["VehicleType"] = ["UNSPECIFIED", "SPACESHIP", "GROUND", "GRAVLEV", "BOAT"],
        ["ActorLocomotionState"] = ["UNSPECIFIED", "ON_FOOT", "EVA", "SEATED"],
        ["ActorCrewRole"] = ["UNSPECIFIED", "PILOT", "GUNNER", "CREW"],
        // 5.0 (1.3.44). Operator mode skips 10; the gap is kept so the index is the number.
        ["VehicleMasterMode"] = ["UNSPECIFIED", "NAVIGATION", "SCM", "STEALTH"],
        // 5.0 (1.3.52), api reference SDK 5.0.4.
        ["GameState"] = ["UNSPECIFIED", "FRONT_END", "LOADING", "IN_GAME"],
        // Same order as TriggerStatus, which is what the client reads them into.
        ["TriggerGameActionStatus"] = ["UNSPECIFIED", "OK", "UNKNOWN_ACTION", "MAP_INACTIVE", "RATE_LIMITED", "FAILED",
            "HOLD_NOT_ALLOWED", "FILTERED"],
        ["QuantumTravelState"] = ["UNSPECIFIED", "OFF", "IDLE", "ALIGNING", "TRAVELING", "COOLDOWN"],
        ["ActorOperatorMode"] = ["UNSPECIFIED", "INACTIVE", "FLIGHT", "COMBAT", "TURRET", "MISSILE", "SCANNING", "MINING",
            "QUANTUM_NAVIGATION", "REFUEL", "10", "SALVAGE"],
        ["VehicleDoorState.DoorOpenState"] = ["UNSPECIFIED", "OPENED", "CLOSED"],
        ["VehicleDoorState.DoorLockState"] = ["UNSPECIFIED", "UNLOCKED", "LOCKED"],
        [Annunciator] = ["UNSPECIFIED", "NOMINAL", "OFF", "MINOR_FLASHING", "MINOR_ON", "MAJOR_FLASHING", "MAJOR_ON"],
        ["Countermeasures.CountermeasureType"] = ["UNSPECIFIED", "DECOY", "NOISE"],
        ["GameEvent.GameEventType"] =
            ["UNSPECIFIED", "ACTOR_SPAWN", "ACTOR_DEAD", "ACTOR_ENTER_SEAT", "ACTOR_LEAVE_SEAT", "ACTOR_RESPAWN", "ACTOR_DOWNED"],
    };

    /// <summary>The value's name, or its number when this build has added one the table lacks.</summary>
    public static string EnumName(string type, long value) =>
        Enums.TryGetValue(type, out var names) && value >= 0 && value < names.Length ? names[value] : value.ToString();
}
