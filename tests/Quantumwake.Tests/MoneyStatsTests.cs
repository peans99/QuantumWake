using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// The Ledger's money section (1.4.1): every change of the game's balance
/// put down to the ledger lines that explain it, the rest "not in the log".
/// </summary>
public sealed class MoneyStatsTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 21, 20, 0, 0, TimeSpan.Zero); // a Monday
    private static BalancePoint P(double minutes, long balance) => new(T0.AddMinutes(minutes), balance);
    private static LedgerEntry L(double minutes, string kind, decimal amount, string what = "x") =>
        new(T0.AddMinutes(minutes), kind, what, "", "", amount, 0, true, 0);

    // One evening: cargo bought and sold, a contract the log does not write, a repair.
    private static readonly BalancePoint[] Evening =
    [
        P(0, 1_000_000),
        P(10, 600_000),     // Cargo bought 400k
        P(40, 1_100_000),   // Cargo sold 500k
        P(70, 1_350_000),   // a payout with no line
        P(80, 1_340_000),   // a repair with no line
    ];
    private static readonly LedgerEntry[] Lines = [L(10, "Cargo bought", -400_000, "Iron · 100 SCU"), L(40, "Cargo sold", 500_000, "Iron · 100 SCU")];
    private static readonly StreamedSpan[] Span = [new(T0, T0.AddHours(2))];

    [Fact]
    public void Each_change_is_put_down_to_its_lines_or_to_not_in_the_log()
    {
        var pic = MoneyStats.For(Evening, Span, Lines, TimeZoneInfo.Utc, T0.AddHours(3));

        Assert.Equal(340_000, pic.Net);
        Assert.Equal(750_000, pic.Gained);
        Assert.Equal(410_000, pic.Spent);
        Assert.Equal([("Cargo sold", 500_000L), (MoneyStats.NotInLog, 250_000L)], pic.CameFrom.Select(s => (s.Kind, s.Amount)));
        Assert.Equal([("Cargo bought", 400_000L), (MoneyStats.NotInLog, 10_000L)], pic.WentTo.Select(s => (s.Kind, s.Amount)));
        Assert.Equal(170_000m, pic.PerHour);
        Assert.Equal("Iron · 100 SCU", pic.BiggestIn!.What);
        Assert.Equal(-400_000, pic.BiggestOut!.Amount);
    }

    [Fact]
    public void A_session_is_a_span_of_five_minutes_or_more_and_names_where_most_came_from()
    {
        StreamedSpan[] spans = [new(T0, T0.AddHours(2)), new(T0.AddHours(3), T0.AddHours(3).AddMinutes(2))];

        var pic = MoneyStats.For(Evening, spans, Lines, TimeZoneInfo.Utc, T0.AddHours(4));

        var session = Assert.Single(pic.Sessions);
        Assert.Equal(340_000, session.Net);
        Assert.Equal("Cargo sold", session.TopSource);
        Assert.Equal(2, session.Hours, 6);
    }

    [Fact]
    public void Money_moved_while_the_stream_was_off_is_in_no_total_and_the_period_cuts_the_rest()
    {
        // The second evening opens 5 M richer: moved elsewhere, not earned here.
        BalancePoint[] points = [.. Evening, P(60 * 24, 6_340_000), P(60 * 24 + 30, 6_440_000)];
        StreamedSpan[] spans = [.. Span, new(T0.AddDays(1), T0.AddDays(1).AddHours(1))];

        var all = MoneyStats.For(points, spans, Lines, TimeZoneInfo.Utc, T0.AddDays(1).AddHours(2));
        var lastDay = MoneyStats.For(points, spans, Lines, TimeZoneInfo.Utc, T0.AddDays(1).AddHours(2), days: 1);

        Assert.Equal(440_000, all.Net);
        Assert.Equal(100_000, lastDay.Net);
        // The chart starts the period at the balance carried into it, at the period's start.
        Assert.Equal(1_340_000, lastDay.Series[0].Balance);
        Assert.Equal(T0.AddDays(1).AddHours(2).AddDays(-1), lastDay.Series[0].At);
    }

    [Fact]
    public void Weeks_start_on_monday_and_best_and_worst_days_are_named()
    {
        BalancePoint[] points = [P(0, 100), P(10, 900), P(60 * 24 * 6, 900), P(60 * 24 * 6 + 10, 400), P(60 * 24 * 7, 400), P(60 * 24 * 7 + 10, 450)];

        var pic = MoneyStats.For(points, [], [], TimeZoneInfo.Utc, T0.AddDays(8));

        Assert.Equal([new DateOnly(2026, 12, 28), new DateOnly(2026, 12, 21)], pic.Weeks.Select(w => w.Monday));
        Assert.Equal(300, pic.Weeks[1].Net);
        Assert.Equal(new DateOnly(2026, 12, 21), pic.BestDay!.Day);
        Assert.Equal(new DateOnly(2026, 12, 27), pic.WorstDay!.Day);
        Assert.Null(pic.Weeks[0].Hours);
    }
}
