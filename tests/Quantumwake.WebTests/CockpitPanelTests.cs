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

    /// <summary>An honest empty box, and the window stays up for it: what a later version put there may be there to be pressed.</summary>
    [Fact]
    public void What_this_version_cannot_draw_says_so_in_its_place()
    {
        foreach (var more in new[] { "", "&clear=1", "&example=1" })
        {
            var page = Panel("target.0.0.12.24_later:thing.12.0.12.24", "cruise", more);
            page.Do("__show(__x);");
            Assert.Contains("cannot show “later:thing”", page.Text("__in('later:thing', 'message').textContent"));
            Assert.False(page.Truth("qwp.cells[1].host.classList.contains('quiet') || __in('later:thing', 'message').hidden"));
            Assert.Equal("true", page.Text("String(__posted.at(-1).active)"));
        }
    }

    // Keys (1.4.89): "we need to bring the action button also to it" (Nicolas, 2027-01-01).

    private const string Deck = """
        {"ready":true,"commands":[
          {"id":"preset/Flight/gear","preset":true,"group":"Flight","label":"Landing\nGear","action":"spaceship_movement/v_toggle_landing_system","key":"n","appearance":{"icon":"gear","color":"#7fe3d8"}},
          {"id":"preset/Flight/qt","preset":true,"group":"Flight","label":"Quantum","action":"spaceship_quantum/v_toggle_qdrive_engagement","key":"b","hold":1},
          {"id":"preset/Combat/missile","preset":true,"group":"Combat","label":"Missile","action":"spaceship_missiles/v_weapon_launch_missile","problem":"No key bound"},
          {"id":"player/flashlight","group":"On foot","label":"Flashlight","key":"t"}]}
        """;

    private static Page Keys(string cells, string more = "")
    {
        var page = Panel(cells, "cruise", more);
        page.Serve("/api/streamdeck", Deck);
        page.Serve("/api/streamdeck/state", """{"status":"live","lit":{"spaceship_movement/v_toggle_landing_system":"on"},"live":{}}""");
        page.Do("""
            globalThis.__key = id => qwp.cells.find(c => c.key === id);
            globalThis.__presses = () => __fetch.calls.filter(c => c.method === 'POST').map(c => c.url + ' ' + c.body).join(' | ');
            __fetch.calls.length = 0; await askKeys(); __show(__x);
            """);
        return page;
    }

    [Fact]
    public void A_key_is_a_button_in_its_box_with_the_decks_name_picture_and_lamp()
    {
        var page = Keys("flight.0.0.12.24_key:preset~002fFlight~002fgear.12.0.6.8_key:preset~002fFlight~002fqt.18.0.6.8_key:preset~002fCombat~002fmissile.12.8.6.8_key:player~002fflashlight.18.8.6.8_key:gone~002faction.12.16.6.8");
        Assert.Equal("/api/streamdeck,/api/streamdeck/state", page.Text("__fetch.calls.map(c => c.url).join()"));
        // The reading beside them is drawn as it ever was, and asks for what it ever did.
        Assert.Contains("1,240", page.Text("__in('flight', 'left').textContent"));
        Assert.Equal("flight", page.Text("shownWidgets().join()"));
        Assert.Equal("50%|0%|25%|33.33333333333333%", page.Text("(s => [s.left, s.top, s.width, s.height].join('|'))(__key('preset/Flight/gear').host.style)"));
        // The name on one line, the lamp from the game, the picture in the command's colour.
        Assert.Equal("Landing Gear|on|panel-key lamp-on|#7fe3d8", page.Text("(k => [k.name.textContent, k.word.textContent, k.button.className, k.icon.style.color].join('|'))(__key('preset/Flight/gear'))"));
        Assert.Contains("<svg", page.Text("__key('preset/Flight/gear').icon.innerHTML"));
        Assert.Equal("Quantum|hold|panel-key held", page.Text("(k => [k.name.textContent, k.word.textContent, k.button.className].join('|'))(__key('preset/Flight/qt'))"));
        Assert.Equal("no key|panel-key unbound|true", page.Text("(k => [k.word.textContent, k.button.className, k.button.getAttribute('aria-disabled')].join('|'))(__key('preset/Combat/missile'))"));
        // One from the whole catalogue presses its own action, and one the game no longer has says so.
        Assert.Equal("player/flashlight", page.Text("qwk.byId.get('player/flashlight').action"));
        Assert.Equal("action|not in this game", page.Text("(k => [k.name.textContent, k.word.textContent].join('|'))(__key('gone/action'))"));
    }

    [Fact]
    public void A_window_with_a_key_in_it_stays_up_and_the_readings_do_not_speak_across_the_keys()
    {
        var page = Keys("target.0.0.8.24_guns.8.0.8.24_key:preset~002fFlight~002fgear.16.0.8.8");
        // No lock: the target has nothing, and the window is up all the same.
        Assert.Equal("true", page.Text("String(__posted.at(-1).active)"));
        page.Do("__x.state.gameState = 'closed'; __show(__x);");
        // Said once, in a reading's own box and not across the window, and the key is hidden under nothing.
        Assert.True(page.Truth("qwp.words.hidden && !__key('preset/Flight/gear').host.classList.contains('quiet')"));
        Assert.Equal("The game is closed.", page.Text("qwp.cells.filter(c => !c.key && !c.host.classList.contains('quiet')).map(c => c.root.getElementById('message').textContent).join()"));
        Assert.Equal("true", page.Text("String(__posted.at(-1).active)"));
    }

    [Fact]
    public void A_touch_is_one_press_of_the_keys_game_action_and_only_a_refusal_is_said()
    {
        var page = Keys("key:preset~002fFlight~002fgear.0.0.12.24_key:preset~002fCombat~002fmissile.12.0.12.24");
        page.Serve("/api/game/press", """{"sent":true,"route":"game"}""");
        page.Do("await __key('preset/Flight/gear').button.fire('click');");
        Assert.Equal("""/api/game/press {"id":"spaceship_movement/v_toggle_landing_system"}""", page.Text("__presses()"));
        Assert.True(page.Truth("qwp.says.hidden && !qwk.pressing.size"));

        page.Serve("/api/game/press", """{"sent":false,"key":"N","why":"Star Citizen is not the window in front","word":"game not in front"}""");
        page.Do("await __key('preset/Flight/gear').button.fire('click');");
        Assert.Equal("game not in front|panel-key lamp-on refused", page.Text("(k => k.word.textContent + '|' + k.button.className)(__key('preset/Flight/gear'))"));
        Assert.Equal("Landing Gear was not pressed: Star Citizen is not the window in front|false", page.Text("qwp.says.textContent + '|' + qwp.says.hidden"));
        // Taken down when its time is up.
        page.Do("qwk.said.get('preset/Flight/gear').at -= KEY_SAYS_MS; renderPanel();");
        Assert.Equal("on|true|0", page.Text("__key('preset/Flight/gear').word.textContent + '|' + qwp.says.hidden + '|' + qwk.said.size"));

        // One with no key asks the app for nothing and says why.
        page.Do("__fetch.calls.length = 0; await __key('preset/Combat/missile').button.fire('click');");
        Assert.Equal("", page.Text("__presses()"));
        Assert.Equal("Missile was not pressed: No key bound", page.Text("qwp.says.textContent"));
    }

    [Fact]
    public void A_picture_on_the_cockpit_page_has_the_names_and_presses_nothing()
    {
        var page = Panel("key:preset~002fFlight~002fgear.0.0.12.24", "cruise", "&example=1");
        page.Serve("/api/streamdeck", Deck);
        page.Serve("/api/game/press", """{"sent":true}""");
        page.Do("__fetch.calls.length = 0; qwk.listAt = 0; await askKeys(); renderPanel(); await qwp.cells[0].button.fire('click');");
        // The list and never the lamps: a picture is drawn once.
        Assert.Equal("/api/streamdeck", page.Text("__fetch.calls.map(c => c.url).join()"));
        Assert.Equal("Landing Gear|panel-key", page.Text("qwp.cells[0].name.textContent + '|' + qwp.cells[0].button.className"));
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
        // The words' line, the line for a key that was not pressed, and the two.
        Assert.Equal(4, page.Count("qwp.box.children.length"));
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
