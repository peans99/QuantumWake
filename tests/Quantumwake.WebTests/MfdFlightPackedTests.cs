using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// FLIGHT packed (1.4.16): the page a pilot leaves up beside Target. The ship
/// in its shield faces with its readings round it, a view that follows a real
/// fight rather than a selected mode and is held so it does not flicker, and
/// the lit lamps popping at its foot. None of the 5.0 fields has been seen in
/// a real stream; these hold the page to the protos' own words.
/// </summary>
public class MfdFlightPackedTests
{
    private static Engine Core()
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        engine.Execute("""
            var MAX = 3.4028234663852886e38;
            var ship = (extra, cls) => ({ enabled: true, link: 'streaming', values: Object.assign({
              'vehicle.state.class_name': cls || 'ANVL_Hornet_F7C_Mk2', 'vehicle.state.power.shield_generators': true,
              'vehicle.state.shields.level': 1, 'vehicle.state.health': 1,
              'vehicle.state.flight.instruments.radar_altitude': MAX, 'vehicle.state.flight.instruments.speed': 200 }, extra || {}) });
            var mem = null;
            var step = (t, at, locked) => (mem = QwMfd.flightStep(mem, { telemetry: t, locked: !!locked, now: at })).view;
            """);
        return engine;
    }

    private static string? Eval(Engine e, string script) => e.Evaluate(script) is var v && v.IsNull() ? null : v.AsString();

    [Fact]
    public void A_real_fight_is_evidence_and_a_selected_mode_is_not()
    {
        var e = Core();
        Assert.Equal("cruise", Eval(e, "step(ship({}), 0)"));
        // Gunnery or missile mode with nothing locked and nothing hitting is flying around.
        Assert.Equal("cruise", Eval(e, "step(ship({ 'actor.state.operator_mode': 'COMBAT' }), 1000)"));
        Assert.Equal("cruise", Eval(e, "step(ship({ 'actor.state.operator_mode': 'MISSILE', 'vehicle.state.master_mode.mode': 'SCM' }), 2000)"));
        // A lock read off the screen: at once.
        Assert.Equal("fight", Eval(e, "step(ship({}), 3000, true)"));
        Assert.Equal("lock", Eval(e, "mem.why"));

        foreach (var (lamp, why) in new[] { ("misl", "missile"), ("hit", "hit") })
        {
            e.Execute("mem = null;");
            Assert.Equal("fight", Eval(e, $"step(ship({{ 'vehicle.state.annunciators.{lamp}': 'MINOR_ON' }}), 0)"));
            Assert.Equal(why, Eval(e, "mem.why"));
        }
        // A nominal or dark lamp is not a hit.
        e.Execute("mem = null;");
        Assert.Equal("cruise", Eval(e, "step(ship({ 'vehicle.state.annunciators.hit': 'NOMINAL', 'vehicle.state.annunciators.misl': 'OFF' }), 0)"));
    }

    [Fact]
    public void Shields_or_hull_falling_is_a_fight_and_shields_switched_off_are_not()
    {
        var e = Core();
        Assert.Equal("cruise", Eval(e, "step(ship({ 'vehicle.state.shields.level': 0.9 }), 0)"));
        // Two points down, then recharging: not a fight.
        Assert.Equal("cruise", Eval(e, "step(ship({ 'vehicle.state.shields.level': 0.88 }), 100)"));
        Assert.Equal("cruise", Eval(e, "step(ship({ 'vehicle.state.shields.level': 0.95 }), 200)"));
        // A slow drain is caught against the recent best, not frame against frame.
        Assert.Equal("cruise", Eval(e, "step(ship({ 'vehicle.state.shields.level': 0.935 }), 300)"));
        Assert.Equal("fight", Eval(e, "step(ship({ 'vehicle.state.shields.level': 0.915 }), 400)"));
        Assert.Equal("shields", Eval(e, "mem.why"));

        e.Execute("mem = null;");
        Eval(e, "step(ship({ 'vehicle.state.shields.level': 0.9 }), 0)");
        // Generators off: the level goes to nothing without a shot fired.
        Assert.Equal("cruise", Eval(e, "step(ship({ 'vehicle.state.shields.level': 0.1, 'vehicle.state.power.shield_generators': false }), 100)"));

        e.Execute("mem = null;");
        Eval(e, "step(ship({ 'vehicle.state.health': 0.8 }), 0)");
        Assert.Equal("fight", Eval(e, "step(ship({ 'vehicle.state.health': 0.79 }), 100)"));
        Assert.Equal("hull", Eval(e, "mem.why"));
    }

    [Fact]
    public void The_fight_holds_through_a_quiet_spell_and_another_ship_starts_afresh()
    {
        var e = Core();
        Assert.Equal("fight", Eval(e, "step(ship({}), 0, true)"));
        // A lock lost in a turn is not the end of the fight.
        Assert.Equal("fight", Eval(e, "step(ship({}), 5000)"));
        Assert.Equal("fight", Eval(e, "step(ship({}), 6000, true)"));
        Assert.Equal("fight", Eval(e, $"step(ship({{}}), 6000 + {e.Evaluate("QwMfd.FIGHT_QUIET").AsNumber()} - 1)"));
        Assert.Equal("cruise", Eval(e, $"step(ship({{}}), 6000 + {e.Evaluate("QwMfd.FIGHT_QUIET").AsNumber()})"));
        Assert.Null(Eval(e, "mem.why"));

        Assert.Equal("fight", Eval(e, "step(ship({ 'vehicle.state.annunciators.hit': 'MAJOR_ON' }), 100000)"));
        // Into another ship: its shields and its quiet are its own.
        Assert.Equal("cruise", Eval(e, "step(ship({ 'vehicle.state.shields.level': 0.2 }, 'RSI_Aurora_MR'), 101000)"));
    }

    [Fact]
    public void The_approach_outranks_a_fight_and_is_held_over_a_hover()
    {
        var e = Core();
        const string approach = "{ 'vehicle.state.flight.instruments.radar_altitude': 60, 'vehicle.state.flight.instruments.vertical_speed_indicator': -3, 'vehicle.state.annunciators.hit': 'MAJOR_ON' }";
        Assert.Equal("landing", Eval(e, $"step(ship({approach}), 0)"));
        // Climbing a metre a second over the pad no longer wants it; the view stays a moment.
        const string hover = "{ 'vehicle.state.flight.instruments.radar_altitude': 60, 'vehicle.state.flight.instruments.vertical_speed_indicator': 1 }";
        Assert.Equal("landing", Eval(e, $"step(ship({hover}), 2000)"));
        Assert.Equal("fight", Eval(e, $"step(ship({hover}), {e.Evaluate("QwMfd.LANDING_HOLD").AsNumber()})"));
        // Without a memory the model still knows an approach.
        Assert.Equal("landing", Eval(e, $"QwMfd.instrument('fly', ship({approach})).view"));
        Assert.Equal("cruise", Eval(e, "QwMfd.instrument('fly', ship({})).view"));
    }

    [Fact]
    public void Lit_lamps_are_named_worst_first_and_a_lamp_not_sent_is_neither_lit_nor_off()
    {
        var e = Core();
        var order = Eval(e, """
            QwMfd.flightAlerts({ 'vehicle.state.annunciators.radr': 'MINOR_ON', 'vehicle.state.annunciators.cool': 'MAJOR_ON',
              'vehicle.state.annunciators.prox': 'MINOR_FLASHING', 'vehicle.state.annunciators.misl': 'MAJOR_FLASHING',
              'vehicle.state.annunciators.pwr': 'NOMINAL', 'vehicle.state.annunciators.wpn': 'OFF' })
              .lit.map(a => a.name + ':' + a.level + (a.flash ? '!' : '')).join(' ')
            """);
        Assert.Equal("MISSILE:warning! COOLING:warning PROXIMITY:caution! RADAR:caution", order);
        Assert.Equal(6, e.Evaluate("QwMfd.flightAlerts({ 'vehicle.state.annunciators.radr': 'MINOR_ON', 'vehicle.state.annunciators.cool': 'MAJOR_ON', 'vehicle.state.annunciators.prox': 'MINOR_FLASHING', 'vehicle.state.annunciators.misl': 'MAJOR_FLASHING', 'vehicle.state.annunciators.pwr': 'NOMINAL', 'vehicle.state.annunciators.wpn': 'OFF' }).sent").AsNumber());
        Assert.Equal(0, e.Evaluate("QwMfd.flightAlerts({}).sent").AsNumber());
        Assert.Equal(0, e.Evaluate("QwMfd.flightAlerts({ 'vehicle.state.annunciators.thr': 'UNSPECIFIED' }).sent").AsNumber());
    }

    [Fact]
    public void The_model_carries_only_what_was_sent_and_the_shields_pages_own_faces()
    {
        var e = Core();
        // Open space: no height, the drive in its place.
        Assert.True(e.Evaluate("QwMfd.instrument('fly', ship({})).height === null").AsBoolean());
        Assert.Equal("READY", Eval(e, "QwMfd.instrument('fly', ship({ 'vehicle.state.quantum_travel.state': 'IDLE' })).drive.word"));
        Assert.True(e.Evaluate("QwMfd.instrument('fly', ship({})).drive === null").AsBoolean());
        // Near a planet: radar first, then sea level, and the climb with it.
        Assert.Equal("140|true|2.5", Eval(e, "(m => [m.height.metres, m.height.radar, m.climb].join('|'))(QwMfd.instrument('fly', ship({ 'vehicle.state.flight.instruments.radar_altitude': 140, 'vehicle.state.flight.instruments.altitude': 900, 'vehicle.state.flight.instruments.vertical_speed_indicator': 2.5 })))"));
        Assert.Equal("4200|false", Eval(e, "(m => [m.height.metres, m.height.radar].join('|'))(QwMfd.instrument('fly', ship({ 'vehicle.state.flight.instruments.altitude': 4200 })))"));
        // Heading only when the frame carried one.
        Assert.True(e.Evaluate("QwMfd.instrument('fly', ship({})).heading === null").AsBoolean());
        Assert.Equal(284, e.Evaluate("QwMfd.instrument('fly', ship({ 'vehicle.state.flight.instruments.heading': 284.4 })).heading").AsNumber());
        // A level not sent is no bar: a ship without quantum fuel has none.
        Assert.True(e.Evaluate("QwMfd.instrument('fly', ship({})).quantumFuel === null").AsBoolean());
        Assert.Equal("88%", Eval(e, "QwMfd.instrument('fly', ship({ 'vehicle.state.flight.instruments.quantum_fuel': 0.88 })).quantumFuel.text"));
        // The faces are SHIELDS' own model, so the two pages cannot disagree.
        const string faces = "{ 'vehicle.state.shields.faces[0]': 0.62, 'vehicle.state.shields.faces[1]': 1, 'vehicle.state.shields.faces[2]': 1, 'vehicle.state.shields.faces[3]': 0.38 }";
        Assert.Equal(Eval(e, $"JSON.stringify(QwMfd.instrument('shields', ship({faces})))"), Eval(e, $"JSON.stringify(QwMfd.instrument('fly', ship({faces})).shields)"));
        // PROXIMITY is a lamp at the foot now, not a chip as well.
        Assert.DoesNotContain("PROXIMITY", Eval(e, "QwMfd.instrument('fly', ship({ 'vehicle.state.annunciators.prox': 'MAJOR_ON' })).warnings.join()"));
        Assert.Equal("PROXIMITY", Eval(e, "QwMfd.instrument('fly', ship({ 'vehicle.state.annunciators.prox': 'MAJOR_ON' })).alerts.lit[0].name"));
        Assert.Contains("PROXIMITY", Eval(e, "QwMfd.liveLine('fly', ship({ 'vehicle.state.annunciators.prox': 'MAJOR_ON' }))"));
    }

    private static Panel Flying(string values) => FlyingPanel(new Panel(), values);
    private static Panel FlyingPanel(Panel panel, string values)
    {
        panel.Do($$"""
            extra = { ...extra, telemetry: { enabled: true, link: 'streaming', lit: {}, figures: {}, values: Object.assign({
              'vehicle.state.class_name': 'ANVL_Hornet_F7C_Mk2', 'vehicle.state.power.shield_generators': true,
              'vehicle.state.flight.instruments.radar_altitude': 3.4028234663852886e38, 'vehicle.state.flight.instruments.speed': 214 }, {{values}}) } };
            navigate('fly');
            render();
            """);
        return panel;
    }

    [Fact]
    public void Cruising_in_space_draws_the_ship_in_its_faces_with_the_drive_and_a_quiet_foot()
    {
        var panel = Flying("""
            { 'vehicle.state.shields.level': 0.94, 'vehicle.state.shields.faces[0]': 1, 'vehicle.state.shields.faces[1]': 0.92, 'vehicle.state.shields.faces[2]': 0.4, 'vehicle.state.shields.faces[3]': 0.94,
              'vehicle.state.health': 1, 'vehicle.state.quantum_travel.state': 'IDLE', 'vehicle.state.flight.instruments.quantum_fuel': 0.88,
              'vehicle.state.flight.instruments.hydrogen_fuel': 0.97, 'vehicle.state.flight.instruments.boost.reserves': 1,
              'vehicle.state.annunciators.hit': 'NOMINAL', 'vehicle.state.annunciators.misl': 'NOMINAL' }
            """);
        var text = panel.Text("byId('instrument').textContent");
        Assert.Contains("SPEED214m/s", text);
        Assert.Contains("QUANTUMREADY", text);
        Assert.Contains("SHIELDS94%", text);
        Assert.Contains("L 40", text);
        Assert.Contains("HULL100%", text);
        Assert.Contains("QT FUEL88%", text);
        Assert.DoesNotContain("R-ALT", text);
        Assert.DoesNotContain("FIGHT", text);
        // Two lamps sent and neither lit: quiet, and it says the rest were not sent.
        Assert.Contains("NO CAUTION OR WARNING · 8 NOT SENT", text);
        Assert.Contains("packed cruise", panel.Text("byId('instrument').querySelector('svg').getAttribute('class')"));
        // The weak face is amber on the ring and on its figure.
        Assert.Contains("warn", panel.Text("[...byId('instrument').querySelectorAll('.face-level')].map(n => n.getAttribute('class')).join('|')"));
        Assert.Contains("/api/fleet/outline/ANVL_Hornet_F7C_Mk2", panel.Text("byId('instrument').querySelector('image').getAttribute('href')"));
    }

    [Fact]
    public void Near_a_planet_the_height_and_climb_take_the_drives_place_and_the_quantum_line_returns()
    {
        var panel = Flying("""
            { 'vehicle.state.flight.instruments.radar_altitude': 1400, 'vehicle.state.flight.instruments.vertical_speed_indicator': 3.2,
              'vehicle.state.flight.instruments.heading': 284, 'vehicle.state.quantum_travel.state': 'ALIGNING', 'vehicle.state.quantum_travel.spool_ratio': 0.5 }
            """);
        var text = panel.Text("byId('instrument').textContent");
        Assert.Contains("HDG 284°", text);
        Assert.Contains("R-ALT1.40km", text);
        Assert.Contains("CLIMB+3.2m/s", text);
        // The picture has no room for the drive here, so the line under it says the jump.
        Assert.Contains("QT ALIGNING", text);
        // Not sent: said, not drawn as a zero.
        Assert.Contains("SHIELDSNOT SENT", text);
        Assert.Contains("WARNING LAMPS NOT SENT", text);
    }

    [Fact]
    public void In_space_the_jump_is_said_once_in_the_picture()
    {
        var panel = Flying("""
            { 'vehicle.state.quantum_travel.state': 'TRAVELING', 'vehicle.state.quantum_travel.destination.display_name': 'Hurston',
              'vehicle.state.quantum_travel.eta_seconds': 134 }
            """);
        var text = panel.Text("byId('instrument').textContent");
        Assert.Contains("TRAVELLING→ Hurston", text);
        Assert.Contains("ETA 2:14", text);
        Assert.Equal(0, (double)panel.Eval("byId('instrument').querySelectorAll('.qt').length")!);
        // Near a planet the line is there, which keeps this assertion honest about the stub.
        FlyingPanel(panel, "{ 'vehicle.state.flight.instruments.radar_altitude': 900, 'vehicle.state.quantum_travel.state': 'TRAVELING' }");
        Assert.Equal(1, (double)panel.Eval("byId('instrument').querySelectorAll('.qt').length")!);
    }

    [Fact]
    public void A_fight_draws_the_faces_large_the_guns_ready_and_the_lit_lamps_worst_first()
    {
        var panel = Flying("""
            { 'vehicle.state.shields.level': 0.52, 'vehicle.state.shields.faces[0]': 0.18, 'vehicle.state.shields.faces[1]': 0.92, 'vehicle.state.shields.faces[2]': 0.9, 'vehicle.state.shields.faces[3]': 0.31,
              'vehicle.state.health': 0.64, 'weapons.weapons[0].name': 'GATS_BallisticGatling_S3_967422019700', 'weapons.weapons[0].ready_to_fire': true,
              'weapons.weapons[1].name': 'GATS_BallisticGatling_S3_967422019701',
              'weapons.countermeasures[0].type': 'DECOY', 'weapons.countermeasures[0].amount': 3,
              'vehicle.state.annunciators.hit': 'MAJOR_ON', 'vehicle.state.annunciators.misl': 'MAJOR_FLASHING', 'vehicle.state.annunciators.shld': 'MINOR_ON',
              'vehicle.state.annunciators.prox': 'MINOR_FLASHING', 'vehicle.state.annunciators.thr': 'MINOR_ON', 'vehicle.state.annunciators.pwr': 'NOMINAL' }
            """);
        var text = panel.Text("byId('instrument').textContent");
        Assert.Contains("FIGHT · MISSILE", text);
        Assert.Contains("GUNS RDY1/2", text);
        Assert.Contains("DECOY 3", text);
        Assert.DoesNotContain("QT FUEL", text);
        Assert.Contains("packed fight", panel.Text("byId('instrument').querySelector('svg').getAttribute('class')"));
        Assert.Contains("danger", panel.Text("[...byId('instrument').querySelectorAll('.face-level')].map(n => n.getAttribute('class')).join('|')"));
        // Five lit: three shown, worst first, and a count of the rest.
        var alerts = panel.Text("[...byId('instrument').querySelectorAll('.alert')].map(g => g.getAttribute('class') + ':' + g.textContent).join(' ')");
        Assert.Equal("alert warning flash:MISSILE alert warning:HIT alert caution flash:PROXIMITY alert more caution:+2 MORE", alerts);
        // A flashing lamp has a second frame, so it reads without the blink.
        Assert.Equal(2, (double)panel.Eval("byId('instrument').querySelectorAll('.alert-inner').length")!);
    }

    [Fact]
    public void The_approach_is_still_the_dial_and_tape_with_gear_up_low_and_the_lamps_under_it()
    {
        var panel = Flying("""
            { 'vehicle.state.flight.instruments.radar_altitude': 62, 'vehicle.state.flight.instruments.vertical_speed_indicator': -3.2,
              'vehicle.state.flight.instruments.speed': 18, 'vehicle.state.flight.state.gear': 'RETRACTED', 'vehicle.state.annunciators.prox': 'MINOR_ON' }
            """);
        var text = panel.Text("byId('instrument').textContent");
        Assert.Contains("GEAR UP", text);
        Assert.Contains("R-ALT", text);
        Assert.Contains("62 m", text);
        Assert.Contains("PROXIMITY", text);
        Assert.Contains("landing", panel.Text("byId('instrument').querySelector('svg').getAttribute('class')"));
    }

    [Fact]
    public void On_foot_the_blank_switches_light_nothing()
    {
        var panel = new Panel();
        panel.Do("""
            extra = { ...extra, telemetry: { enabled: true, link: 'streaming', lit: { 'spaceship_movement/v_toggle_landing_system': 'on' }, figures: {}, values: {
              'actor.state.locomotion': 'ON_FOOT', 'vehicle.state.class_name': 'ANVL_Hornet_F7C_Mk2' } } };
            navigate('fly');
            render();
            drawLabels(extra.telemetry);
            """);
        Assert.Equal("body", panel.Text("byId('instrument').className"));
        Assert.Equal(0, (double)panel.Eval("osbs.filter(n => face[n].button.classList.contains('on')).length")!);
    }
}
