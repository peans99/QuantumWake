namespace Quantumwake.WebTests;

/// <summary>
/// One module of the cockpit display alone in a small window (1.4.84,
/// <c>/display.html?widget=&lt;id&gt;</c>): "we should be able to spawn multiple
/// small windows" (Nicolas, 2026-12-31). What each draws, whether it says it
/// has anything to show, how it fits its window, and the map's scene.
/// </summary>
public sealed class CockpitWidgetTests
{
    private static readonly string[] Ids =
        ["head", "contract", "flight", "quantum", "picture", "protection", "body", "suit", "gauges", "alerts", "target", "guns", "power", "map"];

    /// <summary>The models with a frame for each situation the desktop window has to answer for.</summary>
    private static Page Models()
    {
        var page = new Page();
        page.Load("display-core.js");
        page.Load("map-scene.js");
        page.Do("""
            globalThis.__q = (state, more = {}) => Object.fromEntries(Object.entries({ state, ...more }).map(([k, v]) => ['vehicle.state.quantum_travel.' + k, v]));
            globalThis.__frame = (situation, values = {}, more = {}) => {
              const x = QwDisplay.example(situation);
              if (situation === 'cruise') for (const k of Object.keys(x.reading.values)) if (k.includes('quantum_travel')) delete x.reading.values[k];
              Object.assign(x.reading.values, values);
              Object.assign(x.reading, more);
              return x;
            };
            globalThis.__says = (id, x, more = {}) => {
              const now = Date.now();
              const m = QwDisplay.model({ state: x.state, telemetry: x.reading, flight: x.flight, live: x.live, trail: x.trail, now });
              const q = QwMfd.instrument('quantum', x.reading, null, null, now);
              return QwDisplay.widgetSays(id, { m, state: x.state, reading: x.reading, readAt: now, live: x.live, quantum: q?.kind === 'quantum' ? q : null, map: x.state?.where ? {} : null, now, ...more });
            };
            globalThis.__shown = x => QwDisplay.WIDGETS.slice(1).filter(w => __says(w.id, x).kind === 'shown').map(w => w.id).join();
            globalThis.__kinds = x => [...new Set(QwDisplay.WIDGETS.slice(1).map(w => w.id + ':' + __says(w.id, x).kind))].join();
            """);
        return page;
    }

    [Fact]
    public void The_table_names_every_module_the_whole_display_and_the_map()
    {
        var page = Models();
        Assert.Equal("full," + string.Join(',', Ids), page.Text("QwDisplay.WIDGETS.map(w => w.id).join()"));
        Assert.Equal("", page.Text("QwDisplay.MODULES.filter(m => !QwDisplay.widgetNamed(m.id)).map(m => m.id).join()"));
        // The desktop app copies this table: every row whole, and no window asked to open under its own least size.
        Assert.Equal("", page.Text("""
            QwDisplay.WIDGETS.filter(w => Object.keys(w).join() !== 'id,name,about,w,h,minW,minH,aspect,footing' || !w.name || !w.about
              || ![w.w, w.h, w.minW, w.minH].every(Number.isInteger) || w.minW > w.w || w.minH > w.h
              || !(w.aspect === null || w.aspect > 0) || !['ship', 'foot', 'both'].includes(w.footing)).map(w => w.id).join()
            """));
        // Which modules a footing offers is the display's own rule.
        Assert.Equal("", page.Text("QwDisplay.MODULES.filter(m => QwDisplay.widgetNamed(m.id).footing !== (m.ship && m.foot ? 'both' : m.ship ? 'ship' : 'foot')).map(m => m.id).join()"));
    }

    [Theory]
    [InlineData("cruise", "head,contract,flight,picture,protection,gauges,guns,power,map")]
    [InlineData("fight", "head,contract,flight,picture,protection,gauges,alerts,target,guns,power,map")]
    [InlineData("foot", "head,contract,picture,body,suit,gauges,map")]
    public void Each_widget_says_whether_it_has_anything_to_show(string situation, string shown) =>
        Assert.Equal(shown, Models().Text($"__shown(__frame('{situation}'))"));

    [Fact]
    public void The_quantum_widget_is_up_for_a_jump_and_its_end_and_not_for_a_drive_standing_ready()
    {
        var page = Models();
        page.Do("globalThis.__qt = (state, leg = null) => __says('quantum', __frame('cruise', __q(state), { quantumLeg: leg })).kind;");
        Assert.Equal("shown", page.Text("__qt('ALIGNING')"));
        Assert.Equal("shown", page.Text("__qt('TRAVELING')"));
        Assert.Equal("shown", page.Text("__qt('COOLDOWN')"));
        Assert.Equal("nothing", page.Text("__qt('IDLE')"));
        Assert.Equal("nothing", page.Text("__qt('OFF')"));
        page.Do("globalThis.__ended = ago => ({ from: 'Port Tressler', to: 'Everus Harbor', arrived: true, startedAt: new Date(Date.now() - 90000).toISOString(), endedAt: new Date(Date.now() - ago).toISOString() });");
        Assert.Equal("shown", page.Text("__qt('IDLE', __ended(3000))"));
        Assert.Equal("nothing", page.Text("__qt('IDLE', __ended(9000))"));
        // With nothing to report the card itself still stands, for a window being placed.
        Assert.Equal("null", page.Text("String(__says('quantum', __frame('cruise', __q('IDLE'))).line)"));
    }

    [Fact]
    public void Nothing_locked_tracked_or_lit_is_nothing_and_a_reader_that_is_off_is_said()
    {
        var page = Models();
        Assert.Equal("nothing|Nothing locked.", page.Text("(s => s.kind + '|' + s.line)(__says('target', __frame('cruise')))"));
        Assert.Equal("screen", page.Text("(() => { const x = __frame('cruise'); x.live = { enabled: false }; return __says('target', x).kind; })()"));
        Assert.Equal("nothing", page.Text("(() => { const x = __frame('cruise'); delete x.state.gameSays.contract; return __says('contract', x).kind; })()"));
        Assert.Equal("nothing", page.Text("__says('alerts', __frame('cruise')).kind"));
        Assert.Equal("Not in a ship.", page.Text("__says('flight', __frame('foot')).line"));
    }

    [Fact]
    public void A_closed_game_closes_them_all_and_missing_telemetry_is_said_by_those_that_need_it()
    {
        var page = Models();
        page.Do("globalThis.__x = __frame('cruise'); __x.state.gameState = 'closed';");
        Assert.DoesNotContain(page.Text("__kinds(__x)").Split(','), k => !k.EndsWith(":closed"));

        page.Do("__x = __frame('cruise'); __x.reading = { available: true, enabled: false, link: 'off' };");
        foreach (var id in Ids)
            Assert.Equal(id is "head" or "map" ? "shown" : "telemetry", page.Text($"__says('{id}', __x).kind"));
        Assert.Equal("Game telemetry is off. Settings turns it on.", page.Text("__says('guns', __x).line"));

        page.Do("__x = __frame('cruise'); __x.reading.link = 'connecting'; __x.reading.values = {};");
        Assert.Equal("telemetry", page.Text("__says('flight', __x).kind"));
        // In the menu the stream stops because the game stopped it: said as the menu.
        page.Do("__x.state.gameState = 'menu'; __x.state.game = {};");
        Assert.Equal("out|In the main menu.", page.Text("(s => s.kind + '|' + s.line)(__says('flight', __x))"));
        Assert.Equal("link", page.Text("__says('flight', __frame('cruise'), { lost: true }).kind"));
    }

    /// <summary>Said first and hidden after, once: a widget already hidden is not brought back by a loading screen.</summary>
    [Fact]
    public void A_source_that_stops_is_said_for_a_while_before_the_window_goes()
    {
        var page = Models();
        page.Do("globalThis.__step = (prev, kind, now) => QwDisplay.widgetStep(prev, { kind }, now); globalThis.__up = QwDisplay.widgetStep(null, { kind: 'shown' }, 0);");
        page.Do("globalThis.__t = __step(__up, 'telemetry', 1000);");
        Assert.True(page.Truth("__t.active"));
        Assert.True(page.Truth("__step(__t, 'telemetry', 1000 + QwDisplay.EXPLAIN_MS - 1).active"));
        Assert.False(page.Truth("__step(__t, 'telemetry', 1000 + QwDisplay.EXPLAIN_MS).active"));
        // One trouble turning into another does not start the clock again.
        Assert.False(page.Truth("__step(__t, 'out', 1000 + QwDisplay.EXPLAIN_MS).active"));
        // Hidden for having nothing, it stays hidden.
        Assert.False(page.Truth("__step(__step(__up, 'nothing', 0), 'telemetry', 1000).active"));
        // A page just opened explains itself, counted from the first answer rather than from connecting.
        Assert.True(page.Truth("__step(__step(null, 'connecting', 0), 'telemetry', 19000).active"));
        Assert.True(page.Truth("__step(__step(__step(null, 'connecting', 0), 'telemetry', 19000), 'telemetry', 30000).active"));
        Assert.False(page.Truth("__step(__up, 'closed', 0).active"));
    }

    /// <summary>The unit is the largest that keeps the arrangement inside, so a window of any shape clips nothing.</summary>
    [Fact]
    public void Every_window_shape_gets_the_arrangement_that_comes_out_largest()
    {
        var page = Models();
        Assert.Equal("", page.Text("""
            (() => { const faults = [];
              for (const w of QwDisplay.WIDGETS.slice(1)) for (const [W, H] of [[w.w, w.h], [w.w / 2, w.h / 2], [w.minW, w.minH], [1200, 60], [90, 900]]) for (const n of [1, 3, 4, 7]) {
                const f = QwDisplay.widgetFit(w.id, W, H, n);
                if (f.w * f.u > W + .01 || f.h * f.u > H + .01) faults.push(w.id + ' spills ' + W + 'x' + H);
                if (Math.abs(f.w * f.u - W) > .01 && Math.abs(f.h * f.u - H) > .01) faults.push(w.id + ' fills neither side');
              } return faults.join('\n'); })()
            """));
        Assert.Equal("row|column", page.Text("QwDisplay.widgetFit('quantum', 900, 90).layout + '|' + QwDisplay.widgetFit('quantum', 160, 480).layout"));
        Assert.True(page.Truth("(f => f.cols * f.rows >= 4)(QwDisplay.widgetFit('alerts', 360, 104))"));
    }

    [Fact]
    public void Feeds_that_are_off_or_closed_are_asked_only_to_see_them_come_back()
    {
        var page = Models();
        Assert.Equal("500", page.Text("QwDisplay.feedEvery('flight', 'telemetry', { reading: { enabled: true } })"));
        Assert.Equal("5000", page.Text("QwDisplay.feedEvery('flight', 'telemetry', { reading: { enabled: false } })"));
        Assert.Equal("5000", page.Text("QwDisplay.feedEvery('flight', 'telemetry', { closed: true })"));
        Assert.Equal("0", page.Text("QwDisplay.feedEvery('head', 'telemetry')"));
        Assert.Equal("2000|500", page.Text("QwDisplay.feedEvery('map', 'telemetry') + '|' + QwDisplay.feedEvery('map', 'telemetry', { jumping: true })"));
    }

    // ---------- the quantum card ----------

    [Fact]
    public void The_jump_is_from_where_to_where_how_far_and_how_long()
    {
        var page = Models();
        page.Do("""
            globalThis.__card = (values, leg) => { const x = __frame('cruise', values, { quantumLeg: leg });
              return QwDisplay.quantumCard(QwMfd.instrument('quantum', x.reading, null, null, Date.now()), QwMfd.instrument('fly', x.reading, null, x.flight)); };
            globalThis.__leg = { from: 'Port Tressler', system: 'Stanton', to: 'Everus Harbor', startedAt: new Date().toISOString(), startMetres: 40e9 };
            globalThis.__c = __card(__q('TRAVELING', { 'destination.display_name': 'Everus Harbor', eta_seconds: 83, remaining_distance_m: 10e9 }), __leg);
            """);
        Assert.Equal("Port Tressler|Everus Harbor|0.75|10.00 Gm|40.00 Gm|1:23|to go|58%", page.Text("[__c.from, __c.to, __c.progress, __c.left, __c.total, __c.big, __c.small, __c.fuel.text].join('|')"));

        page.Do("__c = __card(__q('ALIGNING', { spool_ratio: .8, calibration_ratio: .35 }), { ...__leg, from: null, to: null });");
        Assert.Equal("ALIGNING|80,35|Open space · Stanton|Not named|false", page.Text("[__c.big, __c.bars.map(b => b.p), __c.from, __c.to, __c.toNamed].join('|')"));

        // A ship that sends no quantum fuel has no gauge, never an empty one.
        page.Do("__c = __card({ ...__q('IDLE'), 'vehicle.state.flight.instruments.quantum_fuel': undefined }, null);");
        Assert.Equal("READY|null|null|No jump yet this session", page.Text("[__c.big, String(__c.fuel), String(__c.from), __c.small].join('|')"));
    }

    // ---------- the page ----------

    private static Page Widget(string id, string situation = "fight", bool host = true)
    {
        var page = new Page(search: "?widget=" + id);
        page.Load("display-core.js");
        page.Load("map-scene.js");
        page.Load("display-widget.js");
        page.Load("display-panel.js");
        page.Load("display.js", "bootDisplay();");
        page.Do($$"""
            globalThis.__posted = [];
            {{(host ? "window.chrome = { webview: { postMessage: m => __posted.push(m) } };" : "")}}
            globalThis.__x = QwDisplay.example('{{situation}}');
            globalThis.__show = x => { qwd.state = x.state; qwd.reading = x.reading; qwd.readAt = Date.now(); qwd.live = x.live; qwd.trail = x.trail; qwd.flight = x.flight; qww.okAt = Date.now(); renderWidget(); };
            window.innerWidth = 300; window.innerHeight = 260;
            loadScript = () => Promise.resolve();
            askWidget = () => {};
            bootDisplay();
            """);
        return page;
    }

    [Theory]
    [InlineData("head", "head", "Flying|In ")]
    [InlineData("contract", "head", "Covalex")]
    [InlineData("flight", "left", "186")]
    [InlineData("protection", "right", "58")]
    [InlineData("gauges", "gauges", "Guns ready")]
    [InlineData("alerts", "alerts", "MISSILE")]
    [InlineData("picture", "ship-cell", "")]
    [InlineData("target", "extra", "Cutlass Black")]
    [InlineData("guns", "extra", "ready")]
    [InlineData("power", "extra", "Coolers")]
    public void A_widget_draws_its_module_and_nothing_else(string id, string region, string words)
    {
        var page = Widget(id);
        page.Do("__show(__x);");
        Assert.Equal(region, page.Text("[...new Set(Object.values(REGION_NODES)), 'widget-quantum', 'widget-map'].filter(n => !$d(n).hidden).join()"));
        Assert.True(page.Truth("$d('settings-open').hidden && $d('message').hidden"));
        if (id is "head" or "contract")
            Assert.Equal(id == "head" ? "true|false" : "false|true", page.Text("!$d('headline').hidden + '|' + !$d('contract').hidden"));
        var said = page.Text(id switch { "picture" => "$d('ship-top').textContent", "head" => "$d('doing').textContent", "contract" => "$d('contract').textContent", _ => $"$d('{region}').textContent" });
        Assert.Contains(words.Split('|'), said.Contains);
        Assert.Equal($$"""[{"type":"qw-widget","widget":"{{id}}","active":true}]""", page.Text("JSON.stringify(__posted)"));
    }

    [Fact]
    public void On_foot_the_vitals_and_the_suit_are_the_ones_with_something_to_say()
    {
        var page = Widget("body", "foot");
        page.Do("__show(__x);");
        Assert.Contains("86", page.Text("$d('left').textContent"));
        Assert.Contains("94", page.Text("$d('right').textContent"));
        // The suit is a widget of its own.
        Assert.DoesNotContain("suit", page.Text("$d('right').textContent").ToLowerInvariant());
        page = Widget("suit", "foot");
        page.Do("__show(__x);");
        Assert.Contains("Suit fine", page.Text("$d('right').textContent"));
        Assert.True(page.Truth("$d('left').hidden"));
    }

    [Fact]
    public void The_host_is_told_once_per_change_and_a_browser_not_at_all()
    {
        var page = Widget("target");
        page.Do("__show(__x); __show(__x); __x.live.status.combat.target = null; __show(__x); __show(__x);");
        Assert.Equal("true,false", page.Text("__posted.map(p => p.active).join()"));
        Assert.Equal("Nothing locked.", page.Text("$d('message').textContent"));
        // Hidden by the host it draws nothing, and still says when there is something again.
        page.Do("document.hidden = true; __x = QwDisplay.example('fight'); __show(__x); document.hidden = false;");
        Assert.Equal("true,false,true", page.Text("__posted.map(p => p.active).join()"));

        page = Widget("target", host: false);
        page.Do("__show(__x);");
        Assert.Equal("0", page.Text("__posted.length"));
    }

    [Fact]
    public void An_unknown_name_is_explained_with_the_list_and_no_name_is_the_whole_display()
    {
        var page = Widget("speedo");
        Assert.Contains("no widget called “speedo”", page.Text("document.body.textContent"));
        Assert.Equal(15, page.Count("document.body.descendants().filter(n => n.tagName === 'a').length"));
        Assert.Equal("", page.Text("$d('display').dataset.widget || ''"));

        foreach (var search in new[] { "", "?widget=full", "?clear=1" })
        {
            page = new Page(search: search);
            page.Load("display-core.js");
            page.Load("display-widget.js");
        page.Load("display-panel.js");
            Assert.Equal("null", page.Text("String(widgetAsked())"));
        }
    }

    [Fact]
    public void A_widget_opens_no_stream_and_presses_nothing()
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "display-widget.js"));
        // Six streams would use up the connections every window of the app shares.
        Assert.DoesNotContain("new EventSource", source);
        Assert.DoesNotContain("startStream(", source);
        Assert.DoesNotContain("method:", source);
        Assert.DoesNotContain("viewer3d", source);
        Assert.DoesNotContain("app.js", source);
    }

    // ---------- the map's scene ----------

    private static Page Scene()
    {
        var page = Models();
        page.Do("""
            atlas = [
              { rawId: 'lor', name: 'Lorville', system: 'Stanton', body: 'Hurston', kind: 'City', visits: 4 },
              { rawId: 'lost', name: 'Perlman', system: 'Stanton', body: 'Hurston', kind: 'Outpost', visits: 0 },
              { rawId: 'leo', name: 'microTech LEO', system: 'Stanton', body: 'microTech', kind: 'Station', visits: 2 },
              { rawId: 'qv', name: 'QV Station', system: 'Stanton', body: null, kind: 'Station', visits: 1 } ];
            bodyPositions = { stanton: { Ita: { x: 12.83e9, y: 0.11e9, radius: 325000 }, Hurston: { x: 12.85e9, y: 0, radius: 1000000 }, microTech: { x: 22.4e9, y: 37.1e9, radius: 1000000 } } };
            mapPlaces = { stanton: { lorville: { x: 12.85e9, y: 0.0006e9, z: -0.0008e9 } } };
            mapSpread = { stanton: { 'QV Station': [10e9, 20e9] } };
            mapBands = { stanton: [{ inner: 19e9, outer: 20.5e9 }] };
            mapLandmarks = { stanton: [ { name: 'Nyx Gateway', type: 'Manmade', x: -62.3e9, y: 23.5e9, z: 20.2e9 }, { name: 'Port Tressler', type: 'Manmade', x: 22.401e9, y: 37.1e9, z: 0 } ] };
            globalThis.__data = { nodes: atlas, positions: bodyPositions, places: mapPlaces, bands: mapBands, spread: mapSpread, landmarks: mapLandmarks };
            globalThis.__scene = QwMapScene.model(__data, 'Stanton');
            globalThis.__where = (kind, place, chain, more = {}) => ({ where: { source: 'game', kind, place, system: 'Stanton System', chain, within: chain.slice(1, -1).reverse(), ...more } });
            globalThis.__here = (state, told = null) => QwMapScene.here(state, atlas, __scene, told);
            """);
        return page;
    }

    /// <summary>
    /// The scene was lifted out of app.js, which still has its own copy until
    /// it calls this one. Until then they are held to one answer.
    /// </summary>
    [Fact]
    public void The_scene_is_the_Map_pages_own()
    {
        var page = Scene();
        foreach (var part in new[] { "system", "reach", "bodies", "places", "unplaced", "landmarks", "bands", "colour", "density" })
            Assert.Equal(page.Text($"JSON.stringify(map3dModel(atlas, 'Stanton').{part})"), page.Text($"JSON.stringify(__scene.{part})"));
        Assert.Equal(page.Text("JSON.stringify([...map3dModel(atlas, 'Stanton').spots])"), page.Text("JSON.stringify([...__scene.spots])"));
        foreach (var table in new[] { "KIND_SHAPES", "PLAIN_MARK", "MAP_KIND_COLOURS", "SYSTEM_COLOURS", "BODY_TINTS" })
            Assert.Equal(page.Text($"JSON.stringify({table})"), page.Text($"JSON.stringify(QwMapScene.{table})"));
    }

    [Fact]
    public void The_marker_is_where_the_game_says_and_in_open_space_where_it_last_said()
    {
        var page = Scene();
        Assert.Equal("YOU ARE HERE|12850000000", page.Text("(h => h.spot.label + '|' + h.spot.x)(__here(__where('place', 'Lorville', ['Stanton System', 'Hurston', 'Lorville'])))"));
        // The star map has the spot where the atlas knows only the planet.
        Assert.Equal("YOU ARE HERE|22401000000", page.Text("(h => h.spot.label + '|' + h.spot.x)(__here(__where('place', 'Port Tressler', ['Stanton System', 'microTech', 'Port Tressler'])))"));
        Assert.Equal("YOU · somewhere at Hurston", page.Text("__here(__where('place', 'Perlman', ['Stanton System', 'Hurston', 'Perlman'])).spot.label"));
        Assert.Equal("YOU · somewhere at Hurston", page.Text("__here(__where('body', 'Hurston', ['Stanton System', 'Hurston'])).spot.label"));

        page.Do("globalThis.__space = __where('space', 'Open space', ['Stanton System', 'Open space'], { lastKnown: 'Lorville' });");
        Assert.Equal("LAST KNOWN PLACE|Open space|Last known: Lorville|true", page.Text("(h => [h.spot.label, h.title, h.note, h.last].join('|'))(__here(__space))"));
        // The last place the game itself named is newer than the log's.
        Assert.Equal("Last known: microTech LEO", page.Text("__here(__space, atlas[2]).note"));
        // Nothing known: no marker, and said.
        Assert.Equal("true|No place named since you left it", page.Text("(h => (h.spot === null) + '|' + h.note)(__here({ where: { ...__space.where, lastKnown: null } }))"));
        // A place that is not on the map is not put somewhere near.
        Assert.Equal("true|Not on this map", page.Text("(h => (h.spot === null) + '|' + h.note)(__here(__where('place', 'Nowhere', ['Stanton System', 'Nowhere'])))"));
        // The log's place says it is the log's.
        Assert.Contains("From the logs · low confidence", page.Text("__here({ locationId: 'lor', where: { source: 'log', kind: 'place', place: 'Lorville', system: 'Stanton', chain: ['Stanton', 'Hurston', 'Lorville'], within: ['Hurston', 'Stanton'], confidence: 'Low' } }).note"));
        // Another system's place is not drawn on this one.
        Assert.Equal("null", page.Text("String(__here({ where: { source: 'game', kind: 'place', place: 'Levski', system: 'Nyx System', chain: ['Nyx System', 'Levski'], within: [] } }))"));
    }

    [Fact]
    public void A_jump_is_a_line_between_two_places_the_map_has_or_no_line_and_why()
    {
        var page = Scene();
        page.Do("globalThis.__line = (jump, here = null) => QwMapScene.jumpLine({ phase: 'travelling', progress: .4, from: 'Port Tressler', to: 'Lorville', ...jump }, __scene, here);");
        Assert.Equal("0.4|null", page.Text("(l => l.travel.share + '|' + l.note)(__line({}))"));
        // A gateway is on the star map alone.
        Assert.Equal("-62300000000", page.Text("__line({ to: 'Nyx Gateway' }).travel.to.x"));
        Assert.Contains("No name was sent", page.Text("(l => l.travel === null ? l.note : 'a line')(__line({ to: null }))"));
        Assert.Contains("Not on this map", page.Text("(l => l.travel === null ? l.note : 'a line')(__line({ to: 'Somewhere Else' }))"));
        Assert.Equal("Drawn from the last known place", page.Text("__line({ from: null }, { x: 1, y: 2, z: 3 }).note"));
        Assert.Contains("not known", page.Text("(l => l.travel === null ? l.note : 'a line')(__line({ from: null }))"));
        Assert.Equal("null", page.Text("String(__line({ phase: 'idle' }).travel)"));
        Assert.Equal("Nyx|Stanton|null", page.Text("[QwMapScene.systemOf(__where('place', 'x', ['a']), { system: 'Nyx' }), QwMapScene.systemOf(__where('place', 'x', ['a'])), QwMapScene.systemOf({})].map(String).join('|')"));
    }

    [Fact]
    public void In_a_jump_the_ship_on_the_line_is_you()
    {
        var page = Scene();
        page.Load("display-widget.js");
        page.Load("display-panel.js");
        page.Do("""
            globalThis.qwd = { state: __where('place', 'Port Tressler', ['Stanton System', 'microTech', 'Port Tressler']) }; globalThis.sayd = QwMfd.say;
            mapw.data = __data;
            globalThis.__jump = { phase: 'travelling', progress: .4, from: 'Port Tressler', to: 'Lorville', system: 'Stanton', eta: '1:23', left: '9 Gm' };
            """);
        Assert.Equal("YOU ARE HERE", page.Text("mapFrame(null).here.label"));
        Assert.Equal("null|0.4|1:23", page.Text("(f => [String(f.here), f.travel.share, f.card.clock].join('|'))(mapFrame(__jump))"));
        Assert.Equal("LAST KNOWN PLACE", page.Text("mapFrame({ ...__jump, to: null }).here.label"));
        page.Do("qwd.state = {};");
        Assert.Equal("null", page.Text("String(mapFrame(null))"));
    }
}
