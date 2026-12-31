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

        Assert.True((bool)panel.Eval("face[6].button.classList.contains('on')")!);       // gear down
        Assert.True((bool)panel.Eval("face[7].button.classList.contains('moving')")!);   // VTOL on its way
        Assert.False((bool)panel.Eval("face[8].button.classList.contains('on')")!);      // lights: not said
        Assert.Equal("GEAR", panel.Text("face[6].text.textContent"));
    }

    [Fact]
    public void Power_shows_the_engines_off_and_the_decoys_left_on_their_button()
    {
        var panel = On("power").Do(Streaming);

        Assert.False((bool)panel.Eval("face[6].button.classList.contains('on')")!);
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

        panel.Press(6);
        Assert.Equal($"{{\"id\":\"{Gear}\"}}", Body(panel, "/api/game/press"));
        Assert.Contains("GEAR: sent N", panel.Strip);

        panel.Do("__fetch.calls = [];").Press(20);
        Assert.Equal($"{{\"id\":\"{GSafe}\"}}", Body(panel, "/api/game/press"));
    }

    [Fact]
    public void The_top_row_is_the_ship_systems_menu_on_each_of_its_pages()
    {
        // 1.2.106: the switches went to the sides, so the top row moves
        // between the pages the way it moves between any menu's pages. Since
        // 1.3.64 the row is Ship systems', Live's submenu, not all of Live.
        var panel = On("fly");
        Assert.Equal("FLIGHT,POWER,SHIELDS,,", panel.Text("[1,2,3,4,5].map(n => face[n].text.textContent).join(',')"));

        panel.Press(2);
        Assert.Equal("power", panel.Text("screen"));
        panel.Press(3);
        Assert.Equal("shields", panel.Text("screen"));
        panel.Press(1);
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

        Assert.Equal("fly", e.Evaluate("QwMfd.resolveCommand('menu-1', 'fly')").AsString());
        Assert.Equal("game:" + Gear, e.Evaluate("QwMfd.resolveCommand('right-1', 'fly')").AsString());
        Assert.Equal("game:" + Engines, e.Evaluate("QwMfd.resolveCommand('right-1', 'power')").AsString());
        Assert.Equal("game:" + Decoy, e.Evaluate("QwMfd.resolveCommand('side-1', 'power')").AsString());
        Assert.True(e.Evaluate("QwMfd.resolveCommand('side-1', 'nav') === null").AsBoolean());
        // DOORS on POWER's last left button (1.3.20); LOCKS beside it on WEAPONS.
        Assert.Equal("game:seat_general/v_toggle_all_doors", e.Evaluate("QwMfd.resolveCommand('side-5', 'power')").AsString());
        Assert.Equal("game:seat_general/v_toggle_all_doorlocks", e.Evaluate("QwMfd.resolveCommand('side-5', 'weapons')").AsString());
        // A button saved before 5.0 moved the doors still opens them.
        Assert.Equal("game:seat_general/v_open_all_doors", e.Evaluate("QwMfd.buttons({ 7: 'game:spaceship_general/v_open_all_doors' })[7]").AsString());
        // Where a page has no switch, the right column's third and fifth are
        // Done and More, which is what 8 and 10 always were.
        Assert.Equal("confirm", e.Evaluate("QwMfd.resolveCommand('right-3', 'act')").AsString());
        Assert.Equal("details", e.Evaluate("QwMfd.resolveCommand('right-5', 'fly')").AsString());
        Assert.True(e.Evaluate("QwMfd.resolveCommand('right-1', 'nav') === null").AsBoolean());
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
        Assert.Equal(29, e.Evaluate("QwMfd.pageGameActions().length").AsNumber());
    }

    /// <summary>A lamp the game flashes flashes on the MFD too (1.3.59), as on the deck.</summary>
    [Fact]
    public void A_lamp_the_game_flashes_is_marked_to_flash()
    {
        var e = Core();
        e.Execute("""
            var m = QwMfd.instrument('power', { enabled: true, link: 'streaming', values: {
              'vehicle.state.class_name': 'MISC_Hull_B',
              'vehicle.state.annunciators.misl': 'MAJOR_FLASHING', 'vehicle.state.annunciators.shld': 'MINOR_FLASHING',
              'vehicle.state.annunciators.hit': 'MAJOR_ON' } });
            """);

        Assert.Equal("SHLD:minor,MISL:major", e.Evaluate("m.lamps.filter(l => l.flash).map(l => l.label + ':' + l.state).join(',')").AsString());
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
        // Steady lamps are not flagged; the flashing one is in the test below.
        Assert.False(e.Evaluate("m.lamps.some(l => l.flash)").AsBoolean());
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

        panel.Press(1);
        var fly = panel.Text("byId('instrument').textContent");
        Assert.Contains("SPEED", fly);
        // In open space FLIGHT is the packed page (1.4.16): its fuel and countermeasures, no ground tape.
        Assert.Contains("HYDROGEN50%", fly);
        Assert.Contains("DECOY 12", fly);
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

    [Fact]
    public void A_profile_saved_before_the_right_column_gets_it_and_keeps_Done_and_More()
    {
        var e = Core();
        e.Execute("var old = QwMfd.buttons({ 1: 'menu-1', 8: 'confirm', 10: 'details', 13: 'home', 20: 'side-1' });");

        Assert.Equal("right-1,right-2,right-3,right-4,right-5", e.Evaluate("[6,7,8,9,10].map(n => old[n]).join(',')").AsString());
        // One that had the column keeps what the pilot put there.
        Assert.Equal("confirm", e.Evaluate("QwMfd.buttons({ 6: null, 8: 'confirm' })[8]").AsString());
        Assert.True(e.Evaluate("QwMfd.buttons({ 6: null, 8: 'confirm' })[6] === null").AsBoolean());
    }

    [Fact]
    public void Shields_puts_each_face_on_its_own_side_and_draws_what_was_pressed()
    {
        var panel = On("shields");
        panel.Do("__fetch.routes['/api/game/press'] = { sent: true, key: 'RCtrl + F2' };");

        Assert.Equal("FRONT,LEFT,REAR", panel.Text("[20,19,18].map(n => face[n].text.textContent).join(',')"));
        Assert.Equal("TOP,RIGHT,BOTTOM,BALANCE", panel.Text("[6,7,8,9].map(n => face[n].text.textContent).join(',')"));

        panel.Press(20).Press(20).Press(7);
        Assert.Equal("2,1,right", panel.Text("[shieldFaces.front, shieldFaces.right, shieldFaces.last].join(',')"));
        Assert.Contains("AS PRESSED", panel.Text("byId('instrument').textContent"));

        panel.Press(9);
        Assert.Equal("0,0,", panel.Text("[shieldFaces.front, shieldFaces.right, shieldFaces.last ?? ''].join(',')"));
    }

    [Fact]
    public void A_face_counts_three_steps_at_most_and_a_press_not_sent_counts_nothing()
    {
        var e = Core();
        e.Execute("""
            var f = QwMfd.shieldFaces();
            for (let i = 0; i < 5; i++) f = QwMfd.shieldStep(f, 'spaceship_defensive/v_shield_raise_level_up');
            var same = QwMfd.shieldStep(f, 'spaceship_movement/v_toggle_landing_system') === f;
            """);
        Assert.Equal(3, e.Evaluate("f.top").AsNumber());
        Assert.True(e.Evaluate("same").AsBoolean());

        var panel = On("shields");
        panel.Do("__fetch.routes['/api/game/press'] = { sent: false, why: 'Star Citizen is not in front' };").Press(20);
        Assert.Equal("0", panel.Text("String(shieldFaces.front)"));
    }
}
