namespace Quantumwake.WebTests;

/// <summary>
/// The Now console (1.3.74): the ship panel, the reading tiles and the
/// warning-light strip at the top of the Now page. Every tile is the game's
/// telemetry or a log figure; nothing is estimated for the ship.
/// </summary>
public sealed class NowConsoleTests
{
    private const string Flying = """
        {"vehicle.state.class_name":"DRAK_Clipper","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED","vehicle.state.type":"SPACESHIP",
         "vehicle.state.flight.state.gear":"RETRACTED","vehicle.state.master_mode.mode":"SCM",
         "vehicle.state.flight.instruments.speed":212.4,"vehicle.state.flight.instruments.radar_altitude":3400,
         "vehicle.state.flight.instruments.vertical_speed_indicator":-6.5,
         "vehicle.state.flight.instruments.hydrogen_fuel":0.62,"vehicle.state.flight.instruments.quantum_fuel":0.18,
         "vehicle.state.health":0.91,"vehicle.state.shields.level":0.74,"vehicle.state.power.shield_generators":true,
         "vehicle.state.annunciators.pwr":"NOMINAL","vehicle.state.annunciators.shld":"MINOR","vehicle.state.annunciators.misl":"MAJOR_FLASHING",
         "vehicle.state.quantum_travel.state":"TRAVELING","vehicle.state.quantum_travel.destination.display_name":"Baijini Point",
         "vehicle.state.quantum_travel.eta_seconds":245,
         "weapons.countermeasures[0].type":"DECOY","weapons.countermeasures[0].amount":12,
         "weapons.countermeasures[1].type":"NOISE","weapons.countermeasures[1].amount":2}
        """;

    private const string Here = "connected:true, inGame:true, gameState:'playing', "
        + "where:{source:'log',place:'Lorville',system:'Stanton',chain:['Stanton','Hurston','Lorville'],within:['Hurston','Stanton'],confidence:'High'}, ship:'Drake Clipper', handle:'nekron', deaths:1, incapacitations:2, recentEvents:[]";

    private static Page Live(string seat = "{where:'ship',warnings:[],attention:[]}")
    {
        var page = new Page();
        page.Do($$"""
            telemetryState = { available: true, enabled: true };
            nowState = { {{Here}}, seat: {{seat}} };
            instrumentsReading = { available: true, enabled: true, link: 'streaming', ageMs: 30, values: {{Flying}}, lit: {}, figures: {} };
            instrumentsReadAt = Date.now();
            """);
        return page;
    }

    private static string Tile(Page page, string id, string field) =>
        page.Text($"(nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt).tiles.find((t) => t.id === '{id}') || {{}}).{field}");

    [Fact]
    public void A_ship_streaming_fills_the_tiles_from_the_stream()
    {
        var page = Live();

        Assert.Equal("212", Tile(page, "speed", "value"));
        Assert.Equal("SCM", Tile(page, "speed", "note"));
        Assert.Equal("3.40", Tile(page, "altitude", "value"));
        Assert.Equal("km", Tile(page, "altitude", "unit"));
        Assert.Equal("−6.5", Tile(page, "vertical", "value"));
        Assert.Equal("74", Tile(page, "shields", "value"));
        Assert.Equal("91", Tile(page, "hull", "value"));
        Assert.Equal("62", Tile(page, "hydrogen", "value"));
        // A fuel the MFD calls low is low here too.
        Assert.Equal("18", Tile(page, "quantum", "value"));
        Assert.Equal("warn", Tile(page, "quantum", "tone"));
        Assert.Equal("12 · 2", Tile(page, "countermeasures", "value"));
        Assert.Equal("warn", Tile(page, "countermeasures", "tone"));
        Assert.Equal("telemetry", Tile(page, "speed", "source"));
    }

    [Fact]
    public void The_log_tiles_are_there_with_or_without_the_stream_and_say_where_they_come_from()
    {
        var page = new Page();
        page.Do($"nowState = {{ {Here}, sessionStarted: null }};");

        Assert.Equal("logs", Tile(page, "session", "source"));
        Assert.Equal("1 · 2", Tile(page, "downs", "value"));
        // Deaths are inferred, and the tile says so rather than leaving it to the status card.
        Assert.Equal("inferred", Tile(page, "downs", "unit"));
        Assert.Equal("", page.Text("nowConsoleModel(nowState).tiles.filter((t) => t.source === 'telemetry').map((t) => t.id).join()"));
    }

    [Fact]
    public void Nothing_streaming_says_why_rather_than_showing_zeros()
    {
        var page = new Page();
        page.Do($"telemetryState = {{ available: true, enabled: false }}; nowState = {{ {Here} }};");
        Assert.Contains("Turn on game telemetry in Settings", page.Text("nowConsoleModel(nowState).note"));

        page.Do("telemetryState = { available: false };");
        Assert.Contains("sends no telemetry", page.Text("nowConsoleModel(nowState).note"));

        page.Do("telemetryState = { available: true, enabled: true };");
        Assert.Contains("Waiting for the game", page.Text("nowConsoleModel(nowState).note"));
    }

    [Fact]
    public void A_stale_frame_is_no_reading()
    {
        var page = Live();
        page.Do("instrumentsReadAt = Date.now() - 60000; instrumentsReading.ageMs = 60000;");

        Assert.Equal("", Tile(page, "altitude", "value"));
        Assert.Equal("", Tile(page, "shields", "value"));
    }

    [Fact]
    public void The_ship_panel_names_the_place_the_ship_and_the_jump()
    {
        var page = Live();

        Assert.Equal("Stanton,Hurston,Lorville", page.Text("nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt).where.join()"));
        Assert.Equal("high confidence", page.Text("nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt).confidence"));
        Assert.Equal("FLYING,SCM,GEAR UP", page.Text("nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt).states.map((s) => s.text).join()"));
        Assert.Equal("Baijini Point", page.Text("nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt).quantum.destination"));
        Assert.Equal("4:05", page.Text("nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt).quantum.eta"));
        Assert.Equal("Pilot=nekron", page.Text("nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt).facts.map(([k, v]) => `${k}=${v}`).join()"));
    }

    /// <summary>
    /// The same rule as FLIGHT's band (1.4.25): weapons and shields MINOR_ON stood
    /// for a median 151 s and 96 s on the first real 5.0 evening.
    /// </summary>
    [Fact]
    public void A_caution_that_has_stood_is_said_quietly_on_the_strip()
    {
        var page = Live();
        page.Do("""
            instrumentsReading.values = Object.assign({}, instrumentsReading.values, { 'vehicle.state.annunciators.shld': 'MINOR_ON',
              'vehicle.state.annunciators.wpn': 'MINOR_ON', 'vehicle.state.annunciators.misl': 'NOMINAL' });
            var lampsT0 = Date.now();
            var lampsFirst = nowConsoleModel(nowState, instrumentsReading, lampsT0, lampsT0);
            var lampsLater = nowConsoleModel(nowState, instrumentsReading, lampsT0 + 151000, lampsT0 + 151000);
            """);

        Assert.Equal("2 warning lights lit", page.Text("lampsFirst.nominal.text"));
        Assert.Equal("Steady caution: Shields, Weapons", page.Text("lampsLater.nominal.text"));
        Assert.True(page.Truth("lampsLater.lamps.filter((l) => l.standing).length === 2"));
    }

    [Fact]
    public void The_lamp_strip_counts_what_is_lit_and_flashes_what_flashes()
    {
        var page = Live();
        page.Do("renderNowConsole();");

        Assert.Equal("2 warning lights lit", page.NodeText("#console-nominal"));
        Assert.True(page.Truth("__dom.node('#console-nominal').className.includes('danger')"));
        Assert.True(page.Truth("__dom.node('#console-lamps').querySelectorAll('.flash').length === 1"));
        Assert.False(page.Truth("__dom.node('#console-status').hidden"));
    }

    [Fact]
    public void On_foot_the_tiles_are_the_body()
    {
        var page = new Page();
        page.Do($"telemetryState = {{ available: true, enabled: true }}; nowState = {{ {Here}, seat: {{where:'on-foot',health:0.98,oxygen:0.4,hydration:0.22,nutrition:0.84,heartRate:111,warnings:[],attention:[{{kind:'hydration',tone:'warn',text:'Hydration 22%'}}]}} }};");

        Assert.Equal("98", Tile(page, "health", "value"));
        Assert.Equal("22", Tile(page, "hydration", "value"));
        Assert.Equal("warn", Tile(page, "hydration", "tone"));
        Assert.Equal("111", Tile(page, "heart", "value"));
        Assert.Equal("", Tile(page, "speed", "value"));
    }

    [Fact]
    public void A_closed_game_is_a_record_not_a_reading()
    {
        var page = Live();
        page.Do("nowState = { ...nowState, gameState: 'closed', where: null };");

        Assert.Equal("Game closed", page.Text("nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt).where.join()"));
        Assert.Equal("Last session", Tile(page, "session", "label"));
        Assert.Equal("", Tile(page, "speed", "value"));
    }

    [Fact]
    public void The_gauges_draw_their_figure_and_scale()
    {
        // The tiles became round gauges in 1.4.11 and a form each in 1.4.60; the figures are the same.
        var page = Live();
        page.Do("renderNowConsole();");

        var speed = page.Text("[...__dom.node('#now-gauges-flight-body').byClass('now-form')].find((t) => t.dataset.gauge === 'speed').textContent");
        Assert.Contains("Speed", speed);
        Assert.Contains("212", speed);
        Assert.Contains("m/s", speed);
        Assert.Contains("250", speed);
        Assert.True(page.Truth("[...__dom.node('#now-gauges-fuel-body').byClass('now-form')].find((t) => t.dataset.gauge === 'quantum').className.includes('warn')"));
        Assert.Contains("Clipper", page.NodeText("#now-headline"));
    }

    [Fact]
    public void Every_overlay_layout_but_full_leads_with_the_console_instead_of_the_status_parts()
    {
        var page = new Page();
        Assert.Equal("flight,mining,combat,trading,minimal",
            page.Text("Object.entries(OVERLAY_PRESETS).filter(([, p]) => p && p.cards.includes('console')).map(([n]) => n).join()"));
        Assert.Equal("", page.Text("Object.entries(OVERLAY_PRESETS).filter(([, p]) => p && p.cards.some((c) => OVERLAY_STATUS_PARTS.includes(c))).map(([n]) => n).join()"));
    }

    [Fact]
    public void The_page_carries_the_console_above_the_cards_and_the_strip_below()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "index.html"));
        var console = html.IndexOf("id=\"now-console\"", StringComparison.Ordinal);
        var grid = html.IndexOf("<div class=\"now-grid\">", StringComparison.Ordinal);
        var strip = html.IndexOf("id=\"console-status\"", StringComparison.Ordinal);
        Assert.True(console > 0 && console < grid && grid < strip);
    }
}
