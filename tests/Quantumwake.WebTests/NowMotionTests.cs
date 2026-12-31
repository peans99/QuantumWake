namespace Quantumwake.WebTests;

/// <summary>
/// The ship panel in motion (1.4.14): streaks and engine glow by where the
/// speed sits on its gauge's scale, a boost flare, a climb cue, a compass
/// ring when the game sends a heading, and the 3D look that draws the game's
/// own model. Decoration only: each piece says what a reading already says,
/// and nothing moves when the ship is still or the look is Still.
/// </summary>
public sealed class NowMotionTests
{
    private const string Values = """
        {"vehicle.state.class_name":"ANVL_Hornet_F7C_Mk2","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED","vehicle.state.type":"SPACESHIP",
         "vehicle.state.flight.state.gear":"RETRACTED","vehicle.state.master_mode.mode":"SCM",
         "vehicle.state.flight.instruments.speed":SPEED,"vehicle.state.flight.instruments.radar_altitude":1400,
         "vehicle.state.flight.instruments.vertical_speed_indicator":CLIMB,
         "vehicle.state.flight.instruments.boost.engaged":BOOST,
         "vehicle.state.flight.instruments.heading":284,
         "vehicle.state.shields.level":0.75,"vehicle.state.power.shield_generators":true}
        """;

    private static Page Flying(double speed = 212, double climb = 3.2, bool boost = false)
    {
        var values = Values.Replace("SPEED", speed.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("CLIMB", climb.ToString(System.Globalization.CultureInfo.InvariantCulture))
            .Replace("BOOST", boost ? "true" : "false");
        var page = new Page();
        page.Do($$"""
            telemetryState = { available: true, enabled: true };
            nowState = { connected:true, inGame:true, gameState:'playing', where:{source:'log',place:'Lorville',system:'Stanton',chain:['Stanton','Hurston','Lorville'],within:['Hurston','Stanton'],confidence:'High'},
              confidence:'high', ship:'Anvil F7C Hornet Mk II', situation:'flight', deaths:0, incapacitations:0, recentEvents:[],
              shipFacts:{class:'ANVL_Hornet_F7C_Mk2', name:'Anvil F7C Hornet Mk II', maker:'Anvil Aerospace', makerFrom:'files', picture:true, kind:'Spaceship'},
              seat: {where:'ship',warnings:[],attention:[]} };
            instrumentsReading = { available: true, enabled: true, link: 'streaming', ageMs: 30, values: {{values}}, lit: {}, figures: {} };
            instrumentsReadAt = Date.now();
            globalThis.__motion = (look = '') => nowMotionModel(nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt).motion, look);
            """);
        return page;
    }

    [Fact]
    public void The_pace_follows_where_the_speed_sits_on_its_gauges_scale()
    {
        Assert.Equal("0", Flying(speed: 0).Text("String(__motion().band)"));
        var slow = int.Parse(Flying(speed: 30).Text("String(__motion().band)"));
        var fast = int.Parse(Flying(speed: 1100).Text("String(__motion().band)"));
        Assert.InRange(slow, 1, 5);
        Assert.InRange(fast, 1, 5);
        Assert.True(fast >= slow, $"1,100 m/s drew band {fast}, 30 m/s band {slow}");
        // The band is the gauge's own ratio in fifths: the speed tile and the streaks never disagree.
        var page = Flying(speed: 212);
        Assert.Equal(page.Text("String(Math.max(1, Math.ceil(nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt).tiles.find((t) => t.id === 'speed').ratio * 5)))"),
            page.Text("String(__motion().band)"));
    }

    [Fact]
    public void Boost_flares_only_while_moving_and_the_climb_cue_says_which_way()
    {
        Assert.Equal("true", Flying(boost: true).Text("String(__motion().boost)"));
        Assert.Equal("false", Flying(speed: 0, boost: true).Text("String(__motion().boost)"));
        Assert.Equal("1", Flying(climb: 3.2).Text("String(__motion().climb)"));
        Assert.Equal("-2", Flying(climb: -25).Text("String(__motion().climb)"));
        Assert.Equal("0", Flying(climb: .2).Text("String(__motion().climb)"));
    }

    [Fact]
    public void Still_holds_the_picture_but_keeps_the_heading_which_is_a_reading()
    {
        var page = Flying(speed: 900, climb: 10, boost: true);
        Assert.Equal("0|0|false|284|true", page.Text("(() => { const m = __motion('still'); return [m.band, m.climb, m.boost, m.heading, m.still].join('|'); })()"));
    }

    [Fact]
    public void No_heading_sent_is_no_compass_not_north()
    {
        var page = Flying();
        page.Do("delete instrumentsReading.values['vehicle.state.flight.instruments.heading'];");
        Assert.Equal("null", page.Text("String(__motion().heading)"));
        page.Do("renderNowConsole();");
        Assert.Equal("", page.Text("nowMotionEl.dataset.heading"));
    }

    [Fact]
    public void The_panel_keeps_one_motion_layer_through_redraws_and_none_on_foot()
    {
        var page = Flying(speed: 30);
        page.Do("renderNowConsole(); globalThis.__first = nowMotionEl; globalThis.__scene = nowPanelScene.scene;");
        var slow = page.Text("nowMotionEl.dataset.band");
        Assert.Equal("1", page.Text("nowMotionEl.dataset.heading"));
        Assert.Equal("-284deg", page.Text("nowMotionEl.style['--heading']"));

        page.Do("instrumentsReading.values['vehicle.state.flight.instruments.speed'] = 1100; renderNowConsole();");
        Assert.True(page.Truth("nowMotionEl === __first && nowPanelScene.scene === __scene"));
        Assert.True(page.Truth("__scene.parentElement === __dom.node('#now-panel-body')"));
        Assert.NotEqual(slow, page.Text("nowMotionEl.dataset.band"));
        Assert.Contains("1,100", page.NodeText("#now-panel-body"));

        page.Do("""
            nowState = { ...nowState, seat: { where: 'foot', warnings: [], attention: [] }, situation: 'foot' };
            instrumentsReading.values = { 'actor.state.locomotion': 'ON_FOOT', 'actor.vitals.health': 1 };
            renderNowConsole();
            """);
        Assert.True(page.Truth("nowMotionEl.parentElement === null"));
    }

    [Fact]
    public void The_3d_look_mounts_the_games_model_painted_and_keeps_the_picture_until_it_is_in()
    {
        var page = Flying();
        page.Do("""
            globalThis.WebGL2RenderingContext = function () {};
            globalThis.__mounts = []; globalThis.__disposed = 0;
            window.QW3D = { mountLoadout: (host, cls, options) => { __mounts.push([cls, options && options.flat]); return Promise.resolve({ dispose() { __disposed++; } }); } };
            nowLayouts = [{ name: 'Model', cards: [], hidden: [], use: '', variants: { panel: '3d' } }];
            nowLayoutWorn = 'Model';
            renderNowConsole();
            """);

        Assert.Equal("ANVL_Hornet_F7C_Mk2|false", page.Text("__mounts.map((m) => m.join('|')).join()"));
        Assert.True(page.Truth("nowModel.node.classList.contains('ready')"));
        Assert.Equal("3d", page.Text("__dom.node('#now-panel').dataset.look"));
        // The flat picture is still underneath, for while the model loads.
        Assert.True(page.Truth("nowModel.node.children.some((c) => c.classList && c.classList.contains('now-hull-art'))"));

        page.Do("nowLayoutWorn = ''; renderNowConsole();");
        Assert.Equal("1", page.Text("String(__disposed)"));
        Assert.Equal("null", page.Text("String(nowModel)"));
    }

    [Fact]
    public void An_install_with_no_model_keeps_the_flat_picture()
    {
        var page = Flying();
        page.Do("""
            globalThis.WebGL2RenderingContext = function () {};
            window.QW3D = { mountLoadout: () => Promise.reject(new Error('no model')) };
            nowLayouts = [{ name: 'Model', cards: [], hidden: [], use: '', variants: { panel: '3d' } }];
            nowLayoutWorn = 'Model';
            renderNowConsole();
            """);

        Assert.True(page.Truth("nowModel.node.classList.contains('failed')"));
        Assert.False(page.Truth("nowModel.node.classList.contains('ready')"));
    }

    [Fact]
    public void The_look_is_chosen_in_the_editor_and_saved_with_the_layout()
    {
        var page = Flying();
        page.Do("initNowLayouts();");
        Assert.Equal("|still|3d", page.Text("__dom.node('#now-layout-look').children.map((o) => o.value).join('|')"));

        page.Do("""
            startNowEdit();
            __dom.node('#now-layout-name').value = 'Still panel';
            __dom.node('#now-layout-look').value = 'still';
            __fetch.routes['/api/now/layouts'] = { layouts: [{ name: 'Still panel', cards: [], hidden: [], use: '', variants: { panel: 'still' } }] };
            saveNowEdit();
            """);
        Assert.Equal("still", page.Text("JSON.parse(__fetch.calls.filter((c) => c.method === 'POST').pop().body).layouts[0].variants.panel"));
        Assert.Equal("still", page.Text("nowPanelLook()"));
    }

    [Fact]
    public void A_ship_never_known_by_name_is_said_without_its_makers_code()
    {
        var page = new Page();
        Assert.Equal("Hornet F7C Mk2", page.Text("tonightRecordName('ANVL_Hornet_F7C_Mk2')"));
        Assert.Equal("Cutlass Black", page.Text("tonightRecordName('DRAK_Cutlass_Black')"));
        Assert.Equal("Something", page.Text("tonightRecordName('Something')"));
    }
}
