namespace Quantumwake.WebTests;

/// <summary>
/// The Now page as redrawn in 1.4.11: the headline with the ship's picture
/// and maker, the tracked-contract strip, the round gauges grouped by type,
/// and the panel that is the ship when flying and you on foot. Every figure
/// is still the console model's, which <see cref="NowConsoleTests"/> pins;
/// these pin what the new pieces make of it.
/// </summary>
public sealed class NowMakeoverTests
{
    private const string Flying = """
        {"vehicle.state.class_name":"DRAK_Clipper","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED","vehicle.state.type":"SPACESHIP",
         "vehicle.state.flight.state.gear":"RETRACTED","vehicle.state.master_mode.mode":"SCM",
         "vehicle.state.flight.instruments.speed":212.4,"vehicle.state.flight.instruments.radar_altitude":3400,
         "vehicle.state.flight.instruments.vertical_speed_indicator":-6.5,
         "vehicle.state.flight.instruments.hydrogen_fuel":0.62,"vehicle.state.flight.instruments.quantum_fuel":0.18,
         "vehicle.state.health":0.91,"vehicle.state.shields.level":0.74,"vehicle.state.power.shield_generators":true,
         "vehicle.state.shields.faces[0]":0.9,"vehicle.state.shields.faces[1]":1,"vehicle.state.shields.faces[2]":0.5,"vehicle.state.shields.faces[3]":0.15,
         "vehicle.state.flight.instruments.heading":284,
         "vehicle.state.annunciators.pwr":"NOMINAL",
         "weapons.countermeasures[0].type":"DECOY","weapons.countermeasures[0].amount":12,
         "weapons.countermeasures[1].type":"NOISE","weapons.countermeasures[1].amount":2}
        """;

    private const string Clipper = "shipFacts:{class:'DRAK_Clipper', name:'Drake Clipper', maker:'Drake Interplanetary', makerFrom:'files', picture:true, kind:'Spaceship'}";

    private static Page Live(string extra = "", string seat = "{where:'ship',warnings:[],attention:[]}", string values = Flying)
    {
        var page = new Page();
        page.Do($$"""
            telemetryState = { available: true, enabled: true };
            nowState = { connected:true, inGame:true, gameState:'playing', where:{source:'log',place:'Lorville',system:'Stanton',chain:['Stanton','Hurston','Lorville'],within:['Hurston','Stanton'],confidence:'High'},
              confidence:'high', ship:'Drake Clipper', situation:'flight', handle:'Citizen', deaths:0, incapacitations:0, recentEvents:[],
              {{Clipper}}, seat: {{seat}} {{extra}} };
            instrumentsReading = { available: true, enabled: true, link: 'streaming', ageMs: 30, values: {{values}}, lit: {}, figures: {} };
            instrumentsReadAt = Date.now();
            globalThis.__model = () => nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt);
            globalThis.__head = () => nowHeadlineModel(nowState, __model());
            """);
        return page;
    }

    [Fact]
    public void The_headline_names_what_you_are_doing_in_which_ship_and_who_built_it()
    {
        var page = Live();

        Assert.Equal("Flying the Clipper", page.Text("__head().headline"));
        Assert.Equal("Drake Interplanetary", page.Text("__head().shipLine"));
        Assert.Equal("files", page.Text("__head().makerFrom"));
        Assert.Equal("icon", page.Text("__head().picture.kind"));
        Assert.Equal("DRAK_Clipper", page.Text("__head().picture.cls"));
    }

    [Fact]
    public void The_source_label_says_from_the_game_only_when_the_game_said_where()
    {
        var page = Live();
        Assert.DoesNotContain("from the game", page.Text("__head().kicker"));
        Assert.Contains("from the logs", page.Text("__head().kicker"));

        page.Do("nowState = { ...nowState, where: { source: 'game', place: 'Lorville', system: 'Stanton', chain: ['Stanton', 'Hurston', 'Lorville'], within: ['Hurston', 'Stanton'] }, gameSays: { law: 'Hurston Dynamics', armistice: true } };");
        Assert.Contains("from the game", page.Text("__head().kicker"));
        Assert.Equal("Hurston Dynamics law", page.Text("__head().law"));
    }

    [Fact]
    public void A_ship_the_files_do_not_know_gets_the_drawn_outline_and_the_apps_own_maker_code()
    {
        var page = Live();
        page.Do("nowState = { ...nowState, ship: 'ANVL Hornet F7C Mk2', shipFacts: null };");

        Assert.Equal("outline", page.Text("__head().picture.kind"));
        Assert.Equal("app", page.Text("__head().makerFrom"));
        Assert.Equal("Flying the Hornet F7C Mk2", page.Text("__head().headline"));
    }

    /// <summary>
    /// The Constellation Mk V Centaurus has no icon of its own (its record
    /// names the Cutlass's, dropped since 1.4.22). Its picture is still
    /// asked for, from the outline route, which traces one from the hull's
    /// own model (1.4.37); the drawn outline stands in only on a 404. The
    /// 3D look keys on the same picture, so it is offered for the Mk V too.
    /// </summary>
    [Fact]
    public void A_hull_without_its_own_icon_asks_for_the_outline_traced_from_its_model()
    {
        var page = Live();
        page.Do("nowState = { ...nowState, ship: 'RSI Constellation Mk V Centaurus', shipFacts: { class: 'RSI_Constellation_Mk5_Centaurus', name: 'RSI Constellation Mk V Centaurus', maker: 'Roberts Space Industries', makerFrom: 'files', picture: false, kind: 'Spaceship' } };");

        Assert.Equal("icon", page.Text("__head().picture.kind"));
        Assert.Equal("RSI_Constellation_Mk5_Centaurus", page.Text("__head().picture.cls"));
        page.Do("globalThis.__node = nowHullNode(__head().picture, 'test');");
        Assert.Contains("/api/fleet/outline/RSI_Constellation_Mk5_Centaurus", page.Text("__node.style['--outline']"));
    }

    [Fact]
    public void A_ground_vehicle_is_drawn_not_taken_from_the_files_tiny_side_view()
    {
        var page = Live();
        page.Do("nowState = { ...nowState, situation: 'ground', ship: 'Tumbril Cyclone', shipFacts: { class: 'TMBL_Cyclone', name: 'Tumbril Cyclone', maker: 'Tumbril Land Systems', makerFrom: 'files', picture: true, kind: 'GroundVehicle' } };");

        Assert.Equal("outline", page.Text("__head().picture.kind"));
        Assert.Equal("true", page.Text("String(__head().picture.ground)"));
        Assert.Equal("Driving the Cyclone", page.Text("__head().headline"));
    }

    [Fact]
    public void On_foot_the_headline_is_you_and_the_ship_is_named_as_the_last_one()
    {
        var page = Live(seat: "{where:'on-foot',warnings:[],attention:[],health:0.98,oxygen:1,nutrition:0.6,hydration:0.22,heartRate:111}");
        page.Do("nowState = { ...nowState, situation: 'foot' };");

        Assert.Equal("On foot in Lorville", page.Text("__head().headline"));
        Assert.Equal("figure", page.Text("__head().picture.kind"));
        Assert.Contains("last ship retrieved", page.Text("__head().shipLine"));
    }

    [Fact]
    public void The_gauges_are_grouped_by_type_and_a_speed_is_never_drawn_as_a_share()
    {
        var page = Live();
        page.Do("globalThis.__groups = nowGaugeGroups(__model());");

        Assert.Equal("flight,protection,fuel,body,supplies,air", page.Text("__groups.map((g) => g.id).join()"));
        Assert.Equal("speed:scale,altitude:scale,vertical:centred",
            page.Text("__groups[0].gauges.map((g) => g.id + ':' + g.kind).join()"));
        Assert.Equal("shields:share,hull:share,countermeasures-decoy:plain,countermeasures-noise:plain",
            page.Text("__groups[1].gauges.map((g) => g.id + ':' + g.kind).join()"));
        Assert.Equal("hydrogen,quantum", page.Text("__groups[2].gauges.map((g) => g.id).join()"));
        Assert.Equal("warn", page.Text("__groups[2].gauges[1].tone"));
        // Not sent is not drawn: no G meter came, so there is no G gauge.
        Assert.Equal("", page.Text("__groups[0].gauges.filter((g) => g.id === 'g').map((g) => g.id).join()"));
    }

    [Fact]
    public void The_scale_ring_carries_its_unit_and_its_ends_so_it_cannot_read_as_a_percentage()
    {
        var page = Live();
        page.Do("globalThis.__speed = nowGaugeNode(nowGaugeGroups(__model())[0].gauges[0]);");

        var text = page.Text("__speed.textContent");
        Assert.Contains("212", text);
        Assert.Contains("m/s", text);
        Assert.DoesNotContain("%", text);
    }

    [Fact]
    public void The_panel_puts_the_shield_faces_where_the_proto_says_they_face()
    {
        var page = Live();
        page.Do("globalThis.__panel = nowPanelModel(__model(), __head());");

        Assert.Equal("ship", page.Text("__panel.mode"));
        Assert.Equal("Drake Interplanetary · Clipper", page.Text("__panel.title"));
        Assert.Equal("Front:90,Back:100,Left:50,Right:15", page.Text("__panel.faces.map((f) => f.name + ':' + f.value).join()"));
        Assert.Equal("danger", page.Text("__panel.faces[3].tone"));
        Assert.Contains("284", page.Text("__panel.aside"));
        Assert.Equal("speed,altitude,vertical", page.Text("__panel.left.map((f) => f.id).join()"));
        Assert.Equal("Climb", page.Text("__panel.left[2].label"));
        Assert.Equal("DECOY:12,NOISE:2", page.Text("__panel.counts.map((c) => c.label + ':' + c.value).join()"));
    }

    [Fact]
    public void Without_a_heading_the_panel_says_none_rather_than_north()
    {
        var page = Live(values: Flying.Replace("\"vehicle.state.flight.instruments.heading\":284,", ""));
        Assert.DoesNotContain("Heading", page.Text("nowPanelModel(__model(), __head()).aside || ''"));
    }

    [Fact]
    public void On_foot_the_panel_becomes_you()
    {
        // The tone is the server's word (attention), not a threshold the page invents.
        var page = Live(seat: "{where:'on-foot',warnings:[],attention:[{kind:'hydration',tone:'warn',text:'Hydration 22%'}],health:0.98,oxygen:1,nutrition:0.6,hydration:0.22,heartRate:111}");
        page.Do("nowState = { ...nowState, situation: 'foot' }; globalThis.__panel = nowPanelModel(__model(), __head());");

        Assert.Equal("foot", page.Text("__panel.mode"));
        Assert.Equal("health,heart", page.Text("__panel.left.map((f) => f.id).join()"));
        Assert.Equal("nutrition,hydration", page.Text("__panel.gauges.map((g) => g.id).join()"));
        Assert.Equal("warn", page.Text("__panel.gauges[1].tone"));
    }

    [Fact]
    public void Rendering_draws_the_headline_the_panel_and_hides_empty_gauge_cards()
    {
        var page = Live();
        page.Do("renderNowConsole();");

        Assert.Equal("Flying the Clipper", page.NodeText("#now-headline"));
        Assert.Contains("212", page.NodeText("#now-panel-body"));
        Assert.Contains("Front", page.NodeText("#now-panel-body"));
        Assert.False(page.Truth("__dom.node('#now-gauges-flight').hidden"));
        Assert.True(page.Truth("__dom.node('#now-gauges-body').hidden"));
        Assert.True(page.Truth("__dom.node('#now-contract-card').hidden"));
    }

    [Fact]
    public void The_contract_strip_is_there_only_while_a_contract_is_tracked()
    {
        var page = Live(extra: ", gameSays: { contract: { title: 'Deliver supplies', giver: 'Covalex', objective: 'Pick up the crates', done: 1, total: 3, endsAt: '2026-12-19T21:30:00Z' } }");
        page.Do("globalThis.__c = nowContractModel(nowState, Date.parse('2026-12-19T20:05:00Z'));");

        Assert.Equal("Covalex|Deliver supplies|Pick up the crates|1|3", page.Text("[__c.giver, __c.title, __c.objective, __c.done, __c.total].join('|')"));
        Assert.Equal("1 h 25 min", page.Text("__c.left"));

        page.Do("nowState = { ...nowState, gameSays: {} };");
        Assert.Equal("null", page.Text("String(nowContractModel(nowState))"));
    }

    [Fact]
    public void A_fresh_browser_gets_quantum_wakes_layout_and_an_arranged_one_keeps_its_cards()
    {
        var fresh = new Page();
        fresh.Do("hiddenNowCards = new Set(); offerNewNowCards(['console', 'panel', 'briefing', 'feed', 'gauges-flight', 'target'], false);");
        Assert.Equal("briefing,feed,gauges-flight", fresh.Text("[...hiddenNowCards].sort().join()"));

        // Someone who arranged 1.4.10's page keeps its cards; only the new gauge card arrives hidden.
        var arranged = new Page();
        arranged.Do("hiddenNowCards = new Set(); offerNewNowCards(['console', 'briefing', 'feed', 'gauges-flight'], true);");
        Assert.Equal("gauges-flight", arranged.Text("[...hiddenNowCards].join()"));

        // And once offered, a card the pilot shows again stays shown.
        arranged.Do("hiddenNowCards.delete('gauges-flight'); offerNewNowCards(['console', 'briefing', 'feed', 'gauges-flight'], true);");
        Assert.Equal("", arranged.Text("[...hiddenNowCards].join()"));
    }
}
