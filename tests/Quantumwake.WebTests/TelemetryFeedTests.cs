namespace Quantumwake.WebTests;

/// <summary>
/// The page's one reading of the game's telemetry: who gets it, how often it
/// is asked for, and the cash card that follows the balance in it.
/// </summary>
public sealed class TelemetryFeedTests
{
    private static string Frame(string values, bool enabled = true, string link = "streaming") => $$$"""
        {"available":true,"enabled":{{{(enabled ? "true" : "false")}}},"link":"{{{link}}}","ageMs":30,"values":{{{values}}},"lit":{},"figures":{}}
        """;

    private static int Asked(Page page) => page.Fetched().Count(f => f == "GET /api/telemetry");

    private static Page Now(string seat = "{ where: 'ship' }")
    {
        var page = new Page();
        page.Serve("/api/telemetry", Frame("""{"actor.state.uec_balance":1000}"""));
        page.Do($"telemetryState = {{ available: true, enabled: true }}; nowState = {{ seat: {seat} }}; shownView = 'now';");
        return page;
    }

    [Fact]
    public void It_asks_at_the_pace_of_what_is_on_screen_and_not_when_nobody_looks()
    {
        var page = Now();
        page.Do("telemetryAskedAt = 0; await tickTelemetry(10000);");
        Assert.Equal(1, Asked(page));

        // Half a second in a ship; sooner than that is the same reading.
        page.Do("telemetryAskedAt = 10000; await tickTelemetry(10200);");
        Assert.Equal(1, Asked(page));
        page.Do("telemetryAskedAt = 10000; await tickTelemetry(10500);");
        Assert.Equal(2, Asked(page));

        // On foot the balance alone does with less.
        page.Do("nowState = { seat: { where: 'on-foot' } }; telemetryAskedAt = 10000; await tickTelemetry(10500);");
        Assert.Equal(2, Asked(page));

        // A hidden page asks nothing and does not keep the old frame as current.
        page.Do("nowState = { seat: { where: 'ship' } }; document.visibilityState = 'hidden'; telemetryAskedAt = 0; await tickTelemetry(20000);");
        Assert.Equal(2, Asked(page));
        Assert.True(page.Truth("telemetryReading === null"));
    }

    [Fact]
    public void On_foot_it_asks_less_often_and_a_build_without_telemetry_never()
    {
        var page = Now("{ where: 'on-foot' }");
        Assert.Equal(2000, page.Number("telemetryPace()"));
        // Nothing streaming: now and then, for the line that says why.
        Assert.Equal(5000, page.Number("(nowState = {}, telemetryPace())"));
        Assert.Equal(30000, page.Number("(telemetryState = { available: true, enabled: false }, telemetryPace())"));
        page.Do("telemetryState = { available: false }; await refreshNowTelemetry(); telemetryAskedAt = 0; await tickTelemetry(10000);");
        Assert.Equal(0, Asked(page));
    }

    /// <summary>Map, Settings and the Ledger follow the page's one reading instead of asking for their own.</summary>
    [Fact]
    public void Every_page_sets_the_pace_of_the_one_reading()
    {
        var page = Now();
        Assert.Equal(2000, page.Number("(shownView = 'map', telemetryPace())"));
        Assert.Equal(500, page.Number("(mapLiveModel = { phase: 'travelling' }, telemetryPace())"));
        Assert.Equal(2000, page.Number("(shownView = 'ledger', telemetryPace())"));
        Assert.True(page.Truth("(shownView = 'settings', telemetryPace() === null)"));
        Assert.Equal(1000, page.Number("(__dom.node('#settings-telemetry-group').open = true, telemetryPace())"));
        Assert.True(page.Truth("(shownView = 'market', telemetryPace() === null)"));
    }

    [Fact]
    public void Two_askers_at_once_share_one_request()
    {
        var page = Now();
        page.Do("await Promise.all([readTelemetry(), readTelemetry()]);");
        Assert.Equal(1, Asked(page));
    }

    /// <summary>
    /// Since the screen balance stands down while the stream gives one, nothing
    /// redrew the cash card: a purchase at a kiosk left it on the old figure.
    /// </summary>
    [Fact]
    public void The_cash_card_follows_the_games_balance()
    {
        var page = Now("{ where: 'on-foot' }");
        page.Serve("/api/ledger/wallet", """{"read":{"source":"telemetry","live":true,"shotAt":"2026-12-31T12:00:00Z","balance":1250000,"movedSince":0,"movementsSince":0,"estimate":1250000}}""");
        page.Do("""
            globalThis.__read = (b, at) => followCashBalance({ enabled: true, link: 'streaming', ageMs: 0, values: b === null ? {} : { 'actor.state.uec_balance': b } }, at, at);
            __read(1250000, 1000); await __read(1250000, 3000);
            """);
        Assert.Contains("1,250,000 aUEC", page.NodeText("#ledger-wallet"));
        int Loads() => page.Fetched().Count(f => f == "GET /api/ledger/wallet");
        Assert.Equal(1, Loads());

        // The same balance is no reason to ask again.
        page.Do("await __read(1250000, 5000); await __read(1250000, 7000);");
        Assert.Equal(1, Loads());

        // Spent at a kiosk. Not on the reading that brought it: the server keeps the balance once a second.
        page.Serve("/api/ledger/wallet", """{"read":{"source":"telemetry","live":true,"shotAt":"2026-12-31T12:05:00Z","balance":777123,"movedSince":0,"movementsSince":0,"estimate":777123}}""");
        page.Do("await __read(777123, 9000);");
        Assert.Equal(1, Loads());
        page.Do("await __read(777123, 11000);");
        Assert.Equal(2, Loads());
        Assert.Contains("777,123 aUEC", page.NodeText("#ledger-wallet"));

        // The stream stopping is news too: "live" is no longer true.
        page.Do("await __read(null, 13000); await __read(null, 15000);");
        Assert.Equal(3, Loads());
    }
}
