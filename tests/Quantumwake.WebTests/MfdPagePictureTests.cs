using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// Pictures on Target, Nav, Cargo and Fracture charge (1.2.98), drawn from
/// what each page's rows already know and nothing they do not.
/// </summary>
public class MfdPagePictureTests
{
    private static Engine Engine()
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        engine.Execute("""
            var lock = (target) => ({ available: true, enabled: true, status: { combat: { target } } });
            var pic = (screen, ctx) => QwMfd.pageInstrument(screen, ctx);
            """);
        return engine;
    }

    private static string Json(Engine e, string expression) => e.Evaluate($"JSON.stringify({expression})").AsString();

    [Fact]
    public void Closure_needs_two_readings_far_enough_apart_and_calls_a_small_drift_holding()
    {
        var e = Engine();

        Assert.Equal("null", Json(e, "QwMfd.closure([{ at: 0, km: 2 }])"));
        // 1.5 s apart is too close to tell a closing ship from a misread digit.
        Assert.Equal("null", Json(e, "QwMfd.closure([{ at: 0, km: 2 }, { at: 1500, km: 1.9 }])"));
        Assert.Equal("""{"rate":120,"dir":"closing"}""", Json(e, "QwMfd.closure([{ at: 0, km: 2 }, { at: 1500, km: 1.8 }, { at: 2500, km: 1.7 }])"));
        Assert.Equal("""{"rate":50,"dir":"opening"}""", Json(e, "QwMfd.closure([{ at: 0, km: 1 }, { at: 4000, km: 1.2 }])"));
        Assert.Equal("holding", e.Evaluate("QwMfd.closure([{ at: 0, km: 1 }, { at: 4000, km: 1.01 }]).dir").AsString());
    }

    [Fact]
    public void Target_draws_only_with_a_lock_and_leaves_unread_figures_unread()
    {
        var e = Engine();

        Assert.Equal("null", Json(e, "pic('target', { live: lock(null) })"));
        Assert.Equal("null", Json(e, "pic('target', { live: { available: true, enabled: false, status: { combat: { target: { rangeKm: 1 } } } } })"));

        var m = "pic('target', { live: lock({ stance: 'hostile', hull: 'damaged', rangeKm: 1.84, speedMs: 212, em: 14200 }), trail: [{ at: 0, km: 2 }, { at: 3000, km: 1.84 }] })";
        Assert.Equal("hostile", e.Evaluate(m + ".stance").AsString());
        Assert.Equal("damaged", e.Evaluate(m + ".hull").AsString());
        Assert.Equal("closing", e.Evaluate(m + ".closure.dir").AsString());
        Assert.Equal("14.2K,—,—", e.Evaluate(m + ".signature.map(s => s.value).join(',')").AsString());

        // A stopped ship has no speed to show, and no range means no closure.
        Assert.Equal("null", Json(e, "pic('target', { live: lock({ disabled: true, speedMs: 40 }) }).speedMs"));
        Assert.Equal("null", Json(e, "pic('target', { live: lock({ speedMs: 40 }), trail: [{ at: 0, km: 2 }, { at: 3000, km: 1 }] }).closure"));
    }

    [Fact]
    public void Range_dial_is_logarithmic_so_the_last_kilometre_gets_room()
    {
        var e = Engine();

        Assert.Equal(0, e.Evaluate("QwMfd.rangeAt(0)").AsNumber());
        Assert.Equal(1, e.Evaluate("QwMfd.rangeAt(10)").AsNumber(), 6);
        Assert.Equal(1, e.Evaluate("QwMfd.rangeAt(40)").AsNumber(), 6);
        Assert.True(e.Evaluate("QwMfd.rangeAt(1) > 0.4").AsBoolean());
    }

    [Fact]
    public void Nav_spaces_bodies_by_the_maps_legs_and_falls_back_to_here_and_the_next_stop()
    {
        var e = Engine();

        var map = "{ here: 'Hurston', gm: 41.2, legs: [{ from: 'Hurston', to: 'Crusader', gm: 29.1 }, { from: 'Crusader', to: 'ArcCorp', gm: 12.1 }] }";
        var m = $"pic('nav', {{ state: {{ location: 'Lorville', confidence: 'High' }}, map: {map} }})";
        Assert.Equal("Hurston,Crusader,ArcCorp", e.Evaluate(m + ".nodes.map(n => n.name).join(',')").AsString());
        Assert.True(e.Evaluate(m + ".direct").AsBoolean());
        Assert.Equal(3, e.Evaluate(m + ".confidence").AsNumber());

        // No map legs: where you are and the next stop, with no distance.
        var plain = "pic('nav', { state: { location: 'Port Tressler', confidence: 'Low' }, briefing: { stops: [{ place: 'Area18', done: false }] } })";
        Assert.Equal("Port Tressler,Area18", e.Evaluate(plain + ".nodes.map(n => n.name).join(',')").AsString());
        Assert.Equal("null", Json(e, plain + ".gm"));
        Assert.False(e.Evaluate(plain + ".direct").AsBoolean());

        Assert.Equal("null", Json(e, "pic('nav', { state: {} })"));
        Assert.Equal("Area18", e.Evaluate("pic('nav', { state: { travelling: true, travellingTo: 'Area18' } }).destination").AsString());
    }

    [Fact]
    public void Cargo_plans_per_stop_keeps_unmeasured_loads_apart_and_never_claims_the_hold()
    {
        var e = Engine();

        var briefing = """
            { stops: [
              { place: 'Area18', actions: [{ kind: 'buy', unit: 'SCU', quantity: 32 }, { kind: 'buy', unit: 'SCU', quantity: 16, done: true }] },
              { place: 'Orison', actions: [{ kind: 'load', unit: 'box' }] },
              { place: 'Everus', actions: [{ kind: 'sell', unit: 'SCU', quantity: 32 }] } ] }
            """;
        var m = $"pic('cargo', {{ briefing: {briefing}, state: {{ cargo: {{ boughtScu: 96, soldScu: 32 }} }} }})";
        Assert.Equal("Area18:32:0,Orison:0:1", e.Evaluate(m + ".stops.map(s => s.place + ':' + s.scu + ':' + s.unmeasured).join(',')").AsString());
        Assert.Equal(96, e.Evaluate(m + ".bought").AsNumber());
        Assert.False(e.Evaluate($"'hold' in {m}").AsBoolean());

        Assert.Equal("null", Json(e, "pic('cargo', { briefing: { stops: [] }, state: {} })"));
    }

    [Fact]
    public void Charge_draws_while_a_rock_is_being_cracked_and_lights_one_zone()
    {
        var e = Engine();
        var live = "f => ({ available: true, enabled: true, status: { fracture: f } })";

        Assert.Equal("null", Json(e, $"pic('charge', {{ live: ({live})({{ active: false, cracked: 2 }}) }})"));
        Assert.Equal("in", e.Evaluate($"pic('charge', {{ live: ({live})({{ active: true, state: 'in', fill: .7 }}) }}).zone").AsString());
        Assert.Equal("below", e.Evaluate($"pic('charge', {{ live: ({live})({{ active: true, state: 'charging', fill: .2, belowBy: 1.5 }}) }}).zone").AsString());
        Assert.Equal(1, e.Evaluate($"pic('charge', {{ live: ({live})({{ active: true, state: 'above', fill: 1.4 }}) }}).fill").AsNumber());
    }

    [Theory]
    [InlineData("target", "instruments target hostile")]
    [InlineData("nav", "instruments route travelling")]
    [InlineData("cargo", "instruments cargo")]
    [InlineData("charge", "instruments charge in")]
    public void Each_picture_draws_on_the_panel(string screen, string svgClass)
    {
        var panel = new Panel("""{ stops: [{ place: 'Area18', actions: [{ kind: 'buy', unit: 'SCU', quantity: 32 }] }] }""");
        panel.Do("""
            extra.live = { available: true, enabled: true, status: {
              combat: { target: { stance: 'hostile', hull: 'critical', rangeKm: 0.8, speedMs: 150, em: 9000 } },
              fracture: { active: true, state: 'in', fill: .6, cracked: 4 } } };
            state = { ...state, travelling: true, travellingTo: 'Area18', location: 'Port Tressler', confidence: 'Medium',
              cargo: { boughtScu: 64, soldScu: 0 } };
            """);
        panel.Do($"navigate('{screen}');");

        Assert.Equal(false, panel.Eval("__dom.node('#instrument').hidden"));
        Assert.Equal(svgClass, panel.Eval("__dom.node('#instrument').children.find(c => c.tagName === 'svg').getAttribute('class')"));
    }

    [Fact]
    public void A_page_with_a_picture_keeps_only_its_headline_in_the_overview()
    {
        var e = Engine();

        var rows = "[['A', '1'], ['B', '2'], ['C', '3']]";
        Assert.Equal("A", e.Evaluate($"QwMfd.readingView('nav', {rows}, false).rows.map(r => r[0]).join(',')").AsString());
        Assert.Equal("B,C", e.Evaluate($"QwMfd.readingView('nav', {rows}, true).rows.map(r => r[0]).join(',')").AsString());
        // Cargo's qualifier stays in both views, as before.
        Assert.Equal("A,NOT A MANIFEST", e.Evaluate($"QwMfd.readingView('cargo', [['A', '1'], ['B', '2'], ['NOT A MANIFEST', 'x']], false).rows.map(r => r[0]).join(',')").AsString());
        Assert.Equal("A,B,C", e.Evaluate($"QwMfd.readingView('status', {rows}, false).rows.map(r => r[0]).join(',')").AsString());
    }
}
