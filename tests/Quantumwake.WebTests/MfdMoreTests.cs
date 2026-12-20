using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// 1.2.141: POWER names its guns, FLIGHT shows the flight modes it has no
/// button for, BODY carries radiation and turns up when the pilot is down,
/// and Follow the action keeps a record of what it did for MFD setup.
/// </summary>
public class MfdMoreTests
{
    private static Engine Core()
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        engine.Execute("""
            var tel = (values, more) => Object.assign({ enabled: true, link: 'streaming', values }, more || {});
            var t0 = 1000000;
            """);
        return engine;
    }

    private static string? Eval(Engine e, string script) => e.Evaluate(script) is var v && v.IsNull() ? null : v.AsString();

    [Fact]
    public void Power_lists_each_gun_by_the_name_the_server_gave_its_class()
    {
        var e = Core();
        e.Execute("""
            var m = QwMfd.instrument('power', tel({
              'vehicle.state.class_name': 'MISC_Hull_B', 'vehicle.state.power.weapons': true,
              'weapons.preset_index': 1,
              'weapons.weapons[0].name': 'AMRS_LaserCannon_S3_961684292600', 'weapons.weapons[0].is_powered': true,
              'weapons.weapons[0].ready_to_fire': true, 'weapons.weapons[0].contained_in_preset': true,
              'weapons.weapons[1].name': 'AMRS_LaserCannon_S3_961684292601', 'weapons.weapons[1].is_powered': true,
              'weapons.weapons[1].contained_in_preset': true,
              'weapons.weapons[2].name': 'KLWE_LaserRepeater_S2_900000009' },
              { gunNames: { AMRS_LaserCannon_S3: 'Omnisky IX Cannon' } }));
            """);

        // Out first: the row scrolls on a small opening, and a dead gun is the news.
        Assert.Equal("S2 KLWE LaserRepeater S2 off out|S3 Omnisky IX Cannon powered in|S3 Omnisky IX Cannon ready in",
            Eval(e, "m.weapons.map(w => [w.size, w.name, w.state, w.inPreset ? 'in' : 'out'].join(' ')).join('|')"));
        Assert.Equal(1, e.Evaluate("m.preset").AsNumber());
        // The ship picture's count is unchanged by the row.
        Assert.Equal("3|1", Eval(e, "[m.ship.guns, m.ship.ready].join('|')"));
    }

    [Fact]
    public void Without_guns_there_is_no_row_and_no_preset()
    {
        var e = Core();
        e.Execute("var m = QwMfd.instrument('power', tel({ 'vehicle.state.class_name': 'MISC_Hull_B' }));");
        Assert.Equal(0, e.Evaluate("m.weapons.length").AsNumber());
        Assert.True(e.Evaluate("m.preset === null").AsBoolean());
        // proto3 leaves a zero out: guns with no preset index are on preset 0.
        e.Execute("var g = QwMfd.instrument('power', tel({ 'vehicle.state.class_name': 'X', 'weapons.weapons[0].name': 'A_B_S1_1' }));");
        Assert.Equal(0, e.Evaluate("g.preset").AsNumber());
    }

    [Fact]
    public void Flight_shows_decoupled_and_cruise_only_when_the_ship_sends_them()
    {
        var e = Core();
        e.Execute("""
            var ship = extra => tel(Object.assign({ 'vehicle.state.class_name': 'MISC_Hull_B' }, extra));
            var set = 'vehicle.state.flight.settings.';
            """);

        // No settings at all: nothing is said, rather than DECOUPLED from silence.
        Assert.Equal("", Eval(e, "QwMfd.instrument('fly', ship({})).modes.join()"));
        Assert.Equal("", Eval(e, "QwMfd.instrument('fly', ship({ [set + 'ifcs_coupled.enabled']: true, [set + 'ifcs_coupled.active']: true })).modes.join()"));
        Assert.Equal("DECOUPLED", Eval(e, "QwMfd.instrument('fly', ship({ [set + 'ifcs_coupled.enabled']: true })).modes.join()"));
        Assert.Equal("DECOUPLED,CRUISE", Eval(e, "QwMfd.instrument('fly', ship({ [set + 'ifcs_coupled.enabled']: true, [set + 'ifcs_cruise_mode.active']: true })).modes.join()"));
    }

    [Fact]
    public void Body_carries_radiation_as_sent_and_none_when_the_rate_is_left_out()
    {
        var e = Core();
        e.Execute("var foot = extra => tel(Object.assign({ 'actor.state.locomotion': 'ON_FOOT' }, extra));");

        // The environment in the frame and no rate: proto3's zero.
        Assert.Equal(0, e.Evaluate("QwMfd.instrument('fly', foot({ 'actor.environment.external_temperature': 21 })).radiation").AsNumber());
        // No environment at all: nothing to say.
        Assert.True(e.Evaluate("QwMfd.instrument('fly', foot({})).radiation === null").AsBoolean());
        e.Execute("var hot = QwMfd.instrument('fly', foot({ 'actor.environment.external_temperature': 30, 'actor.environment.ambient_radiation_rate': 0.4567 }));");
        Assert.Equal(0.46, e.Evaluate("hot.radiation").AsNumber());
        Assert.Contains("RADIATION", Eval(e, "hot.warnings.join()"));
    }

    [Fact]
    public void Down_in_the_seat_flight_becomes_body_and_the_frame_turns_to_it_at_once()
    {
        var e = Core();
        e.Execute("""
            var seatedDown = tel({ 'actor.state.locomotion': 'SEATED', 'vehicle.state.class_name': 'MISC_Hull_B',
              'actor.vitals.health.current': 20, 'actor.vitals.health.max': 100 }, { downedAt: '2026-12-12T20:00:00Z' });
            """);

        Assert.Equal("downed", Eval(e, "QwMfd.followWant(null, t0, seatedDown)"));
        Assert.True(e.Evaluate("QwMfd.flyIsBody(seatedDown)").AsBoolean());
        Assert.Equal("body", Eval(e, "QwMfd.instrument('fly', seatedDown).kind"));
        Assert.Equal("DOWNED", Eval(e, "QwMfd.instrument('fly', seatedDown).warnings[0]"));
        // Down is danger: the fight's tick, no wait, even straight after a page was given back.
        Assert.Equal("fly", Eval(e, """
            QwMfd.followStep({ ...QwMfd.followIdle(), movedAt: t0 - 1000 },
              { want: 'downed', screen: 'task', now: t0, lastPress: t0 - 60000, switches: ['fight'] }).go
            """));
        // Without the tick it lights the button like any other reason.
        Assert.Equal("fly", Eval(e, """
            QwMfd.followStep(null, { want: 'downed', screen: 'task', now: t0, lastPress: t0 - 60000, switches: [] }).cue
            """));
        // A stale frame says nothing, downed or not.
        Assert.Null(Eval(e, "QwMfd.followWant(null, t0, { enabled: true, link: 'stale', values: {}, downedAt: 'x' })"));
    }

    [Fact]
    public void Each_step_reports_a_switch_a_return_a_cue_and_a_no_once()
    {
        var e = Core();
        e.Execute("""
            var opts = (want, screen, now, switches) => ({ want, screen, now, lastPress: t0 - 60000, home: 'task', switches: switches || ['fight'] });
            var lock = { available: true, enabled: true, status: { combat: { target: { name: 'X' }, callouts: [] } } };
            var m0 = QwMfd.followIdle();
            var r1 = QwMfd.followStep(m0, opts('target', 'task', t0));
            var ev1 = QwMfd.followEvents(m0, r1, { want: 'target' });
            // The pilot presses away to MAP while the lock lasts.
            var r2 = QwMfd.followStep(r1.memory, opts('target', 'map', t0 + 3000));
            var ev2 = QwMfd.followEvents(r1.memory, r2, { want: 'target' });
            // Landing unticked: a cue, counted when it starts and not after.
            var r3 = QwMfd.followStep(r2.memory, opts('fly', 'map', t0 + 60000));
            var ev3 = QwMfd.followEvents(r2.memory, r3, { want: 'fly', cueBefore: null });
            var ev4 = QwMfd.followEvents(r3.memory, QwMfd.followStep(r3.memory, opts('fly', 'map', t0 + 61000)), { want: 'fly', cueBefore: 'fly' });
            var show = list => list.map(x => [x.kind, x.reason, x.page].join(' ')).join('|');
            """);

        Assert.Equal("switch fight target", Eval(e, "show(ev1)"));
        Assert.Equal("declined fight target", Eval(e, "show(ev2)"));
        Assert.Equal("cue landing fly", Eval(e, "show(ev3)"));
        Assert.Equal("", Eval(e, "show(ev4)"));

        // The fight over, the frame gives the page back: a return, under the fight.
        e.Execute("""
            var on = QwMfd.followStep(m0, opts('target', 'task', t0));
            var held = QwMfd.followStep(on.memory, { ...opts('target', 'target', t0 + 1000), locked: true });
            var gone = QwMfd.followStep(held.memory, opts(null, 'target', t0 + 2000));
            var away = QwMfd.followStep(gone.memory, opts(null, 'target', t0 + 2000 + QwMfd.TARGET_GONE));
            var evBack = QwMfd.followEvents(gone.memory, away, {});
            """);
        Assert.Equal("back fight task", Eval(e, "show(evBack)"));
    }

    [Fact]
    public void Setup_says_what_the_frame_did_and_nothing_without_a_record()
    {
        var e = Core();
        Assert.Null(Eval(e, "QwMfd.followRecordText({ days: 7, evenings: 0, switches: 0, quickNo: 0, reasons: [] })"));
        Assert.Null(Eval(e, "QwMfd.followRecordText(null)"));
        Assert.Equal("Last 7 days, 2 evenings flown · the frame turned the page 3 times (fight 2, landing 1) · 1 you pressed away from within 10 s · a button was lit 4 times instead.",
            Eval(e, """
                QwMfd.followRecordText({ days: 7, evenings: 2, switches: 3, quickNo: 1, reasons: [
                  { reason: 'fight', switches: 2, backs: 2, cues: 0, declined: 1, quickNo: 1 },
                  { reason: 'landing', switches: 1, backs: 1, cues: 3, declined: 0, quickNo: 0 },
                  { reason: 'foot', switches: 0, backs: 0, cues: 1, declined: 0, quickNo: 0 }] })
                """));
        Assert.Equal("Last 7 days, 1 evening flown · the frame never turned the page · a button was lit once instead.",
            Eval(e, "QwMfd.followRecordText({ days: 7, evenings: 1, switches: 0, quickNo: 0, reasons: [{ reason: 'foot', switches: 0, backs: 0, cues: 1, declined: 0, quickNo: 0 }] })"));
    }

    [Fact]
    public void Power_leaves_the_guns_to_weapons_and_the_frame_posts_its_switches()
    {
        var panel = new Panel();
        panel.Do("""
            navigate('power');
            extra = { ...extra, telemetry: { enabled: true, link: 'streaming', lit: {}, figures: {},
              gunNames: { AMRS_LaserCannon_S3: 'Omnisky IX Cannon' }, values: {
              'vehicle.state.class_name': 'MISC_Hull_B', 'vehicle.state.power.weapons': true,
              'weapons.weapons[0].name': 'AMRS_LaserCannon_S3_961684292600', 'weapons.weapons[0].is_powered': true,
              'weapons.weapons[0].contained_in_preset': true } } };
            render();
            """);
        // 1.3 lists the guns on WEAPONS, so POWER keeps its picture and lamps only.
        var power = panel.Text("byId('instrument').textContent");
        Assert.DoesNotContain("Omnisky IX Cannon", power);
        Assert.Contains("WPN", power);

        panel.Do("""
            follow = panelId;
            navigate('task');
            lastPress = Date.now() - 60000;
            followTheAction(Date.now(), { screenHealth: 'live',
              live: { available: true, enabled: true, status: { combat: { target: { name: 'Vanduul Blade', stance: 'hostile', rangeKm: 4.24, candidates: [{ name: 'Blade', chance: 0.62 }] }, callouts: [] } } },
              telemetry: { enabled: true, link: 'streaming', values: { 'vehicle.state.class_name': 'X' } } });
            """);
        Assert.Equal("target", panel.Eval("screen"));
        var posted = panel.Text("__fetch.calls.filter(c => c.url === '/api/mfd/follow-log').map(c => c.body).join('|')");
        Assert.Contains("\"kind\":\"switch\"", posted);
        Assert.Contains("\"reason\":\"fight\"", posted);
        // What the reader said the target was goes with the switch (1.4.34).
        Assert.Contains("\"read\":\"name \\\"Vanduul Blade\\\" · hostile · 4.2 km · likely Blade 62%\"", posted);
        Assert.Equal("no name · unknown", panel.Text("targetRead({ stance: 'unknown' })"));
        Assert.Equal("no target in the reading", panel.Text("targetRead(null)"));
    }

    [Fact]
    public void Setup_has_a_line_for_the_record_beside_the_ticks()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-setup.html"));
        Assert.Contains("id=\"follow-record\"", html);
        var js = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-setup.js"));
        Assert.Contains("/api/mfd/follow-log", js);
    }
}
