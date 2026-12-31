using System.Text.Json;

namespace Quantumwake.Data;

/// <summary>A balance the game reported, kept when it changed.</summary>
public sealed record BalancePoint(DateTimeOffset At, long Balance);

/// <summary>A stretch of time the game's telemetry was reporting the balance (1.3.83).</summary>
public sealed record StreamedSpan(DateTimeOffset From, DateTimeOffset To)
{
    public TimeSpan Length => To - From;
}

/// <summary>
/// A change in the game's balance the ledger has no line for: from the
/// previous figure at <paramref name="From"/> to the one at <paramref name="To"/>,
/// <paramref name="Amount"/> moved that the log did not record.
/// </summary>
public sealed record UnloggedMove(DateTimeOffset From, DateTimeOffset To, long Amount);

/// <summary>
/// <c>telemetry-wallet.json</c>: the aUEC balance the game's telemetry
/// reported, one point per change (1.2.75).
/// </summary>
/// <remarks>
/// <para>
/// The game sends the balance in every frame, 15-17 times a second; only a
/// change is kept, so a long session costs a few lines. When it was last seen
/// at all is kept too, because "10,477,490 as of a second ago" and "as of last
/// Tuesday" are different claims, and the page says which.
/// </para>
/// <para>
/// A 0 balance never arrives: proto3 leaves a zero out, and a missing value is
/// as likely "not sent". So a wallet that truly hits zero is not recorded.
/// </para>
/// </remarks>
public sealed class TelemetryWalletStore
{
    /// <summary>How many changes are kept. A busy trading session moves the balance a few hundred times.</summary>
    public const int Kept = 5000;

    /// <summary>How often a balance that has not changed re-saves when it was last seen.</summary>
    private static readonly TimeSpan SeenSaveEvery = TimeSpan.FromMinutes(1);

    /// <summary>
    /// A silence longer than this ends a streamed span. Frames come 15-17 a
    /// second and the wallet service takes one a second, so two minutes is a
    /// loading screen or a crash, never a lull.
    /// </summary>
    public static readonly TimeSpan SpanGap = TimeSpan.FromMinutes(2);

    /// <summary>Spans kept: a few a session, so years of play.</summary>
    public const int SpansKept = 5000;

    private sealed record Saved(List<BalancePoint> Points, DateTimeOffset? SeenAt, List<StreamedSpan>? Spans = null);

    private readonly string _path;
    private readonly Lock _gate = new();
    private List<BalancePoint> _points = [];
    private List<StreamedSpan> _spans = [];
    private DateTimeOffset? _seenAt;
    private DateTimeOffset _savedAt;

    /// <summary>
    /// The last reading was out of play, so the next one in play opens a new
    /// span. Not saved: after a restart the two-minute gap decides, as before.
    /// </summary>
    private bool _spanClosed;

    public TelemetryWalletStore(string? directory = null)
    {
        _path = Path.Combine(directory ?? Quantumwake.Core.AppPaths.Root, "telemetry-wallet.json");
        Load();
    }

    public IReadOnlyList<BalancePoint> Points
    {
        get { lock (_gate) return [.. _points]; }
    }

    /// <summary>
    /// When the game was streaming (1.3.83): the hours a balance-based rate
    /// divides by. Kept from 1.3.83 on; the points from before have no spans,
    /// because only changes were kept and an unchanged hour left no trace.
    /// </summary>
    public IReadOnlyList<StreamedSpan> Spans
    {
        get { lock (_gate) return [.. _spans]; }
    }

    /// <summary>The newest balance, and when the game last confirmed it.</summary>
    public (BalancePoint Point, DateTimeOffset SeenAt)? Last
    {
        get
        {
            lock (_gate)
                return _points.Count == 0 ? null : (_points[^1], _seenAt ?? _points[^1].At);
        }
    }

    /// <summary>
    /// The balance as of a moment, for a figure read off a screen then to be
    /// checked against; null when the game had given none yet.
    /// </summary>
    /// <remarks>
    /// Dated by when it was last known to hold, not by when it changed. A log
    /// line can land a second after the balance it explains, so a baseline
    /// dated at the change would count that line a second time.
    /// </remarks>
    public WalletBaseline? Before(DateTimeOffset moment)
    {
        lock (_gate)
        {
            var i = _points.FindLastIndex(p => p.At < moment);
            if (i < 0) return null;
            var point = _points[i];
            var held = i == _points.Count - 1 ? _seenAt ?? point.At
                : _spans.LastOrDefault(s => s.From <= point.At && s.To >= point.At)?.To ?? point.At;
            if (held > moment) held = moment;
            return new WalletBaseline(held > point.At ? held : point.At, point.Balance, FromGame: true);
        }
    }

    /// <summary>Takes one reading; returns true when it was a change and was kept.</summary>
    /// <param name="play">
    /// False while the game says it is in the main menu, loading or in Arena
    /// Commander (1.4.6, <see cref="Quantumwake.Core.Telemetry.GamePhase.CountsAsPlay"/>):
    /// the balance is still kept, but the moment is no streamed hour, and the
    /// span it interrupts is closed so the next one starts afresh rather than
    /// bridging the gap.
    /// </param>
    public bool Note(DateTimeOffset at, long balance, bool play = true)
    {
        lock (_gate)
        {
            _seenAt = at;
            if (!play) _spanClosed = true;
            else if (!_spanClosed && _spans.Count > 0 && at >= _spans[^1].To && at - _spans[^1].To <= SpanGap)
                _spans[^1] = _spans[^1] with { To = at };
            else
            {
                _spanClosed = false;
                _spans.Add(new StreamedSpan(at, at));
                if (_spans.Count > SpansKept) _spans.RemoveRange(0, _spans.Count - SpansKept);
            }
            if (_points.Count > 0 && _points[^1].Balance == balance)
            {
                if (at - _savedAt >= SeenSaveEvery) Save(at);
                return false;
            }
            _points.Add(new BalancePoint(at, balance));
            if (_points.Count > Kept) _points.RemoveRange(0, _points.Count - Kept);
            Save(at);
            return true;
        }
    }

    /// <summary>
    /// The game said it is out of play with no balance to note: the main menu
    /// may send none. Ends the open span all the same, so a quick trip to the
    /// menu and back is not bridged by the two-minute gap.
    /// </summary>
    public void OutOfPlay()
    {
        lock (_gate) _spanClosed = true;
    }

    private void Save(DateTimeOffset at)
    {
        _savedAt = at;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(new Saved(_points, _seenAt, _spans)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_path) && JsonSerializer.Deserialize<Saved>(File.ReadAllText(_path)) is { } saved)
            {
                _points = [.. saved.Points.OrderBy(p => p.At)];
                _seenAt = saved.SeenAt;
                _spans = [.. (saved.Spans ?? []).OrderBy(x => x.From)];
            }
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            _points = [];
            _spans = [];
        }
    }
}

/// <summary>
/// Sets the game's balance changes against the ledger, to find money that
/// moved without a line in the log (1.2.75).
/// </summary>
/// <remarks>
/// <para>
/// The ledger is built from the log, and the log misses things: insurance,
/// hangar fees, fines, trades the parser does not know. Until now the only way
/// to see that was a mobiGlas screenshot, set against the ledger's running
/// sum since the last one. The telemetry balance does the same, continuously
/// and to the aUEC.
/// </para>
/// <para>
/// Each change is matched to ledger lines of the same amount close by, one,
/// two or three of them, so a payout and a purchase a second apart are not
/// mixed up. What no lines account for is the unlogged part. Log time and
/// telemetry time are both this PC's clock, but a log line can land a little
/// before or after the balance moves, hence the window either side.
/// </para>
/// </remarks>
public static class WalletMoves
{
    /// <summary>How far a ledger line may be from the change it explains.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(20);

    private const int MaxCandidates = 12;

    public static IReadOnlyList<UnloggedMove> Unlogged(IReadOnlyList<BalancePoint> points, IReadOnlyList<LedgerEntry> ledger) => [.. Explain(points, ledger)
        .Where(m => m.Parts.Any(p => p.Kind == MoneyStats.NotInLog))
        .Select(m => new UnloggedMove(m.From, m.At, m.Parts.Where(p => p.Kind == MoneyStats.NotInLog).Sum(p => p.Amount)))];

    /// <summary>
    /// Every change of the balance with the ledger lines that explain it, and
    /// what they leave as <see cref="MoneyStats.NotInLog"/> (1.4.1). Each line
    /// explains one change at most, the nearest it fits.
    /// </summary>
    public static IReadOnlyList<ExplainedMove> Explain(IReadOnlyList<BalancePoint> points, IReadOnlyList<LedgerEntry> ledger)
    {
        var moves = new List<ExplainedMove>();
        var used = new HashSet<LedgerEntry>(ReferenceEqualityComparer.Instance);
        var lines = ledger.OrderBy(e => e.At).ToList();
        static MovePart Part(LedgerEntry e) => new(e.Kind, (long)Math.Round(e.Amount), e.What);

        for (var i = 1; i < points.Count; i++)
        {
            var from = points[i - 1];
            var to = points[i];
            var delta = to.Balance - from.Balance;

            var near = lines
                .Where(e => !used.Contains(e) && e.At > from.At - Window && e.At <= to.At + Window)
                .OrderBy(e => Math.Abs((e.At - to.At).Ticks))
                .Take(MaxCandidates)
                .ToList();
            if (Subset(near, delta) is { } match)
            {
                used.UnionWith(match);
                moves.Add(new ExplainedMove(from.At, to.At, delta, [.. match.Select(Part)]));
                continue;
            }

            // No combination explains it: the lines inside the interval are
            // its own, and whatever they leave is what the log missed.
            var inside = lines.Where(e => !used.Contains(e) && e.At > from.At && e.At <= to.At).ToList();
            used.UnionWith(inside);
            var parts = inside.Select(Part).ToList();
            var residual = delta - (long)Math.Round(inside.Sum(e => e.Amount));
            if (residual != 0) parts.Add(new MovePart(MoneyStats.NotInLog, residual, null));
            moves.Add(new ExplainedMove(from.At, to.At, delta, parts));
        }
        return moves;
    }

    /// <summary>One, two or three of the lines whose amounts add up to the change, nearest first.</summary>
    private static List<LedgerEntry>? Subset(List<LedgerEntry> near, long delta)
    {
        static bool Same(decimal sum, long delta) => Math.Abs(sum - delta) < 1m;

        foreach (var a in near)
            if (Same(a.Amount, delta)) return [a];
        for (var i = 0; i < near.Count; i++)
            for (var j = i + 1; j < near.Count; j++)
                if (Same(near[i].Amount + near[j].Amount, delta)) return [near[i], near[j]];
        for (var i = 0; i < near.Count; i++)
            for (var j = i + 1; j < near.Count; j++)
                for (var k = j + 1; k < near.Count; k++)
                    if (Same(near[i].Amount + near[j].Amount + near[k].Amount, delta)) return [near[i], near[j], near[k]];
        return null;
    }
}

/// <summary>
/// What the balance did over some streamed hours: the net, everything that
/// came in and went out, and per hour.
/// </summary>
public sealed record BalanceRate(long Net, long Gained, long Spent, double Hours, decimal PerHour, int Days);

/// <summary>One local day of the balance, for the Ledger's money-by-day table.</summary>
/// <param name="Hours">Streamed hours, or null for a day from before spans were kept.</param>
public sealed record BalanceDay(DateOnly Day, long Net, long Gained, long Spent, double? Hours, decimal? PerHour);

/// <summary>
/// Earnings from the game's own balance (1.3.83): every aUEC, where the
/// logs see only commodity trades.
/// </summary>
/// <remarks>
/// <para>
/// Only what moved inside a streamed span counts, and only the span's hours
/// divide it. The balance at a span's start is the last point at or before
/// it - the store keeps a point only on a change, so an unchanged balance
/// carried in is that last point - and money that moved while the stream was
/// off, the app closed or the game on another PC, shows up as the first
/// point of the next span and is left out rather than credited to an evening
/// it was not earned in.
/// </para>
/// <para>
/// Net, not income: cargo bought and not yet sold counts as spent, a
/// repair or a fine is subtracted. That is how fast money accumulates, which
/// is what a goal needs.
/// </para>
/// </remarks>
public static class BalanceRates
{
    /// <summary>Below this many streamed hours there is no rate, the same floor the trading rate uses.</summary>
    public const double MinHours = 0.1;

    public static BalanceRate Over(IReadOnlyList<BalancePoint> points, IReadOnlyList<StreamedSpan> spans, DateTimeOffset now, int days = 0)
    {
        var since = days > 0 ? now.AddDays(-days) : DateTimeOffset.MinValue;
        long net = 0, gained = 0, spent = 0;
        double hours = 0;
        foreach (var span in spans)
        {
            if (span.To < since) continue;
            var from = span.From < since ? since : span.From;
            var (n, g, x) = Moved(points, from, span.To);
            net += n; gained += g; spent += x;
            hours += (span.To - from).TotalHours;
        }
        return new BalanceRate(net, gained, spent, hours, hours >= MinHours ? net / (decimal)hours : 0m, days);
    }

    /// <summary>
    /// The balance by local day, newest first. Days with spans say their
    /// hours; days from before 1.3.83 add up the changes within the day and
    /// leave the hours unknown, and the change carried in from the previous
    /// day is left out of both, since when it happened is not known.
    /// </summary>
    public static IReadOnlyList<BalanceDay> ByDay(IReadOnlyList<BalancePoint> points, IReadOnlyList<StreamedSpan> spans, TimeZoneInfo zone)
    {
        DateOnly DayOf(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);
        var days = new Dictionary<DateOnly, (long Net, long Gained, long Spent, double Hours, bool Streamed)>();

        // A span is filed under the day it started: an evening past midnight stays one evening.
        foreach (var span in spans)
        {
            var (n, g, x) = Moved(points, span.From, span.To);
            var day = DayOf(span.From);
            days.TryGetValue(day, out var d);
            days[day] = (d.Net + n, d.Gained + g, d.Spent + x, d.Hours + span.Length.TotalHours, true);
        }

        var firstSpan = spans.Count > 0 ? spans[0].From : DateTimeOffset.MaxValue;
        for (var i = 1; i < points.Count; i++)
        {
            if (points[i].At >= firstSpan) break;
            var day = DayOf(points[i].At);
            if (DayOf(points[i - 1].At) != day || (days.TryGetValue(day, out var seen) && seen.Streamed)) continue;
            var move = points[i].Balance - points[i - 1].Balance;
            days.TryGetValue(day, out var d);
            days[day] = (d.Net + move, d.Gained + Math.Max(move, 0), d.Spent + Math.Max(-move, 0), 0, false);
        }

        return [.. days.OrderByDescending(d => d.Key).Select(d => new BalanceDay(d.Key, d.Value.Net, d.Value.Gained, d.Value.Spent,
            d.Value.Streamed ? d.Value.Hours : null,
            d.Value.Streamed && d.Value.Hours >= MinHours ? d.Value.Net / (decimal)d.Value.Hours : null))];
    }

    /// <summary>What the balance did between two moments of one span.</summary>
    private static (long Net, long Gained, long Spent) Moved(IReadOnlyList<BalancePoint> points, DateTimeOffset from, DateTimeOffset to)
    {
        long? last = null;
        long net = 0, gained = 0, spent = 0;
        foreach (var point in points)
        {
            if (point.At > to) break;
            if (point.At <= from) { last = point.Balance; continue; }
            if (last is { } before)
            {
                var move = point.Balance - before;
                net += move;
                if (move > 0) gained += move; else spent -= move;
            }
            last = point.Balance;
        }
        return (net, gained, spent);
    }
}

