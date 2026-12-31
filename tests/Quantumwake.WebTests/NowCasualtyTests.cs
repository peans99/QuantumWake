namespace Quantumwake.WebTests;

/// <summary>
/// Deaths and downs on the Now page: the status card, the card of their own
/// and the console tile show one figure and say who it came from.
/// </summary>
public sealed class NowCasualtyTests
{
    private static Page With(string counts)
    {
        var page = new Page();
        page.Do($"renderNow({{ connected:true, gameState:'playing', confidence:'None', recentEvents:[], {counts} }}); renderNowConsole();");
        page.Do("globalThis.__t = nowConsoleModel(nowState).tiles.find((t) => t.id === 'downs');");
        return page;
    }

    private static string Tally(int deaths, int deathsTold, int downs, int downsTold) =>
        $"casualties:{{ deaths:{{ count:{deaths}, fromGame:{deathsTold} }}, downs:{{ count:{downs}, fromGame:{downsTold} }} }}";

    private static void Shows(Page page, string deaths, string downs, string unit)
    {
        Assert.Equal((deaths, downs), (page.NodeText("#now-deaths"), page.NodeText("#now-incaps")));
        Assert.Equal((deaths, downs), (page.NodeText("#now-downs-deaths"), page.NodeText("#now-downs-downs")));
        Assert.Equal(($"{deaths} · {downs}", unit), (page.Text("__t.value"), page.Text("__t.unit")));
    }

    [Theory]
    [InlineData("deaths:2, incapacitations:1")]
    [InlineData("deaths:2, incapacitations:1, casualties:{ deaths:{ count:2, fromGame:0 }, downs:{ count:1, fromGame:0 } }")]
    public void From_the_log_alone_it_reads_as_it_did(string counts)
    {
        var page = With(counts);

        Shows(page, "2", "1", "inferred");
        Assert.Contains("INFERRED", page.NodeText("#now-stats-source"));
        Assert.Contains("GAME LOG", page.NodeText("#now-stats-source"));
        Assert.StartsWith("Inferred from the log, this session only", page.NodeText("#now-downs-note"));
        Assert.StartsWith("Deaths are inferred", page.NodeText("#combat-note"));
    }

    [Fact]
    public void When_the_game_said_every_one_it_says_so_and_does_not_wait_for_the_log()
    {
        var page = With("deaths:0, incapacitations:0, " + Tally(1, 1, 0, 0));

        Shows(page, "1", "0", "from the game");
        Assert.Contains("TELEMETRY", page.NodeText("#now-stats-source"));
        Assert.DoesNotContain("INFERRED", page.NodeText("#now-stats-source"));
        foreach (var note in new[] { "#now-downs-note", "#combat-note" })
            Assert.Equal("From the game’s telemetry, this session only.", page.NodeText(note));
    }

    [Fact]
    public void When_the_game_said_some_it_says_how_many()
    {
        var page = With("deaths:2, incapacitations:2, " + Tally(2, 2, 2, 1));

        Shows(page, "2", "2", "part inferred");
        Assert.Contains("PART INFERRED", page.NodeText("#now-stats-source"));
        foreach (var note in new[] { "#now-downs-note", "#combat-note" })
            Assert.Equal("2 of 2 deaths and 1 of 2 downs from the game’s telemetry, the rest inferred from the log, this session only.", page.NodeText(note));

        page = With("deaths:3, incapacitations:0, " + Tally(3, 1, 0, 0));
        Assert.StartsWith("1 of 3 deaths from the game’s telemetry", page.NodeText("#now-downs-note"));
    }

    [Fact]
    public void The_logbooks_check_line_is_listed_and_kept_out_of_the_evening()
    {
        var page = new Page();
        const string line = "{ at: '2026-12-29T05:13:45Z', topic: 'casualty', value: \"ACTOR_DEAD at 05:13:15.4 UTC: the log's death came 29.7 s later\" }";

        Assert.Equal("Against the log", page.Text($"logbookLine({line}).topic"));
        Assert.True(page.Text($"String(tonightLogbookText({line}))") == "null");
    }
}
