namespace Quantumwake.WebTests;

/// <summary>
/// The Routes page's price recon (1.2.136): asking for stations, starting the
/// recon, the checklist that ticks off kiosk reads and hand marks, and the run
/// priced from what was seen.
/// </summary>
public class ReconTests
{
    private const string Suggestion = """
        {"stops":[
           {"terminalId":25,"terminal":"Admin - Everus Harbor","place":"Everus Harbor","system":"Stanton",
            "checks":[{"commodity":"Steel","buying":true,"uex":1376,"why":"sells at Seraphim Station for 2,000"}]},
           {"terminalId":259,"terminal":"Admin - Seraphim","place":"Seraphim Station","system":"Stanton",
            "checks":[{"commodity":"Steel","buying":false,"uex":2000,"why":"bought at Everus Harbor for 1,376"}]}],
         "expected":{"stops":["Everus Harbor","Seraphim Station"],"legs":[],"profit":59904,"endCapital":159904,"loop":false},
         "loads":2,"system":"Stanton","systemDropped":false,"capital":100000,"hold":96}
        """;

    private const string Status = """
        {"created":"2026-12-07T17:30:00Z","capital":100000,"hold":96,"ship":"C2 Hercules","system":"Stanton",
         "stops":[
           {"terminalId":25,"terminal":"Admin - Everus Harbor","place":"Everus Harbor","system":"Stanton",
            "kioskPlace":"Everus Harbor","lastRead":"2026-12-07T17:50:00Z","done":1,"extra":3,
            "checks":[{"commodity":"Steel","buying":true,"uex":1376,"why":"sells at Seraphim Station for 2,000",
                       "state":"read","price":1300,"at":"2026-12-07T17:50:00Z"}]},
           {"terminalId":259,"terminal":"Admin - Seraphim","place":"Seraphim Station","system":"Stanton",
            "done":0,"extra":0,
            "checks":[{"commodity":"Steel","buying":false,"uex":2000,"why":"bought at Everus Harbor for 1,376","state":"todo"}]}],
         "done":1,"total":2,"stopsDone":1,"next":"Seraphim Station"}
        """;

    private const string Route = """
        {"runs":[
           {"stops":["Everus Harbor","Seraphim Station"],"profit":67200,"endCapital":167200,"loop":false,
            "legs":[{"from":"Everus Harbor","to":"Seraphim Station","commodity":"Steel","buyPrice":1300,"sellPrice":2000,"margin":700,
                     "units":96,"outlay":124800,"profit":67200,"limitedBy":"hold","buyStock":null,
                     "buyAt":"2026-12-07T17:50:00Z","sellAt":"2026-12-07T17:55:00Z","oldest":"2026-12-07T17:50:00Z"}]}],
         "legs":[],"stations":["Everus Harbor","Seraphim Station"],"missing":[],"misread":0,"stale":0,"capital":200000,"hold":96}
        """;

    private static Page Fresh()
    {
        var page = new Page();
        page.Do("""
            __dom.node('#kiosk-hold').value = '96';
            kioskSetCapital(100000);
            __dom.node('#recon-system').value = 'Stanton';
            """);
        return page;
    }

    [Fact]
    public void Suggesting_asks_with_the_capital_hold_system_and_count()
    {
        var page = Fresh();
        page.Serve("/api/recon/suggest?capital=100000&scu=96&stops=4&minFill=0.25&minProfit=0&system=Stanton", Suggestion);

        page.Do("await suggestRecon();");

        Assert.Contains("GET /api/recon/suggest?capital=100000&scu=96&stops=4&minFill=0.25&minProfit=0&system=Stanton", page.Fetched());
        var body = page.NodeText("#recon-body");
        Assert.Contains("UEX expects Everus Harbor → Seraphim Station", body);
        Assert.Contains("+59,904 aUEC", body);
        Assert.Contains("Seraphim Station", body);
        Assert.Contains("sells at Seraphim Station for 2,000", body);
        Assert.Contains("UEX 1,376", body);
    }

    /// <summary>
    /// "Only the stations I ticked above" (1.2.146): the stations ticked under
    /// Your kiosk prices go along, and the system is left out of the ask.
    /// </summary>
    [Fact]
    public void Suggesting_among_the_ticked_stations_sends_them_and_not_the_system()
    {
        var page = Fresh();
        const string url = "/api/recon/suggest?capital=100000&scu=96&stops=4&minFill=0.25&minProfit=0&place=Everus%20Harbor&place=Seraphim%20Station";
        page.Serve(url, Suggestion);

        page.Do("""
            kioskBook = { stations: [{ place: 'Everus Harbor' }, { place: 'Seraphim Station' }, { place: 'Area18' }] };
            kioskPicked = ['Everus Harbor', 'Seraphim Station'];
            __dom.node('#recon-ticked').checked = true;
            reconTickedChanged();
            await suggestRecon();
            """);

        Assert.Contains("GET " + url, page.Fetched());
        Assert.Contains("Only the 2 stations I ticked under Your prices", page.NodeText("#recon-ticked-label"));
        Assert.Contains("UEX expects Everus Harbor → Seraphim Station", page.NodeText("#recon-body"));
    }

    [Fact]
    public void Suggesting_among_one_ticked_station_asks_for_another_instead()
    {
        var page = Fresh();

        page.Do("""
            kioskBook = { stations: [{ place: 'Everus Harbor' }, { place: 'Seraphim Station' }] };
            kioskPicked = ['Everus Harbor'];
            __dom.node('#recon-ticked').checked = true;
            await suggestRecon();
            """);

        Assert.DoesNotContain(page.Fetched(), f => f.Contains("/api/recon/suggest"));
        Assert.Contains("Tick at least two stations", page.NodeText("#recon-state"));
    }

    [Fact]
    public void Starting_sends_the_ticked_stations_with_the_capital_and_hold()
    {
        var page = Fresh();
        page.Serve("/api/recon/suggest?capital=100000&scu=96&stops=4&minFill=0.25&minProfit=0&system=Stanton", Suggestion);
        page.Serve("/api/recon", Status);
        page.Serve("/api/recon/route?capital=100000&scu=96&minFill=0.25&minProfit=0", Route);

        page.Do("""
            await suggestRecon();
            reconLeftOut.add(259);
            await startRecon();
            """);

        var sent = page.BodyOf("/api/recon");
        Assert.Contains("\"capital\":100000", sent);
        Assert.Contains("\"hold\":96", sent);
        Assert.Contains("Everus Harbor", sent);
        Assert.DoesNotContain("Seraphim", sent.Replace("sells at Seraphim Station", ""));
    }

    [Fact]
    public void The_checklist_shows_what_was_read_against_uex_and_what_is_left()
    {
        var page = Fresh();
        page.Serve("/api/recon", Status);
        page.Serve("/api/recon/route?capital=100000&scu=96&minFill=0.25&minProfit=0", Route);

        page.Do("await loadRecon();");

        var body = page.NodeText("#recon-body");
        Assert.Contains("1 of 2 prices checked", body);
        Assert.Contains("next: Seraphim Station", body);
        Assert.Contains("C2 Hercules", body);
        // Cheaper to buy than UEX said is the good direction.
        Assert.Contains("1,300", body);
        Assert.Contains("−6% vs UEX", body);
        Assert.Contains("3 other prices read here", body);
        Assert.Contains("no kiosk read here yet", body);
        Assert.Contains("Not here", body);
        Assert.True(page.Truth("__dom.node('#recon-setup').hidden"));
    }

    [Fact]
    public void The_run_is_planned_from_the_recon_with_the_capital_set_above()
    {
        var page = Fresh();
        page.Serve("/api/recon", Status);
        page.Serve("/api/recon/route?capital=100000&scu=96&minFill=0.25&minProfit=0", Route);

        page.Do("await loadRecon();");

        Assert.Contains("GET /api/recon/route?capital=100000&scu=96&minFill=0.25&minProfit=0", page.Fetched());
        var runs = page.NodeText("#recon-runs");
        Assert.Contains("Everus Harbor → Seraphim Station", runs);
        Assert.Contains("+67,200 aUEC", runs);
        Assert.Contains("96 SCU Steel", runs);
        Assert.False(page.Truth("__dom.node('#recon-route').hidden"));
    }

    [Fact]
    public void Typing_a_price_marks_the_check_by_hand()
    {
        var page = Fresh();
        page.Serve("/api/recon", Status);
        page.Serve("/api/recon/route?capital=100000&scu=96&minFill=0.25&minProfit=0", Route);
        page.Serve("/api/recon/mark", """{"marked":true}""");

        page.Do("""
            await loadRecon();
            const input = __dom.node('#recon-body').descendants().find(n => n.type === 'number');
            input.value = '2100';
            input.fire('change');
            """);

        var sent = page.BodyOf("/api/recon/mark");
        Assert.Contains("\"terminalId\":259", sent);
        Assert.Contains("\"commodity\":\"Steel\"", sent);
        Assert.Contains("\"buying\":false", sent);
        Assert.Contains("\"price\":2100", sent);
    }
}
