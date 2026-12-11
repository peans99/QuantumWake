namespace Quantumwake.WebTests;

/// <summary>
/// The Routes page's "Your kiosk prices" section (1.2.135): the line that says
/// a kiosk was read, the stations to pick, the capital slider, and the runs
/// priced from the pilot's own kiosks.
/// </summary>
public class KioskRunTests
{
    private const string Book = """
        {"visits":[
           {"place":"Everus Harbor","from":"2026-12-06T20:40:00Z","to":"2026-12-06T20:42:00Z","buy":1,"sell":3,"frames":40,
            "changed":2,"commodities":["Aluminum","Hephaestanite","Party Favors","Scrap"],"sources":["live"]},
           {"place":"Baijini Point","from":"2026-12-06T19:10:00Z","to":"2026-12-06T19:12:00Z","buy":2,"sell":0,"frames":12,
            "changed":null,"commodities":["Aluminum","Scrap"],"sources":["ScreenShot-1.jpg"]}],
         "stations":[
           {"place":"Everus Harbor","system":"Stanton","terminal":null,"lastAt":"2026-12-06T20:42:00Z",
            "buy":[{"commodity":"Scrap","buying":true,"price":1000,"stock":500,"at":"2026-12-06T20:42:00Z","frames":5,"disagreed":0,"uex":null,"verdict":"unchecked"}],
            "sell":[{"commodity":"Aluminum","buying":false,"price":3500,"stock":20,"at":"2026-12-06T20:42:00Z","frames":5,"disagreed":0,"uex":null,"verdict":"unchecked"}]},
           {"place":"Baijini Point","system":"Stanton","terminal":null,"lastAt":"2026-12-06T19:12:00Z",
            "buy":[{"commodity":"Aluminum","buying":true,"price":3000,"stock":400,"at":"2026-12-06T19:12:00Z","frames":5,"disagreed":0,"uex":null,"verdict":"unchecked"}],
            "sell":[]}],
         "unplaced":0}
        """;

    private const string Plan = """
        {"runs":[
           {"stops":["Baijini Point","Everus Harbor"],"profit":25000,"endCapital":125000,"loop":false,
            "legs":[{"from":"Baijini Point","to":"Everus Harbor","commodity":"Aluminum","buyPrice":3000,"sellPrice":3500,"margin":500,
                     "units":33,"outlay":99000,"profit":16500,"limitedBy":"capital","buyStock":400,
                     "buyAt":"2026-12-06T19:12:00Z","sellAt":"2026-12-06T20:42:00Z","oldest":"2026-12-06T19:12:00Z"}]}],
         "legs":[{"from":"Baijini Point","to":"Everus Harbor","commodity":"Aluminum","buyPrice":3000,"sellPrice":3500,"margin":500,
                  "units":33,"outlay":99000,"profit":16500,"limitedBy":"capital","buyStock":400,
                  "buyAt":"2026-12-06T19:12:00Z","sellAt":"2026-12-06T20:42:00Z","oldest":"2026-12-06T19:12:00Z"}],
         "stations":["Everus Harbor","Baijini Point"],"missing":[],"misread":1,"stale":0,"capital":100000,"hold":96}
        """;

    private const string Both = "/api/kiosk-book/routes?capital=100000&scu=96&maxHours=24&minFill=0.25&minProfit=0&place=Everus%20Harbor&place=Baijini%20Point";

    private static Page Loaded()
    {
        var page = new Page();
        page.Serve("/api/kiosk-book", Book);
        page.Serve(Both, Plan);
        page.Do("""
            __dom.node('#kiosk-hold').value = '96';
            await loadKioskRun();
            """);
        return page;
    }

    [Fact]
    public void The_last_kiosk_visit_says_where_and_how_many_prices_landed()
    {
        var text = Loaded().NodeText("#kiosk-latest");

        Assert.Contains("Everus Harbor", text);
        Assert.Contains("3 sell prices", text);
        Assert.Contains("1 buy price", text);
    }

    [Fact]
    public void Every_visit_is_listed_with_what_changed_and_where_it_came_from()
    {
        var text = Loaded().NodeText("#kiosk-visits");

        Assert.Contains("2 changed since the last visit", text);
        Assert.Contains("first visit", text);
        Assert.Contains("screenshot", text);
        Assert.Contains("Aluminum, Hephaestanite, Party Favors, Scrap", text);
    }

    [Fact]
    public void The_runs_are_asked_for_the_ticked_stations_with_the_capital_and_hold()
    {
        var page = Loaded();

        Assert.Contains("GET " + Both, page.Fetched());
        var runs = page.NodeText("#kiosk-runs");
        Assert.Contains("Baijini Point → Everus Harbor", runs);
        Assert.Contains("+25,000 aUEC", runs);
        Assert.Contains("33 SCU Aluminum", runs);
        Assert.Contains("limited by capital", runs);
        Assert.Contains("1 price left out as a misread.", page.NodeText("#kiosk-state"));
    }

    [Fact]
    public void A_load_says_what_the_buyer_takes_and_the_page_counts_what_was_not_worth_flying()
    {
        var page = new Page();
        page.Serve("/api/kiosk-book", Book);
        page.Serve(Both, Plan
            .Replace("\"limitedBy\":\"capital\"", "\"limitedBy\":\"demand\",\"sellDemand\":33,\"demandAt\":\"2026-12-06T18:00:00Z\"")
            .Replace("\"misread\":1", "\"misread\":0,\"thin\":2"));
        page.Do("""
            __dom.node('#kiosk-hold').value = '96';
            await loadKioskRun();
            """);

        var runs = page.NodeText("#kiosk-runs");
        Assert.Contains("limited by what the buyer takes", runs);
        Assert.Contains("buyer takes 33 SCU · UEX", runs);
        Assert.Contains("2 loads left out as not worth flying", page.NodeText("#kiosk-state"));
    }

    [Fact]
    public void Worth_flying_settings_go_with_every_plan()
    {
        var page = new Page();
        page.Do("""
            __dom.node('#kiosk-fill').value = '0.5';
            __dom.node('#kiosk-min-profit').value = '20000';
            """);

        Assert.Equal("minFill=0.5&minProfit=20000", page.Text("kioskWorth()"));
    }

    [Fact]
    public void Unticking_a_station_leaves_too_few_to_plan_between()
    {
        var page = Loaded();

        page.Do("""
            const box = __dom.node('#kiosk-stations').descendants().find(n => n.tagName === 'INPUT' || n.type === 'checkbox');
            box.checked = false;
            box.fire('change');
            """);

        Assert.Contains("Tick at least two stations", page.NodeText("#kiosk-state"));
        Assert.Equal("[\"Baijini Point\"]", page.Text("localStorage.getItem('qw-kiosk-stations')"));
    }

    [Fact]
    public void The_capital_slider_runs_ten_thousand_to_ten_million_on_a_log_scale()
    {
        var page = new Page();

        Assert.Equal("10000", page.Text("String(kioskCapitalFromSlider(0))"));
        Assert.Equal("10000000", page.Text("String(kioskCapitalFromSlider(1000))"));
        // The middle of the travel is the geometric middle, rounded to a sayable figure.
        Assert.Equal("320000", page.Text("String(kioskCapitalFromSlider(500))"));
        Assert.Equal("500", page.Text("String(kioskSliderFromCapital(316228))"));
    }
}
