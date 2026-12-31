using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>
/// Says the game's own warnings from its telemetry stream (1.2.74): a missile,
/// hits, low hydrogen, low oxygen.
/// </summary>
/// <remarks>
/// Through the same switches as every other callout - the voice, the group's
/// switch and the kind's own row in Settings → Callouts - so turning telemetry
/// on adds callouts only to a pilot who has the voice on. It needs no screen
/// reading: the voice can be on with reading off, and then these are the only
/// callouts said. What was said also lands on the MFD's callout card, since
/// that card lists what the voice was asked to say. The missile also goes to
/// <see cref="LiveScreenService.FromStream"/>, which stops reading the screen
/// for one while the stream carries it.
/// </remarks>
public sealed class TelemetryCalloutService(
    TelemetryService telemetry,
    LiveScreenStore settings,
    ILogger<TelemetryCalloutService> logger,
    ICalloutVoice? voice = null,
    LiveSessionService? session = null,
    LiveScreenService? screen = null) : BackgroundService
{
    /// <summary>A little faster than the stream's 15-17 frames, so a warning is said within a frame or two.</summary>
    private static readonly TimeSpan Every = TimeSpan.FromMilliseconds(150);

    private readonly TelemetryWatch _watch = new(screen?.Missiles);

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
                    logger.LogWarning(e, "Telemetry callout tick failed.");
                }
            }
        }
        catch (OperationCanceledException)
        {
        }
    }

    /// <summary>One look at the newest frame; public so a test can drive it without the clock.</summary>
    public IReadOnlyList<CombatCallout> Tick(DateTimeOffset at)
    {
        if (telemetry.Link == TelemetryLink.Off)
            return [];
        _watch.Playful = settings.Current.Playful;
        var said = _watch.See(telemetry.Fresh(), at, telemetry.Contract()).ToList();
        // The suit check needs the worn armour, which the live session keeps (1.2.78).
        said.AddRange(_watch.SeeSuit(session?.Current?.Environment?.Verdict, at));
        foreach (var callout in said)
        {
            logger.LogInformation("Telemetry callout: {Text}", callout.Text);
            screen?.FromStream(callout);
            if (settings.Current.Speaks(callout.Kind))
                voice?.Say(callout.Text);
        }
        return said;
    }
}
