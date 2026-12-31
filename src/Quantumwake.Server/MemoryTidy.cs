using System.Runtime;

namespace Quantumwake.Server;

/// <summary>
/// Gives memory back after a burst of work (1.4.72).
/// </summary>
/// <remarks>
/// <para>
/// "Check why we are hitting 3 gig" (Nicolas, 2026-12-30). It was not a leak.
/// The first start after a game patch traces every hull's outline again from
/// its mesh, tens of megabytes each. On a copy of his data that took the
/// process from 1.0 GB to 1.7 GB, and a heap snapshot 20 s later found 744 MB
/// of large objects of which 48 MB were in use. The runtime collects when a
/// program allocates, and with the work done nothing did - on a machine with
/// 64 GB it is in no hurry either - so the rest was held for as long as the
/// app ran, beside a game that wanted it.
/// </para>
/// <para>
/// So once the heap has grown well past what it was and has stopped growing,
/// collect once and hand the pages back. What is left becomes the new
/// ordinary, so a heap that is large because it is used is not collected
/// again and again.
/// </para>
/// </remarks>
public sealed class MemoryTidy(ILogger<MemoryTidy> log) : BackgroundService
{
    internal const long Grown = 400L << 20;
    internal const long Still = 50L << 20;

    /// <summary>Whether it is worth a collection: well over the ordinary size, and no longer growing.</summary>
    internal static bool Due(long committed, long before, long ordinary) =>
        committed > ordinary + Grown && committed <= before + Still;

    protected override async Task ExecuteAsync(CancellationToken stop)
    {
        long before = 0, ordinary = 0;
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(30));
        try
        {
            while (await timer.WaitForNextTickAsync(stop))
            {
                var committed = Committed();
                if (Due(committed, before, ordinary))
                {
                    var clock = System.Diagnostics.Stopwatch.StartNew();
                    GCSettings.LargeObjectHeapCompactionMode = GCLargeObjectHeapCompactionMode.CompactOnce;
                    GC.Collect(GC.MaxGeneration, GCCollectionMode.Aggressive, blocking: true, compacting: true);
                    ordinary = Committed();
                    log.LogInformation("Memory tidied: heap {Before} MB to {After} MB in {Ms} ms",
                        committed >> 20, ordinary >> 20, clock.ElapsedMilliseconds);
                    committed = ordinary;
                }
                before = committed;
            }
        }
        catch (OperationCanceledException) { }
    }

    // What the collector holds from Windows now. GCMemoryInfo has the same
    // figure only as of the last collection, and no collection is the trouble.
    private static long Committed()
    {
        var info = GC.GetGCMemoryInfo(GCKind.Any);
        return Math.Max(info.TotalCommittedBytes, GC.GetTotalMemory(false));
    }
}
