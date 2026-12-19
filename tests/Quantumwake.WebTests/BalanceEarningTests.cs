namespace Quantumwake.WebTests;

/// <summary>
/// The earning rate from the game's balance on Now, the goal counting down
/// from it, and the Ledger's money by day (1.3.83).
/// </summary>
public sealed class BalanceEarningTests
{
    private const string State = """
        { basis: 'balance', window: { perHour: 120000, days: 30, inGame: '10:00:00' }, lifetime: { perHour: 90000 },
          balance: { leads: true, have: 4000000,
            window: { perHour: 850000, hours: 6.5, days: 30 }, lifetime: { perHour: 700000, hours: 9 } },
          goal: { name: 'Caterpillar', target: 10000000 }, toGo: 6000000, hoursToGoal: 7.06 }
        """;

    [Fact]
    public void The_balance_rate_leads_with_trading_alone_beneath_it()
    {
        var page = new Page();

        Assert.Contains("850", page.Text($"balanceEarningLines({State}).value"));
        Assert.Contains("streamed", page.Text($"balanceEarningLines({State}).sub"));
        Assert.Contains("120", page.Text($"balanceEarningLines({State}).trading"));
    }

    [Fact]
    public void A_spending_evening_reads_below_zero()
    {
        var page = new Page();

        Assert.StartsWith("−", page.Text("balanceEarningLines({ balance: { window: { perHour: -40000, hours: 2, days: 30 }, lifetime: {} } }).value"));
        Assert.True(page.Truth("balanceEarningLines({ balance: { window: { perHour: -40000, hours: 2, days: 30 }, lifetime: {} } }).negative"));
    }

    [Fact]
    public void The_goal_counts_down_from_the_balance()
    {
        var page = new Page();

        var line = page.Text($"goalEtaLine({State})");
        Assert.Contains("to go", line);
        Assert.Contains("of play", line);
        Assert.Equal("you have it", page.Text("goalEtaLine({ balance: { have: 12 }, toGo: 0 })"));
        // No telemetry: the old line, unchanged.
        Assert.Contains("of trading", page.Text("goalEtaLine({ hoursToGoal: 3 })"));
    }

    [Fact]
    public void Money_by_day_says_a_day_without_streamed_hours_has_no_rate()
    {
        var page = new Page();
        page.Do("""
            globalThis.__rows = moneyByDayRows([
              { day: '2026-12-19', net: 2000000, gained: 2500000, spent: 500000, hours: 2, perHour: 1000000 },
              { day: '2026-12-17', net: -1000000, gained: 0, spent: 1000000, hours: null, perHour: null },
            ]);
            """);

        Assert.Equal("100", page.Text("__rows[0].share"));
        Assert.Equal("50", page.Text("__rows[1].share"));
        Assert.Equal("—", page.Text("__rows[1].perHour"));
        Assert.True(page.Truth("__rows[1].out"));
        Assert.StartsWith("+", page.Text("__rows[0].net"));
    }
}
