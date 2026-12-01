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
    [InlineData("task", "instruments mission")]
    [InlineData("contract", "instruments contract")]
    [InlineData("event", "instruments event")]
    [InlineData("money", "instruments money")]
    [InlineData("mine", "instruments mine")]
    [InlineData("list", "instruments lists")]
    public void Each_picture_draws_on_the_panel(string screen, string svgClass)
    {
        var panel = new Panel("""
            { stops: [{ place: 'Area18', done: true, actions: [] }, { place: 'Orison', actions: [{ kind: 'buy', unit: 'SCU', quantity: 32 }] }],
              mining: [{ place: 'Daymar', here: true, perRock: 48200, best: 'Quantanium' }, { place: 'Aberdeen', system: 'Stanton', perRock: 61500 }] }
            """);
        panel.Do("""
            extra.live = { available: true, enabled: true, status: {
              combat: { target: { stance: 'hostile', hull: 'critical', rangeKm: 0.8, speedMs: 150, em: 9000 } },
              fracture: { active: true, state: 'in', fill: .6, cracked: 4 } } };
            extra.events = { available: true, tracked: 'e1', open: [], events: [{ id: 'e1', title: 'Discovery',
              tracks: [{ name: 'Your total', overall: true, points: 900, nextTier: 1500, tiers: [{ minPoints: 500 }, { minPoints: 1500 }] }] }] };
            extra.earnings = { basis: 'recent', window: { perHour: 120000, earned: 900000, days: 30 } };
            extra.wallet = { read: { balance: 7496335, movementsSince: 0 } };
            extra.ledger = [{ at: new Date().toISOString(), amount: 25000 }, { at: new Date().toISOString(), amount: -4000 }];
            extra.jobs = [{ title: 'Fleet purchases', haveCount: 6, totalCount: 12 }];
            state = { ...state, travelling: true, travellingTo: 'Area18', location: 'Port Tressler', confidence: 'Medium',
              cargo: { boughtScu: 64, soldScu: 0 }, contracts: [{ name: 'Covalex delivery', steps: 4, stepsDone: 1, since: new Date().toISOString() }] };
            """);
        panel.Do($"navigate('{screen}');");

        Assert.Equal(false, panel.Eval("__dom.node('#instrument').hidden"));
        Assert.Equal(svgClass, panel.Eval("__dom.node('#instrument').children.find(c => c.tagName === 'svg').getAttribute('class')"));
        Assert.Equal(true, panel.Eval("__dom.node('#mfd').classList.contains('pictured')"));
    }

    [Fact]
    public void A_page_with_nothing_to_draw_keeps_its_rows_first()
    {
        var panel = new Panel();
        panel.Do("extra.live = { available: true, enabled: true, status: { combat: {} } }; navigate('target');");

        Assert.Equal(true, panel.Eval("__dom.node('#instrument').hidden"));
        Assert.Equal(false, panel.Eval("__dom.node('#mfd').classList.contains('pictured')"));
        Assert.Equal("NO TARGET", panel.Eval("__dom.node('#readings').children[0].children[1].textContent"));
    }

    [Fact]
    public void A_page_with_a_picture_keeps_only_its_headline_in_the_overview()
    {
        var e = Engine();

        var rows = "[['A', '1'], ['B', '2'], ['C', '3']]";
        Assert.Equal("A", e.Evaluate($"QwMfd.readingView('nav', {rows}, false, true).rows.map(r => r[0]).join(',')").AsString());
        Assert.Equal("B,C", e.Evaluate($"QwMfd.readingView('nav', {rows}, true, true).rows.map(r => r[0]).join(',')").AsString());
        // Not drawn: the old three-row overview, because the rows say why.
        Assert.Equal("A,B,C", e.Evaluate($"QwMfd.readingView('nav', {rows}, false).rows.map(r => r[0]).join(',')").AsString());
        // Cargo's qualifier stays in both views, as before.
        Assert.Equal("A,NOT A MANIFEST", e.Evaluate($"QwMfd.readingView('cargo', [['A', '1'], ['B', '2'], ['NOT A MANIFEST', 'x']], false, true).rows.map(r => r[0]).join(',')").AsString());
        // A bar per place is the whole of the list: no headline under it.
        Assert.Equal("", e.Evaluate($"QwMfd.readingView('mine', {rows}, false, true).rows.map(r => r[0]).join(',')").AsString());
        Assert.True(e.Evaluate($"QwMfd.readingView('mine', {rows}, false, true).more").AsBoolean());
    }

    [Fact]
    public void Mission_counts_objectives_when_the_journal_does_and_stops_otherwise()
    {
        var e = Engine();
        var briefing = "{ stops: [{ place: 'A', done: true }, { place: 'B' }, { place: 'C' }] }";

        var plan = $"pic('task', {{ briefing: {briefing}, state: {{}} }})";
        Assert.Equal("null", Json(e, plan + ".objectives"));
        Assert.Equal("2,3,1", e.Evaluate($"[{plan}.stopAt, {plan}.stopCount, {plan}.stopsDone].join(',')").AsString());
        Assert.Equal("B", e.Evaluate(plan + ".stops.find(s => s.next).place").AsString());

        var job = $"pic('task', {{ briefing: {briefing}, state: {{ contracts: [{{ name: 'X', steps: 5, stepsDone: 2 }}] }} }})";
        Assert.Equal("""{"done":2,"count":5}""", Json(e, job + ".objectives"));
        Assert.Equal("null", Json(e, "pic('task', { briefing: { stops: [] }, state: {} })"));
    }

    [Fact]
    public void Event_bars_tick_every_tier_and_count_the_ones_reached()
    {
        var e = Engine();
        var events = """
            { available: true, tracked: 'e', open: [], events: [{ id: 'e', title: 'T', tracks: [
              { name: 'Total', overall: true, points: 900, nextTier: 1500, tiers: [{ minPoints: 1500 }, { minPoints: 500 }, { minPoints: 3000 }] },
              { name: 'Side', points: 10, tiers: [] }] }] }
            """;
        var m = $"pic('event', {{ extra: {{ events: {events} }} }})";
        Assert.Equal("500,1500,3000", e.Evaluate(m + ".bars[0].tiers.join(',')").AsString());
        Assert.Equal(1, e.Evaluate(m + ".bars[0].reached").AsNumber());
        Assert.Equal(3000, e.Evaluate(m + ".bars[0].top").AsNumber());
        Assert.Equal("TOTAL,SIDE", e.Evaluate(m + ".bars.map(b => b.name).join(',')").AsString());
        Assert.Equal("null", Json(e, "pic('event', { extra: { events: { available: false } } })"));
    }

    [Fact]
    public void Money_sums_fourteen_days_of_priced_moves_and_calls_a_carried_balance_an_estimate()
    {
        var e = Engine();
        var now = "new Date(2026, 11, 1, 12).getTime()";
        var ledger = "[{ at: new Date(2026, 11, 1, 9).toISOString(), amount: 25000 }, { at: new Date(2026, 11, 1, 10).toISOString(), amount: -4000 },"
            + " { at: new Date(2026, 10, 30, 10).toISOString(), amount: 1000 }, { at: new Date(2026, 9, 1).toISOString(), amount: 99999 }]";
        var m = $"pic('money', {{ now: {now}, extra: {{ ledger: {ledger}, wallet: {{ read: {{ balance: 100, estimate: 140, movementsSince: 2 }} }} }} }})";

        Assert.Equal(14, e.Evaluate(m + ".days.length").AsNumber());
        Assert.Equal("""{"label":"1","in":25000,"out":4000}""", Json(e, m + ".days[13]"));
        Assert.Equal(1000, e.Evaluate(m + ".days[12].in").AsNumber());
        // A move older than the fortnight is not drawn anywhere.
        Assert.Equal(26000, e.Evaluate(m + ".days.reduce((t, d) => t + d.in, 0)").AsNumber());
        Assert.Equal("""{"amount":140,"estimate":true}""", Json(e, m + ".cash"));
        Assert.Equal("null", Json(e, "pic('money', {})"));
    }

    [Fact]
    public void Mining_and_shopping_draw_a_bar_each_and_nothing_when_there_is_nothing()
    {
        var e = Engine();

        Assert.Equal("Daymar:true:null,Aberdeen:false:Stanton", e.Evaluate(
            "pic('mine', { briefing: { mining: [{ place: 'Daymar', here: true, system: 'Stanton', perRock: 1 }, { place: 'Aberdeen', system: 'Stanton', perRock: 2 }] } })"
            + ".places.map(p => p.name + ':' + p.here + ':' + p.system).join(',')").AsString());
        Assert.Equal("null", Json(e, "pic('mine', { briefing: { mining: [] } })"));

        Assert.Equal("B:1:3", e.Evaluate("pic('list', { extra: { jobs: [{ title: 'A', done: true }, { title: 'B', haveCount: 1, totalCount: 3 }] } })"
            + ".lists.map(l => l.title + ':' + l.have + ':' + l.count).join(',')").AsString());
        Assert.Equal("null", Json(e, "pic('list', { extra: { jobs: [{ title: 'A', done: true }] } })"));
    }
}
