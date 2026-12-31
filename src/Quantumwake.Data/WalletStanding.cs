namespace Quantumwake.Data;

/// <summary>
/// What the Ledger can say about the balance: the last figure read off a
/// screen, and where the logs have moved it since.
/// </summary>
/// <param name="Balance">The figure as it was on the screen.</param>
/// <param name="MovedSince">Every movement the ledger recorded after the shot, netted. Zero when nothing has.</param>
/// <param name="MovementsSince">How many lines that was, so the estimate can say what it rests on.</param>
/// <param name="Source">Where the figure came from: a screen read, or the game's telemetry (1.2.75).</param>
/// <param name="Live">The game confirmed it within the last few seconds: the balance now, not then.</param>
/// <param name="Estimate">
/// The balance plus the movement - what the wallet holds now if every aUEC
/// that moved left a line in the log. It is an estimate and is labelled one
/// on the page, because the logs miss things: insurance claims, hangar fees,
/// a trade the parser did not recognise. The next screenshot says how far off it was.
/// </param>
public sealed record WalletStanding(
    string? Shot,
    DateTimeOffset ShotAt,
    long Balance,
    decimal MovedSince,
    int MovementsSince,
    long Estimate,
    string Source = WalletStanding.Screen,
    bool Live = false)
{
    public const string Screen = "screen";
    public const string Telemetry = "telemetry";
}

public static class WalletStandings
{
    /// <summary>The standing now, or null when no screenshot has ever shown a balance that read.</summary>
    /// <remarks>
    /// The ledger is a movement record - <c>Game.log</c> never states a total -
    /// so a balance only exists once a screen has been read, and the running
    /// sum is what carries it forward from there. The whole ledger rather than
    /// a period, because the shot may be older than any period the page offers.
    /// </remarks>
    public static WalletStanding? Now(ScreenReadingStore readings, LogLibrary library,
        TelemetryWalletStore? telemetry = null, DateTimeOffset? asOf = null)
    {
        // The game's own figure (1.2.75), when it is newer than any screen
        // read: exact to the aUEC, and as of the last frame rather than the
        // last screenshot.
        var screen = readings.LastWallet();
        if (telemetry?.Last is { } game && (screen is null || game.SeenAt > screen.At))
        {
            var (gameMoved, gameLines) = Since(library.Ledger(), game.SeenAt);
            var live = (asOf ?? DateTimeOffset.UtcNow) - game.SeenAt <= LiveFor;
            return new WalletStanding(null, game.SeenAt, game.Point.Balance, gameMoved, gameLines,
                game.Point.Balance + (long)Math.Round(gameMoved), WalletStanding.Telemetry, live);
        }

        if (screen is not { } last) return null;

        var (moved, lines) = Since(library.Ledger(), last.At);
        return new WalletStanding(last.Shot, last.At, last.Balance, moved, lines,
            last.Balance + (long)Math.Round(moved));
    }

    /// <summary>
    /// How recently the game must have confirmed the balance for it to be
    /// called live. Not the frame's freshness (<see cref="Freshness.Frame"/>,
    /// 2 s): it is measured from the last confirmation, which is taken once a
    /// second, and a balance does not drift while nobody spends.
    /// </summary>
    public static readonly TimeSpan LiveFor = TimeSpan.FromSeconds(10);

    /// <summary>
    /// What the ledger moved after a moment. Newest first: the head carries the
    /// total to date, and the first entry at or before the moment carries the
    /// total as it stood then.
    /// </summary>
    private static (decimal Moved, int Lines) Since(IReadOnlyList<LedgerEntry> ledger, DateTimeOffset at)
    {
        var now = ledger.FirstOrDefault()?.Running ?? 0m;
        var then = ledger.FirstOrDefault(e => e.At <= at)?.Running ?? 0m;
        return (now - then, ledger.Count(e => e.At > at));
    }
}
