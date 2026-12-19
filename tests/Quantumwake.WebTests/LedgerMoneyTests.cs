namespace Quantumwake.WebTests;

/// <summary>The Ledger's money section (1.4.1).</summary>
public sealed class LedgerMoneyTests
{
    private const string Picture = """
        { days: 0, net: -3653110, gained: 26008039, spent: 29661149, hours: null, perHour: null,
          cameFrom: [{ kind: 'Cargo sold', amount: 17213436, moves: 7 }, { kind: 'Not in the log', amount: 8794603, moves: 13 }],
          wentTo: [{ kind: 'Not in the log', amount: 13276024, moves: 139 }, { kind: 'Cargo bought', amount: 13004260, moves: 7 }],
          bestDay: { day: '2026-12-13', net: 6202608 }, worstDay: { day: '2026-11-30', net: -6951244 },
          biggestIn: { at: '2026-12-17T18:30:47Z', amount: 4953312, kind: 'Cargo sold', what: 'Iron · 1456 SCU' },
          biggestOut: null,
          series: [{ at: '2026-11-30T02:45:00Z', balance: 14447579 }, { at: '2026-12-01T03:32:00Z', balance: 7496335 }, { at: '2026-12-19T03:18:00Z', balance: 2651384 }],
          byDay: [{ day: '2026-12-13', net: 6202608, gained: 6366000, spent: 163392, hours: null, perHour: null }],
          weeks: [{ monday: '2026-12-07', net: 5527631, gained: 6366000, spent: 838369, hours: null, perHour: null }],
          sessions: [], spansSince: null }
        """;

    [Fact]
    public void Short_figures_drop_trailing_zeros()
    {
        var page = new Page();

        Assert.Equal("5 M|4.53 M|−950 k|10 M|820", page.Text("[5e6, 4.531e6, -950000, 1e7, 820].map(moneyShort).join('|')"));
    }

    [Fact]
    public void The_tiles_lead_with_the_net_and_say_when_there_are_no_streamed_hours()
    {
        var page = new Page();

        Assert.Equal("Net|Came in|Went out|Per streamed hour|Best day", page.Text($"moneyTiles({Picture}).map((t) => t.label).join('|')"));
        Assert.StartsWith("−", page.Text($"moneyTiles({Picture})[0].value"));
        Assert.Equal("no streamed hours yet", page.Text($"moneyTiles({Picture})[3].note"));
    }

    [Fact]
    public void Sources_say_what_not_in_the_log_could_be_and_share_their_side()
    {
        var page = new Page();

        Assert.Equal("66|34", page.Text($"moneyBarRows({Picture}.cameFrom, true).map((r) => r.share).join('|')"));
        Assert.Contains("contracts", page.Text($"moneyBarRows({Picture}.cameFrom, true)[1].name"));
        Assert.Contains("repairs", page.Text($"moneyBarRows({Picture}.wentTo, false)[0].name"));
    }

    [Fact]
    public void The_chart_steps_and_its_axis_runs_in_round_steps_from_zero()
    {
        var page = new Page();
        page.Do($"globalThis.__m = moneyChartModel({Picture}.series, 800, 200);");

        Assert.Equal("0|5 M|10 M|15 M", page.Text("__m.yTicks.map((t) => t.label).join('|')"));
        Assert.Contains("H", page.Text("__m.d"));
        Assert.Equal("3", page.Text("__m.points.length"));
        Assert.True(page.Truth("moneyChartModel([{ at: '2026-12-01T00:00:00Z', balance: 5 }]) === null"));
    }

    [Fact]
    public void The_section_draws_and_stays_hidden_without_a_balance()
    {
        var page = new Page();
        page.Do($"renderLedgerMoney({Picture});");

        Assert.False(page.Truth("__dom.node('#ledger-money').hidden"));
        Assert.Contains("Cargo sold", page.NodeText("#ledger-money-in"));
        Assert.Contains("Iron · 1456 SCU", page.NodeText("#ledger-money-note"));
        Assert.Contains("week of", page.NodeText("#ledger-money-weeks"));
        Assert.Contains("five minutes", page.NodeText("#ledger-money-sessions"));

        page.Do("renderLedgerMoney({ series: [] });");
        Assert.True(page.Truth("__dom.node('#ledger-money').hidden"));
    }
}
