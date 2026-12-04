using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>
/// Keeps the aUEC balance the game's telemetry reports (1.2.75), once a second,
/// so the Ledger has the exact figure and every change to check the log against.
/// </summary>
/// <remarks>
/// Once a second is enough: the store only grows on a change, and a purchase
/// that moves the balance twice inside a second is still one change of the
/// sum, which is what the ledger is checked against.
/// </remarks>
public sealed class TelemetryWalletService(
    TelemetryService telemetry,
    TelemetryWalletStore wallet,
    ILogger<TelemetryWalletService> logger) : BackgroundService
{
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        using var tick = new PeriodicTimer(Every);
        try
        {
            while (await tick.WaitForNextTickAsync(stopping))
            {
                try
                {
                    Tick(DateTimeOffset.UtcNow);
                }
                catch (Exception e) when (e is not OperationCanceledException)
                {
                    logger.LogWarning(e, "Telemetry wallet tick failed.");
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>One reading; true when the balance changed and was kept.</summary>
    public bool Tick(DateTimeOffset at) =>
        telemetry.Fresh()?.Long("actor.state.uec_balance") is { } balance && wallet.Note(at, balance);
}
