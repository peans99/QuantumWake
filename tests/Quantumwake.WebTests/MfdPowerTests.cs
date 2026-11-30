using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// The Power and Shields pages (1.2.80): buttons around the edge that press
/// game actions, never on a button the game reads for itself, and a free key
/// offered for an action that has none.
/// </summary>
public class MfdPowerTests
{
    private const string ShieldsUp = "spaceship_power/v_engineering_assignment_shields_increase";
    private const string ShieldsDown = "spaceship_power/v_engineering_assignment_shields_decrease";

    private static Panel OnPower()
    {
        var panel = new Panel();
        panel.Do("navigate('power');");
        return panel;
    }

    private static string Body(Panel panel, string url) =>
        panel.Text($"__fetch.calls.filter(c => c.url === '{url}').map(c => c.body).join('|')");

    [Fact]
    public void The_top_row_raises_and_the_side_column_lowers()
    {
        var panel = OnPower();
        panel.Do($"__fetch.routes['/api/game/press'] = {{ sent: true, key: 'F5' }};");

        panel.Press(1);
        Assert.Equal($"{{\"id\":\"{ShieldsUp}\"}}", Body(panel, "/api/game/press"));
        Assert.Contains("SHLD +: sent F5", panel.Strip);

        panel.Do("__fetch.calls = [];").Press(20);
        Assert.Equal($"{{\"id\":\"{ShieldsDown}\"}}", Body(panel, "/api/game/press"));
    }

    [Fact]
    public void What_was_sent_is_listed_on_the_page()
    {
        var panel = OnPower();
        panel.Do($"__fetch.routes['/api/game/press'] = {{ sent: true, key: 'F5' }};").Press(1);

        panel.Do("lastRows = ''; render();");
        Assert.Contains("SHLD + · F5", panel.Text("__dom.node('#readings').textContent"));
    }

    [Fact]
    public void A_button_the_game_reads_for_itself_is_refused_and_says_whose_it_is()
    {
        var panel = OnPower();
        panel.Do("gameOwned = new Map([[20, { button: 20, label: 'Set Weapons Power Off' }]]); drawLabels();");

        panel.Press(20);

        Assert.Empty(panel.Writes());
        Assert.Contains("Button 20 is Star Citizen’s own: Set Weapons Power Off", panel.Strip);
        Assert.Equal("IN GAME", panel.Text("face[20].text.textContent"));
        Assert.True((bool)panel.Eval("face[20].button.classList.contains('game-owned')")!);
    }

    [Fact]
    public void An_action_with_no_key_is_bound_only_on_a_second_press()
    {
        var panel = OnPower();
        panel.Do("""
            __fetch.routes['/api/game/press'] = { sent: false, needsKey: true, why: 'no key',
              action: { spare: { actionMap: 'spaceship_power', action: 'v_engineering_assignment_shields_increase', input: 'kb1_ralt+np_1', shown: 'RAlt + Num 1' } } };
            __fetch.routes['/api/controls/bindings'] = { how: 'export', command: 'pp_rebindkeys quantumwake-mfd.xml' };
            """);

        panel.Press(1);
        Assert.Contains("has no key. Press again to bind it to RAlt + Num 1", panel.Strip);
        Assert.DoesNotContain("POST /api/controls/bindings", panel.Writes());

        panel.Press(1);
        Assert.Contains("POST /api/controls/bindings", panel.Writes());
        Assert.Contains("\"input\":\"kb1_ralt+np_1\"", Body(panel, "/api/controls/bindings"));
        Assert.Contains("type pp_rebindkeys quantumwake-mfd.xml in the game console", panel.Strip);
    }

    [Fact]
    public void Pressing_something_else_in_between_withdraws_the_offer()
    {
        var panel = OnPower();
        panel.Do("""
            __fetch.routes['/api/game/press'] = { sent: false, needsKey: true,
              action: { spare: { actionMap: 'spaceship_power', action: 'x', input: 'kb1_ralt+np_1', shown: 'RAlt + Num 1' } } };
            """);

        panel.Press(1).Press(2).Press(1);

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

        Assert.Equal("game:spaceship_defensive/v_shield_raise_level_forward", e.Evaluate("QwMfd.resolveCommand('menu-1', 'shields')").AsString());
        Assert.Equal("shields", e.Evaluate("QwMfd.resolveCommand('menu-5', 'power')").AsString());
        Assert.Equal("game:spaceship_power/v_power_toggle_shields", e.Evaluate("QwMfd.resolveCommand('side-4', 'shields')").AsString());
        Assert.True(e.Evaluate("QwMfd.resolveCommand('side-1', 'nav') === null").AsBoolean());
        Assert.Equal(ShieldsDown, e.Evaluate($"QwMfd.effect('game:{ShieldsDown}').game").AsString());
    }

    [Fact]
    public void Every_game_action_has_a_caption_and_an_icon_and_fits_the_saved_file()
    {
        var e = Core();

        Assert.True(e.Evaluate("QwMfd.gameActions.every(([a]) => QwMfd.caption('game:' + a) && QwMfd.icon('game:' + a))").AsBoolean());
        // The desktop app keeps button values up to 96 characters.
        Assert.True(e.Evaluate("QwMfd.gameActions.every(([a]) => ('game:' + a).length <= 96)").AsBoolean());
    }

    [Fact]
    public void The_power_page_says_what_the_game_reports_and_that_the_split_is_not_reported()
    {
        var e = Core();
        e.Execute("""
            var tel = { enabled: true, link: 'streaming', values: {
              'vehicle.state.class_name': 'MISC_Hull_B', 'vehicle.state.power.engines': true,
              'vehicle.state.power.shield_generators': true, 'vehicle.state.power.weapons': true,
              'vehicle.state.power.powerplants': true, 'vehicle.state.annunciators.cool': 'MINOR_ON' } };
            var text = (rows) => rows.map(r => r[0] + ': ' + r[1] + (r[3] ? ' [' + r[3] + ']' : '')).join(' | ');
            """);

        var power = e.Evaluate("text(QwMfd.powerRows(tel, [{ caption: 'SHLD +', key: 'F5' }]))").AsString();
        Assert.Contains("SYSTEMS: Off: Coolers, Life support [warn]", power);
        Assert.Contains("SYSTEMS: All on", e.Evaluate("""
            text(QwMfd.powerRows({ enabled: true, link: 'streaming', values: Object.assign({}, tel.values,
              { 'vehicle.state.power.coolers': true, 'vehicle.state.power.life_support': true }) }, []))
            """).AsString());
        Assert.Contains("WARNINGS: COOL [warn]", power);
        Assert.Contains("LAST SENT: SHLD + · F5", power);
        Assert.Contains("PIPS: The game does not send the split", power);

        var shields = e.Evaluate("text(QwMfd.shieldRows(tel, []))").AsString();
        Assert.StartsWith("SHIELDS: Powered", shields);
        Assert.Contains("FACES: The game does not send", shields);

        Assert.Contains("Game telemetry adds which systems are on", e.Evaluate("text(QwMfd.powerRows(null, []))").AsString());
    }
}
