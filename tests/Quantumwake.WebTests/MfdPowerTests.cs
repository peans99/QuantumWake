using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// FLIGHT and POWER's edge buttons (1.2.83): each one switch of the ship, its
/// legend boxed while the game says it is on, a press that flips it, never on a
/// button the game reads for itself, and a dimmed legend where the game has no
/// key for it. Plus POWER's centre: a caution panel, gauges and counts.
/// </summary>
public class MfdPowerTests
{
    private const string Gear = "spaceship_movement/v_toggle_landing_system";
    private const string GSafe = "spaceship_movement/v_ifcs_toggle_gforce_safety";
    private const string Engines = "spaceship_power/v_power_toggle_thrusters";
    private const string Decoy = "spaceship_defensive/v_weapon_countermeasure_decoy_launch";

    private static Panel On(string page)
    {
        var panel = new Panel();
        panel.Do($"navigate('{page}');");
        return panel;
    }

    private static string Body(Panel panel, string url) =>
        panel.Text($"__fetch.calls.filter(c => c.url === '{url}').map(c => c.body).join('|')");

    // A /api/telemetry answer from a Hull B on a pad, as the real stream gave it.
    private const string Streaming = """
        extra = { ...extra, telemetry: { enabled: true, link: 'streaming',
          values: { 'vehicle.state.class_name': 'MISC_Hull_B', 'vehicle.state.flight.state.gear': 'DEPLOYED' },
          lit: { 'spaceship_movement/v_toggle_landing_system': 'on', 'spaceship_movement/v_vtol_toggle': 'moving',
                 'spaceship_power/v_power_toggle_thrusters': 'off' },
          figures: { 'spaceship_defensive/v_weapon_countermeasure_decoy_launch': { text: '2', warn: true } } } };
        render();
        """;

    [Fact]
    public void A_switch_that_is_on_has_its_legend_boxed_and_one_moving_blinks()
    {
        var panel = On("fly").Do(Streaming);

        Assert.True((bool)panel.Eval("face[1].button.classList.contains('on')")!);       // gear down
        Assert.True((bool)panel.Eval("face[2].button.classList.contains('moving')")!);   // VTOL on its way
        Assert.False((bool)panel.Eval("face[3].button.classList.contains('on')")!);      // lights: not said
        Assert.Equal("GEAR", panel.Text("face[1].text.textContent"));
    }

    [Fact]
    public void Power_shows_the_engines_off_and_the_decoys_left_on_their_button()
    {
        var panel = On("power").Do(Streaming);

        Assert.False((bool)panel.Eval("face[1].button.classList.contains('on')")!);
        Assert.Equal("DECOY 2", panel.Text("face[20].text.textContent"));
        Assert.True((bool)panel.Eval("face[20].button.classList.contains('low')")!);
    }

    [Fact]
    public void Without_telemetry_no_legend_is_boxed()
    {
        var panel = On("fly");

        Assert.False((bool)panel.Eval("face[1].button.classList.contains('on')")!);
    }

    [Fact]
    public void A_press_flips_the_switch_with_its_toggle()
    {
        var panel = On("fly");
        panel.Do("__fetch.routes['/api/game/press'] = { sent: true, key: 'N' };");

        panel.Press(1);
        Assert.Equal($"{{\"id\":\"{Gear}\"}}", Body(panel, "/api/game/press"));
        Assert.Contains("GEAR: sent N", panel.Strip);

        panel.Do("__fetch.calls = [];").Press(20);
        Assert.Equal($"{{\"id\":\"{GSafe}\"}}", Body(panel, "/api/game/press"));
    }

    [Fact]
    public void The_fifth_top_button_crosses_to_the_other_page()
    {
        var panel = On("fly").Press(5);

        Assert.Equal("power", panel.Text("screen"));
        panel.Press(5);
        Assert.Equal("fly", panel.Text("screen"));
    }

    [Fact]
    public void A_button_the_game_reads_for_itself_is_refused_and_says_whose_it_is()
    {
        var panel = On("power");
        panel.Do("gameOwned = new Map([[20, { button: 20, label: 'Set Weapons Power Off' }]]); drawLabels();");

        panel.Press(20);

        Assert.Empty(panel.Writes());
        Assert.Contains("Button 20 is Star Citizen’s own: Set Weapons Power Off", panel.Strip);
        Assert.Equal("DECOY", panel.Text("face[20].text.textContent"));
        Assert.Contains("Star Citizen reads this button itself (Set Weapons Power Off)", panel.Text("face[20].button.title"));
        Assert.True((bool)panel.Eval("face[20].button.classList.contains('game-owned')")!);
    }

    [Fact]
    public void An_action_with_no_key_is_dimmed_and_pointed_at_setup_and_nothing_is_bound()
    {
        var panel = On("fly");
        panel.Do($"noKey = new Set(['{GSafe}']); drawLabels();");
        Assert.True((bool)panel.Eval("face[20].button.classList.contains('no-key')")!);

        panel.Do("__fetch.routes['/api/game/press'] = { sent: false, needsKey: true, why: 'no key' };");
        panel.Press(20).Press(20);

        Assert.Contains("G-SAFE has no key in Star Citizen. MFD setup can give it a free one.", panel.Strip);
        Assert.DoesNotContain("POST /api/controls/bindings", panel.Writes());
    }

    private static Engine Core()
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        return engine;
    }

    [Fact]
    public void Side_slots_follow_the_page_and_are_blank_elsewhere()
    {
        var e = Core();

        Assert.Equal("game:" + Gear, e.Evaluate("QwMfd.resolveCommand('menu-1', 'fly')").AsString());
        Assert.Equal("game:" + Engines, e.Evaluate("QwMfd.resolveCommand('menu-1', 'power')").AsString());
        Assert.Equal("game:" + Decoy, e.Evaluate("QwMfd.resolveCommand('side-1', 'power')").AsString());
        Assert.True(e.Evaluate("QwMfd.resolveCommand('side-1', 'nav') === null").AsBoolean());
        Assert.True(e.Evaluate("QwMfd.resolveCommand('side-5', 'power') === null").AsBoolean());
    }

    [Fact]
    public void Every_game_action_has_a_caption_and_an_icon_and_fits_the_saved_file()
    {
        var e = Core();

        Assert.True(e.Evaluate("QwMfd.gameActions.every(([a]) => QwMfd.caption('game:' + a) && QwMfd.icon('game:' + a))").AsBoolean());
        // The desktop app keeps button values up to 96 characters.
        Assert.True(e.Evaluate("QwMfd.gameActions.every(([a]) => ('game:' + a).length <= 96)").AsBoolean());
        // Every action the two pages press is a known command.
        Assert.True(e.Evaluate("QwMfd.pageGameActions().every(a => QwMfd.gameActions.some(([g]) => g === a))").AsBoolean());
        Assert.Equal(16, e.Evaluate("QwMfd.pageGameActions().length").AsNumber());
    }

    [Fact]
    public void Power_centre_is_a_caution_panel_gauges_and_counts()
    {
        var e = Core();
        e.Execute("""
            var m = QwMfd.instrument('power', { enabled: true, link: 'streaming', values: {
              'vehicle.state.class_name': 'MISC_Hull_B',
              'vehicle.state.annunciators.pwr': 'NOMINAL', 'vehicle.state.annunciators.shld': 'MINOR_ON',
              'vehicle.state.annunciators.wpn': 'MAJOR_ON',
              'vehicle.state.flight.instruments.hydrogen_fuel': 0.986, 'vehicle.state.flight.instruments.boost.reserves': 0.1,
              'weapons.countermeasures[0].type': 'DECOY', 'weapons.countermeasures[0].amount': 48,
              'weapons.countermeasures[1].type': 'NOISE',
              'vehicle.state.power.powerplants': true, 'vehicle.state.power.life_support': true, 'vehicle.state.power.sensors': true } });
            """);

        Assert.Equal("PWR:nominal,WPN:major,THR:off,SHLD:minor,COOL:off,QDRV:off,RADR:off,PROX:off,HIT:off,MISL:off",
            e.Evaluate("m.lamps.map(l => l.label + ':' + l.state).join(',')").AsString());
        // No quantum fuel in the frame: no gauge for it, rather than an empty one.
        Assert.Equal("HYDROGEN 99%,BOOST 10%!", e.Evaluate("m.bars.map(b => b.label + ' ' + b.text + (b.warn ? '!' : '')).join(',')").AsString());
        // proto3 leaves a zero out: noise missing its amount has none left.
        Assert.Equal("DECOY 48,NOISE 0!", e.Evaluate("m.counts.map(c => c.label + ' ' + c.value + (c.warn ? '!' : '')).join(',')").AsString());
        Assert.Equal("Off: Coolers", e.Evaluate("m.off").AsString());
    }

    [Fact]
    public void The_ship_picture_lights_what_is_powered_and_counts_the_guns_ready()
    {
        var e = Core();
        e.Execute("""
            var m = QwMfd.instrument('power', { enabled: true, link: 'streaming', values: {
              'vehicle.state.class_name': 'MISC_Hull_B', 'vehicle.state.power.engines': true, 'vehicle.state.power.weapons': true,
              'weapons.weapons[0].name': 'AMRS_LaserCannon_S3_1', 'weapons.weapons[0].ready_to_fire': true,
              'weapons.weapons[1].name': 'AMRS_LaserCannon_S3_2' } });
            """);

        Assert.Equal("true|false|true|2|1", e.Evaluate("[m.ship.engines, m.ship.shields, m.ship.weapons, m.ship.guns, m.ship.ready].join('|')").AsString());
    }

    [Fact]
    public void Both_pages_are_drawn_as_instruments_on_the_frame()
    {
        var panel = On("power").Do("""
            extra = { ...extra, telemetry: { enabled: true, link: 'streaming', lit: {}, figures: {}, values: {
              'vehicle.state.class_name': 'MISC_Hull_B', 'vehicle.state.power.shield_generators': true,
              'vehicle.state.flight.instruments.hydrogen_fuel': 0.5,
              'weapons.countermeasures[0].type': 'DECOY', 'weapons.countermeasures[0].amount': 12 } } };
            render();
            """);

        var power = panel.Text("byId('instrument').textContent");
        Assert.Contains("SHLD ON", power);
        Assert.Contains("50%", power);
        Assert.Contains("12", power);
        Assert.Contains("ENG OFF", power);

        panel.Press(5);
        var fly = panel.Text("byId('instrument').textContent");
        Assert.Contains("SPEED", fly);
        Assert.Contains("NO GROUND", fly);
    }

    [Fact]
    public void A_switch_reads_the_servers_lamps_only_while_in_a_ship()
    {
        var e = Core();
        e.Execute("""
            var lit = { 'spaceship_movement/v_toggle_landing_system': 'on' };
            var ship = { enabled: true, link: 'streaming', values: { 'vehicle.state.class_name': 'X' }, lit };
            var foot = { enabled: true, link: 'streaming', values: {}, lit };
            """);

        Assert.Equal("on", e.Evaluate($"QwMfd.switchState('game:{Gear}', ship)").AsString());
        Assert.True(e.Evaluate($"QwMfd.switchState('game:{Gear}', foot) === null").AsBoolean());
        Assert.True(e.Evaluate("QwMfd.switchState('nav', ship) === null").AsBoolean());
    }
}
