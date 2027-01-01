namespace Quantumwake.WebTests;

/// <summary>
/// Building a Cockpit window: "a bit like the action page we can drag and
/// build, I think we should be able to grab telemetry widget" (Nicolas,
/// 2026-12-31). The sums of a drag (web/panel-core.js), and what the page
/// sends for one (web/cockpit.js).
/// </summary>
public class CockpitBuilderTests
{
    private static Page Sums()
    {
        var page = new Page();
        page.Load("display-core.js");
        page.Do("""
            globalThis.__size = { w: 960, h: 540 };
            globalThis.__p = text => QwPanel.fromText(text);
            globalThis.__t = cells => cells ? QwPanel.toText(cells) : 'no';
            """);
        return page;
    }

    // A list from outside.

    [Fact]
    public void A_list_is_tidied_rather_than_refused()
    {
        var page = Sums();
        // Kept in step with PanelCellsTests, which gives the desktop app the same list.
        Assert.Equal("flight.0.0.8.12_warp-core.20.0.4.4_map.14.14.10.10_guns.0.20.3.2", page.Text("""
            __t(QwPanel.tidy([
              { widget: 'flight', x: -4, y: 0, w: 8, h: 12 }, { widget: 'flight', x: 12, y: 0, w: 8, h: 8 }, { widget: 'warp-core', x: 20, y: 0, w: 4, h: 4 },
              { widget: 'full', x: 0, y: 0, w: 24, h: 24 }, { widget: 'map', x: 20, y: 20, w: 10, h: 10 }, { widget: 'head', x: 6, y: 6, w: 6, h: 6 },
              { widget: 'guns', x: 0, y: 20, w: 0, h: 0 }, { widget: 'suit', x: 0, y: '1', w: 3, h: 3 }, null ]))
            """));
        Assert.Equal("", page.Text("__t(QwPanel.tidy('nonsense')) + __t(__p('')) + __t(__p('flight.1_.._flight.a.0.4.4'))"));
        Assert.Equal("flight.0.0.8.12_map.8.0.16.24", page.Text("__t(__p('flight.0.0.8.12_map.8.0.16.24'))"));
    }

    /// <summary>
    /// Keys are to stand beside the readings, and a window a later version put
    /// them in has to come through this one whole.
    /// </summary>
    [Fact]
    public void What_this_version_does_not_know_keeps_its_name_and_place_and_is_moved_like_the_rest()
    {
        var page = Sums();
        page.Do("globalThis.__later = QwPanel.tidy([{ widget: 'flight', x: 0, y: 0, w: 12, h: 24 }, { widget: 'key:spaceship_power/v_power.toggle é', x: 12, y: 0, w: 4, h: 4 }, { widget: 'section:My guns', x: 16, y: 0, w: 4, h: 4 }]);");
        Assert.Equal("flight|key:spaceship_power/v_power.toggle é|section:My guns", page.Text("__later.map(c => c.widget).join('|')"));
        // There and back through an address, whatever is in the name.
        Assert.Equal(page.Text("JSON.stringify(__later)"), page.Text("JSON.stringify(__p(new URLSearchParams('?c=' + __t(__later)).get('c')))"));
        Assert.Equal("16,12", page.Text("QwPanel.move(__later, __later[1].widget, 17, 0, 'section:My guns').slice(1).map(c => c.x).join()"));
        Assert.Equal("", page.Text("QwPanel.tight(__later, { w: 200, h: 60 }).filter(id => id !== 'flight').join()"));
        Assert.Equal(48, page.Count("QwPanel.tidy(Array.from({ length: 60 }, (_, i) => ({ widget: 'key:' + i, x: i % 8 * 3, y: Math.floor(i / 8) * 2, w: 3, h: 2 }))).length"));
    }

    // Putting one down.

    [Fact]
    public void Dropped_on_empty_room_it_has_its_own_size_round_the_pointer_or_what_room_there_is()
    {
        var page = Sums();
        // 300 by 260 of 960 by 540 is 8 by 12 of the grid.
        Assert.Equal("flight.8.6.8.12", page.Text("__t(QwPanel.drop([], 'flight', 12.4, 12.9, __size))"));
        // Never over the edge.
        Assert.Equal("flight.16.12.8.12", page.Text("__t(QwPanel.drop([], 'flight', 23, 23, __size))"));
        // Between two, in the gap.
        Assert.Equal("map.0.0.9.24_guns.14.0.10.24_flight.9.0.5.12", page.Text("__t(QwPanel.drop(__p('map.0.0.9.24_guns.14.0.10.24'), 'flight', 11, 3, __size))"));
        // Too narrow a gap is no room.
        Assert.Equal("no", page.Text("__t(QwPanel.drop(__p('map.0.0.11.24_guns.13.0.11.24'), 'flight', 12, 3, __size))"));
        Assert.Equal("no|no|no", page.Text("[QwPanel.drop(__p('flight.0.0.4.4'), 'flight', 12, 12, __size), QwPanel.drop([], 'full', 1, 1, __size), QwPanel.add([], '', __size)].map(__t).join('|')"));
    }

    [Fact]
    public void Dropped_on_another_it_takes_the_half_it_was_dropped_in()
    {
        var page = Sums();
        // A window of one widget is full, and this is how a second gets in.
        Assert.Equal("flight.0.0.12.24_map.12.0.12.24", page.Text("__t(QwPanel.drop(__p('flight.0.0.24.24'), 'map', 20, 4, __size))"));
        Assert.Equal("flight.12.0.12.24_map.0.0.12.24", page.Text("__t(QwPanel.drop(__p('flight.0.0.24.24'), 'map', 3, 20, __size))"));
        // Cut across its longer side to the eye, not on the grid.
        Assert.Equal("flight.0.0.12.12_map.0.12.12.12", page.Text("__t(QwPanel.drop(__p('flight.0.0.12.24'), 'map', 3, 20, { w: 600, h: 540 }))"));
        // Unless that makes a sliver of one of them: a contract needs 200 pixels of width, and half of this has 140.
        Assert.Equal("protection.0.6.7.6_contract.0.0.7.6", page.Text("__t(QwPanel.drop(__p('protection.0.0.7.12'), 'contract', 5, 2, __size))"));
        Assert.Equal("no", page.Text("__t(QwPanel.drop(__p('flight.0.0.5.3'), 'map', 1, 1, __size))"));
    }

    [Fact]
    public void Added_with_no_spot_named_every_widget_finds_a_place_and_none_is_lost()
    {
        var page = Sums();
        page.Do("globalThis.__all = []; for (const w of QwDisplay.WIDGETS.slice(1)) __all = QwPanel.add(__all, w.id, __size) || __all;");
        Assert.Equal(14, page.Count("__all.length"));
        Assert.True(page.Truth("QwPanel.same(QwPanel.tidy(__all), __all)"));
    }

    // Moving and sizing.

    [Fact]
    public void Moved_over_another_the_two_change_places_and_merely_touching_it_stands_beside()
    {
        var page = Sums();
        page.Do("globalThis.__two = __p('flight.0.0.8.12_map.12.0.12.24');");
        Assert.Equal("flight.12.0.12.24_map.0.0.8.12", page.Text("__t(QwPanel.move(__two, 'flight', 9, 2, 'map'))"));
        Assert.Equal("flight.4.3.8.12_map.12.0.12.24", page.Text("__t(QwPanel.move(__two, 'flight', 7, 3))"));
        Assert.Equal("flight.0.12.8.12_map.12.0.12.24", page.Text("__t(QwPanel.move(__two, 'flight', -9, 40))"));
        Assert.Equal("no", page.Text("__t(QwPanel.move(__two, 'guns', 0, 0))"));
    }

    [Fact]
    public void A_step_goes_past_one_neighbour_and_stops_at_the_edge_and_at_two()
    {
        var page = Sums();
        Assert.Equal("flight.1.0.8.12", page.Text("__t(QwPanel.step(__p('flight.0.0.8.12'), 'flight', 'right'))"));
        Assert.Equal("no", page.Text("__t(QwPanel.step(__p('flight.0.0.8.12'), 'flight', 'left'))"));
        Assert.Equal("flight.8.0.16.24_map.0.0.8.24", page.Text("__t(QwPanel.step(__p('flight.0.0.8.24_map.8.0.16.24'), 'flight', 'right'))"));
        Assert.Equal("no", page.Text("__t(QwPanel.step(__p('flight.0.0.8.24_map.8.0.8.12_guns.8.12.8.12'), 'flight', 'right'))"));
    }

    [Fact]
    public void Sizing_one_moves_the_line_it_shares_and_never_makes_a_neighbour_less_than_its_least()
    {
        var page = Sums();
        page.Do("globalThis.__two = __p('flight.0.0.12.24_map.12.0.12.24');");
        Assert.Equal("flight.0.0.15.24_map.15.0.9.24", page.Text("__t(QwPanel.resize(__two, 'flight', { right: 15.2 }))"));
        Assert.Equal("flight.0.0.21.24_map.21.0.3.24", page.Text("__t(QwPanel.resize(__two, 'flight', { right: 40 }))"));
        Assert.Equal("flight.0.0.6.24_map.6.0.18.24", page.Text("__t(QwPanel.resize(__two, 'map', { left: 6 }))"));
        // Made smaller, the neighbour stays: room is for something else.
        Assert.Equal("flight.0.0.5.24_map.12.0.12.24", page.Text("__t(QwPanel.resize(__two, 'flight', { right: 5 }))"));
        Assert.Equal("flight.0.0.3.24_map.12.0.12.24", page.Text("__t(QwPanel.resize(__two, 'flight', { right: -5 }))"));
        // A corner is two edges, and one beside that is not in the way is left alone.
        Assert.Equal("flight.0.0.10.10_map.10.0.8.8_guns.0.12.8.8", page.Text("__t(QwPanel.resize(__p('flight.0.0.8.8_map.10.0.8.8_guns.0.12.8.8'), 'flight', { right: 10, bottom: 10 }))"));
    }

    [Fact]
    public void Whatever_is_done_nothing_overlaps_leaves_the_grid_or_is_there_twice()
    {
        // A fixed sequence: a fault found here can be found again.
        Assert.Equal("", Sums().Text("""
            (() => {
              let seed = 7; const r = n => (seed = (seed * 16807) % 2147483647) % n;
              const ids = QwDisplay.WIDGETS.slice(1).map(w => w.id); let cells = [];
              for (let i = 0; i < 400; i++) {
                const id = ids[r(14)], at = () => r(32) - 4;
                const next = [() => QwPanel.drop(cells, id, r(24), r(24), __size), () => QwPanel.add(cells, id, __size), () => QwPanel.move(cells, id, at(), at(), r(2) ? ids[r(14)] : null),
                  () => QwPanel.step(cells, id, ['left', 'right', 'up', 'down'][r(4)]), () => QwPanel.resize(cells, id, r(2) ? { right: at(), bottom: at() } : { left: at(), top: at() }),
                  () => (r(3) ? cells : QwPanel.remove(cells, id))][r(6)]();
                if (next && !QwPanel.same(QwPanel.tidy(next), next)) return __t(cells) + ' became ' + __t(next);
                cells = next || cells;
              }
              return ''; })()
            """));
    }

    [Fact]
    public void The_whole_cockpit_fills_a_window_of_any_shape_and_what_is_too_small_is_named()
    {
        var page = Sums();
        foreach (var size in new[] { "{ w: 1280, h: 720 }", "{ w: 600, h: 900 }", "{ w: 1920, h: 480 }" })
            Assert.Equal("8|576|", page.Text($"(c => [c.length, c.reduce((a, b) => a + b.w * b.h, 0), QwPanel.tight(c, {size}).join()].join('|'))(QwPanel.whole({size}))"));
        Assert.Equal("contract", page.Text("QwPanel.tight(__p('flight.0.0.8.12_contract.8.0.4.12'), __size).join()"));
    }

    // The page.

    private const string Two = """[{"widget":"flight","x":0,"y":0,"w":12,"h":24},{"widget":"map","x":12,"y":0,"w":12,"h":24}]""";

    private static Page Bench(string cells = Two, string more = "")
    {
        var state = CockpitPageTests.State(CockpitPageTests.Window("w1", "panel", "Flight and 1 more", cells: cells) + more);
        var page = CockpitPageTests.Open(state);
        CockpitPageTests.Answer(page, "/api/display/widgets/w1", state);
        // The canvas is 900 by 700 where the stub puts everything: 37.5 and 29.17 pixels to a grid line.
        page.Do("""
            __fetch.calls.length = 0;
            globalThis.__at = (x, y, more = {}) => ({ pointerId: 1, button: 0, clientX: x * 37.5, clientY: y * 700 / 24, pointerType: 'mouse', stopPropagation() {}, preventDefault() {}, ...more });
            globalThis.__drag = async (node, from, to, more = {}) => { node.fire('pointerdown', __at(...from, more)); document.fire('pointermove', __at(...to, more)); await document.fire('pointerup', __at(...to, more)); };
            globalThis.__cells = i => { const c = __fetch.calls.filter(c => c.method === 'POST')[i]; return c ? c.url + ' ' + QwPanel.toText(JSON.parse(c.body).cells) : 'nothing'; };
            """);
        return page;
    }

    [Fact]
    public void A_widget_dragged_in_is_shown_as_it_goes_and_sent_once_when_let_go()
    {
        var page = Bench();
        page.Do("__button('piece-guns').fire('pointerdown', __at(-5, 2)); document.fire('pointermove', __at(3, 20));");
        // On the canvas already, half of the flight widget its, and nothing said to the app.
        Assert.Equal("flight,map,guns", page.Text("$('#cockpit-cells').children.map(n => n.dataset.widget).join()"));
        Assert.Equal("nothing", page.Text("__cells(0)"));
        page.Do("document.fire('pointermove', __at(4, 20)); await document.fire('pointerup', __at(4, 20));");
        Assert.Equal("/api/display/widgets/w1 flight.0.0.12.12_map.12.0.12.24_guns.0.12.12.12", page.Text("__cells(0)"));
        Assert.Equal("nothing", page.Text("__cells(1)"));
        Assert.Equal("guns", page.Text("cockpit.cell"));

        // Let go beside the window, nothing came of it.
        page = Bench();
        page.Do("await __drag(__button('piece-guns'), [-5, 2], [-3, 9]);");
        Assert.Equal("nothing|flight,map", page.Text("__cells(0) + '|' + $('#cockpit-cells').children.map(n => n.dataset.widget).join()"));
    }

    [Fact]
    public void Dragged_it_moves_by_its_edge_it_is_sized_and_off_the_window_it_is_out()
    {
        var page = Bench();
        page.Do("await __drag(__button('cell-flight'), [3, 3], [15, 5]);");
        Assert.Equal("/api/display/widgets/w1 flight.12.0.12.24_map.0.0.12.24", page.Text("__cells(0)"));

        page = Bench();
        page.Do("await __drag(__button('cell-flight').children.find(n => n.className === 'right'), [12, 3], [8, 3]);");
        Assert.Equal("/api/display/widgets/w1 flight.0.0.8.24_map.12.0.12.24", page.Text("__cells(0)"));

        page = Bench();
        CockpitPageTests.Answer(page, "/api/display/widgets/w1", CockpitPageTests.State(CockpitPageTests.Window("w1", "panel", "3D map", cells: """[{"widget":"map","x":12,"y":0,"w":12,"h":24}]""")));
        page.Do("await __drag(__button('cell-flight'), [3, 3], [-2, 3]);");
        Assert.Equal("/api/display/widgets/w1 map.12.0.12.24", page.Text("__cells(0)"));
        // And back again.
        page.Do("await __press('undo');");
        Assert.Equal("/api/display/widgets/w1 flight.0.0.12.24_map.12.0.12.24", page.Text("__cells(1)"));
    }

    [Fact]
    public void A_press_that_hardly_moves_is_no_drag_and_a_finger_that_has_not_rested_scrolls()
    {
        var page = Bench();
        page.Do("await __drag(__button('cell-flight'), [3, 3], [3.1, 3]);");
        page.Do("await __drag(__button('cell-map'), [20, 3], [3, 3], { pointerType: 'touch' });");
        Assert.Equal("nothing|null", page.Text("__cells(0) + '|' + cockpit.drag"));
        // One picked already, or an edge, a finger has at once.
        page.Do("cockpit.cell = 'map'; await __drag(__button('cell-map'), [20, 3], [3, 3], { pointerType: 'touch' });");
        Assert.Equal("/api/display/widgets/w1 flight.12.0.12.24_map.0.0.12.24", page.Text("__cells(0)"));
    }

    [Fact]
    public void Without_dragging_a_click_picks_up_and_a_click_puts_down()
    {
        var page = Bench("""[{"widget":"flight","x":0,"y":0,"w":12,"h":24}]""");
        page.Do("await __press('piece-guns');");
        Assert.Contains("Guns: click where it goes", page.Text("$('#cockpit-tools').textContent"));
        page.Do("await $('#cockpit-canvas').fire('click', __at(18, 12));");
        Assert.StartsWith("/api/display/widgets/w1 flight.0.0.12.24_guns.", page.Text("__cells(0)"));

        // Or wherever there is room, for a keyboard.
        page = Bench();
        page.Do("await __press('piece-guns'); await __press('armed-add');");
        Assert.Contains("_guns.", page.Text("__cells(0)"));
        // One that is in the window is found, not put there twice.
        page.Do("await __press('piece-map');");
        Assert.Equal("map|nothing", page.Text("cockpit.cell + '|' + __cells(1)"));
    }

    [Fact]
    public void The_keys_and_the_buttons_do_what_a_drag_does()
    {
        var page = Bench("""[{"widget":"flight","x":4,"y":4,"w":8,"h":12}]""");
        page.Do("""
            globalThis.__key = (key, shiftKey = false) => __button('cell-flight').fire('keydown', { key, shiftKey, preventDefault() {} });
            await __key('ArrowRight'); await __key('ArrowDown', true); await __press('move-up'); await __press('size-left'); await __key('Delete');
            """);
        // The stand-in answers every write with what it began with, so each is one step from there.
        Assert.Equal("flight.5.4.8.12|flight.4.4.8.13|flight.4.3.8.12|flight.4.4.7.12|", page.Text("[0,1,2,3,4].map(i => __cells(i).replace('/api/display/widgets/w1 ', '')).join('|')"));
    }

    [Fact]
    public void A_window_of_one_widget_is_built_on_like_any_other()
    {
        var state = CockpitPageTests.State(CockpitPageTests.Window("w1", "flight", "Flight"));
        var page = CockpitPageTests.Open(state);
        CockpitPageTests.Answer(page, "/api/display/widgets/w1", state);
        page.Do("await __press('piece-map'); await __press('armed-add');");
        Assert.Equal("""POST /api/display/widgets/w1 {"cells":[{"widget":"flight","x":0,"y":0,"w":12,"h":24},{"widget":"map","x":12,"y":0,"w":12,"h":24}]}""", page.Text("__sent()"));
    }

    [Fact]
    public void A_copy_is_all_of_it_but_the_pin_and_an_arrangement_is_not_deleted_by_one_press()
    {
        var page = Bench(more: "," + CockpitPageTests.Window("w2", "suit", "Suit"));
        page.Do("cockpit.state.windows[0].pinned = true; await __press('copy-w1');");
        Assert.Equal($$"""POST /api/display/widgets {"widget":"panel","cells":{{Two}},"seeThrough":false,"opacity":90,"onlyWhenActive":false,"still":false,"monitor":"side","width":300,"height":260}""", page.Text("__sent()"));
        page.Do("__fetch.calls.length = 0; await __press('window-w1'); await __press('close-w1');");
        Assert.Equal("", page.Text("__sent()"));
        page.Do("await __press('close-w1');");
        Assert.Equal("DELETE /api/display/widgets/w1", page.Text("__sent()"));
    }

    [Fact]
    public void The_canvas_is_the_windows_own_page_loaded_once_and_told_after_that()
    {
        var page = Bench();
        Assert.Equal("display.html?widget=panel&example=1&still=1&cells=flight.0.0.12.24_map.12.0.12.24", page.Text("cockpit.canvas.frame.src"));
        page.Do("""
            globalThis.__told = []; globalThis.__frame = cockpit.canvas.frame;
            __frame.contentWindow = { postMessage: m => __told.push(QwPanel.toText(m.cells)) };
            __frame.fire('load');
            await __drag(__button('cell-flight'), [3, 3], [15, 5]);
            """);
        Assert.True(page.Truth("cockpit.canvas.frame === __frame"));
        Assert.Contains("flight.12.0.12.24_map.0.0.12.24", page.Text("__told.join(' ')"));
    }

    // Keys (1.4.89): "we need to bring the action button also to it ... drag
    // widget button resize them" (Nicolas, 2027-01-01).

    [Fact]
    public void A_key_is_a_cell_of_a_fingers_size_and_a_folder_of_them_is_a_pad_that_fills_its_window()
    {
        var page = Sums();
        Assert.Equal("preset/Flight/gear|null|null|null", page.Text("[QwPanel.keyOf('key:preset/Flight/gear'), QwPanel.keyOf('flight'), QwPanel.keyOf('key:'), QwPanel.keyOf('section:key:x')].map(String).join('|')"));
        // 112 by 92 of 960 by 540 is 3 by 4 of the grid, round the pointer.
        Assert.Equal("key:a~002fb.11.10.3.4", page.Text("__t(QwPanel.drop([], 'key:a/b', 12.4, 12.9, __size))"));
        // Moved and sized by the same sums as a reading, down to the same least size.
        Assert.Equal("key:a.0.0.3.2_flight.12.0.12.24", page.Text("__t(QwPanel.resize(__p('key:a.0.0.12.24_flight.12.0.12.24'), 'key:a', { right: 1, bottom: 1 }))"));

        page.Do("globalThis.__pad = n => QwPanel.pad(Array.from({ length: n }, (_, i) => 'k' + i));");
        // Four are three and one, each 8 by 12 of the grid, in a window that makes each 112 by 92.
        Assert.Equal("key:k0.0.0.8.12_key:k1.8.0.8.12_key:k2.16.0.8.12_key:k3.0.12.8.12|336|184", page.Text("(p => [__t(p.cells), p.width, p.height].join('|'))(__pad(4))"));
        Assert.Equal("1|24|24|112|92", page.Text("(p => [p.cells.length, p.cells[0].w, p.cells[0].h, p.width, p.height].join('|'))(__pad(1))"));
        // No more than a window holds, none twice, none on another.
        Assert.Equal("48|48|896|552", page.Text("(p => [p.cells.length, QwPanel.tidy(p.cells).length, p.width, p.height].join('|'))(__pad(70))"));
        Assert.Equal("1|0", page.Text("QwPanel.pad(['a', 'a']).cells.length + '|' + QwPanel.pad([]).cells.length"));
    }

    private const string Deck = """
        {"ready":true,"groups":[{"name":"Flight","title":"Flight"},{"name":"Power","title":"Ship power"}],"commands":[
          {"id":"preset/Flight/gear","preset":true,"group":"Flight","label":"Landing\nGear","action":"spaceship_movement/v_toggle_landing_system","key":"n"},
          {"id":"preset/Flight/lights","preset":true,"group":"Flight","label":"Lights","action":"spaceship_lights/v_lights","key":"l"},
          {"id":"preset/Flight/speed","preset":true,"group":"Flight","label":"Speed","live":"speed"},
          {"id":"preset/Power/shields","preset":true,"group":"Power","label":"Shields","action":"spaceship_power/v_power_toggle_shields","problem":"No key bound"},
          {"id":"player/flashlight","group":"On foot","label":"Flashlight","key":"t"}]}
        """;

    private static Page KeyBench(string cells = Two)
    {
        var state = CockpitPageTests.State(CockpitPageTests.Window("w1", "panel", "Flight and 1 more", cells: cells));
        var page = new Page();
        page.Serve("/api/streamdeck", Deck);
        page = CockpitPageTests.Open(state, page: page);
        CockpitPageTests.Answer(page, "/api/display/widgets/w1", state);
        CockpitPageTests.Answer(page, "/api/display/widgets", state);
        page.Do("""
            await loadCockpitKeys();
            __fetch.calls.length = 0;
            globalThis.__at = (x, y, more = {}) => ({ pointerId: 1, button: 0, clientX: x * 37.5, clientY: y * 700 / 24, pointerType: 'mouse', stopPropagation() {}, preventDefault() {}, ...more });
            globalThis.__cells = i => { const c = __fetch.calls.filter(c => c.method === 'POST')[i]; return c ? c.url + ' ' + QwPanel.toText(JSON.parse(c.body).cells) : 'nothing'; };
            globalThis.__shelf = () => cockpit.keyShelf.list.children.map(n => n.dataset.widget || n.textContent).join();
            await __press('shelf-keys');
            """);
        return page;
    }

    [Fact]
    public void The_shelf_has_the_decks_keys_by_folder_and_every_action_by_a_word()
    {
        var page = KeyBench();
        // One shelf at a time, and the readings' pictures are kept for coming back to.
        Assert.True(page.Truth("cockpit.keyShelf.sections.every(s => s.hidden) && !cockpit.keyShelf.box.hidden"));
        Assert.Equal("Flight · 2,Ship power · 1", page.Text("cockpit.keyShelf.folder.children.map(o => o.textContent).join()"));
        // The deck's own keys of the folder; its live reading is a widget's business.
        Assert.Equal("key:preset/Flight/gear,key:preset/Flight/lights", page.Text("__shelf()"));
        page.Do("cockpit.keyShelf.folder.value = 'Power'; await cockpit.keyShelf.folder.fire('change');");
        Assert.Equal("key:preset/Power/shields", page.Text("__shelf()"));
        Assert.Contains("no key", page.Text("cockpit.keyShelf.list.children[0].textContent"));
        // A word looks past the folders, into everything the game has.
        page.Do("cockpit.keyShelf.find.value = 'flash'; await cockpit.keyShelf.find.fire('input');");
        Assert.Equal("key:player/flashlight|true", page.Text("__shelf() + '|' + cockpit.keyShelf.folder.disabled"));
        page.Do("cockpit.keyShelf.find.value = 'zzz'; await cockpit.keyShelf.find.fire('input');");
        Assert.Contains("Nothing matches", page.Text("__shelf()"));
        page.Do("await __press('shelf-readings');");
        Assert.True(page.Truth("cockpit.keyShelf.sections.every(s => !s.hidden) && cockpit.keyShelf.box.hidden"));
    }

    [Fact]
    public void A_key_is_dragged_in_sized_and_taken_out_as_a_reading_is_and_called_by_its_name()
    {
        var page = KeyBench("""[{"widget":"flight","x":0,"y":0,"w":12,"h":24}]""");
        page.Do("__button('piece-key:preset/Flight/gear').fire('pointerdown', __at(-5, 2)); document.fire('pointermove', __at(18, 12)); await document.fire('pointerup', __at(18, 12));");
        // The stand-in's window is 300 by 260, where a key of 112 by 92 is 9 by 8 of the grid.
        Assert.Equal("/api/display/widgets/w1 flight.0.0.12.24_key:preset~002fFlight~002fgear.14.8.9.8", page.Text("__cells(0)"));
        Assert.Equal("Landing Gear", page.Text("widgetName('key:preset/Flight/gear')"));
        // Before the list is in, by the game's own word for it.
        Assert.Equal("gear", page.Text("(k => { cockpit.keys = null; const n = widgetName('key:preset/Flight/gear'); cockpit.keys = k; return n; })(cockpit.keys)"));

        page = KeyBench("""[{"widget":"flight","x":0,"y":0,"w":12,"h":24},{"widget":"key:preset/Flight/gear","x":12,"y":0,"w":3,"h":4}]""");
        Assert.Contains("In this window", page.Text("__button('piece-key:preset/Flight/gear').textContent"));
        Assert.Equal("Landing Gear", page.Text("__button('cell-key:preset/Flight/gear').getAttribute('aria-label')"));
        page.Do("""
            const edge = __button('cell-key:preset/Flight/gear').children.find(n => n.className === 'bottom right');
            edge.fire('pointerdown', __at(15, 4)); document.fire('pointermove', __at(20, 10)); await document.fire('pointerup', __at(20, 10));
            await __press('out-key:preset/Flight/gear');
            """);
        Assert.Equal("/api/display/widgets/w1 flight.0.0.12.24_key:preset~002fFlight~002fgear.12.0.8.10", page.Text("__cells(0)"));
        Assert.Equal("/api/display/widgets/w1 flight.0.0.12.24", page.Text("__cells(1)"));
        // What is said about the window is said for one with keys in it.
        Assert.Contains("Its keys still take a click", page.Text("$('#cockpit-controls').textContent"));
        Assert.Contains("stays up whatever the readings say", page.Text("$('#cockpit-controls').textContent"));
    }

    [Fact]
    public void A_whole_folder_opens_as_a_window_of_its_own_sized_for_its_keys()
    {
        var page = KeyBench();
        page.Do("await __press('key-pad');");
        Assert.Equal("""POST /api/display/widgets {"cells":[{"widget":"key:preset/Flight/gear","x":0,"y":0,"w":12,"h":24},{"widget":"key:preset/Flight/lights","x":12,"y":0,"w":12,"h":24}],"width":224,"height":92,"monitor":"side"}""", page.Text("__sent()"));
    }
}
