using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// BODY (1.2.122): the pilot rather than the ship on the MFD - the overlay's
/// You card on the glass - and the frame that follows the action turning to
/// it when the pilot stands up. Since 1.2.124 it is what FLIGHT shows out of
/// the seat rather than a page of its own: "when not flying the flying should
/// become body" (Nicolas, 2026-12-04). "If we are in telemetry on the Live, we should
/// also switch to on foot stats" (Nicolas, 2026-12-04).
/// </summary>
public class MfdBodyTests
{
    private static Engine Engine()
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        engine.Execute("""
            var tel = (values) => ({ enabled: true, link: 'streaming', values });
            var foot = (extra) => tel(Object.assign({ 'actor.state.locomotion': 'ON_FOOT' }, extra || {}));
            var seated = (extra) => tel(Object.assign({ 'actor.state.locomotion': 'SEATED', 'vehicle.state.class_name': 'ANVL_Hornet_F7C_Mk2' }, extra || {}));
            var t0 = 1000000;
            var memory = QwMfd.followIdle();
            // On foot turns the page only when ticked (1.2.123).
            var switches = ['fight', 'foot'];
            var step = (want, screen, now, lastPress) => {
              const r = QwMfd.followStep(memory, { want, screen, now, lastPress: lastPress ?? t0 - 60000, previous: null, home: 'task', switches });
              memory = r.memory;
              return r.go;
            };
            """);
        return engine;
    }

    private static string? Eval(Engine e, string script) => e.Evaluate(script) is var v && v.IsNull() ? null : v.AsString();

    [Fact]
    public void On_foot_or_in_eva_the_frame_wants_body_and_in_the_seat_it_does_not()
    {
        var e = Engine();

        Assert.Equal("body", Eval(e, "QwMfd.followWant(null, t0, foot())"));
        Assert.Equal("body", Eval(e, "QwMfd.followWant(null, t0, tel({ 'actor.state.locomotion': 'EVA' }))"));
        Assert.Null(Eval(e, "QwMfd.followWant(null, t0, seated())"));
        // No locomotion in the frame is not "on foot": nothing is guessed.
        Assert.Null(Eval(e, "QwMfd.followWant(null, t0, tel({}))"));
        // Telemetry off says nothing either.
        Assert.Null(Eval(e, "QwMfd.followWant(null, t0, { enabled: false, values: { 'actor.state.locomotion': 'ON_FOOT' } })"));
        // A fight read off the screen still comes first.
        Assert.Equal("target", Eval(e, "QwMfd.followWant({ available: true, enabled: true, status: { combat: { target: { name: 'X' }, callouts: [] } } }, t0, foot())"));
    }

    [Fact]
    public void Standing_up_turns_to_body_and_sitting_down_goes_straight_back()
    {
        var e = Engine();

        // Five seconds out of the seat first: a step to the hold is not a walk.
        Assert.Null(Eval(e, "step('body', 'nav', t0)"));
        Assert.Equal("fly", Eval(e, "step('body', 'nav', t0 + 5000)"));
        Assert.Null(Eval(e, "step('body', 'fly', t0 + 6000)"));
        // Seated again: back to the pilot's page at once, not twenty seconds later.
        Assert.Equal("nav", Eval(e, "step(null, 'fly', t0 + 7000)"));
        // Already on FLIGHT, standing up moves nothing: the page changes face.
        e.Execute("memory = QwMfd.followIdle();");
        Assert.Null(Eval(e, "step('body', 'fly', t0 + 100000)"));
        Assert.Null(Eval(e, "step('body', 'fly', t0 + 110000)"));
        Assert.Null(Eval(e, "step(null, 'fly', t0 + 120000)"));
    }

    [Fact]
    public void A_pilot_who_leaves_body_keeps_their_page_until_they_next_stand_up()
    {
        var e = Engine();

        Eval(e, "step('body', 'nav', t0 - 5000)");
        Assert.Equal("fly", Eval(e, "step('body', 'nav', t0)"));
        Assert.Null(Eval(e, "step('body', 'fly', t0 + 1000)"));
        // Pressed over to the map, still on foot: the walk can be long, and
        // the frame is not taken back five seconds after every press.
        Assert.Null(Eval(e, "step('body', 'map', t0 + 2000, t0 + 1500)"));
        Assert.Null(Eval(e, "step('body', 'map', t0 + 60000)"));
        Assert.Null(Eval(e, "step('body', 'map', t0 + 600000)"));
        // Sat down and stood up again: a new walk, so BODY again.
        Assert.Null(Eval(e, "step(null, 'map', t0 + 610000)"));
        Eval(e, "step('body', 'map', t0 + 620000)");
        Assert.Equal("fly", Eval(e, "step('body', 'map', t0 + 625000)"));
    }

    [Fact]
    public void The_rings_turn_where_the_strip_starts_talking_and_no_air_is_said()
    {
        var e = Engine();
        e.Execute("""
            var m = QwMfd.instrument('fly', foot({
              'actor.state.crew_role': 'PILOT',
              'actor.vitals.health.current': 100, 'actor.vitals.health.max': 100,
              'actor.vitals.oxygen.current': 0.35, 'actor.vitals.oxygen.max': 1,
              'actor.vitals.hunger.current': 25, 'actor.vitals.hunger.max': 100,
              'actor.vitals.thirst.current': 10, 'actor.vitals.thirst.max': 100,
              'actor.vitals.heart_rate': 131.6, 'actor.vitals.body_temperature.current': 35.04,
              'actor.environment.external_temperature': -45, 'actor.environment.breathable_atmosphere': false }));
            """);

        Assert.Equal("body", Eval(e, "m.kind"));
        Assert.Equal("ON FOOT · PILOT", Eval(e, "m.status"));
        Assert.Equal("ok,warn,warn,danger", Eval(e, "m.rings.map(r => r.level).join()"));
        Assert.Equal("100%,35%,25%,10%", Eval(e, "m.rings.map(r => r.text).join()"));
        Assert.Equal("WATER LOW|NO AIR", Eval(e, "m.warnings.join('|')"));
        Assert.Equal(132, e.Evaluate("m.heart").AsNumber());
        Assert.Equal("35.0", Eval(e, "m.temperature"));
        Assert.Equal(-45, e.Evaluate("m.outside").AsNumber());
        // The loading placeholder is not a temperature.
        Assert.True(e.Evaluate("QwMfd.instrument('fly', foot({ 'actor.environment.external_temperature': -273.15 })).outside === null").AsBoolean());
        Assert.Contains("Settings", Eval(e, "QwMfd.instrument('fly', { enabled: false }).message"));
        // In the seat FLIGHT is the ship again.
        Assert.Equal("flight", Eval(e, "QwMfd.instrument('fly', seated({ 'vehicle.state.flight.state.gear': 'DEPLOYED' })).kind"));
    }

    [Fact]
    public void Flight_turns_into_body_out_of_the_seat_with_its_button_and_switches()
    {
        var panel = new Panel();
        panel.Do("""
            extra = { ...extra, telemetry: { enabled: true, link: 'streaming', values: {
              'actor.state.locomotion': 'ON_FOOT', 'actor.vitals.health.current': 90, 'actor.vitals.health.max': 100,
              'actor.vitals.oxygen.current': 1, 'actor.vitals.oxygen.max': 1, 'actor.vitals.heart_rate': 72,
              'actor.environment.breathable_atmosphere': true } } };
            navigate('fly');
            render();
            """);
        Assert.Equal("Body", panel.Title.Split(" · ")[0]);
        // The FLIGHT button says BODY, and the ship's switches around it are blank.
        Assert.Contains("BODY", panel.Text("osbs.map(n => face[n].text.textContent).join('|')"));
        Assert.DoesNotContain("GEAR", panel.Text("osbs.map(n => face[n].text.textContent).join('|')"));
        Assert.DoesNotContain("FLIGHT", panel.Text("osbs.map(n => face[n].text.textContent).join('|')"));
        // Blank switches are not called the game's, nor framed as keyless.
        panel.Do("gameOwned = new Map(osbs.map(n => [n, { label: 'Landing gear' }])); noKey = new Set(['spaceship_movement/v_toggle_landing_system']); drawLabels(extra.telemetry); lastInstrument = ''; render();");
        Assert.Equal(0, (double)panel.Eval("osbs.filter(n => face[n].button.classList.contains('game-owned') || face[n].button.classList.contains('no-key')).length")!);
        Assert.DoesNotContain("Star Citizen", panel.Text("__dom.node('#instrument').textContent"));

        var text = panel.Text("__dom.node('#instrument').textContent");
        Assert.Contains("ON FOOT", text);
        Assert.Contains("HEALTH", text);
        Assert.Contains("90%", text);
        Assert.Contains("72", text);
        Assert.Contains("BREATHABLE", text);
        Assert.Equal("body", panel.Text("__dom.node('#instrument').className"));

        // Back in the seat: FLIGHT, its button and its switches again.
        panel.Do("""
            extra = { ...extra, telemetry: { enabled: true, link: 'streaming', values: {
              'actor.state.locomotion': 'SEATED', 'vehicle.state.class_name': 'ANVL_Hornet_F7C_Mk2',
              'vehicle.state.flight.state.gear': 'DEPLOYED' } } };
            render();
            """);
        Assert.Equal("Flight systems", panel.Title.Split(" · ")[0]);
        Assert.Contains("FLIGHT", panel.Text("osbs.map(n => face[n].text.textContent).join('|')"));
        Assert.Contains("GEAR", panel.Text("osbs.map(n => face[n].text.textContent).join('|')"));
        Assert.Equal("flight", panel.Text("__dom.node('#instrument').className"));
    }
}
