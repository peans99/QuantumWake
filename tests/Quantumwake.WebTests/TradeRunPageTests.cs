namespace Quantumwake.WebTests;

/// <summary>
/// The Routes page's run being flown (1.2.138): the next step with its kiosk,
/// what was delivered against the plan, and the rest planned again.
/// </summary>
public class TradeRunPageTests
{
    private const string Status = """
        {"started":"2026-12-07T20:00:00Z","capital":100000,"hold":96,"stops":["Seraphim Station","Everus Harbor","Port Tressler"],
         "planned":[
           {"from":"Seraphim Station","to":"Everus Harbor","commodity":"Aluminum","buyPrice":3285,"sellPrice":3500,"margin":215,"units":24,
            "outlay":78840,"profit":5160,"limitedBy":"demand","buyStock":null,"buyAt":"2026-12-07T19:00:00Z","sellAt":"2026-12-07T19:00:00Z","oldest":"2026-12-07T19:00:00Z"},
           {"from":"Everus Harbor","to":"Port Tressler","commodity":"Waste","buyPrice":200,"sellPrice":450,"margin":250,"units":75,
            "outlay":15000,"profit":18750,"limitedBy":"stock","buyStock":75,"buyAt":"2026-12-07T19:00:00Z","sellAt":"2026-12-07T19:00:00Z","oldest":"2026-12-07T19:00:00Z"}],
         "delivered":[{"commodity":"Aluminum","from":"Seraphim Station","to":"Everus Harbor","units":24,"cost":78840,"revenue":83400,"profit":4560,"at":"2026-12-07T20:30:00Z"}],
         "aboard":[],
         "wallet":104560,"realized":4560,"position":"Everus Harbor",
         "next":{"kind":"buy","commodity":"Waste","place":"Everus Harbor","kiosk":"Admin - Everus Harbor","units":75,"price":200,"demand":120,"to":"Port Tressler"},
         "rest":{"stops":["Everus Harbor","Port Tressler"],"profit":18750,"endCapital":123310,"loop":false,
           "legs":[{"from":"Everus Harbor","to":"Port Tressler","commodity":"Waste","buyPrice":200,"sellPrice":450,"margin":250,"units":75,
            "outlay":15000,"profit":18750,"limitedBy":"stock","buyStock":75,"buyAt":"2026-12-07T19:00:00Z","sellAt":"2026-12-07T19:00:00Z","oldest":"2026-12-07T19:00:00Z",
            "sellDemand":120,"demandAt":"2026-12-07T18:00:00Z"}]},
         "hopsLeft":1,"kiosks":{"Seraphim Station":"Admin - Seraphim"},"recon":false}
        """;

    private static Page Loaded()
    {
        var page = new Page();
        page.Serve("/api/trade-run", Status);
        page.Do("await loadTradeRun();");
        return page;
    }

    [Fact]
    public void The_next_step_names_the_kiosk_to_open()
    {
        var page = Loaded();

        Assert.False(page.Truth("__dom.node('#trade-run').hidden"));
        var body = page.NodeText("#trade-run-body");
        Assert.Contains("Buy 75 SCU Waste at Everus Harbor, for Port Tressler", body);
        Assert.Contains("open the Admin - Everus Harbor kiosk", body);
        Assert.Contains("buyer takes 120 SCU per UEX", body);
    }

    [Fact]
    public void A_delivery_shows_what_it_made_against_the_plan_and_the_rest_is_planned_again()
    {
        var body = Loaded().NodeText("#trade-run-body");

        Assert.Contains("1 of 2 hops delivered", body);
        Assert.Contains("+4,560 aUEC", body);
        Assert.Contains("planned +5,160 aUEC", body);
        Assert.Contains("wallet 104,560 aUEC", body);
        Assert.Contains("planned again from here", body);
        Assert.Contains("75 SCU Waste", body);
    }

    [Fact]
    public void No_run_keeps_the_panel_hidden()
    {
        var page = new Page();
        page.Serve("/api/trade-run", """{"none":true}""");
        page.Do("await loadTradeRun();");

        Assert.True(page.Truth("__dom.node('#trade-run').hidden"));
    }

    [Fact]
    public void Flying_a_run_sends_its_stops_hops_and_what_is_worth_flying()
    {
        var page = new Page();
        page.Serve("/api/trade-run", Status);
        page.Do("""
            __dom.node('#kiosk-fill').value = '0.5';
            await flyKioskRun(
              { stops: ['Seraphim Station', 'Everus Harbor'], legs: [{ from: 'Seraphim Station', to: 'Everus Harbor', commodity: 'Aluminum', units: 24, profit: 5160 }] },
              { capital: 100000, hold: 96 }, true);
            """);

        var sent = page.BodyOf("/api/trade-run");
        Assert.Contains("\"capital\":100000", sent);
        Assert.Contains("\"stops\":[\"Seraphim Station\",\"Everus Harbor\"]", sent);
        Assert.Contains("\"recon\":true", sent);
        Assert.Contains("\"minFill\":0.5", sent);
    }

    [Fact]
    public void A_demand_from_the_pilots_own_sale_says_so()
    {
        var page = new Page();
        var text = page.Text("""
            kioskDemandNote({ units: 96, sellDemand: 320, demandSold: true, demandAt: null }).textContent
            """);

        Assert.Equal("buyer took 320 SCU from you", text);
    }

    [Fact]
    public void An_off_plan_sale_is_not_set_against_another_commoditys_plan()
    {
        var page = new Page();
        page.Serve("/api/trade-run", Status.Replace(
            "\"delivered\":[{\"commodity\":\"Aluminum\"",
            "\"delivered\":[{\"commodity\":\"Ammonia\",\"from\":\"Seraphim Station\",\"to\":\"Everus Harbor\",\"units\":1408,\"cost\":1101507,\"revenue\":1502028,\"profit\":400521,\"at\":\"2026-12-07T20:30:00Z\"},{\"commodity\":\"Gold\",\"from\":null,\"to\":null,\"units\":1,\"cost\":1,\"revenue\":2,\"profit\":1,\"at\":\"2026-12-07T20:30:00Z\"},{\"commodity\":\"Aluminum\""));
        page.Do("await loadTradeRun();");

        var body = page.NodeText("#trade-run-body");
        Assert.Contains("3 deliveries, 2 planned", body);
        Assert.Equal(1, body.Split("planned +5,160").Length - 1);
    }
}
