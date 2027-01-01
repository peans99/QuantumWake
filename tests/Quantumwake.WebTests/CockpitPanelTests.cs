namespace Quantumwake.WebTests;

/// <summary>
/// Several widgets in one window (/display.html?widget=panel, 1.4.88,
/// web/display-panel.js): each in its box with its own parts, one set of
/// requests for the lot, and changed without loading again.
/// </summary>
public class CockpitPanelTests
{
    private static Page Panel(string cells, string situation = "fight", string more = "", bool host = true)
    {
        var page = new Page(search: "?widget=panel" + (cells.Length > 0 ? "&cells=" + cells : "") + more);
        foreach (var script in new[] { "display-core.js", "map-scene.js", "display-widget.js", "display-panel.js" }) page.Load(script);
        page.Load("display.js", "bootDisplay();");
        page.Do($$"""
            globalThis.__posted = []; globalThis.__hears = [];
            {{(host ? "window.chrome = { webview: { postMessage: m => __posted.push(m), addEventListener: (type, hear) => __hears.push(hear) } };" : "")}}
            globalThis.__x = QwDisplay.example('{{situation}}');
            globalThis.__show = x => { qwd.state = x.state; qwd.reading = x.reading; qwd.readAt = Date.now(); qwd.live = x.live; qwd.trail = x.trail; qwd.flight = x.flight; qww.okAt = Date.now(); renderPanel(); };
            globalThis.__in = (id, part) => qwp.cells.find(c => c.own.id === id).root.getElementById(part);
            window.innerWidth = 960; window.innerHeight = 540;
            loadScript = () => Promise.resolve();
            globalThis.__asked = []; globalThis.__realAsk = askWidget;
            askWidget = () => {};
            bootDisplay();
            """);
        return page;
    }

    [Fact]
    public void Each_widget_draws_in_its_own_box_and_its_own_parts()
    {
        var page = Panel("flight.0.0.8.12_protection.8.0.8.12_target.16.0.8.24");
        page.Do("__show(__x);");
        Assert.Contains("186", page.Text("__in('flight', 'left').textContent"));
        Assert.Contains("58", page.Text("__in('protection', 'right').textContent"));
        Assert.Contains("Cutlass Black", page.Text("__in('target', 'extra').textContent"));
        // Two on the same part of the page, were it one page.
        Assert.True(page.Truth("__in('flight', 'right').hidden && __in('protection', 'left').hidden && __in('flight', 'extra').hidden"));
        // Measured for the box and not for the window: 320 by 270, 320 by 540.
        Assert.Equal("320,270|320,540", page.Text("[qwp.cells[0], qwp.cells[2]].map(c => c.own.room.join()).join('|')"));
        Assert.Equal(page.Text("QwDisplay.widgetFit('target', 320, 540).u.toFixed(3)"), page.Text("qwp.cells[2].own.fit.u.toFixed(3)"));
        Assert.Equal("66.66666666666666%|0%|33.33333333333333%|100%", page.Text("(s => [s.left, s.top, s.width, s.height].join('|'))(qwp.cells[2].host.style)"));
        // The page's own state is as it was.
        Assert.Equal("panel|true", page.Text("qww.id + '|' + (qwScope === document)"));
    }

    [Fact]
    public void One_set_of_requests_as_often_as_the_one_that_needs_it_most()
    {
        var page = Panel("");
        page.Do("globalThis.__e = (ids, feed, more = {}) => QwDisplay.feedsEvery(ids, feed, { reading: { enabled: true }, live: { enabled: true }, ...more });");
        Assert.Equal("1000|500|1000", page.Text("['now', 'telemetry', 'live'].map(f => __e(['head', 'flight', 'target', 'power'], f)).join('|')"));
        Assert.Equal("3000|1000|0", page.Text("['now', 'telemetry', 'live'].map(f => __e(['body'], f)).join('|')"));
        Assert.Equal("0", page.Text("String(__e([], 'now'))"));
        Assert.Equal("5000", page.Text("String(__e(['flight', 'body'], 'telemetry', { reading: { enabled: false } }))"));

        page = Panel("head.0.0.8.24_flight.8.0.8.24_gauges.16.0.8.24");
        page.Do("__fetch.calls.length = 0; qww.asked = { now: 0, telemetry: 0, live: 0 }; await __realAsk();");
        Assert.Equal("/api/now,/api/telemetry,/api/live", page.Text("__fetch.calls.map(c => c.url).join()"));
    }

    [Fact]
    public void The_window_is_up_while_any_of_them_has_something_to_say()
    {
        var page = Panel("target.0.0.12.24_alerts.12.0.12.24");
        page.Do("__show(__x);");
        page.Do("__x.live.status.combat.target = null; __show(__x);");
        // No lock, but a lamp.
        Assert.Equal("""[{"type":"qw-widget","widget":"panel","active":true}]""", page.Text("JSON.stringify(__posted)"));
        page.Do("__x = QwDisplay.example('cruise'); __show(__x);");
        Assert.Equal("true,false", page.Text("__posted.map(p => p.active).join()"));
        // Hidden it draws nothing and still says so when there is something.
        page.Do("document.hidden = true; __x = QwDisplay.example('fight'); __show(__x); document.hidden = false;");
        Assert.Equal("true,false,true", page.Text("__posted.map(p => p.active).join()"));
        Assert.Equal(0, Panel("target.0.0.24.24", host: false).Count("__posted.length"));
    }

    [Fact]
    public void A_sentence_is_said_once_and_over_the_game_an_empty_place_is_left_to_the_game()
    {
        var page = Panel("flight.0.0.8.24_protection.8.0.8.24_guns.16.0.8.24");
        page.Do("__x.state.gameState = 'closed'; __show(__x);");
        Assert.Equal("The game is closed.|false", page.Text("qwp.words.textContent + '|' + qwp.words.hidden"));
        Assert.Equal("true,true,true", page.Text("qwp.cells.map(c => c.host.classList.contains('quiet')).join()"));

        // On foot the ship's two say it once between them, the larger of them.
        page = Panel("flight.0.0.6.24_protection.6.0.10.24_body.16.0.8.24", "foot");
        page.Do("__show(__x);");
        Assert.Equal("true,false,false", page.Text("qwp.cells.map(c => c.host.classList.contains('quiet')).join()"));
        Assert.Equal("Not in a ship.", page.Text("__in('protection', 'message').textContent"));
        Assert.True(page.Truth("qwp.words.hidden"));

        page = Panel("flight.0.0.6.24_protection.6.0.10.24_body.16.0.8.24", "foot", "&clear=1");
        page.Do("__show(__x);");
        Assert.Equal("true,true,false", page.Text("qwp.cells.map(c => c.host.classList.contains('quiet')).join()"));
    }

    /// <summary>An honest empty box, and the window stays up for it: a later version's keys are there to be pressed.</summary>
    [Fact]
    public void What_this_version_cannot_draw_says_so_in_its_place()
    {
        foreach (var more in new[] { "", "&clear=1", "&example=1" })
        {
            var page = Panel("target.0.0.12.24_key:landing-gear.12.0.12.24", "cruise", more);
            page.Do("__show(__x);");
            Assert.Contains("cannot show “key:landing-gear”", page.Text("__in('key:landing-gear', 'message').textContent"));
            Assert.False(page.Truth("qwp.cells[1].host.classList.contains('quiet') || __in('key:landing-gear', 'message').hidden"));
            Assert.Equal("true", page.Text("String(__posted.at(-1).active)"));
        }
    }

    [Fact]
    public void Told_what_it_holds_now_it_keeps_what_was_there_and_loads_nothing()
    {
        var page = Panel("flight.0.0.12.24_guns.12.0.12.24");
        page.Do("""
            __show(__x);
            globalThis.__was = qwp.cells[0].host; globalThis.__figure = __in('flight', 'left').children[0];
            __hears[0]({ data: { type: 'qw-cells', cells: [{ widget: 'flight', x: 6, y: 0, w: 8, h: 12 }, { widget: 'target', x: 14, y: 0, w: 10, h: 24 }] } });
            """);
        Assert.Equal("flight,target", page.Text("qwp.cells.map(c => c.own.id).join()"));
        // The same widget in another place: not made again, and not drawn again either.
        Assert.True(page.Truth("qwp.cells[0].host === __was && __in('flight', 'left').children[0] === __figure"));
        Assert.Equal("25%|320", page.Text("__was.style.left + '|' + qwp.cells[0].own.room[0]"));
        // The words' line and the two.
        Assert.Equal(3, page.Count("qwp.box.children.length"));
        // Something else's message is not taken for one.
        page.Do("__hears[0]({ data: { type: 'other', cells: [] } }); __hears[0]({ data: null });");
        Assert.Equal(2, page.Count("qwp.cells.length"));
        page.Do("__hears[0]({ data: { type: 'qw-cells', cells: [] } });");
        Assert.Contains("Nothing in this window yet", page.Text("qwp.words.textContent"));
        // One with nothing in it is being built, and stays up for that.
        Assert.Equal("true", page.Text("String(__posted.at(-1).active)"));
    }

    [Fact]
    public void Without_cells_in_the_address_it_asks_for_its_windows_by_the_key()
    {
        var page = Panel("", more: "&key=w3");
        page.Serve("/api/display/widgets", """{"windows":[{"id":"w3","widget":"panel","cells":[{"widget":"flight","x":0,"y":0,"w":12,"h":24}]},{"id":"w4","widget":"suit","cells":null}]}""");
        page.Do("await findCells();");
        Assert.Equal("flight", page.Text("qwp.cells.map(c => c.own.id).join()"));
        // A window of one widget is a panel of one.
        page.Do("qww.key = 'w4'; await findCells();");
        Assert.Equal("suit.0.0.24.24", page.Text("QwPanel.toText(qwp.cells.map(c => c.box))"));

        page = Panel("", more: "&key=w9");
        page.Serve("/api/display/widgets", """{"windows":[]}""");
        page.Do("await findCells();");
        Assert.Contains("not in the layout", page.Text("qwp.words.textContent"));
    }
}
