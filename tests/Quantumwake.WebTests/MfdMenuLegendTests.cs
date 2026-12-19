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
        Assert.Equal("FLIGHT,OPS,RSRC,PILOT,LIVE", Keys(panel, "keys.map(k => k.children.find(c => c.tagName === 'b').textContent).join(',')"));
        // The number on each legend is the button above it.
        Assert.Equal("01,02,03,04,05", Keys(panel, "keys.map(k => k.children[0].textContent).join(',')"));
        Assert.Equal(5d, panel.Eval("__dom.node('#menu').children[1].children.length"));
    }

    [Fact]
    public void A_menu_with_more_than_five_entries_keeps_its_legends_on_one_row()
    {
        // Live has eight since LOADOUT and MSL (1.3.60); its second row of
        // legends is what made the menu scroll on every frame size (1.3.61).
        var panel = new Panel();
        panel.Do("navigate('combat');");

        Assert.Equal(8d, Keys(panel, "keys.length"));
        Assert.Equal(8d, panel.Eval("__dom.node('#menu').children[0].style['--keys']"));
        Assert.Equal(true, panel.Eval("__dom.node('#menu').className.includes('crowded')"));
        // Short names, so eight fit across.
        Assert.Equal("TGT,CALL,FLT,PWR,SHLD,WPN,LOAD,MSL", Keys(panel, "keys.map(k => k.children.find(c => c.tagName === 'b').textContent).join(',')"));

        panel.Do("navigate('home');");
        Assert.Equal(false, panel.Eval("__dom.node('#menu').className.includes('crowded')"));
        Assert.Equal(5d, panel.Eval("__dom.node('#menu').children[0].style['--keys']"));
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
        panel.Do("navigate('combat');");
        Assert.Equal("No game telemetry", panel.Eval("__dom.node('#menu').children[1].children[2].children[1].textContent"));

        panel.Do("extra.telemetry = { enabled: true, link: 'streaming', values: {} }; lastMenu = ''; render();");
        Assert.Equal("Game telemetry coming in", panel.Eval("__dom.node('#menu').children[1].children[2].children[1].textContent"));
        Assert.Equal("off", panel.Eval("QwMfd.liveFeed('target', { live: { available: true, enabled: false } })"));
        Assert.Equal("on", panel.Eval("QwMfd.liveFeed('combat', { live: { available: true, enabled: true } })"));
        Assert.Null(panel.Eval("QwMfd.liveFeed('flight', {})"));
    }
}
