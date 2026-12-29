namespace Quantumwake.WebTests;

/// <summary>
/// Menus as legends under the top buttons and one line per option below
/// (1.2.97). Home was five cards in a 2 x 3 grid and the fifth never fitted a
/// Cougar's opening (Nicolas, 2026-12-01).
/// </summary>
public class MfdMenuLegendTests
{
    private static object? Keys(Panel panel, string expression) =>
        panel.Eval($"(function () {{ var keys = __dom.node('#menu').children[0].children; return {expression}; }})()");

    [Fact]
    public void Home_puts_one_legend_per_top_button_and_one_line_per_menu()
    {
        var panel = new Panel();
        panel.Do("navigate('home');");

        Assert.Equal(5d, Keys(panel, "keys.length"));
        Assert.Equal("LIVE,TRAVEL,OPS,RSRC,PILOT", Keys(panel, "keys.map(k => k.children.find(c => c.tagName === 'b').textContent).join(',')"));
        // The number on each legend is the button above it.
        Assert.Equal("01,02,03,04,05", Keys(panel, "keys.map(k => k.children[0].textContent).join(',')"));
        Assert.Equal(5d, panel.Eval("__dom.node('#menu').children[1].children.length"));
    }

    [Fact]
    public void Live_is_two_submenus_and_the_target()
    {
        // Eight on one row was "a mess of button" (1.3.64): the ship's
        // systems and its stores are menus, Target stays a press away.
        // Callouts left in 1.3.68: every live page's strip shows each line as it is said.
        var panel = new Panel();
        panel.Do("navigate('combat');");

        // QUANTUM joined them in 1.4.65: four still fit the top row of five.
        Assert.Equal(4d, Keys(panel, "keys.length"));
        Assert.Equal("SHIP,STORES,TARGET,QUANTUM", Keys(panel, "keys.map(k => k.children.find(c => c.tagName === 'b').textContent).join(',')"));
        Assert.Equal(false, panel.Eval("__dom.node('#menu').className.includes('crowded')"));
        Assert.Equal("01,02,03,04", Keys(panel, "keys.map(k => k.children[0].textContent).join(',')"));

        panel.Do("navigate('home');");
        Assert.Equal(false, panel.Eval("__dom.node('#menu').className.includes('crowded')"));
        Assert.Equal(5d, panel.Eval("__dom.node('#menu').children[0].style['--keys']"));
    }

    [Fact]
    public void Live_lines_quote_each_pages_reading_rather_than_that_the_feed_is_in()
    {
        // 1.3.62: five of Live's eight lines all said "Game telemetry coming in".
        var panel = new Panel();
        panel.Do("""
            extra = { ...extra, telemetry: { enabled: true, link: 'streaming', lit: {}, figures: {}, values: {
              'vehicle.state.class_name': 'ANVL_Hornet_F7C_Mk2', 'vehicle.state.power.weapons': true,
              'vehicle.state.shields.level': 0.82,
              'weapons.weapons[0].name': 'APAR_BallisticGatling_S4_9000000010', 'weapons.weapons[0].ready_to_fire': true,
              'weapons.weapons[1].name': 'APAR_BallisticGatling_S4_9000000011',
              'weapons.countermeasures[0].type': 'DECOY', 'weapons.countermeasures[0].amount': 48 } } };
            navigate('stores'); render();
            """);
        string Line(string id) => (string)panel.Eval($"__dom.node('#menu').children[1].children.find(l => l.dataset.screen === '{id}').textContent")!;

        Assert.Contains("1/2 RDY", Line("weapons"));
        Assert.Contains("DECOY 48", Line("weapons"));
        // MSL's fit is off the ship model, which the menu never loads.
        Assert.Contains("not a live count", Line("missiles"));
        Assert.DoesNotContain("Game telemetry coming in", Line("weapons"));
        panel.Do("navigate('vessel'); render();");
        Assert.Contains("SHIELDS 82%", Line("shields"));
        // Live's own line for a submenu quotes the page it opens on.
        panel.Do("navigate('combat'); render();");
        Assert.Contains("1/2 RDY", Line("stores"));
    }

    [Fact]
    public void Only_a_legend_with_a_live_feed_behind_it_carries_a_lamp()
    {
        var panel = new Panel();
        panel.Do("navigate('home');");

        // Four of Home's menus read the logs and have nothing to be off; Live does.
        Assert.Equal("live:off", Keys(panel, "keys.filter(k => k.children.some(c => c.tagName === 'i')).map(k => k.dataset.screen === 'combat' ? 'live:' + (k.children.find(c => c.tagName === 'i').className.includes('on') ? 'on' : 'off') : k.dataset.screen).join(',')"));

        panel.Do("extra.telemetry = { enabled: true, link: 'streaming', values: { 'vehicle.state.class_name': 'MISC_Hull_B' } }; lastMenu = ''; render();");
        Assert.Equal(true, Keys(panel, "keys.find(k => k.dataset.screen === 'combat').children.find(c => c.tagName === 'i').className.includes('on')"));
    }

    [Fact]
    public void Flight_and_power_lines_say_whether_telemetry_is_coming_in()
    {
        var panel = new Panel();
        panel.Do("navigate('vessel');");
        Assert.Equal("No game telemetry", panel.Eval("__dom.node('#menu').children[1].children[0].children[1].textContent"));

        panel.Do("extra.telemetry = { enabled: true, link: 'streaming', values: {} }; lastMenu = ''; render();");
        Assert.Equal("Game telemetry coming in", panel.Eval("__dom.node('#menu').children[1].children[0].children[1].textContent"));
        Assert.Equal("off", panel.Eval("QwMfd.liveFeed('target', { live: { available: true, enabled: false } })"));
        Assert.Equal("on", panel.Eval("QwMfd.liveFeed('combat', { live: { available: true, enabled: true } })"));
        Assert.Null(panel.Eval("QwMfd.liveFeed('flight', {})"));
    }
}
