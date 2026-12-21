using Quantumwake.Server;
using Xunit;

namespace Quantumwake.Tests;

/// <summary>
/// The gate in front of the outline tracer (1.4.48): a Fleet page asks for
/// every hull at once, and twelve traces together took ten seconds each and
/// three gigabytes.
/// </summary>
public class OnceEachTests
{
    [Fact]
    public async Task NoMoreThanTheSlotsRunAtOnce()
    {
        var gate = new OnceEach<int>(2);
        int running = 0, most = 0;
        var go = new TaskCompletionSource();
        int Work(int n)
        {
            var now = Interlocked.Increment(ref running);
            InterlockedMax(ref most, now);
            go.Task.Wait(TimeSpan.FromSeconds(5));
            Thread.Sleep(20);
            Interlocked.Decrement(ref running);
            return n;
        }

        var asks = Enumerable.Range(0, 12).Select(n => gate.Get($"hull{n}", () => Work(n))).ToArray();
        // Waited for, not slept for: the work starts on the thread pool, and a
        // busy runner took more than a fixed 100 ms to start the second one. The
        // first v1.4.61 release build failed here with one running, on timing alone.
        var until = DateTime.UtcNow.AddSeconds(4);
        while (Volatile.Read(ref running) < 2 && DateTime.UtcNow < until) await Task.Delay(10);
        // A moment more, so a third that slipped past the gate would show.
        await Task.Delay(50);
        Assert.Equal(2, Volatile.Read(ref running));
        go.SetResult();
        var got = await Task.WhenAll(asks);

        Assert.Equal(Enumerable.Range(0, 12), got);
        Assert.Equal(2, most);
    }

    [Fact]
    public async Task TheSameKeyIsWorkedOnceAndShared()
    {
        var gate = new OnceEach<string?>(2);
        var made = 0;
        string? Make() { Interlocked.Increment(ref made); Thread.Sleep(30); return "outline"; }

        var first = gate.Get("RSI_Constellation_Mk5_Centaurus", Make);
        var second = gate.Get("rsi_constellation_mk5_centaurus", Make);
        Assert.Same(first, gate.Asked("RSI_Constellation_Mk5_Centaurus"));
        Assert.Equal("outline", await first);
        Assert.Equal("outline", await second);
        Assert.Equal(1, made);
    }

    [Fact]
    public async Task NothingAskedIsNull_AndNoModelIsKeptAsNull()
    {
        var gate = new OnceEach<byte[]?>(1);
        Assert.Null(gate.Asked("DRAK_Clipper"));
        var made = 0;
        Assert.Null(await gate.Get("DRAK_Clipper", () => { made++; return null; }));
        Assert.Null(await gate.Get("DRAK_Clipper", () => { made++; return null; }));
        Assert.Equal(1, made);
    }

    private static void InterlockedMax(ref int target, int value)
    {
        for (var seen = Volatile.Read(ref target); value > seen; seen = Volatile.Read(ref target))
            if (Interlocked.CompareExchange(ref target, value, seen) == seen) return;
    }
}
