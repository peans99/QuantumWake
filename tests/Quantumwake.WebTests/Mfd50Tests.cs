using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// Star Citizen 5.0's readings on the MFD (1.3.44): NAV / SCM / STEALTH and
/// CrimeStat beside FLYING, quantum travel under FLIGHT, the hull over POWER's
/// lamps, and the shield's own level and faces under SHIELDS. Drawn as sent:
/// no 5.0 frame has been recorded yet.
/// </summary>
public class Mfd50Tests
{
    private static Engine Core()
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        engine.Execute("""
            var ship = extra => ({ enabled: true, link: 'streaming', values: Object.assign({ 'vehicle.state.class_name': 'ANVL_Hornet_F7C_Mk2' }, extra) });
            """);
        return engine;
    }

    private static string? Eval(Engine e, string script) => e.Evaluate(script) is var v && v.IsNull() ? null : v.AsString();

    [Fact]
    public void Flight_leads_with_the_master_mode_and_names_a_crimestat()
    {
        var e = Core();
        Assert.Equal("SCM", Eval(e, "QwMfd.instrument('fly', ship({ 'vehicle.state.master_mode.mode': 'SCM' })).modes.join()"));
        Assert.Equal("NAV", Eval(e, "QwMfd.instrument('fly', ship({ 'vehicle.state.master_mode.mode': 'NAVIGATION' })).modes.join()"));
        // 4.10 sends none: nothing is said.
        Assert.Equal("", Eval(e, "QwMfd.instrument('fly', ship({})).modes.join()"));
        Assert.Contains("CS 3", Eval(e, "QwMfd.instrument('fly', ship({ 'actor.state.crime_stat': 3 })).warnings.join()"));
        Assert.DoesNotContain("CS", Eval(e, "QwMfd.instrument('fly', ship({})).warnings.join()"));
    }

    [Fact]
    public void Quantum_travel_shows_only_while_it_is_happening()
    {
        var e = Core();
        e.Execute("""
            var q = QwMfd.instrument('fly', ship({ 'vehicle.state.quantum_travel.state': 'TRAVELING',
              'vehicle.state.quantum_travel.spool_ratio': 1, 'vehicle.state.quantum_travel.calibration_ratio': 0.456,
              'vehicle.state.quantum_travel.destination.display_name': 'Crusader',
              'vehicle.state.quantum_travel.eta_seconds': 125.4, 'vehicle.state.quantum_travel.remaining_distance_m': 2104000000 })).quantum;
            """);
        Assert.Equal("QT TRAVELLING|100|46|Crusader|2:05|2.10 Gm",
            Eval(e, "[q.state, q.spool, q.calibration, q.destination, q.eta, q.distance].join('|')"));
        Assert.True(e.Evaluate("QwMfd.instrument('fly', ship({ 'vehicle.state.quantum_travel.state': 'IDLE' })).quantum === null").AsBoolean());
        Assert.True(e.Evaluate("QwMfd.instrument('fly', ship({})).quantum === null").AsBoolean());
    }

    [Fact]
    public void Power_carries_the_hull_as_a_share_or_as_sent()
    {
        var e = Core();
        Assert.Equal("74%|ok", Eval(e, "(h => h.text + '|' + h.level)(QwMfd.instrument('power', ship({ 'vehicle.state.health': 0.74 })).hull)"));
        Assert.Equal("40%|warn", Eval(e, "(h => h.text + '|' + h.level)(QwMfd.instrument('power', ship({ 'vehicle.state.health': 0.4 })).hull)"));
        Assert.Equal("20%|danger", Eval(e, "(h => h.text + '|' + h.level)(QwMfd.instrument('power', ship({ 'vehicle.state.health': 0.2 })).hull)"));
        // A hit-point figure is shown as it came, with no colour it cannot earn.
        Assert.Equal("1800|plain", Eval(e, "(h => h.text + '|' + h.level)(QwMfd.instrument('power', ship({ 'vehicle.state.health': 1800 })).hull)"));
        Assert.True(e.Evaluate("QwMfd.instrument('power', ship({})).hull === null").AsBoolean());
    }

    [Fact]
    public void Shields_read_their_level_and_faces_in_the_streams_order()
    {
        var e = Core();
        e.Execute("""
            var s = QwMfd.instrument('shields', ship({ 'vehicle.state.power.shield_generators': true,
              'vehicle.state.shields.level': 0.8, 'vehicle.state.shields.faces[0]': 1, 'vehicle.state.shields.faces[1]': 0.2 }));
            """);
        Assert.Equal("80%", Eval(e, "s.level.text"));
        Assert.Equal("100%,20%", Eval(e, "s.faces.map(f => f.text).join()"));
        Assert.True(e.Evaluate("QwMfd.instrument('shields', ship({})).level === null").AsBoolean());
        Assert.Equal(0, e.Evaluate("QwMfd.instrument('shields', ship({})).faces.length").AsNumber());
    }

    [Fact]
    public void The_frame_draws_the_lines_under_its_pictures()
    {
        var panel = new Panel();
        panel.Do("""
            extra = { ...extra, telemetry: { enabled: true, link: 'streaming', lit: {}, figures: {}, values: {
              'vehicle.state.class_name': 'ANVL_Hornet_F7C_Mk2', 'vehicle.state.health': 0.2,
              'vehicle.state.quantum_travel.state': 'ALIGNING', 'vehicle.state.quantum_travel.spool_ratio': 0.5,
              'vehicle.state.shields.level': 0.9, 'vehicle.state.shields.faces[0]': 0.9 } } };
            navigate('power');
            render();
            """);
        Assert.Contains("HULL20%", panel.Text("byId('instrument').textContent"));
        panel.Do("navigate('fly'); render();");
        Assert.Contains("QT ALIGNING", panel.Text("byId('instrument').textContent"));
        panel.Do("navigate('shields'); render();");
        Assert.Contains("LEVEL 90%", panel.Text("byId('instrument').textContent"));
    }
}
