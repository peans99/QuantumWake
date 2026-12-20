namespace Quantumwake.WebTests;

/// <summary>
/// The cockpit display (1.4.17, web/display.html): the second-screen page that
/// draws the ship and what it can still take, laid out by the window's shape.
/// Its models live in display-core.js and are checked here in the same engine
/// as app.js, so where the display and the Now page say the same thing (the
/// headline, the motion) they are held to saying it the same way.
/// </summary>
public sealed class CockpitDisplayTests
{
    private const string Flying = """
        {"vehicle.state.class_name":"ANVL_Hornet_F7C_Mk2","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED","vehicle.state.type":"SPACESHIP",
         "vehicle.state.flight.state.gear":"RETRACTED","vehicle.state.master_mode.mode":"SCM",
         "vehicle.state.flight.instruments.speed":212,"vehicle.state.flight.instruments.radar_altitude":1400,
         "vehicle.state.flight.instruments.vertical_speed_indicator":3.2,"vehicle.state.flight.instruments.heading":284,
         "vehicle.state.shields.level":0.75,"vehicle.state.power.shield_generators":true,
         "vehicle.state.shields.faces[0]":0.62,"vehicle.state.shields.faces[1]":1,"vehicle.state.shields.faces[2]":1,"vehicle.state.shields.faces[3]":0.38,
         "vehicle.state.health":0.64,"vehicle.state.annunciators.misl":"MAJOR_FLASHING","vehicle.state.annunciators.cool":"MINOR_ON",
         "weapons.countermeasures[0].type":"DECOY","weapons.countermeasures[0].amount":12}
        """;

    private const string OnFoot = """
        {"actor.state.locomotion":"WALKING","actor.vitals.health.current":0.92,"actor.vitals.heart_rate":88,
         "actor.vitals.oxygen":0.97,"actor.vitals.hydration":0.9,"actor.vitals.nutrition":0.8,"actor.state.crime_stat":2}
        """;

    private const string State = """
        { connected:true, inGame:true, gameRunning:true, location:'Lorville', locationBody:'Hurston', locationSystem:'Stanton',
          confidence:'high', ship:'Anvil F7C Hornet Mk II', situation:'flight', handle:'Citizen', deaths:0, incapacitations:0, recentEvents:[],
          shipFacts:{class:'ANVL_Hornet_F7C_Mk2', name:'Anvil F7C Hornet Mk II', maker:'Anvil Aerospace', makerFrom:'files', picture:true, kind:'Spaceship'},
          seat:{where:'ship',warnings:[],attention:[]},
          gameSays:{place:['Stanton','Hurston','Lorville'], law:'Hurston Dynamics', armistice:true, crimeStat:0,
            contract:{title:'Deliver 12 SCU of medical supplies', giver:'Covalex', objective:'Pick up the cargo at HDMS-Edmond', done:1, total:3}} }
        """;

    private static Page Display(string values = Flying, string state = State)
    {
        var page = new Page();
        page.Load("display-core.js");
        page.Do($$"""
            telemetryState = { available: true, enabled: true };
            nowState = {{state}};
            instrumentsReading = { available: true, enabled: true, link: 'streaming', ageMs: 30, values: {{values}}, lit: {}, figures: {} };
            instrumentsReadAt = Date.now();
            globalThis.__reading = () => ({ available: true, enabled: true, link: 'streaming', ageMs: 30, values: {{values}}, lit: {}, figures: {} });
            globalThis.__model = (extra = {}) => QwDisplay.model({ state: nowState, telemetry: __reading(), flight: QwMfd.flightIdle(), ...extra });
            """);
        return page;
    }

    [Theory]
    [InlineData(1920, 1080, "wide")]
    [InlineData(2560, 1440, "wide")]
    [InlineData(3440, 1440, "wide")]
    [InlineData(1920, 320, "strip")]
    [InlineData(2560, 720, "strip")]
    [InlineData(480, 480, "square")]
    [InlineData(1024, 900, "square")]
    [InlineData(600, 400, "square")]
    [InlineData(390, 844, "tall")]
    [InlineData(820, 1180, "tall")]
    public void The_window_shape_picks_the_layout(int width, int height, string shape)
    {
        Assert.Equal(shape, Display().Text($"QwDisplay.shape({width}, {height})"));
    }

    [Fact]
    public void The_headline_says_what_the_Now_page_says()
    {
        var page = Display();
        page.Do("globalThis.__now = () => nowHeadlineModel(nowState, nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt));");
        Assert.Equal("Flying the F7C Hornet Mk II", page.Text("QwDisplay.headline(nowState).text"));
        Assert.Equal(page.Text("__now().headline"), page.Text("QwDisplay.headline(nowState).text"));
        Assert.Equal("Anvil Aerospace", page.Text("QwDisplay.headline(nowState).maker"));

        page.Do("nowState.situation = 'foot'; nowState.seat = { where: 'on-foot', warnings: [], attention: [] };");
        Assert.Equal("On foot in Lorville", page.Text("QwDisplay.headline(nowState).text"));
        Assert.Equal(page.Text("__now().headline"), page.Text("QwDisplay.headline(nowState).text"));
    }

    [Fact]
    public void The_motion_is_the_Now_panels_own_model()
    {
        var page = Display();
        foreach (var input in new[] { "{speed:212,ratio:.3,climb:3.2,boost:false,heading:284}", "{speed:900,ratio:.9,climb:-25,boost:true,heading:null}", "{speed:0,ratio:0,climb:0,boost:true,heading:10}" })
            foreach (var look in new[] { "", "still" })
                Assert.Equal(page.Text($"JSON.stringify(nowMotionModel({input}, '{look}'))"), page.Text($"JSON.stringify(QwMfd.motion({input}, '{look}'))"));
        Assert.Equal("ship", page.Text("__model().mode"));
        Assert.Equal("1", page.Text("String(__model().motion.climb)"));
        Assert.Equal("0", page.Text("String(__model({ look: 'still' }).motion.band)"));
    }

    [Fact]
    public void A_live_frame_outweighs_a_log_that_says_the_game_is_closed()
    {
        // The server's word is the game's process and its log; a frame
        // streaming now is the game itself saying it runs.
        var page = Display();
        page.Do("nowState.gameRunning = false;");
        Assert.Equal("ship", page.Text("__model().mode"));
        Assert.Equal("false", page.Text("String(__model().head.closed)"));
        Assert.Equal("Deliver 12 SCU of medical supplies", page.Text("__model().contract.title"));

        // With nothing streaming, closed is closed: no ship, no contract, and a sentence saying why.
        Assert.Equal("none", page.Text("QwDisplay.model({ state: nowState, telemetry: { available: true, enabled: true, link: 'waiting', values: {} } }).mode"));
        Assert.Contains("game is closed", page.Text("QwDisplay.model({ state: nowState, telemetry: { available: true, enabled: true, link: 'waiting', values: {} } }).message"));
        Assert.Equal("null", page.Text("String(QwDisplay.model({ state: nowState, telemetry: { available: true, enabled: true, link: 'waiting', values: {} } }).contract)"));
    }

    [Fact]
    public void Before_the_first_answer_it_says_it_is_connecting_not_that_nothing_is_there()
    {
        var page = Display();
        Assert.Equal("none", page.Text("QwDisplay.model({ state: nowState }).mode"));
        Assert.Contains("Connecting", page.Text("QwDisplay.model({ state: nowState }).message"));
    }

    [Fact]
    public void The_contract_shows_only_while_one_is_tracked()
    {
        var page = Display();
        Assert.Equal("1|3", page.Text("(() => { const c = __model().contract; return c.done + '|' + c.total; })()"));
        page.Do("delete nowState.gameSays.contract;");
        Assert.Equal("null", page.Text("String(__model().contract)"));
    }

    [Fact]
    public void Lamps_come_most_serious_first_and_gear_up_low_joins_them()
    {
        var page = Display();
        Assert.Equal("warning|caution", page.Text("__model().alerts.lit.map(a => a.level).join('|')"));
        Assert.Equal("true", page.Text("String(__model().alerts.lit[0].flash)"));
    }

    [Fact]
    public void On_foot_draws_the_body_and_leaves_the_crime_stat_to_the_headline()
    {
        var page = Display(OnFoot, State.Replace("situation:'flight'", "situation:'foot'").Replace("seat:{where:'ship'", "seat:{where:'on-foot'"));
        Assert.Equal("foot", page.Text("__model().mode"));
        Assert.DoesNotContain("CS", page.Text("__model().alerts.lit.map(a => a.name).join('|')"));
    }

    [Fact]
    public void A_reading_not_sent_is_not_drawn()
    {
        // No height in the frame: no altitude and no climb, never a zero.
        var page = Display(Flying.Replace("\"vehicle.state.flight.instruments.radar_altitude\":1400,", "").Replace("\"vehicle.state.flight.instruments.vertical_speed_indicator\":3.2,", ""));
        Assert.Equal("null", page.Text("String(QwDisplay.motionInput(__model().fly, __reading().values).climb)"));
    }

    [Fact]
    public void The_page_draws_every_module_and_never_presses_anything()
    {
        var page = Display();
        page.Do("window.innerWidth = 1920; window.innerHeight = 1080;");
        page.Load("display.js", "bootDisplay();");
        page.Do("qwd.state = nowState; qwd.reading = __reading(); qwd.readAt = Date.now(); applyShape(); render();");
        Assert.Equal("wide", page.Text("$d('display').dataset.shape"));
        Assert.Equal("ship", page.Text("$d('display').dataset.mode"));
        Assert.Contains("212", page.Text("$d('left').textContent"));
        Assert.Contains("75", page.Text("$d('right').textContent"));
        Assert.Contains("Covalex", page.Text("$d('contract').textContent"));
        Assert.Contains("MISSILE", page.Text("$d('alerts').textContent").ToUpperInvariant());

        // Telemetry may redraw; it must never trigger a game action. The page
        // only ever asks: no fetch with a method, no game route.
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "display.js"));
        Assert.DoesNotContain("method:", source);
        Assert.DoesNotContain("/api/game", source);
        Assert.DoesNotContain("app.js", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "display.html")));
    }

    /// <summary>
    /// The 3D look is drawn for the box it was mounted in, and the hull does
    /// not change when the window does, so draw3d keeps the view: a resize
    /// has to measure and frame it again, or the canvas is stretched from
    /// the old size. Within one shape too: a wide window made wider is still
    /// wide.
    /// </summary>
    [Fact]
    public void A_resized_window_frames_the_kept_model_again()
    {
        var page = Display();
        page.Do("window.innerWidth = 1920; window.innerHeight = 1080;");
        page.Load("display.js", "bootDisplay();");
        page.Do("""
            qwd.settings.look = '3d';
            window.WebGL2RenderingContext = function () {};
            globalThis.__fits = [];
            // Mounted already, for the hull the telemetry names, so draw3d keeps it.
            model3d = { cls: 'ANVL_Hornet_F7C_Mk2', view: { resize: () => __fits.push('resize'), frameTop: () => __fits.push('frame') } };
            qwd.state = nowState; qwd.reading = __reading(); qwd.readAt = Date.now(); applyShape(); render();
            __fits.length = 0;
            window.innerWidth = 2400; applyShape();
            """);
        Assert.Equal("wide", page.Text("$d('display').dataset.shape"));
        Assert.Equal("resize,frame", page.Text("__fits.join()"));

        page.Do("window.innerWidth = 1920; window.innerHeight = 400; applyShape();");
        Assert.Equal("strip", page.Text("$d('display').dataset.shape"));
        Assert.Equal("resize,frame,resize,frame", page.Text("__fits.join()"));

        // A view already let go is left alone.
        page.Do("model3d.view.disposed = true; applyShape();");
        Assert.Equal(4, (int)page.Number("__fits.length"));
    }

    /// <summary>
    /// See-through (1.4.35) is the desktop window's to ask for, by the URL:
    /// a browser or a tablet keeps the opaque page, since a clear page with
    /// nothing behind it is only a black one.
    /// </summary>
    [Fact]
    public void Only_the_url_makes_the_page_see_through()
    {
        foreach (var (search, clear) in new[] { ("", false), ("?clear=1", true), ("?clear=0", false), ("?still=1", false) })
        {
            var page = Display();
            page.Do($"window.innerWidth = 1920; window.innerHeight = 1080; location.search = '{search}';");
            page.Load("display.js", "bootDisplay();");
            page.Do("loadSettings();");
            Assert.Equal(clear, page.Truth("document.documentElement.classList.contains('clear')"));
        }
        // A saved setting cannot make a tablet see-through.
        Assert.DoesNotContain("saved.clear", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "display.js")));
    }

    /// <summary>
    /// The ring's hull is asked for by the outline route, which answers with
    /// a hull's own icon or one traced from its model (1.4.37), out of the
    /// cockpit too: a parked Mk V, whose files carry no icon of its own, is
    /// asked for rather than drawn as the generic fighter.
    /// </summary>
    [Fact]
    public void The_ring_asks_for_the_hulls_own_outline_even_with_no_icon_in_the_files()
    {
        var page = Display();
        page.Do("window.innerWidth = 1920; window.innerHeight = 1080;");
        page.Load("display.js", "bootDisplay();");
        page.Do("""
            qwd.state = { ...nowState, situation: null, seat: null,
              shipFacts: { class: 'RSI_Constellation_Mk5_Centaurus', name: 'RSI Constellation Mk V Centaurus', maker: 'Roberts Space Industries', makerFrom: 'files', picture: false, kind: 'Spaceship' } };
            qwd.reading = { available: true, enabled: true, link: 'streaming', ageMs: 30, values: {}, lit: {}, figures: {} }; qwd.readAt = Date.now();
            applyShape(); render();
            """);
        Assert.Equal("none", page.Text("$d('display').dataset.mode"));
        Assert.Contains("/api/fleet/outline/RSI_Constellation_Mk5_Centaurus", page.Text("$d('hull').querySelector('image')?.getAttribute('href')"));
    }

    private static Page SettingsWith(string display, string tablets)
    {
        var page = new Page();
        page.Serve("/api/overlay", """{"available":true,"visible":false}""");
        page.Serve("/api/display", display);
        page.Serve("/api/tablets", tablets);
        page.Serve("/api/community", """{"enabled":false,"commodities":0,"fetchedAt":null,"dump":null,"playing":null,"behind":false,"source":"x"}""");
        page.Serve("/api/uex", """{"enabled":false,"prices":0,"fetchedAt":null,"hasCredentials":false}""");
        page.Do("await renderSettings();");
        return page;
    }

    [Fact]
    public void Settings_offers_the_window_when_there_is_one_and_the_page_always()
    {
        var page = SettingsWith("""{"available":true,"visible":false,"page":"/display.html"}""",
            """{"here":true,"listening":true,"network":true,"addresses":["http://192.168.1.20:31337/"],"tablets":[]}""");
        Assert.False(page.Truth("$('#display-toggle').hidden"));
        Assert.Equal("Show the cockpit display", page.Text("$('#display-toggle').textContent"));
        Assert.Contains("http://192.168.1.20:31337/display.html", page.Text("$('#display-where').textContent"));

        // Pressed, it asks the shell for the window: the one write the block makes.
        page.Do("$('#display-toggle').click(); await new Promise(r => setTimeout(r, 0));");
        Assert.Contains("/api/display?visible=true", page.Text("__fetch.calls.filter(c => c.method === 'POST').map(c => c.url).join('|')"));
    }

    [Fact]
    public void Under_the_bare_server_there_is_no_window_but_the_page_is_still_offered()
    {
        var page = SettingsWith("""{"available":false,"visible":false,"page":"/display.html"}""",
            """{"here":true,"listening":false,"network":false,"addresses":[],"tablets":[]}""");
        Assert.True(page.Truth("$('#display-toggle').hidden"));
        Assert.Contains("Open it in this browser", page.Text("$('#display-where').textContent"));
        Assert.Contains("Tablets and phones", page.Text("$('#display-where').textContent"));
    }

    [Fact]
    public void An_open_window_can_be_pinned_and_unpinned_from_Settings()
    {
        // The second way back to a pinned window, beside the tray: a pinned
        // window cannot be clicked.
        var closed = SettingsWith("""{"available":true,"visible":false,"pinned":false,"page":"/display.html"}""", """{"here":true,"listening":false,"addresses":[],"tablets":[]}""");
        Assert.True(closed.Truth("$('#display-pin').hidden"));

        var pinned = SettingsWith("""{"available":true,"visible":true,"pinned":true,"page":"/display.html"}""", """{"here":true,"listening":false,"addresses":[],"tablets":[]}""");
        Assert.False(pinned.Truth("$('#display-pin').hidden"));
        Assert.Equal("Unpin it", pinned.Text("$('#display-pin').textContent"));
        pinned.Do("$('#display-pin').click(); await new Promise(r => setTimeout(r, 0));");
        Assert.Contains("/api/display/pin?pinned=false", pinned.Text("__fetch.calls.filter(c => c.method === 'POST').map(c => c.url).join('|')"));
    }
}
