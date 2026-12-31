namespace Quantumwake.Data;

/// <summary>
/// How old a live reading may be and still count as now: one place (1.4.74)
/// for the server, the Stream Deck and, held to it by a test, the pages.
/// </summary>
/// <remarks>
/// Two other figures look like copies and answer other questions.
/// <see cref="WalletStandings.LiveFor"/> (10 s) is how long a confirmed
/// balance is called live: money does not change by itself.
/// <c>TelemetryQuantumLeg.LostAfter</c> (30 s) is when a jump whose drive went
/// silent is given up as over.
/// </remarks>
public static class Freshness
{
    /// <summary>
    /// How long a telemetry frame is the game's state. The stream runs at
    /// 15-17 a second, so two seconds is some thirty frames missed.
    /// <c>FRESH_MS</c> in <c>web/mfd-core.js</c>.
    /// </summary>
    public static readonly TimeSpan Frame = TimeSpan.FromSeconds(2);

    /// <summary>
    /// How long a look at the power screen is. Longer than a frame because it
    /// is another clock: the screen reader looks at most every 0.9 s and can
    /// miss a look, so two seconds would have the pips flicker between live
    /// and stale. <c>PIPS_STALE</c> in <c>web/mfd-core.js</c>.
    /// </summary>
    public static readonly TimeSpan Screen = TimeSpan.FromSeconds(5);

    /// <summary>Whether a frame of this age is still the game's state.</summary>
    public static bool FrameIsFresh(TimeSpan age) => age <= Frame;
}
