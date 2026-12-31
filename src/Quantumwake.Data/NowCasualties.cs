using System.Globalization;

namespace Quantumwake.Data;

/// <summary>
/// This session's deaths and downs, the log's count and the stream's events
/// made into one figure each, never added together.
/// </summary>
/// <remarks>
/// <para>
/// The log is late and can be wrong; the events are prompt and can be missing.
/// Read on 2026-12-31 against the six recordings made since 2026-12-19: two
/// <c>ACTOR_DEAD</c>, each answered by the log's corpse lines, 29.7 and 30.0 s
/// later; one corpse burst no event came with, the pilot seated at health 91
/// throughout; and one <c>ACTOR_DOWNED</c> for four "Incapacitated" toasts,
/// 0.2 s before its toast. So an event may show a death sooner and say it is
/// the game's, but it never takes one of the log's away.
/// </para>
/// <para>
/// The log's own counts stay on <c>NowState</c> beside this, for whatever
/// reads them already.
/// </para>
/// </remarks>
public sealed record NowCasualties(NowTally Deaths, NowTally Downs)
{
    /// <summary>
    /// How long after an event the log's line for it may come. Thirty seconds
    /// was measured for a death, twice, which looks like the game giving up
    /// the body on a timer; three times that leaves room for a slower server.
    /// </summary>
    public static readonly TimeSpan LogBehind = TimeSpan.FromSeconds(90);

    /// <summary>How long after the log's line the event may still come: the log is the slower of the two, so this is only slack.</summary>
    public static readonly TimeSpan LogAhead = TimeSpan.FromSeconds(10);

    /// <summary>
    /// Pairs each event with the first unclaimed log line in its window, both
    /// oldest first. One line answers one event, so two quick deaths stay two.
    /// </summary>
    public static IReadOnlyList<CasualtyMatch> Match(IEnumerable<DateTimeOffset> events, IEnumerable<DateTimeOffset> logged)
    {
        var lines = logged.Order().ToList();
        var pairs = new List<CasualtyMatch>();
        foreach (var at in events.Order())
        {
            var i = lines.FindIndex(l => l >= at - LogAhead && l <= at + LogBehind);
            pairs.Add(new(at, i < 0 ? null : lines[i]));
            if (i >= 0) lines.RemoveAt(i);
        }
        pairs.AddRange(lines.Select(l => new CasualtyMatch(null, l)));
        return pairs;
    }
}

/// <summary>An event with the log's line for it, or either alone.</summary>
public sealed record CasualtyMatch(DateTimeOffset? Event, DateTimeOffset? Logged)
{
    /// <summary>
    /// The logbook's line about this pair, or null while the other side may
    /// still come. It names both times so that a reading of the logbook alone
    /// says how far the events can be trusted.
    /// </summary>
    /// <param name="logUpTo">The newest line the log holds: an event is unanswered only once the log has got past its window.</param>
    /// <param name="streamed">Whether the stream ran throughout the time an event for this log line could have come.</param>
    public string? Verdict(string type, string logName, DateTimeOffset logUpTo, Func<DateTimeOffset, DateTimeOffset, bool> streamed)
    {
        if (Event is { } at && Logged is { } logged)
        {
            var late = (logged - at).TotalSeconds;
            return $"{type} at {Time(at)}: the log's {logName} came {Seconds(Math.Abs(late))} {(late < 0 ? "earlier" : "later")}";
        }
        if (Event is { } alone)
            return logUpTo > alone + NowCasualties.LogBehind ? $"{type} at {Time(alone)}: no {logName} in the log within {NowCasualties.LogBehind.TotalSeconds:0} s" : null;
        return Logged is { } line && streamed(line - NowCasualties.LogBehind, line + NowCasualties.LogAhead)
            ? $"The log's {logName} at {Time(line)}: no {type} came" : null;
    }

    private static string Time(DateTimeOffset at) => at.UtcDateTime.ToString("HH:mm:ss.f", CultureInfo.InvariantCulture) + " UTC";
    private static string Seconds(double s) => s.ToString("0.0", CultureInfo.InvariantCulture) + " s";
}

/// <param name="Count">The figure to show; never below the log's.</param>
/// <param name="FromGame">How many of them the stream reported itself.</param>
/// <param name="Source">"game" when the stream reported every one, "both" when some, "log" when none or nothing happened.</param>
public sealed record NowTally(int Count, int FromGame, string Source)
{
    /// <param name="logged">
    /// The log's own count, not the number of its lines in <paramref name="pairs"/>:
    /// whatever the pairing makes of the times, the total cannot fall below it.
    /// </param>
    public static NowTally Of(IReadOnlyList<CasualtyMatch> pairs, int logged)
    {
        var events = pairs.Count(p => p.Event is not null);
        var count = logged + pairs.Count(p => p is { Event: not null, Logged: null });
        return new(count, events, events == 0 ? NowWhere.FromLog : events == count ? NowWhere.FromGame : "both");
    }
}
