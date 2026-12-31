namespace Quantumwake.WebTests;

/// <summary>
/// The gauge cards' forms (1.4.60): each kind of reading drawn in a shape of
/// its own, so the card reads by shape before its figures are read. These pin
/// which form each reading takes, that no card has two of one form, that a
/// reading the game did not send draws nothing, and that the low and critical
/// tones reach the drawing.
/// </summary>
public sealed class NowGaugeFormTests
{
    private const string Fight = """
        {"vehicle.state.class_name":"ANVL_Hornet_F7CM_Mk2","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED","vehicle.state.type":"SPACESHIP",
         "vehicle.state.flight.state.gear":"RETRACTED","vehicle.state.master_mode.mode":"SCM",
         "vehicle.state.flight.instruments.speed":318,"vehicle.state.flight.instruments.radar_altitude":2400,
         "vehicle.state.flight.instruments.vertical_speed_indicator":-18.4,
         "vehicle.state.flight.instruments.g_meter.current":4.5,"vehicle.state.flight.instruments.g_meter.max":6.8,
         "vehicle.state.flight.instruments.hydrogen_fuel":0.71,"vehicle.state.flight.instruments.quantum_fuel":0.18,
         "vehicle.state.flight.instruments.boost.reserves":0.08,"vehicle.state.flight.instruments.boost.critical":true,
         "vehicle.state.health":0.85,"vehicle.state.shields.level":0.65,"vehicle.state.power.shield_generators":true,
         "vehicle.state.shields.faces[0]":0.45,"vehicle.state.shields.faces[1]":1,"vehicle.state.shields.faces[2]":0.86,"vehicle.state.shields.faces[3]":0.2,
         "vehicle.state.annunciators.pwr":"NOMINAL",
         "weapons.countermeasures[0].type":"DECOY","weapons.countermeasures[0].amount":12,
         "weapons.countermeasures[1].type":"NOISE","weapons.countermeasures[1].amount":2}
        """;

    private static Page Live(string values = Fight, string seat = "{where:'ship',warnings:[],attention:[]}", string extra = "")
    {
        var page = new Page();
        page.Do($$"""
            telemetryState = { available: true, enabled: true };
            nowState = { connected:true, inGame:true, gameState:'playing', where:{source:'log',place:'Lorville',system:'Stanton',chain:['Stanton','Hurston','Lorville'],within:['Hurston','Stanton'],confidence:'High'},
              confidence:'high', ship:'Anvil F7C-M Super Hornet Mk II', situation:'flight', handle:'Citizen', deaths:0, incapacitations:0, recentEvents:[],
              seat: {{seat}} {{extra}} };
            instrumentsReading = { available: true, enabled: true, link: 'streaming', ageMs: 30, values: {{values}}, lit: {}, figures: {} };
            instrumentsReadAt = Date.now();
            globalThis.__groups = () => nowGaugeGroups(nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt));
            globalThis.__gauge = (id) => __groups().flatMap((g) => g.gauges).find((g) => g.id === id);
            globalThis.__forms = (group) => __groups().find((g) => g.id === group).gauges.map((g) => g.id + ':' + g.form).join();
            """);
        return page;
    }

    private static Page OnFoot() => Live(
        values: """{"actor.state.locomotion":"ON_FOOT"}""",
        seat: "{where:'on-foot',warnings:[],attention:[{kind:'hydration',tone:'warn',text:'Hydration 22%'}],health:0.96,oxygen:0.98,nutrition:0.72,hydration:0.22,heartRate:78}",
        extra: ", situation: 'foot', environment: { outside: -31, breathable: true, verdict: 'cold' }");

    [Fact]
    public void In_a_ship_each_reading_has_its_own_form()
    {
        var page = Live();

        Assert.Equal("speed:tape,altitude:ladder,vertical:climb,g:arc", page.Text("__forms('flight')"));
        Assert.Equal("shields:faces,hull:blocks,countermeasures-decoy:flares,countermeasures-noise:chaff", page.Text("__forms('protection')"));
        Assert.Equal("hydrogen:tank,quantum:tube,boost:chevrons", page.Text("__forms('fuel')"));
    }

    [Fact]
    public void On_foot_each_reading_has_its_own_form()
    {
        var page = OnFoot();

        Assert.Equal("health:cross,heart:trace", page.Text("__forms('body')"));
        Assert.Equal("nutrition:rations,hydration:drop", page.Text("__forms('supplies')"));
        Assert.Equal("oxygen:bubbles,outside:thermometer", page.Text("__forms('air')"));
    }

    [Fact]
    public void No_two_readings_anywhere_share_a_form()
    {
        // Within a card is the rule; across every card is what the two states above give, and worth keeping.
        foreach (var page in new[] { Live(), OnFoot() })
        {
            var forms = page.Text("__groups().flatMap((g) => g.gauges.map((x) => x.form)).join()").Split(',');
            Assert.Equal(forms.Length, forms.Distinct().Count());
        }
    }

    [Fact]
    public void A_reading_the_game_did_not_send_draws_nothing()
    {
        // Open space: the radar sends float.MaxValue, which is no height, and the G meter is an optional block.
        var page = Live(values: Fight
            .Replace("\"vehicle.state.flight.instruments.radar_altitude\":2400", "\"vehicle.state.flight.instruments.radar_altitude\":3.4028235e38")
            .Replace("\"vehicle.state.flight.instruments.g_meter.current\":4.5,\"vehicle.state.flight.instruments.g_meter.max\":6.8,", ""));

        Assert.Equal("speed:tape", page.Text("__forms('flight')"));
        Assert.DoesNotContain("<", page.Text("nowGaugeArt({ id: 'altitude', form: 'figure' })"));
    }

    [Fact]
    public void Shields_with_no_faces_are_one_bubble_and_with_no_level_a_dashed_one()
    {
        var faces = Live();
        Assert.Equal(4, faces.Count("(nowGaugeArt(__gauge('shields')).match(/class=\"sfil/g) || []).length"));
        Assert.Contains("sfil warn", faces.Text("nowGaugeArt(__gauge('shields'))"));
        Assert.Contains("sfil danger", faces.Text("nowGaugeArt(__gauge('shields'))"));
        Assert.Contains("Right 20", faces.Text("nowGaugeFormNode(__gauge('shields')).getAttribute('aria-label')"));

        var level = Live(values: System.Text.RegularExpressions.Regex.Replace(Fight, "\"vehicle\\.state\\.shields\\.faces\\[\\d\\]\":[\\d.]+,", ""));
        Assert.Equal("faces", level.Text("__gauge('shields').form"));
        Assert.Equal(1, level.Count("(nowGaugeArt(__gauge('shields')).match(/class=\"sfil/g) || []).length"));

        // A ship that says its shield is on but sends no level: the ship in a dashed bubble, the figure says On.
        var none = Live(values: Fight.Replace("\"vehicle.state.shields.level\":0.65,", "").Replace("\"vehicle.state.shields.faces[0]\":0.45,\"vehicle.state.shields.faces[1]\":1,\"vehicle.state.shields.faces[2]\":0.86,\"vehicle.state.shields.faces[3]\":0.2,", ""));
        Assert.Contains("class=\"none\"", none.Text("nowGaugeArt(__gauge('shields'))"));
        Assert.DoesNotContain("sfil", none.Text("nowGaugeArt(__gauge('shields'))"));
    }

    [Fact]
    public void A_speed_with_no_scale_is_its_figure_alone()
    {
        // The seat's speed from the logs, with no telemetry: no scale to put a caret on.
        var page = Live(values: "{}", seat: "{where:'ship',warnings:[],attention:[],speed:140}");
        page.Do("instrumentsReading = null;");

        Assert.Equal("figure", page.Text("__gauge('speed').form"));
        Assert.Equal("", page.Text("nowGaugeArt(__gauge('speed'))"));
        Assert.Contains("140", page.Text("nowGaugeFormNode(__gauge('speed')).textContent"));
    }

    [Fact]
    public void Counts_are_one_pip_a_round_with_the_low_ones_marked()
    {
        var page = Live();

        Assert.Equal(12, page.Count("(nowGaugeArt(__gauge('countermeasures-decoy')).match(/class=\"pip\"/g) || []).length"));
        Assert.Equal(2, page.Count("(nowGaugeArt(__gauge('countermeasures-noise')).match(/class=\"pip\"/g) || []).length"));
        Assert.Contains("class=\"reserve\"", page.Text("nowGaugeArt(__gauge('countermeasures-decoy'))"));
        Assert.Equal("", page.Text("__gauge('countermeasures-decoy').tone || ''"));
        Assert.Equal("warn", page.Text("__gauge('countermeasures-noise').tone"));
        Assert.Contains("LOW", page.Text("nowGaugeFormNode(__gauge('countermeasures-noise')).textContent"));
    }

    [Fact]
    public void Low_and_critical_tones_reach_the_drawing()
    {
        var page = Live();
        page.Do("renderNowConsole();");

        var boost = "[...__dom.node('#now-gauges-fuel-body').byClass('now-form')].find((t) => t.dataset.gauge === 'boost')";
        Assert.True(page.Truth($"{boost}.className.includes('danger')"));
        Assert.Equal("chevrons", page.Text($"{boost}.dataset.form"));
        Assert.Contains("CRITICAL", page.Text($"{boost}.textContent"));
        // Eight per cent is under one chevron of eight: still one lit, so the tank is not drawn empty.
        Assert.Equal(1, page.Count("(nowGaugeArt(__gauge('boost')).match(/class=\"fil\"/g) || []).length"));
        Assert.Equal("warn", page.Text("__gauge('quantum').tone"));
        var water = OnFoot();
        Assert.Equal("warn", water.Text("__gauge('hydration').tone"));
        Assert.Equal("warn", water.Text("__gauge('outside').tone"));
    }

    [Fact]
    public void G_marks_its_peak_and_the_heart_trace_beats_with_the_rate()
    {
        var page = Live();
        Assert.Contains("class=\"peak\"", page.Text("nowGaugeArt(__gauge('g'))"));
        Assert.Equal(0.68, page.Number("__gauge('g').peak"), 3);

        // Two seconds of trace: 78 bpm is 2.6 beats, so three spikes start on it; 150 bpm five.
        var foot = OnFoot();
        Assert.Equal(3, foot.Count("(nowGaugeArt(__gauge('heart')).match(/l[\\d.]+ -16/g) || []).length"));
        Assert.Equal(5, foot.Count("(nowGaugeArt({ ...__gauge('heart'), bpm: 150 }).match(/l[\\d.]+ -16/g) || []).length"));
        Assert.DoesNotContain("%", foot.Text("nowGaugeFormNode(__gauge('heart')).textContent"));
    }

    [Fact]
    public void The_panel_keeps_its_round_gauges()
    {
        // The forms are the cards'; the panel's gauges sit under the ship's picture and stay rings.
        var page = Live();
        page.Do("renderNowConsole();");
        Assert.True(page.Truth("__dom.node('#now-panel-body').byClass('now-gauge').length > 0"));
        Assert.Equal(0, page.Count("__dom.node('#now-panel-body').byClass('now-form').length"));
    }
}
