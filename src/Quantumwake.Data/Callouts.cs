namespace Quantumwake.Data;

/// <summary>One sound the voice can make, as Settings → Callouts lists it.</summary>
/// <param name="Kind">The kind the watches tag it with - what a switch mutes.</param>
/// <param name="Group">combat, missions or mining: which of the Log page's three switches it sits under.</param>
/// <param name="Name">What the row is called.</param>
/// <param name="Sample">A sentence of the kind, said by the row's "Hear it".</param>
/// <param name="OffAtFirst">
/// Starts switched off (1.4.9): heard only once the pilot ticks it. Every kind
/// before 1.4.9 starts on, as a callout added later always was; these are
/// chattier, and new to the pilot, so they wait to be asked for.
/// </param>
public sealed record CalloutKind(string Kind, string Group, string Name, string Sample, bool OffAtFirst = false);

/// <summary>
/// Every callout the app can say, so each one can be switched off on its own.
/// </summary>
/// <remarks>
/// The kinds are the ones the watches already tag their callouts with -
/// <see cref="CombatWatch"/>, <see cref="MiningWatch"/>, <see cref="HudWatch"/>
/// and <see cref="MissionWatch"/> - so muting is a lookup on the way to the
/// voice and no watch has to know about it. A callout still appears on the
/// page when its sound is off: the switch is about the headset.
/// </remarks>
public static class Callouts
{
    /// <summary>The ship itself: no switch of its own on the Log page, so only the voice and its own row rule it.</summary>
    public const string Ship = "ship";
    public const string Combat = "combat";
    public const string Missions = "missions";
    public const string Mining = "mining";

    public static readonly IReadOnlyList<CalloutKind> All =
    [
        new("online", Ship, "Ship HUD online", "Quantum Wake system online"),
        new(TelemetryWatch.FuelKind, Ship, "Hydrogen low (game telemetry)", TelemetryWatch.FuelText),
        // Sinking too fast to stop before the ground (1.4.30): TelemetryWatch.TerrainCloses.
        new(TelemetryWatch.TerrainKind, Ship, "Pull up: sinking too fast to stop before the ground (game telemetry)", TelemetryWatch.TerrainText),
        new(TelemetryWatch.OxygenKind, Ship, "Oxygen low (game telemetry)", TelemetryWatch.OxygenLines[0]),
        new(TelemetryWatch.SuitKind, Ship, "Outside your suit's range (game telemetry)", TelemetryWatch.ColdLines[0]),
        new(TelemetryWatch.HydrationKind, Ship, "Hydration low (game telemetry)", TelemetryWatch.HydrationLines[0]),
        new(TelemetryWatch.NutritionKind, Ship, "Nutrition low (game telemetry)", TelemetryWatch.NutritionLines[0]),
        // 1.4.9, from the game's telemetry: off until ticked, and playful unless Playful lines is off (CalloutLines).
        new(TelemetryWatch.CrimeKind, Ship, "Crime stat up or cleared (game telemetry, 5.0)", CalloutLines.CrimeUp[1].Playful[0], OffAtFirst: true),
        new(TelemetryWatch.ArmisticeKind, Ship, "Entering an armistice zone (game telemetry, 5.0)", CalloutLines.Armistice.Playful[0], OffAtFirst: true),
        new(TelemetryWatch.ArrivalKind, Ship, "Quantum arrival (game telemetry, 5.0)", CalloutLines.QuantumArrival.Playful[0], OffAtFirst: true),
        new(TelemetryWatch.QuantumFuelKind, Ship, "Quantum fuel low (game telemetry)", CalloutLines.QuantumFuelLow.Playful[0], OffAtFirst: true),
        // From the hangar's transfer clock the screens read (1.2.147): CargoTransferWatch.
        new(CargoTransferWatch.Kind, Ship, "Cargo autoload: 10 and 5 minutes left, complete", CargoTransferWatch.TenText),
        new("identified", Combat, "Target identified", "Target identified: Vanduul Blade"),
        new("hostile", Combat, "Hostile", "Hostile target identified: Vanduul Blade"),
        new("likely", Combat, "Unknown contact, likely hull", "Unknown contact, likely Anvil Arrow"),
        new("critical", Combat, "Target critical", "Target critical"),
        new("disabled", Combat, "Target disabled", "Target disabled"),
        new("missile", Combat, "Missile inbound", "Missile inbound"),
        new("territory", Combat, "Entering hostile territory", "Entering hostile territory"),
        // From the game's telemetry stream (1.2.74), not the screen: TelemetryWatch.
        new(TelemetryWatch.HitKind, Combat, "Taking hits (game telemetry)", TelemetryWatch.HitText),
        // Star Citizen 5.0's own hull figure (1.3.44): TelemetryWatch.
        new(TelemetryWatch.HullKind, Combat, "Hull critical (game telemetry, 5.0)", TelemetryWatch.HullText),
        new(TelemetryWatch.CountermeasureKind, Combat, "Decoys or noise down to 3 (game telemetry)", TelemetryWatch.DecoyText),
        new("objective-health", Missions, "Escort or objective health low", "Escort hull below 50 percent"),
        new("objective", Missions, "New objective", "New objective"),
        new("objective-done", Missions, "Objective complete", "Objective complete"),
        new("objective-failed", Missions, "Objective failed", "Objective failed"),
        new("contract-done", Missions, "Contract complete", "Contract complete"),
        new("contract-failed", Missions, "Contract failed", "Contract failed"),
        new(TelemetryWatch.ContractEndingKind, Missions, "Tracked contract ends in under ten minutes (game telemetry, 5.0)", CalloutLines.ContractEnding.Playful[0], OffAtFirst: true),
        new("window", Mining, "In / out of the charge window", "In the window"),
        new("overcharge", Mining, "Overcharge", "Overcharge, back off"),
        new("cracked", Mining, "Rock cracked", "Rock cracked"),
        new("ping", Mining, "Radar ping", "three Riccite"),
    ];

    private static readonly Dictionary<string, CalloutKind> ByKind = All.ToDictionary(k => k.Kind, StringComparer.Ordinal);

    /// <summary>The kind's entry, or null for a kind this build does not know.</summary>
    public static CalloutKind? Find(string? kind) => kind is not null && ByKind.TryGetValue(kind, out var k) ? k : null;

    /// <summary>Which group a kind sits under; combat for one this build does not list, which is where every unlisted kind came from.</summary>
    public static string GroupOf(string kind) => Find(kind)?.Group ?? Combat;
}
