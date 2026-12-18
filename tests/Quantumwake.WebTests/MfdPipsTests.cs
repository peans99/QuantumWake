namespace Quantumwake.WebTests;

/// <summary>
/// The power screen's pips (1.3.53): read off the game's screen through the
/// pilot's mark, drawn on the MFD's POWER page a box a pip and said to be off
/// the screen, and marked once a ship on Log → Read from the game.
/// </summary>
public class MfdPipsTests
{
    // The Drake's screen as the reader took it on 2026-11-17: weapons 5 of 10,
    // thrusters without power, shields 4 of 5, output 3 of 24.
    private const string Reading =
        "{columns:[{name:'WPN',lit:5,total:10},{name:'THR',lit:0,total:null},{name:'SHD',lit:4,total:5}],output:3,outputOf:24}";

    private static string Live(string power) =>
        $"{{ available: true, enabled: true, status: {{ state: 'reading' }}, power: {power} }}";

    private const string Streaming =
        "telemetry: { enabled: true, link: 'streaming', lit: {}, figures: {}, values: { 'vehicle.state.class_name': 'DRAK_Cutter' } }";

    private static Panel Power(string live, string telemetry = Streaming)
    {
        var panel = new Panel();
        panel.Do("navigate('power');");
        panel.Do($"extra = {{ ...extra, {telemetry}, live: {live} }}; render();");
        return panel;
    }

    private static string Instrument(Panel panel) => panel.Text("byId('instrument').textContent");

    [Fact]
    public void A_fresh_reading_puts_each_system_and_the_output_on_power_and_says_where_it_came_from()
    {
        var panel = Power(Live($"{{ marked: true, markedFor: 'DRAK_Cutter', reading: {Reading}, readAt: new Date().toISOString(), why: null }}"));

        var text = Instrument(panel);
        Assert.Contains("PIPS", text);
        Assert.Contains("WPN", text);
        Assert.Contains("5/10", text);
        Assert.Contains("THR OFF", text);
        Assert.Contains("4/5", text);
        Assert.Contains("OUT 3/24", text);
        Assert.Contains("off the screen", text);
        // A box a pip the column has room for, lit as many as are lit; none for the system without power.
        Assert.Equal(15, (int)(double)panel.Eval("byId('instrument').querySelectorAll('.pip-boxes').reduce((n, b) => n + b.children.length, 0)")!);
        Assert.Equal(9, (int)(double)panel.Eval("byId('instrument').querySelectorAll('.pip-boxes').reduce((n, b) => n + b.children.filter(c => c.className === 'on').length, 0)")!);
        Assert.False((bool)panel.Eval("byId('instrument').querySelector('.pips').classList.contains('stale')")!);
    }

    [Fact]
    public void An_old_reading_is_greyed_with_its_age_and_why_rather_than_shown_as_now()
    {
        var panel = Power(Live($"{{ marked: true, reading: {Reading}, readAt: new Date(Date.now() - 30000).toISOString(), why: 'the power screen has moved from where it was marked' }}"));

        Assert.True((bool)panel.Eval("byId('instrument').querySelector('.pips').classList.contains('stale')")!);
        var text = Instrument(panel);
        Assert.Contains("30 s ago", text);
        Assert.Contains("has moved from where it was marked", text);
        Assert.DoesNotContain("off the screen", text);
    }

    [Fact]
    public void A_ship_with_no_mark_is_pointed_at_where_to_mark_it()
    {
        Assert.Contains("Mark the power screen in Log → Read from the game", Instrument(Power(Live("{ marked: false }"))));
    }

    [Fact]
    public void With_screen_reading_off_there_is_no_pips_line_at_all()
    {
        var panel = Power($"{{ available: true, enabled: false, status: {{ state: 'off' }}, power: {{ marked: true, reading: {Reading}, readAt: new Date().toISOString() }} }}");

        Assert.Null(panel.Eval("byId('instrument').querySelector('.pips')"));
    }

    [Fact]
    public void The_pips_do_not_wait_for_telemetry_since_they_are_read_off_the_screen()
    {
        var panel = Power(Live($"{{ marked: true, reading: {Reading}, readAt: new Date().toISOString() }}"),
            "telemetry: { enabled: false, link: 'off' }");

        var text = Instrument(panel);
        Assert.Contains("Turn on game telemetry", text);
        Assert.Contains("5/10", text);
    }

    // ---- marking, on Log → Read from the game ----

    private const string Marked = """
        {"available":true,"enabled":true,"asked":true,"status":{"state":"reading","frames":3},
         "power":{"ship":"MISC_Prospector","shipName":"Prospector","marked":true,"markedFor":"*",
                  "reading":{"columns":[{"name":"WPN","lit":1,"total":4},{"name":"THR","lit":1,"total":4},{"name":"SHD","lit":2,"total":3}],"output":3,"outputOf":15},
                  "readAt":"2026-12-18T20:00:00Z","why":"the power screen is not where it was marked","marks":["*"]}}
        """;

    private static Page Loaded(string live)
    {
        var page = new Page();
        page.Serve("/api/live", live);
        page.Do("await loadLiveScreen();");
        return page;
    }

    [Fact]
    public void The_card_says_which_mark_is_used_what_it_last_read_and_why_it_reads_nothing_now()
    {
        var page = Loaded(Marked);

        Assert.False(page.Truth("__dom.node('#live-power-row').hidden"));
        var state = page.NodeText("#live-power-state");
        Assert.Contains("Marked for any ship.", state);
        Assert.Contains("WPN 1/4 · THR 1/4 · SHD 2/3 · output 3/15", state);
        Assert.Contains("Now: the power screen is not where it was marked.", state);
        Assert.Contains("Marked: any ship", page.NodeText("#live-power-marks"));
    }

    [Fact]
    public void A_ship_not_yet_marked_says_so_by_name()
    {
        var page = Loaded(Marked.Replace("\"marked\":true,\"markedFor\":\"*\"", "\"marked\":false,\"markedFor\":null").Replace("\"marks\":[\"*\"]", "\"marks\":[]"));

        Assert.StartsWith("No mark for the Prospector yet.", page.NodeText("#live-power-state"));
    }

    [Fact]
    public void Keeping_a_mark_sends_the_four_corners_and_says_what_it_read()
    {
        var page = Loaded(Marked);
        page.Serve("/api/live/power/mark", """{"kept":true,"ship":"MISC_Prospector","reading":{"columns":[{"name":"WPN","lit":1,"total":4},{"name":"THR","lit":0,"total":null}],"output":3,"outputOf":15},"why":null}""");

        page.Do("powerMarkPoints = [[0.2, 0.2], [0.4, 0.21], [0.39, 0.4], [0.2, 0.41]]; await savePowerMark();");

        Assert.Equal("""{"corners":[0.2,0.2,0.4,0.21,0.39,0.4,0.2,0.41],"anyShip":false}""", page.BodyOf("/api/live/power/mark"));
        Assert.Equal("Kept for MISC_Prospector. It read WPN 1/4 · THR off · output 3/15 - if that is not what the game shows, mark it again.",
            page.NodeText("#live-power-result"));
    }

    [Fact]
    public void A_mark_the_server_could_not_read_through_is_refused_with_its_reason()
    {
        var page = Loaded(Marked);
        page.Fail("/api/live/power/mark", 422, """{"kept":false,"ship":"*","reading":null,"why":"the power screen is not where it was marked"}""");

        page.Do("powerMarkPoints = [[0.2, 0.2], [0.4, 0.2], [0.4, 0.4], [0.2, 0.4]]; await savePowerMark();");

        Assert.Equal("Not kept: the power screen is not where it was marked.", page.NodeText("#live-power-result"));
    }

    [Fact]
    public void Clicking_the_frame_numbers_the_corners_and_the_fourth_lets_the_mark_be_kept()
    {
        var page = Loaded(Marked);
        page.Do("""
            const img = __dom.node('#live-power-img');
            img.clientWidth = 1000; img.clientHeight = 500;
            for (const [x, y] of [[200, 100], [600, 120], [580, 400], [190, 380]])
              powerCornerClick({ currentTarget: img, offsetX: x, offsetY: y });
            """);

        Assert.Equal("[[0.2,0.2],[0.6,0.24],[0.58,0.8],[0.19,0.76]]", page.Text("JSON.stringify(powerMarkPoints)"));
        Assert.Equal(4, page.Count("__dom.node('#live-power-frame').querySelectorAll('.power-dot').length"));
        Assert.False(page.Truth("__dom.node('#live-power-save').disabled"));
    }

    [Fact]
    public void Forgetting_a_mark_deletes_that_ship_only()
    {
        var page = Loaded(Marked);
        page.Serve("/api/live/power/mark?ship=*", "{}");

        page.Do("await forgetPowerMark('*');");

        Assert.Contains("DELETE /api/live/power/mark?ship=*", page.Fetched());
    }
}
