namespace Quantumwake.WebTests;

/// <summary>
/// The Cockpit page (web/cockpit.js): one big cockpit or separate widgets, the
/// windows on the pilot's screens, the gallery and the layouts. "I cant find
/// the widget I thought that was gonna be the cockpit" (Nicolas, 2026-12-31).
/// What is asserted is what the page asks the app for, and that it says only
/// what the app answered.
/// </summary>
public class CockpitPageTests
{
    private const string Here = """{"here":true,"listening":false,"addresses":[],"tablets":[]}""";

    private const string Desk = """
        "hotkey":"Ctrl+Alt+W",
        "widgets":[{"id":"flight","name":"Flight","width":300,"height":260,"minWidth":110,"minHeight":60,"aspect":null}],
        "screens":[{"id":"main","number":1,"x":0,"y":0,"width":3440,"height":1440,"primary":true,"scale":1},{"id":"side","number":2,"x":3440,"y":374,"width":1920,"height":1080,"primary":false,"scale":1}],
        "starters":[{"id":"deck","name":"Flight deck","about":"One cluster.","screen":"side","taken":false,"seeThrough":false,"pinned":false,"onlyWhenActive":false,"pieces":[{"widget":"flight","x":480,"y":500,"width":300,"height":360}]},
                    {"id":"game","name":"Over the game","about":"Along the edges.","screen":"main","taken":true,"seeThrough":true,"pinned":true,"onlyWhenActive":true,"pieces":[]}]
        """;

    private static string Window(string id, string widget, string name, string status = "showing", bool pinned = false) => $$"""
        {"id":"{{id}}","widget":"{{widget}}","name":"{{name}}","place":"screen 2, top left","monitor":"side","x":10,"y":20,"width":300,"height":260,
         "seeThrough":false,"opacity":90,"pinned":{{(pinned ? "true" : "false")}},"onlyWhenActive":{{(status == "waiting" ? "true" : "false")}},
         "open":{{(status == "closed" ? "false" : "true")}},"showing":{{(status == "showing" ? "true" : "false")}},"active":true,"displaced":false,"still":false,"status":"{{status}}"}
        """;

    private static string State(string windows, string shape = "\"separate\"", bool fresh = false, bool visible = true, bool hidden = false) => $$"""
        {"available":true,"visible":{{(visible ? "true" : "false")}},"hidden":{{(hidden ? "true" : "false")}},"layout":"{{(fresh ? "" : "Mine")}}",{{Desk}},
         "windows":[{{windows}}],"layouts":{{(fresh ? "[]" : """[{"name":"Mine","current":true,"windows":1},{"name":"Mining","current":false,"windows":3}]""")}},"shape":{{shape}},"fresh":{{(fresh ? "true" : "false")}}}
        """;

    /// <summary>The page opened as the tab opens it, on what the app answers.</summary>
    private static Page Open(string state, string tablets = Here)
    {
        var page = new Page();
        page.Load("display-core.js");
        page.Do("""
            globalThis.__timers = []; globalThis.__next = 1;
            globalThis.setInterval = (run, ms) => { __timers.push({ id: ++__next, run, ms }); return __next; };
            globalThis.clearInterval = id => { __timers = __timers.filter(t => t.id !== id); };
            globalThis.__asks = () => __fetch.calls.filter(c => c.method === 'GET' && c.url === '/api/display/widgets').length;
            globalThis.__sent = () => __fetch.calls.filter(c => c.method !== 'GET').map(c => c.method + ' ' + c.url + (c.body ? ' ' + c.body : '')).join(' | ');
            globalThis.__button = key => ['#cockpit-switches', '#cockpit-shape-cards', '#cockpit-pins', '#cockpit-desk', '#cockpit-windows', '#cockpit-layouts', '#cockpit-starters', '#cockpit-gallery']
              .flatMap(id => $(id).descendants()).find(n => n.dataset?.cockpit === key);
            globalThis.__press = async key => { await __button(key).fire('click'); };
            """);
        page.Serve("/api/tablets", tablets);
        page.Serve("/api/display/widgets", state);
        page.Do("shownView = 'cockpit'; __fetch.calls.length = 0; await loadCockpit();");
        return page;
    }

    /// <summary>What the app answers a write with, which is the state again.</summary>
    private static void Answer(Page page, string url, string state) { page.Serve(url, state); page.Serve("/api/display/widgets", state); }

    [Fact]
    public void Now_has_it_as_its_neighbour_in_the_menu_and_its_scripts_come_before_the_app()
    {
        var markup = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "index.html"));
        var now = markup.IndexOf("<button data-view=\"now\"", StringComparison.Ordinal);
        var cockpit = markup.IndexOf("<button data-view=\"cockpit\">Cockpit</button>", StringComparison.Ordinal);
        Assert.InRange(cockpit, now, markup.IndexOf("<button data-view=\"actions\"", StringComparison.Ordinal));

        var app = markup.IndexOf("<script src=\"app.js", StringComparison.Ordinal);
        Assert.InRange(markup.IndexOf("<script src=\"display-core.js\"", StringComparison.Ordinal), 0, app);
        Assert.InRange(markup.IndexOf("<script src=\"cockpit.js\"", StringComparison.Ordinal), 0, app);
    }

    // The question, and the switch.

    [Fact]
    public void Never_on_before_the_page_asks_how_and_turns_nothing_on_by_itself()
    {
        var page = Open(State("", "null", fresh: true, visible: false));
        Assert.Equal("How do you want your Cockpit?", page.NodeText("#cockpit-shape-title"));
        Assert.Contains("suggested", page.Text("__button('shape-separate').className"));
        Assert.DoesNotContain("suggested", page.Text("__button('shape-one').className"));
        Assert.True(page.Truth("$('#cockpit-now').hidden"));
        // No switch to press past the question.
        Assert.Equal(0, page.Count("$('#cockpit-switches').children.length"));
        Assert.Equal("", page.Text("__sent()"));

        Answer(page, "/api/display/shape", State(Window("w1", "flight", "Flight")));
        page.Do("await __press('shape-separate');");
        Assert.Equal("POST /api/display/shape {\"shape\":\"separate\"}", page.Text("__sent()"));
        Assert.Equal("true", page.Text("__button('shape-separate').getAttribute('aria-pressed')"));
        Assert.False(page.Truth("$('#cockpit-now').hidden"));
    }

    [Fact]
    public void The_switch_goes_either_way_and_says_which_it_is()
    {
        var page = Open(State(Window("w1", "full", "One big cockpit"), "\"one\""));
        Assert.Equal("true", page.Text("__button('shape-one').getAttribute('aria-pressed')"));
        Assert.Contains("Breaks the big window apart", page.Text("__button('shape-separate').textContent"));
        // Its own settings are in the window, and the page says where.
        Assert.Contains("lower right corner", page.NodeText("#cockpit-shape-note"));
        Assert.Equal("Add a widget beside it", page.NodeText("#cockpit-gallery-title"));

        Answer(page, "/api/display/shape", State(Window("w2", "flight", "Flight")));
        page.Do("await __press('shape-separate'); await __press('shape-one');");
        Assert.Equal("POST /api/display/shape {\"shape\":\"separate\"} | POST /api/display/shape {\"shape\":\"one\"}", page.Text("__sent()"));
    }

    // The gallery.

    [Fact]
    public void Every_widget_is_a_card_with_the_widget_pages_own_words_and_a_click_opens_it()
    {
        var page = Open(State(Window("w1", "flight", "Flight")));
        Assert.Equal(page.Text("QwDisplay.WIDGETS.slice(1).map(w => w.id).join()"), page.Text("$('#cockpit-gallery').children.map(c => c.dataset.widget).join()"));
        Assert.True(page.Truth("QwDisplay.WIDGETS.slice(1).every((w, i) => $('#cockpit-gallery').children[i].textContent.includes(w.about))"));

        page.Do($"__fetch.routes['/api/display/widgets'] = {State(Window("w1", "flight", "Flight") + "," + Window("w2", "map", "3D map"))};");
        page.Do("await __press('open-map');");
        Assert.Equal("POST /api/display/widgets {\"widget\":\"map\"}", page.Text("__sent()"));
        Assert.Equal("w2", page.Text("cockpit.selected"));
        Assert.Contains("3D map is open on screen 2, top left", page.NodeText("#cockpit-note"));

        // Out already: found, not opened twice. A second one is asked for by name.
        page.Do("await __press('open-map');");
        Assert.Equal(1, page.Count("__fetch.calls.filter(c => c.method === 'POST').length"));
        page.Do("await __press('more-map');");
        Assert.Equal(2, page.Count("__fetch.calls.filter(c => c.method === 'POST').length"));
    }

    [Fact]
    public void A_picture_is_an_example_that_asks_for_nothing()
    {
        var page = Open(State(Window("w1", "flight", "Flight")));
        page.Do("drawCockpitPreview($('#cockpit-gallery').children[2]);");
        Assert.Equal("display.html?widget=flight&still=1&example=1", page.Text("$('#cockpit-gallery').children[2].cockpitFrame.children[0].src"));

        // Every one has something to show in it, or the picture is a blank.
        page.Do("""
            globalThis.__m = id => { const x = QwDisplay.widgetExample(id); return { x, m: QwDisplay.model({ state: x.state, telemetry: x.reading, flight: x.flight, look: 'still', now: Date.now(), live: x.live, trail: x.trail, gunNames: {} }) }; };
            """);
        Assert.Equal("", page.Text("""
            QwDisplay.WIDGETS.slice(1).filter(w => { const { x, m } = __m(w.id);
              const says = QwDisplay.widgetSays(w.id, { m, state: x.state, reading: x.reading, readAt: Date.now(), live: x.live, quantum: x.jump, map: {}, now: Date.now() });
              return says.kind !== 'shown'; }).map(w => w.id).join()
            """));
    }

    // The windows.

    [Fact]
    public void Each_window_is_on_the_desk_and_in_the_list_with_the_apps_own_word_for_it()
    {
        var page = Open(State(Window("w1", "flight", "Flight") + "," + Window("w2", "quantum", "Quantum travel", "waiting", pinned: true)));
        Assert.Equal(2, page.Count("$('#cockpit-windows').children.length"));
        Assert.Contains("waiting", page.Text("__button('window-w2').textContent"));
        Assert.Contains("1 waiting for something to show", page.NodeText("#cockpit-state"));
        // 3440 + 10 of a desk 5360 wide.
        Assert.StartsWith("64.36", page.Text("__button('desk-w1').style.left"));

        page.Do("await __press('desk-w2');");
        Assert.Contains("comes up by itself", page.Text("$('#cockpit-windows').children[1].textContent"));
        Assert.Contains("1 of 2 are pinned", page.NodeText("#cockpit-pins"));
        page.Do("await __press('unpin');");
        Assert.Contains("POST /api/display/pin?pinned=false", page.Text("__sent()"));
    }

    [Fact]
    public void Its_controls_send_only_what_was_changed()
    {
        var page = Open(State(Window("w1", "picture", "Ship and shields")));
        Answer(page, "/api/display/widgets/w1", State(Window("w1", "picture", "Ship and shields")));
        page.Do("""
            await __press('window-w1');
            await __press('clear-true-w1');
            let n = __button('pinned-w1'); n.checked = true; await n.fire('change');
            n = __button('opacity-w1'); n.value = '60'; await n.fire('change');
            n = __button('only-w1'); n.checked = true; await n.fire('change');
            n = __button('still-w1'); n.checked = true; await n.fire('change');
            n = __button('screen-w1'); n.value = 'main'; await n.fire('change');
            await __press('close-w1');
            """);
        Assert.Equal(string.Join(" | ", new[] { "{\"seeThrough\":true}", "{\"pinned\":true}", "{\"opacity\":60}", "{\"onlyWhenActive\":true}", "{\"still\":true}", "{\"monitor\":\"main\"}" }
            .Select(b => "POST /api/display/widgets/w1 " + b)) + " | DELETE /api/display/widgets/w1", page.Text("__sent()"));
    }

    [Fact]
    public void Hiding_shows_the_keys_and_a_refusal_is_said_in_the_apps_words()
    {
        var page = Open(State(Window("w1", "flight", "Flight")));
        Assert.Contains("Ctrl+Alt+W", page.Text("__button('hide').textContent"));
        Answer(page, "/api/display/hide?hidden=true", State(Window("w1", "flight", "Flight", "put away"), hidden: true));
        page.Do("await __press('hide');");
        Assert.Contains("Ctrl+Alt+W brings it back", page.NodeText("#cockpit-state"));
        Assert.Contains("Bring back", page.Text("__button('hide').textContent"));

        page.Fail("/api/display/widgets/w1", 404, """{"message":"That widget is not open."}""");
        page.Do("await __press('window-w1'); await __press('close-w1');");
        Assert.Equal("That widget is not open.", page.NodeText("#cockpit-note"));
    }

    // Layouts.

    [Fact]
    public void A_ready_made_layout_goes_on_the_screen_picked_and_never_over_one_of_yours_unasked()
    {
        var page = Open(State(Window("w1", "flight", "Flight")));
        Answer(page, "/api/display/window-layouts/starter", State(Window("w1", "flight", "Flight")));
        page.Do("await __press('starter-deck');");
        Assert.Equal("POST /api/display/window-layouts/starter {\"id\":\"deck\",\"replace\":false}", page.Text("__sent()"));

        page.Do("__fetch.calls.length = 0; $('#cockpit-screen').value = 'side'; $('#cockpit-screen').fire('change', { target: $('#cockpit-screen') }); await __press('starter-game');");
        Assert.Equal("", page.Text("__sent()"));
        page.Do("await __press('replace-game');");
        Assert.Equal("POST /api/display/window-layouts/starter {\"id\":\"game\",\"replace\":true,\"monitor\":\"side\"}", page.Text("__sent()"));

        // Saved from the tray since this page last asked: the app says so, and the page then asks.
        page.Fail("/api/display/window-layouts/starter", 409, """{"message":"You have a layout called Flight deck.","taken":true}""");
        page.Do("await __press('starter-deck');");
        Assert.True(page.Truth("!!__button('replace-deck')"));
    }

    [Fact]
    public void Layouts_are_worn_with_one_press_and_deleted_with_two()
    {
        var page = Open(State(Window("w1", "flight", "Flight")));
        Answer(page, "/api/display/window-layouts/switch", State(Window("w1", "flight", "Flight")));
        Answer(page, "/api/display/window-layouts/delete", State(Window("w1", "flight", "Flight")));
        page.Do("await __press('wear-Mining'); await __press('drop-Mining');");
        Assert.Equal("POST /api/display/window-layouts/switch {\"name\":\"Mining\"}", page.Text("__sent()"));
        page.Do("await __press('drop-Mining');");
        Assert.EndsWith("POST /api/display/window-layouts/delete {\"name\":\"Mining\"}", page.Text("__sent()"));
    }

    // Without the app, and the one timer.

    [Theory]
    [InlineData("""{"available":false,"visible":false,"hidden":false,"hotkey":null,"layout":"","widgets":[],"windows":[],"layouts":[],"screens":[],"starters":[],"shape":null,"fresh":false}""", Here, "need the desktop app")]
    [InlineData(null, """{"here":false,"listening":true,"paired":false}""", "windows are on the PC")]
    public void Without_the_app_here_a_card_opens_a_tab_and_nothing_is_asked_again(string? state, string tablets, string says)
    {
        var page = Open(state ?? State(Window("w1", "flight", "Flight")), tablets);
        Assert.False(page.Truth("$('#cockpit-away').hidden"));
        Assert.Contains(says, page.NodeText("#cockpit-away"));
        Assert.True(page.Truth("$('#cockpit-shape').hidden && $('#cockpit-now').hidden && $('#cockpit-sets').hidden"));
        // The big one has no switch here, so it is among the cards.
        Assert.Equal("display.html|_blank", page.Text("(a => a.href + '|' + a.target)($('#cockpit-gallery').children[0].children[0])"));
        Assert.Equal("display.html?widget=head", page.Text("$('#cockpit-gallery').children[1].children[0].href"));
        Assert.Equal(0, page.Count("__timers.length"));
    }

    [Fact]
    public void One_timer_follows_the_windows_while_the_page_is_looked_at()
    {
        var page = Open(State(Window("w1", "flight", "Flight")));
        page.Do("await loadCockpit(); followCockpit();");
        Assert.Equal("1500", page.Text("__timers.map(t => t.ms).join()"));

        // Closed from the tray meanwhile.
        page.Serve("/api/display/widgets", State(Window("w1", "flight", "Flight") + "," + Window("w2", "map", "3D map")));
        page.Do("await __timers[0].run();");
        Assert.Equal(2, page.Count("$('#cockpit-windows').children.length"));

        page.Do("document.hidden = true; followCockpit();");
        Assert.Equal(0, page.Count("__timers.length"));
        page.Do("document.hidden = false; followCockpit();");
        Assert.Equal(1, page.Count("__timers.length"));
        page.Do("drawCockpitPreview($('#cockpit-gallery').children[0]); shownView = 'now'; followCockpit();");
        Assert.Equal(0, page.Count("__timers.length"));
        // And the pictures go with the page.
        Assert.Equal(0, page.Count("$('#cockpit-gallery').children[0].cockpitFrame.children.length"));
    }

    [Fact]
    public void No_answer_is_said_and_what_was_there_stays()
    {
        var page = Open(State(Window("w1", "flight", "Flight")));
        page.Do("__fetch.unreachable.push('/api/display/widgets'); await askCockpit(); followCockpit();");
        Assert.Contains("No answer", page.NodeText("#cockpit-note"));
        Assert.Equal(1, page.Count("$('#cockpit-windows').children.length"));
        Assert.Equal(1, page.Count("__timers.length"));
    }
}
