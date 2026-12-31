namespace Quantumwake.Data;

/// <summary>
/// Where a telemetry reading starts to matter: the one table (1.4.74) the
/// callouts, the "In the seat" card, the overlay strip and the Stream Deck
/// read. <c>QwMfd.LEVELS</c> in <c>web/mfd-core.js</c> is its copy for the
/// MFD, the cockpit display and the dashboard, and a test holds the two equal.
/// </summary>
/// <remarks>
/// <para>
/// Two kinds of level, on purpose. <b>Watch</b> is where a reading is worth a
/// glance: the surface starts to show it, amber, and red under half of it.
/// <b>Low</b> is where the voice says so. Hydrogen has both on the strip,
/// which starts naming it at half a tank (1.2.95), long before it is low: so
/// there it is red under low, not under half of watch. Half of .50 is .25,
/// and until 1.4.76 the strip was red at 22% with nothing else warning.
/// </para>
/// <para>
/// All fractions of full, compared with "below"; countermeasures are a count,
/// compared with "at or below".
/// </para>
/// </remarks>
public static class ReadingLevels
{
    /// <summary>Half a tank: the strip and the seat card start naming hydrogen here. Not "low".</summary>
    public const double HydrogenWatch = 0.50;

    /// <summary>
    /// Hydrogen low, on every surface that says so. The callout's line since
    /// 1.2.74 and the MFD's since 1.2.83; the deck's live key had .25 until
    /// 1.4.74, with no reason written down for it.
    /// </summary>
    public const double HydrogenLow = 0.20;

    /// <summary>Quantum fuel low: the MFD's amber line, which the callout took in 1.4.9 and the deck in 1.4.74.</summary>
    public const double QuantumFuelLow = 0.20;

    /// <summary>
    /// Boost reserve low. The MFD's line since 1.2.83 and the deck's command
    /// key's since 1.2.82; the deck's live key had .40 from 1.3.55 until
    /// 1.4.76, with no reason written down. The lowest reserve in the
    /// 2026-11-29 recording was .336, so .40 would have warned in ordinary
    /// boosting. The game's own "critical" flag is shown apart from this.
    /// </summary>
    public const double BoostLow = 0.20;

    /// <summary>Shields, whole or by face, and the hull: amber under half, red under a quarter.</summary>
    public const double ShieldWatch = 0.50, HullWatch = 0.50;

    /// <summary>Where the voice says "Hull critical": the hull's red, half of <see cref="HullWatch"/>.</summary>
    public const double HullLow = 0.25;

    /// <summary>The body's gauges: amber under these, red under half of each.</summary>
    public const double HealthWatch = 0.75, OxygenWatch = 0.50, FoodWatch = 0.30;

    /// <summary>
    /// Where the voice says oxygen, and food or water, are low. The game's own
    /// threshold for hunger's effects is in nothing read here, so that one is
    /// ours: a quarter left is about half an hour of hydration at the 0.7 a
    /// minute measured on 2026-11-29.
    /// </summary>
    public const double OxygenLow = 0.25, FoodLow = 0.25;

    /// <summary>
    /// At or below this many, decoys or noise are low.
    /// </summary>
    /// <remarks>
    /// The stream sends counts with no capacity beside them. A quarter of the
    /// most seen would call 48 decoys low at 12, but the most seen is only the
    /// full load if the app was watching when the ship was spawned.
    /// </remarks>
    public const int CountermeasuresLow = 3;
}
