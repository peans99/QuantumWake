namespace Quantumwake.Data;

/// <summary>One part of a balance move: the ledger kind that explains it, or <see cref="MoneyStats.NotInLog"/>.</summary>
public sealed record MovePart(string Kind, long Amount, string? What);

/// <summary>A change of the game's balance with what explains it.</summary>
public sealed record ExplainedMove(DateTimeOffset From, DateTimeOffset At, long Delta, IReadOnlyList<MovePart> Parts);

/// <summary>Money of one kind over the period, in or out.</summary>
public sealed record MoneySource(string Kind, long Amount, int Moves);

/// <summary>A single move worth naming: the largest in or out.</summary>
public sealed record MoneyMove(DateTimeOffset At, long Amount, string Kind, string? What);

/// <summary>A week of the balance, Monday first, local time.</summary>
public sealed record MoneyWeek(DateOnly Monday, long Net, long Gained, long Spent, double? Hours, decimal? PerHour);

/// <summary>A streamed span long enough to call a session.</summary>
public sealed record MoneySession(DateTimeOffset From, DateTimeOffset To, double Hours, long Net, long Gained, long Spent, decimal? PerHour, string? TopSource);

/// <summary>The Ledger's money section (1.4.1).</summary>
public sealed record MoneyPicture(
    int Days,
    long Net,
    long Gained,
    long Spent,
    double? Hours,
    decimal? PerHour,
    IReadOnlyList<MoneySource> CameFrom,
    IReadOnlyList<MoneySource> WentTo,
    BalanceDay? BestDay,
    BalanceDay? WorstDay,
    MoneyMove? BiggestIn,
    MoneyMove? BiggestOut,
    IReadOnlyList<BalancePoint> Series,
    IReadOnlyList<BalanceDay> ByDay,
    IReadOnlyList<MoneyWeek> Weeks,
    IReadOnlyList<MoneySession> Sessions,
    DateTimeOffset? SpansSince);

/// <summary>
/// What the game's balance says about money over a period (1.4.1), every
/// change put down to the ledger lines that explain it.
/// </summary>
/// <remarks>
/// <para>
/// The ledger alone can say what was traded and which contracts paid in the
/// log; the balance alone can say how much moved. Matched, each change has a
/// source: the ledger kinds that add up to it (<see cref="WalletMoves"/>'s
/// matching), and whatever they leave is "not in the log" - contracts that do
/// not write a payout line, bounties, refunds coming in; repairs, fines,
/// fees, insurance and shop purchases the parser does not know going out.
/// That remainder is reported as it is, not guessed into a kind.
/// </para>
/// <para>
/// What counts is what <see cref="BalanceRates"/> counts: changes inside a
/// streamed span, and before spans were kept, changes within one local day.
/// Money that moved while the stream was off is never in a total.
/// </para>
/// </remarks>
public static class MoneyStats
{
    public const string NotInLog = "Not in the log";

    /// <summary>Shorter than this a span is a reconnect, not a session.</summary>
    public static readonly TimeSpan SessionFloor = TimeSpan.FromMinutes(5);

    public static MoneyPicture For(
        IReadOnlyList<BalancePoint> points,
        IReadOnlyList<StreamedSpan> spans,
        IReadOnlyList<LedgerEntry> ledger,
        TimeZoneInfo zone,
        DateTimeOffset now,
        int days = 0)
    {
        var since = days > 0 ? now.AddDays(-days) : DateTimeOffset.MinValue;
        var counted = Counted(points, spans, zone);
        var moves = WalletMoves.Explain(points, ledger)
            .Where(m => m.At >= since && counted.Contains(m.At))
            .ToList();

        long gained = moves.Where(m => m.Delta > 0).Sum(m => m.Delta);
        long spent = -moves.Where(m => m.Delta < 0).Sum(m => m.Delta);
        var hours = spans.Where(s => s.To >= since).Sum(s => (s.To - (s.From < since ? since : s.From)).TotalHours);
        var rate = BalanceRates.Over(points, spans, now, days);

        var parts = moves.SelectMany(m => m.Parts.Select(p => (Move: m, Part: p))).ToList();
        List<MoneySource> Sources(bool income) => [.. parts
            .Where(x => income ? x.Part.Amount > 0 : x.Part.Amount < 0)
            .GroupBy(x => x.Part.Kind)
            .Select(g => new MoneySource(g.Key, Math.Abs(g.Sum(x => x.Part.Amount)), g.Select(x => x.Move).Distinct().Count()))
            .OrderByDescending(s => s.Amount)];

        MoneyMove? Biggest(bool income)
        {
            var move = income ? moves.Where(m => m.Delta > 0).MaxBy(m => m.Delta) : moves.Where(m => m.Delta < 0).MinBy(m => m.Delta);
            if (move is null) return null;
            var main = move.Parts.OrderByDescending(p => Math.Abs(p.Amount)).First();
            return new MoneyMove(move.At, move.Delta, main.Kind, main.What);
        }

        var byDay = BalanceRates.ByDay(points, spans, zone)
            .Where(d => days == 0 || d.Day >= DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(since, zone).DateTime))
            .ToList();

        // The balance carried into the period, then every change in it: the chart's line.
        var series = new List<BalancePoint>();
        if (points.LastOrDefault(p => p.At < since) is { } carried) series.Add(carried with { At = since });
        series.AddRange(points.Where(p => p.At >= since));

        return new MoneyPicture(
            days,
            gained - spent,
            gained,
            spent,
            hours > 0 ? hours : null,
            rate.Hours >= BalanceRates.MinHours ? rate.PerHour : null,
            Sources(income: true),
            Sources(income: false),
            byDay.Where(d => d.Net > 0).MaxBy(d => d.Net),
            byDay.Where(d => d.Net < 0).MinBy(d => d.Net),
            Biggest(income: true),
            Biggest(income: false),
            series,
            byDay,
            Weeks(byDay),
            Sessions(points, spans, moves, since),
            spans.Count > 0 ? spans[0].From : null);
    }

    /// <summary>The moments whose change counts, by the rule <see cref="BalanceRates"/> uses.</summary>
    private static HashSet<DateTimeOffset> Counted(IReadOnlyList<BalancePoint> points, IReadOnlyList<StreamedSpan> spans, TimeZoneInfo zone)
    {
        DateOnly DayOf(DateTimeOffset at) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(at, zone).DateTime);
        var firstSpan = spans.Count > 0 ? spans[0].From : DateTimeOffset.MaxValue;
        var counted = new HashSet<DateTimeOffset>();
        var s = 0;
        for (var i = 1; i < points.Count; i++)
        {
            var at = points[i].At;
            if (at < firstSpan)
            {
                if (DayOf(points[i - 1].At) == DayOf(at)) counted.Add(at);
                continue;
            }
            while (s < spans.Count && spans[s].To < at) s++;
            if (s < spans.Count && spans[s].From < at && at <= spans[s].To) counted.Add(at);
        }
        return counted;
    }

    private static List<MoneyWeek> Weeks(IReadOnlyList<BalanceDay> days) => [.. days
        .GroupBy(d => d.Day.AddDays(-(((int)d.Day.DayOfWeek + 6) % 7)))
        .OrderByDescending(g => g.Key)
        .Take(8)
        .Select(g =>
        {
            var streamed = g.Where(d => d.Hours is not null).ToList();
            double? hours = streamed.Count > 0 ? streamed.Sum(d => d.Hours!.Value) : null;
            var net = g.Sum(d => d.Net);
            return new MoneyWeek(g.Key, net, g.Sum(d => d.Gained), g.Sum(d => d.Spent), hours,
                hours >= BalanceRates.MinHours && streamed.Count == g.Count() ? net / (decimal)hours.Value : null);
        })];

    private static List<MoneySession> Sessions(IReadOnlyList<BalancePoint> points, IReadOnlyList<StreamedSpan> spans, List<ExplainedMove> moves, DateTimeOffset since) => [.. spans
        .Where(s => s.To >= since && s.Length >= SessionFloor)
        .OrderByDescending(s => s.From)
        .Take(20)
        .Select(s =>
        {
            var inside = moves.Where(m => m.At > s.From && m.At <= s.To).ToList();
            long gained = inside.Where(m => m.Delta > 0).Sum(m => m.Delta);
            long spent = -inside.Where(m => m.Delta < 0).Sum(m => m.Delta);
            var top = inside.SelectMany(m => m.Parts).Where(p => p.Amount > 0)
                .GroupBy(p => p.Kind).OrderByDescending(g => g.Sum(p => p.Amount)).FirstOrDefault()?.Key;
            var hours = s.Length.TotalHours;
            return new MoneySession(s.From, s.To, hours, gained - spent, gained, spent,
                hours >= BalanceRates.MinHours ? (gained - spent) / (decimal)hours : null, top);
        })];
}
