namespace Quantumwake.WebTests;

/// <summary>
/// Loops (1.2.149): a Loop button at the foot of the recon that lists the
/// circuits through its stations, and the run panel following one lap after
/// lap.
/// </summary>
public class TradeLoopPageTests
{
    private const string Recon = """
        {"created":"2026-12-17T17:30:00Z","capital":100000,"hold":96,"ship":"C2 Hercules","system":"Stanton",
         "stops":[
           {"terminalId":25,"terminal":"Admin - Everus Harbor","place":"Everus Harbor","system":"Stanton","done":1,"extra":0,
            "checks":[{"commodity":"Steel","buying":true,"uex":1376,"why":"","state":"read","price":1300,"at":"2026-12-17T17:50:00Z"}]},
           {"terminalId":259,"terminal":"Admin - Seraphim","place":"Seraphim Station","system":"Stanton","done":1,"extra":0,
            "checks":[{"commodity":"Steel","buying":false,"uex":2000,"why":"","state":"read","price":2000,"at":"2026-12-17T17:55:00Z"}]}],
         "done":2,"total":2,"stopsDone":2,"next":null}
        """;

    private const string Route = """
        {"runs":[],"legs":[],"stations":["Everus Harbor","Seraphim Station"],"missing":[],"misread":0,"stale":0,"capital":100000,"hold":96}
        """;

    private const string Leg = """
        "buyPrice":1300,"sellPrice":2000,"margin":700,"units":96,"outlay":124800,"profit":67200,"limitedBy":"hold","buyStock":null,
        "buyAt":"2026-12-17T17:50:00Z","sellAt":"2026-12-17T17:55:00Z","oldest":"2026-12-17T17:50:00Z"
        """;

    private static readonly string Loops = $$"""
        {"runs":[
           {"stops":["Everus Harbor","Seraphim Station","Everus Harbor"],"profit":96000,"endCapital":196000,"loop":true,
            "legs":[{"from":"Everus Harbor","to":"Seraphim Station","commodity":"Steel",{{Leg}}},
                    {"from":"Seraphim Station","to":"Everus Harbor","commodity":"Waste",{{Leg}}}]}],
         "legs":[],"stations":["Everus Harbor","Seraphim Station"],"missing":[],"misread":0,"stale":0,"capital":100000,"hold":96}
        """;

    private const string NoLoops = """
        {"runs":[],"legs":[],"stations":["Everus Harbor","Seraphim Station"],"missing":[],"misread":0,"stale":0,"capital":100000,"hold":96}
        """;

    private static Page Recon_with(string loops)
    {
        var page = new Page();
        page.Do("""
            __dom.node('#kiosk-hold').value = '96';
            kioskSetCapital(100000);
            """);
        page.Serve("/api/recon", Recon);
        page.Serve("/api/recon/route?capital=100000&scu=96&minFill=0.25&minProfit=0", Route);
        page.Serve("/api/recon/loops?capital=100000&scu=96", loops);
        page.Serve("/api/trade-run", """{"none":true}""");
        page.Do("""
            await loadRecon();
            const loop = __dom.node('#recon-body').descendants().find(n => n.tagName === 'button' && n.textContent === 'Loop');
            loop.fire('click');
            await new Promise(r => setTimeout(r, 0));
            """);
        return page;
    }

    [Fact]
    public void The_loop_button_sits_at_the_foot_of_the_recon_beside_plan_the_run()
    {
        var page = new Page();
        page.Serve("/api/recon", Recon);
        page.Serve("/api/recon/route?capital=100000&scu=96&minFill=0.25&minProfit=0", Route);
        page.Do("""
            __dom.node('#kiosk-hold').value = '96';
            kioskSetCapital(100000);
            await loadRecon();
            """);

        Assert.Contains("Plan the run nowLoopStart over", page.Text("""
            __dom.node('#recon-body').descendants().filter(n => n.tagName === 'button').map(n => n.textContent).join('')
            """));
        Assert.True(page.Truth("__dom.node('#recon-loops').hidden"));
    }

    [Fact]
    public void The_loop_button_lists_each_circuit_with_what_a_lap_and_a_hop_make()
    {
        var page = Recon_with(Loops);

        Assert.False(page.Truth("__dom.node('#recon-loops').hidden"));
        var list = page.NodeText("#recon-loop-list");
        Assert.Contains("Everus Harbor → Seraphim Station → Everus Harbor", list);
        Assert.Contains("+96,000 aUEC a lap", list);
        Assert.Contains("48,000 aUEC a hop", list);
        Assert.Contains("Fly this loop", list);
    }

    [Fact]
    public void No_closed_circuit_says_what_a_loop_needs()
    {
        var page = Recon_with(NoLoops);

        Assert.Contains("No loop closes yet", page.NodeText("#recon-loops-state"));
    }

    [Fact]
    public void Flying_a_loop_sends_it_as_a_loop()
    {
        var page = Recon_with(Loops);
        page.Do("""
            const fly = __dom.node('#recon-loop-list').descendants().find(n => n.tagName === 'button' && n.textContent === 'Fly this loop');
            fly.fire('click');
            await new Promise(r => setTimeout(r, 0));
            """);

        var sent = page.BodyOf("/api/trade-run");
        Assert.Contains("\"loop\":true", sent);
        Assert.Contains("\"recon\":true", sent);
        Assert.Contains("\"stops\":[\"Everus Harbor\",\"Seraphim Station\"]", sent);
    }

    private static readonly string Flying = $$"""
        {"started":"2026-12-17T20:00:00Z","capital":100000,"hold":96,"stops":["Everus Harbor","Seraphim Station"],
         "planned":[{"from":"Everus Harbor","to":"Seraphim Station","commodity":"Steel",{{Leg}}},
                    {"from":"Seraphim Station","to":"Everus Harbor","commodity":"Waste",{{Leg}}}],
         "delivered":[
           {"commodity":"Steel","from":"Everus Harbor","to":"Seraphim Station","units":96,"cost":124800,"revenue":192000,"profit":67200,"at":"2026-12-17T20:20:00Z"},
           {"commodity":"Waste","from":"Seraphim Station","to":"Everus Harbor","units":96,"cost":124800,"revenue":153600,"profit":28800,"at":"2026-12-17T20:40:00Z"},
           {"commodity":"Steel","from":"Everus Harbor","to":"Seraphim Station","units":96,"cost":124800,"revenue":192000,"profit":67200,"at":"2026-12-17T21:00:00Z"}],
         "aboard":[],"wallet":263200,"realized":163200,"position":"Seraphim Station",
         "next":{"kind":"buy","commodity":"Waste","place":"Seraphim Station","kiosk":"Admin - Seraphim","units":96,"price":1300,"demand":null,"to":"Everus Harbor"},
         "rest":{"stops":["Seraphim Station","Everus Harbor","Seraphim Station"],"profit":96000,"endCapital":359200,"loop":true,
           "legs":[{"from":"Seraphim Station","to":"Everus Harbor","commodity":"Waste",{{Leg}}},
                   {"from":"Everus Harbor","to":"Seraphim Station","commodity":"Steel",{{Leg}}}]},
         "hopsLeft":1,"kiosks":{},"recon":true,"loop":true,"lap":2,"lapHop":2,"laps":[96000,67200]}
        """;

    [Fact]
    public void A_loop_being_flown_shows_the_lap_the_ring_and_what_each_lap_made()
    {
        var page = new Page();
        page.Serve("/api/trade-run", Flying);
        page.Do("await loadTradeRun();");

        Assert.Equal("Flying a loop", page.NodeText("#trade-run-kicker"));
        Assert.Equal("Everus Harbor → Seraphim Station → Everus Harbor", page.NodeText("#trade-run-title"));
        var body = page.NodeText("#trade-run-body");
        Assert.Contains("Lap 2 · hop 2 of 2", body);
        Assert.Contains("lap 1 +96,000 aUEC", body);
        Assert.Contains("lap 2 so far +67,200 aUEC", body);
        Assert.Contains("Buy 96 SCU Waste at Seraphim Station, for Everus Harbor", body);
        Assert.Contains("one lap from here", body);
        Assert.Contains("Stop flying this loop", body);
        Assert.DoesNotContain("Run complete", body);
        // The third delivery is lap 2's Steel, set against the plan again
        // rather than called off-plan.
        Assert.DoesNotContain("deliveries", body);
        Assert.Equal("Seraphim Station", page.Text("""
            __dom.node('#trade-run-body').descendants().find(n => (n.className || '').includes('loop-stop next')).textContent
            """));
    }
}
