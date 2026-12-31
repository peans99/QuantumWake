namespace Quantumwake.WebTests;

/// <summary>
/// "All readings" on Now: what only the Telemetry page and the Current status
/// and Instruments cards showed, folded under the console, and what happens to
/// a pilot who had one of them on his page or in a bookmark.
/// </summary>
public sealed class NowReadingsTests
{
    private const string Ship = """
        {"vehicle.state.class_name":"ANVL_Hornet_F7C_Mk2","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED",
         "vehicle.state.flight.state.gear":"RETRACTED","vehicle.state.flight.instruments.speed":612,
         "vehicle.state.flight.settings.ifcs_coupled.active":true,"vehicle.state.lights_enabled":false,
         "vehicle.state.doors.open_state":"CLOSED","vehicle.state.doors.lock_state":"LOCKED",
         "vehicle.state.power.engines":true,"vehicle.state.power.weapons":true,
         "weapons.countermeasures[0].type":"DECOY","weapons.countermeasures[0].amount":46,
         "weapons.weapons[0].name":"BEHR_LaserCannon_S2_1","weapons.weapons[0].ready_to_fire":true,
         "weapons.weapons[1].name":"BEHR_LaserCannon_S2_2",
         "actor.vitals.health.current":100,"actor.vitals.oxygen.current":1,"actor.vitals.oxygen.max":1,
         "actor.vitals.hunger.current":87.5,"actor.vitals.hunger.max":100,"actor.vitals.heart_rate":68.3,
         "actor.environment.external_temperature":-273.15}
        """;

    private const string OnFoot = """
        {"actor.state.locomotion":"ON_FOOT","actor.vitals.health.current":90,"actor.environment.external_temperature":21,"actor.environment.breathable_atmosphere":true}
        """;

    private static string Telemetry(string values, bool enabled = true, string link = "streaming", long ageMs = 30) => $$$"""
        {"available":true,"enabled":{{{(enabled ? "true" : "false")}}},"link":"{{{link}}}","rate":15.8,"defaultEndpoint":true,"ageMs":{{{ageMs}}},
         "values":{{{values}}},"lit":{},"figures":{}}
        """;

    private static Page Shown(string telemetry, string seat = "ship")
    {
        var page = new Page();
        page.Serve("/api/telemetry", telemetry);
        page.Do($$"""
            telemetryState = { available: true, enabled: true }; shownView = 'now'; __dom.node('#now-readings').open = true;
            nowState = { gameState: 'playing', gameVersion: '5.0.205.1', handle: 'testpilot', gameRules: 'SC_Default', seat: { where: '{{seat}}', warnings: [], attention: [] },
              where: { source: 'game', place: 'Riker Memorial', chain: ['Stanton', 'ArcCorp', 'Area18', 'Riker Memorial'], within: [] } };
            await refreshNowTelemetry();
            """);
        return page;
    }

    [Fact]
    public void In_a_ship_it_lists_what_the_console_has_no_gauge_for()
    {
        var page = Shown(Telemetry(Ship));

        var ship = page.NodeText("#now-readings-ship");
        Assert.Contains("ANVL Hornet F7C Mk2", ship);
        Assert.Contains("closed, locked", ship);
        Assert.Contains("flying · coupled", ship);
        Assert.Contains("612 m/s", ship);
        Assert.Contains("1 of 2 ready", ship);
        Assert.Contains("46 decoy", ship);
        // What POWER lit in its picture, and what it named under it.
        Assert.Contains("engines on · shields off · weapons on", ship);
        Assert.Contains("Other systemsOff: Power plant, Coolers", ship);
        Assert.Contains("LASER CANNON", page.NodeText("#now-readings-guns").ToUpperInvariant());
        // The body in the seat too: the console draws it only on foot.
        var you = page.NodeText("#now-readings-you");
        Assert.Contains("Seated", you);
        Assert.Contains("Pilot", you);
        Assert.Contains("88%", you);
        Assert.Contains("68 bpm", you);
        // The loading placeholder is not a temperature.
        Assert.DoesNotContain("Outside", you);
    }

    [Fact]
    public void On_foot_there_is_no_ship_and_the_air_is_yours()
    {
        var page = Shown(Telemetry(OnFoot), "on-foot");

        Assert.Equal("Not in a ship.", page.NodeText("#now-readings-ship"));
        Assert.True(page.Truth("__dom.node('#now-readings-guns-part').hidden"));
        Assert.Contains("21 °C", page.NodeText("#now-readings-you"));
        Assert.Contains("Breathable", page.NodeText("#now-readings-you"));
        // Open, the body is worth asking for as often as a ship; folded it is not.
        Assert.Equal(500, page.Number("nowTelemetryPace()"));
        Assert.Equal(2000, page.Number("(__dom.node('#now-readings').open = false, nowTelemetryPace())"));
    }

    [Fact]
    public void The_session_part_needs_no_telemetry()
    {
        var page = Shown(Telemetry("{}", enabled: false, link: "off"));
        page.Do("nowRespawn = respawnWords({ known: true, place: 'Orison', at: '2026-12-30T10:00:00Z', settled: true, agreeing: 4, of: 5, bed: { place: 'Area18', at: '2026-12-29T10:00:00Z' } }); renderNowReadings();");

        Assert.True(page.Truth("__dom.node('#now-readings-ship-part').hidden && __dom.node('#now-readings-you-part').hidden"));
        var session = page.NodeText("#now-readings-session");
        // The whole chain: the headline keeps the last three.
        Assert.Contains("Stanton › ArcCorp › Area18 › Riker Memorial", session);
        Assert.Contains("5.0.205.1", session);
        Assert.Contains("testpilot", session);
        Assert.Contains("Wake up atOrisonlast medical bed · Area18", session);
        Assert.Contains("4 of your last 5 times down", session);
        Assert.Equal("Orison", page.Text("nowConsoleModel(nowState).facts.find(f => f[0] === 'Wake up at')[1]"));
    }

    /// <summary>An old frame drawn as the ship now would be worse than none.</summary>
    [Fact]
    public void A_stale_frame_is_not_listed()
    {
        Assert.True(Shown(Telemetry(Ship, ageMs: 5000)).Truth("__dom.node('#now-readings-ship-part').hidden"));
    }

    [Fact]
    public void The_rings_turn_amber_then_red_where_the_strip_starts_talking()
    {
        // Hydration 20% is under the strip's 30% watch, nutrition 10% under half of it.
        var page = Shown(Telemetry("""
            {"actor.state.locomotion":"ON_FOOT","actor.vitals.health.current":100,"actor.vitals.health.max":100,
             "actor.vitals.thirst.current":20,"actor.vitals.thirst.max":100,"actor.vitals.hunger.current":10,"actor.vitals.hunger.max":100,
             "actor.vitals.heart_rate":120,"actor.environment.breathable_atmosphere":false}
            """), "on-foot");

        string Gauge(string kind) => page.Text($"__dom.node('#now-readings-you').byClass('you-gauge').find(g => g.className.includes('{kind}')).className");
        Assert.Contains("ok", Gauge("health"));
        Assert.Contains("warn", Gauge("hydration"));
        Assert.Contains("danger", Gauge("nutrition"));
        Assert.Contains("Not breathable", page.NodeText("#now-readings-you"));
        Assert.True(page.Truth("__dom.node('#now-readings-you').byClass('you-tile').find(g => g.className.includes('air')).className.includes('danger')"));
    }

    /// <summary>Each gun by the game's name, asked of the server as the MFD asks (1.3.16).</summary>
    [Fact]
    public void The_guns_are_listed_by_the_games_names()
    {
        var page = new Page();
        page.Serve("/api/telemetry", Telemetry("""
            {"vehicle.state.class_name":"DRAK_Clipper","vehicle.state.power.weapons":true,
             "weapons.weapons[0].name":"GATS_BallisticGatling_S3_967422019700","weapons.weapons[0].is_powered":true,
             "weapons.weapons[0].ready_to_fire":true,"weapons.weapons[0].contained_in_preset":true,
             "weapons.weapons[1].name":"AMRS_LaserCannon_S3_967422019711"}
            """));
        page.Serve("/api/mfd/weapons?cls=GATS_BallisticGatling_S3_967422019700%2CAMRS_LaserCannon_S3_967422019711",
            """{"GATS_BallisticGatling_S3_967422019700":{"name":"Mantis GT-220 Gatling","size":3}}""");
        page.Do("telemetryState = { available: true }; nowState = { seat: { where: 'ship' } }; shownView = 'now'; __dom.node('#now-readings').open = true;");
        page.Do("await refreshNowTelemetry(); await new Promise(r => setTimeout(r, 0));");

        var drawn = page.NodeText("#now-readings-guns");
        Assert.Contains("MANTIS GT-220 GATLING", drawn);
        Assert.Contains("LASER CANNON", drawn);
    }

    [Fact]
    public void Folded_it_draws_nothing()
    {
        var page = new Page();
        page.Serve("/api/telemetry", Telemetry(Ship));
        page.Do("telemetryState = { available: true }; nowState = { seat: { where: 'ship' } }; shownView = 'now'; await refreshNowTelemetry();");

        Assert.Equal("", page.NodeText("#now-readings-ship"));
    }

    // ---- pilots who had what it replaced ----

    private static Page Kept(string known, string hidden)
    {
        var page = new Page();
        page.Do($$"""
            localStorage.setItem('qw-now-known-cards', '{{known}}');
            hiddenNowCards = new Set({{hidden}});
            initNowReadings();
            """);
        return page;
    }

    [Theory]
    [InlineData("[\"feed\",\"status\",\"instruments\"]", "['instruments']", true)] // the status card on his page
    [InlineData("[\"feed\",\"status\",\"instruments\"]", "['status']", true)] // the instruments
    [InlineData("[\"feed\",\"status\",\"instruments\"]", "['status','instruments']", false)] // neither, as it ships
    [InlineData("[\"feed\",\"readings\"]", "[]", false)] // a browser that never had them
    public void A_pilot_who_had_an_old_card_on_finds_the_readings_open(string known, string hidden, bool open)
    {
        var page = Kept(known, hidden);

        Assert.Equal(open, page.Truth("__dom.node('#now-readings').open"));
        Assert.Equal(open ? "1" : "0", page.Text("localStorage.getItem('qw-now-readings-open')"));

        // Settled once: wearing a layout drops the old names from the hidden
        // list, which would otherwise read as the pilot switching them on.
        page.Do("hiddenNowCards = new Set(); __dom.node('#now-readings').open = false; initNowReadings();");
        Assert.Equal(open, page.Truth("__dom.node('#now-readings').open"));
    }

    [Fact]
    public void A_saved_layout_that_names_the_old_cards_is_worn_without_them()
    {
        var page = new Page();
        page.Do("""
            nowLayouts = [{ name: 'Mine', cards: ['status', 'feed', 'instruments', 'trip', 'briefing', 'record'], hidden: ['instruments', 'trip'], use: '', variants: {} }];
            wearNowLayout('Mine');
            """);

        Assert.DoesNotContain("status", page.Text("nowCardOrder.join()"));
        Assert.DoesNotContain("instruments", page.Text("nowCardOrder.join() + [...hiddenNowCards].join()"));
        Assert.True(page.Truth("hiddenNowCards.has('trip') && nowCardOrder.includes('readings') && !hiddenNowCards.has('readings')"));
        Assert.True(page.Truth("nowCardOrder.indexOf('feed') < nowCardOrder.indexOf('trip')"));
    }

    [Fact]
    public void The_old_pages_address_lands_on_Now()
    {
        var page = new Page();
        page.Do("location.hash = '#telemetry';");
        Assert.Equal("now", page.Text("viewFromHash()"));

        page.Do("location.hash = ''; showView('map'); showView('telemetry');");
        Assert.Equal("now", page.Text("shownView"));
        Assert.True(page.Truth("__dom.node('#view-now').classList.contains('active')"));
    }

    // ---- an approach in the overlay ----

    private const string Landing = """
        {"vehicle.state.class_name":"ANVL_Hornet_F7C_Mk2","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED",
         "vehicle.state.flight.state.gear":"DEPLOYED","vehicle.state.flight.instruments.speed":12,
         "vehicle.state.flight.instruments.radar_altitude":40,"vehicle.state.flight.instruments.vertical_speed_indicator":-3}
        """;

    [Theory]
    [InlineData("?overlay=1", "['console','gauges']", true)]
    [InlineData("?overlay=1", "['console']", false)] // no gauges in this layout: nothing to bring forward
    [InlineData(null, "['console','gauges']", false)] // the dashboard's page is not taken anywhere
    public void A_landing_brings_the_flight_gauges_forward_in_the_overlay(string? search, string cards, bool popped)
    {
        var page = new Page(search: search);
        page.Serve("/api/telemetry", Telemetry(Landing));
        page.Do($"telemetryState = {{ available: true }}; nowState = {{ seat: {{ where: 'ship' }} }}; shownView = 'now'; overlayApplied = {{ cards: {cards} }}; await refreshNowTelemetry();");

        Assert.Equal(popped, page.Truth("__dom.node('#now-gauges-flight').classList.contains('card-popped')"));
    }
}
