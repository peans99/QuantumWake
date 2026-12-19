using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// Earnings from the game's own balance (1.3.83): every aUEC, over the hours
/// the telemetry streamed, with money moved while it was off left out.
/// </summary>
public sealed class BalanceRateTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qw-bal-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset T0 = new(2026, 12, 19, 20, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static BalancePoint P(double hours, long balance) => new(T0.AddHours(hours), balance);
    private static StreamedSpan S(double from, double to) => new(T0.AddHours(from), T0.AddHours(to));

    [Fact]
    public void Only_what_moved_inside_a_streamed_span_counts_and_only_its_hours_divide()
    {
        BalancePoint[] points =
        [
            P(0, 1_000_000),          // carried in when the first evening starts
            P(0.5, 1_400_000),        // a contract paid
            P(1.5, 1_300_000),        // a repair
            P(10, 9_000_000),         // the next evening opens on money moved while the stream was off
            P(11, 9_600_000),
        ];
        StreamedSpan[] spans = [S(0, 2), S(10, 11)];

        var rate = BalanceRates.Over(points, spans, T0.AddHours(12));

        Assert.Equal(300_000 + 600_000, rate.Net);
        Assert.Equal(400_000 + 600_000, rate.Gained);
        Assert.Equal(100_000, rate.Spent);
        Assert.Equal(3, rate.Hours, 6);
        Assert.Equal(300_000m, rate.PerHour);
    }

    [Fact]
    public void A_window_cuts_a_span_at_its_start()
    {
        BalancePoint[] points = [P(0, 100), P(1, 200), P(3, 700)];

        var rate = BalanceRates.Over(points, [S(0, 4)], T0.AddHours(2).AddDays(1), days: 1);

        Assert.Equal(500, rate.Net);
        Assert.Equal(2, rate.Hours, 6);
    }

    [Fact]
    public void By_day_streamed_days_have_a_rate_and_older_days_only_their_moves()
    {
        BalancePoint[] points =
        [
            P(-48, 500), P(-47.5, 800), P(-47, 600),   // two days ago, before spans were kept
            P(-24, 5_000),                              // yesterday's only point: moved in from elsewhere, no move within the day
            P(0, 5_000), P(1, 7_000),
        ];

        var days = BalanceRates.ByDay(points, [S(0, 2)], TimeZoneInfo.Utc);

        var today = days[0];
        Assert.Equal(new DateOnly(2026, 12, 19), today.Day);
        Assert.Equal(2_000, today.Net);
        Assert.Equal(1_000m, today.PerHour);
        var old = Assert.Single(days, d => d.Day == new DateOnly(2026, 12, 17));
        Assert.Equal(100, old.Net);
        Assert.Equal(300, old.Gained);
        Assert.Equal(200, old.Spent);
        Assert.Null(old.Hours);
        Assert.DoesNotContain(days, d => d.Day == new DateOnly(2026, 12, 18));
    }

    [Fact]
    public void The_store_runs_readings_into_spans_and_a_long_silence_starts_another()
    {
        var store = new TelemetryWalletStore(_dir);
        for (var s = 0; s <= 90; s++) store.Note(T0.AddSeconds(s), 1_000);
        store.Note(T0.AddMinutes(30), 1_000);

        var spans = new TelemetryWalletStore(_dir).Spans;

        Assert.Equal(2, spans.Count);
        Assert.Equal(TimeSpan.FromSeconds(90), spans[0].Length);
        Assert.Equal(T0.AddMinutes(30), spans[1].From);
    }

    [Fact]
    public void A_wallet_file_from_before_spans_still_loads()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "telemetry-wallet.json"),
            """{"Points":[{"At":"2026-12-01T20:00:00+00:00","Balance":5}],"SeenAt":"2026-12-01T21:00:00+00:00"}""");

        var store = new TelemetryWalletStore(_dir);

        Assert.Single(store.Points);
        Assert.Empty(store.Spans);
    }
}
