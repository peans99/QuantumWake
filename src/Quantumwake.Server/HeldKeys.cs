using System.Collections.Concurrent;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>
/// Keys down in the game under a finger on the Stream Deck: down when the
/// finger goes down, up when it lifts, and up by themselves when nobody says
/// the finger is still there.
/// </summary>
/// <remarks>
/// <para>
/// The deck's plugin and the app are two programs, so the word that a finger
/// lifted can be lost: the plugin crashes, Stream Deck restarts, the request
/// fails. A key left down in the game is a throttle stuck open. So a held key
/// is on a lease. The plugin says "still held" every 400 ms for as long as the
/// finger stays, and a key nobody has spoken for in <see cref="Lease"/> is let
/// go. There is no limit on how long a finger may stay: a horn or a tractor
/// beam is held for as long as it is held.
/// </para>
/// <para>
/// What this cannot cover is the app itself being killed with a key down.
/// Closing it lets every key go first.
/// </para>
/// </remarks>
public sealed class HeldKeys(IGameKeyboard? keyboard = null, TimeProvider? clock = null) : IDisposable
{
    /// <summary>Three missed words and a half: long enough for a busy plugin, short enough that a stuck key is a blip.</summary>
    public static readonly TimeSpan Lease = TimeSpan.FromSeconds(1.5);

    /// <summary>The shortest a key stays down, so a touch registers as a tap (the plugin's figure since 1.2.9).</summary>
    public static readonly TimeSpan Tap = TimeSpan.FromMilliseconds(60);

    /// <summary><see cref="Lease"/>, unless a test cannot wait for it.</summary>
    public TimeSpan LeaseFor { get; init; } = Lease;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly ConcurrentDictionary<string, Held> _held = new(StringComparer.Ordinal);

    private sealed class Held(KeyPlan plan)
    {
        public KeyPlan Plan { get; } = plan;
        public long DownAt;
        public TimeSpan Least;
        public ITimer? Lease;
        public bool Down;
    }

    /// <summary>How many keys are down now.</summary>
    public int Count => _held.Count;

    /// <summary>
    /// Puts a key down for a press the plugin named. A tap key comes up by
    /// itself after <see cref="Tap"/>, however long the finger stays; any other
    /// waits for <see cref="UpAsync"/>. The same press sent twice presses once.
    /// </summary>
    /// <param name="least">The key's own fixed hold: it stays down this long even when the finger does not.</param>
    /// <returns>Whether it went down, and whether it is now owed an <see cref="UpAsync"/>.</returns>
    public (KeyPress Pressed, bool Holding) Down(string press, KeyPlan plan, TimeSpan least, bool tap)
    {
        if (keyboard is null) return (KeyPress.Not(GamePress.NoKeyboardWhy), false);
        // A double tap is not something a finger can hold; it is pressed whole.
        if (plan.Taps > 1) return (keyboard.Press(plan), false);

        var held = new Held(plan) { Least = tap || least < Tap ? Tap : least };
        if (!_held.TryAdd(press, held)) return (new KeyPress(true), !tap);
        KeyPress sent;
        lock (held)
        {
            sent = keyboard.Down(plan);
            held.Down = sent.Sent;
            held.DownAt = _clock.GetTimestamp();
            if (sent.Sent && !tap)
                held.Lease = _clock.CreateTimer(_ => LetGo(press, held), null, LeaseFor, Timeout.InfiniteTimeSpan);
        }
        if (!sent.Sent) _held.TryRemove(press, out _);
        else if (tap) _ = UpAsync(press);
        return (sent, sent.Sent && !tap);
    }

    /// <summary>The finger is still there. False when the key is up already, so the plugin can stop saying so.</summary>
    public bool Still(string press)
    {
        if (!_held.TryGetValue(press, out var held)) return false;
        lock (held) return held.Down && held.Lease?.Change(LeaseFor, Timeout.InfiniteTimeSpan) == true;
    }

    /// <summary>
    /// The finger lifted. Returns once the key is up, which is at once unless
    /// the key has a fixed hold still to run.
    /// </summary>
    /// <param name="now">Without waiting out the fixed hold: the page on the deck changed under the finger.</param>
    public async Task<bool> UpAsync(string press, bool now = false)
    {
        if (!_held.TryGetValue(press, out var held)) return false;
        TimeSpan left;
        lock (held)
        {
            // The rest of a fixed hold is this method's to see out.
            held.Lease?.Dispose();
            held.Lease = null;
            left = held.Least - _clock.GetElapsedTime(held.DownAt);
        }
        if (!now && left > TimeSpan.Zero) await Task.Delay(left, _clock).ConfigureAwait(false);
        return LetGo(press, held);
    }

    private bool LetGo(string press, Held held)
    {
        lock (held)
        {
            if (!held.Down) return false;
            held.Down = false;
            held.Lease?.Dispose();
            keyboard!.Up(held.Plan);
        }
        _held.TryRemove(press, out _);
        return true;
    }

    /// <summary>Everything up: the app is closing.</summary>
    public void Dispose()
    {
        foreach (var (press, held) in _held) LetGo(press, held);
    }
}
