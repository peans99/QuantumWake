namespace Quantumwake.WebTests;

/// <summary>
/// The cockpit display (1.4.17, web/display.html): the second-screen page that
/// draws the ship and what it can still take, laid out by the window's shape.
/// Its models live in display-core.js and are checked here in the same engine
/// as app.js, so where the display and the Now page say the same thing (the
/// headline, the motion) they are held to saying it the same way.
/// </summary>
public sealed class CockpitDisplayTests
{
    private const string Flying = """
        {"vehicle.state.class_name":"ANVL_Hornet_F7C_Mk2","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED","vehicle.state.type":"SPACESHIP",
         "vehicle.state.flight.state.gear":"RETRACTED","vehicle.state.master_mode.mode":"SCM",
         "vehicle.state.flight.instruments.speed":212,"vehicle.state.flight.instruments.radar_altitude":1400,
         "vehicle.state.flight.instruments.vertical_speed_indicator":3.2,"vehicle.state.flight.instruments.heading":284,
         "vehicle.state.shields.level":0.75,"vehicle.state.power.shield_generators":true,
         "vehicle.state.shields.faces[0]":0.62,"vehicle.state.shields.faces[1]":1,"vehicle.state.shields.faces[2]":1,"vehicle.state.shields.faces[3]":0.38,
         "vehicle.state.health":0.64,"vehicle.state.annunciators.misl":"MAJOR_FLASHING","vehicle.state.annunciators.cool":"MINOR_ON",
         "weapons.countermeasures[0].type":"DECOY","weapons.countermeasures[0].amount":12}
        """;

    private const string OnFoot = """
        {"actor.state.locomotion":"WALKING","actor.vitals.health.current":0.92,"actor.vitals.heart_rate":88,
         "actor.vitals.oxygen":0.97,"actor.vitals.hydration":0.9,"actor.vitals.nutrition":0.8,"actor.state.crime_stat":2}
        """;

    private const string State = """
        { connected:true, inGame:true, gameRunning:true, location:'Lorville', locationBody:'Hurston', locationSystem:'Stanton',
          confidence:'high', ship:'Anvil F7C Hornet Mk II', situation:'flight', handle:'Citizen', deaths:0, incapacitations:0, recentEvents:[],
          shipFacts:{class:'ANVL_Hornet_F7C_Mk2', name:'Anvil F7C Hornet Mk II', maker:'Anvil Aerospace', makerFrom:'files', picture:true, kind:'Spaceship'},
          seat:{where:'ship',warnings:[],attention:[]},
          gameSays:{place:['Stanton','Hurston','Lorville'], law:'Hurston Dynamics', armistice:true, crimeStat:0,
            contract:{title:'Deliver 12 SCU of medical supplies', giver:'Covalex', objective:'Pick up the cargo at HDMS-Edmond', done:1, total:3}} }
        """;

    private static Page Display(string values = Flying, string state = State)
    {
        var page = new Page();
        page.Load("display-core.js");
        page.Do($$"""
            telemetryState = { available: true, enabled: true };
            nowState = {{state}};
            instrumentsReading = { available: true, enabled: true, link: 'streaming', ageMs: 30, values: {{values}}, lit: {}, figures: {} };
            instrumentsReadAt = Date.now();
            globalThis.__reading = () => ({ available: true, enabled: true, link: 'streaming', ageMs: 30, values: {{values}}, lit: {}, figures: {} });
            globalThis.__model = (extra = {}) => QwDisplay.model({ state: nowState, telemetry: __reading(), flight: QwMfd.flightIdle(), ...extra });
            """);
        return page;
    }

    [Theory]
    [InlineData(1920, 1080, "wide")]
    [InlineData(2560, 1440, "wide")]
    [InlineData(3440, 1440, "wide")]
    [InlineData(1920, 320, "strip")]
    [InlineData(2560, 720, "strip")]
    [InlineData(480, 480, "square")]
    [InlineData(1024, 900, "square")]
    [InlineData(600, 400, "square")]
    [InlineData(390, 844, "tall")]
    [InlineData(820, 1180, "tall")]
    public void The_window_shape_picks_the_layout(int width, int height, string shape)
    {
        Assert.Equal(shape, Display().Text($"QwDisplay.shape({width}, {height})"));
    }

    [Fact]
    public void The_headline_says_what_the_Now_page_says()
    {
        var page = Display();
        page.Do("globalThis.__now = () => nowHeadlineModel(nowState, nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt));");
        Assert.Equal("Flying the F7C Hornet Mk II", page.Text("QwDisplay.headline(nowState).text"));
        Assert.Equal(page.Text("__now().headline"), page.Text("QwDisplay.headline(nowState).text"));
        Assert.Equal("Anvil Aerospace", page.Text("QwDisplay.headline(nowState).maker"));

        page.Do("nowState.situation = 'foot'; nowState.seat = { where: 'on-foot', warnings: [], attention: [] };");
        Assert.Equal("On foot in Lorville", page.Text("QwDisplay.headline(nowState).text"));
        Assert.Equal(page.Text("__now().headline"), page.Text("QwDisplay.headline(nowState).text"));
    }

    [Fact]
    public void The_motion_is_the_Now_panels_own_model()
    {
        var page = Display();
        foreach (var input in new[] { "{speed:212,ratio:.3,climb:3.2,boost:false,heading:284}", "{speed:900,ratio:.9,climb:-25,boost:true,heading:null}", "{speed:0,ratio:0,climb:0,boost:true,heading:10}" })
            foreach (var look in new[] { "", "still" })
                Assert.Equal(page.Text($"JSON.stringify(nowMotionModel({input}, '{look}'))"), page.Text($"JSON.stringify(QwMfd.motion({input}, '{look}'))"));
        Assert.Equal("ship", page.Text("__model().mode"));
        Assert.Equal("1", page.Text("String(__model().motion.climb)"));
        Assert.Equal("0", page.Text("String(__model({ look: 'still' }).motion.band)"));
    }

    [Fact]
    public void A_live_frame_outweighs_a_log_that_says_the_game_is_closed()
    {
        // The server's word is the game's process and its log; a frame
        // streaming now is the game itself saying it runs.
        var page = Display();
        page.Do("nowState.gameRunning = false;");
        Assert.Equal("ship", page.Text("__model().mode"));
        Assert.Equal("false", page.Text("String(__model().head.closed)"));
        Assert.Equal("Deliver 12 SCU of medical supplies", page.Text("__model().contract.title"));

        // With nothing streaming, closed is closed: no ship, no contract, and a sentence saying why.
        Assert.Equal("none", page.Text("QwDisplay.model({ state: nowState, telemetry: { available: true, enabled: true, link: 'waiting', values: {} } }).mode"));
        Assert.Contains("game is closed", page.Text("QwDisplay.model({ state: nowState, telemetry: { available: true, enabled: true, link: 'waiting', values: {} } }).message"));
        Assert.Equal("null", page.Text("String(QwDisplay.model({ state: nowState, telemetry: { available: true, enabled: true, link: 'waiting', values: {} } }).contract)"));
    }

    [Fact]
    public void Before_the_first_answer_it_says_it_is_connecting_not_that_nothing_is_there()
    {
        var page = Display();
        Assert.Equal("none", page.Text("QwDisplay.model({ state: nowState }).mode"));
        Assert.Contains("Connecting", page.Text("QwDisplay.model({ state: nowState }).message"));
    }

    [Fact]
    public void The_contract_shows_only_while_one_is_tracked()
    {
        var page = Display();
        Assert.Equal("1|3", page.Text("(() => { const c = __model().contract; return c.done + '|' + c.total; })()"));
        page.Do("delete nowState.gameSays.contract;");
        Assert.Equal("null", page.Text("String(__model().contract)"));
    }

    [Fact]
    public void Lamps_come_most_serious_first_and_gear_up_low_joins_them()
    {
        var page = Display();
        Assert.Equal("warning|caution", page.Text("__model().alerts.lit.map(a => a.level).join('|')"));
        Assert.Equal("true", page.Text("String(__model().alerts.lit[0].flash)"));
    }

    [Fact]
    public void On_foot_draws_the_body_and_leaves_the_crime_stat_to_the_headline()
    {
        var page = Display(OnFoot, State.Replace("situation:'flight'", "situation:'foot'").Replace("seat:{where:'ship'", "seat:{where:'on-foot'"));
        Assert.Equal("foot", page.Text("__model().mode"));
        Assert.DoesNotContain("CS", page.Text("__model().alerts.lit.map(a => a.name).join('|')"));
    }

    [Fact]
    public void A_reading_not_sent_is_not_drawn()
    {
        // No height in the frame: no altitude and no climb, never a zero.
        var page = Display(Flying.Replace("\"vehicle.state.flight.instruments.radar_altitude\":1400,", "").Replace("\"vehicle.state.flight.instruments.vertical_speed_indicator\":3.2,", ""));
        Assert.Equal("null", page.Text("String(QwDisplay.motionInput(__model().fly, __reading().values).climb)"));
    }

    [Fact]
    public void The_page_draws_every_module_and_never_presses_anything()
    {
        var page = Display();
        page.Do("window.innerWidth = 1920; window.innerHeight = 1080;");
        page.Load("display.js", "bootDisplay();");
        page.Do("qwd.state = nowState; qwd.reading = __reading(); qwd.readAt = Date.now(); applyShape(); render();");
        Assert.Equal("wide", page.Text("$d('display').dataset.shape"));
        Assert.Equal("ship", page.Text("$d('display').dataset.mode"));
        Assert.Contains("212", page.Text("$d('left').textContent"));
        Assert.Contains("75", page.Text("$d('right').textContent"));
        Assert.Contains("Covalex", page.Text("$d('contract').textContent"));
        Assert.Contains("MISSILE", page.Text("$d('alerts').textContent").ToUpperInvariant());

        // Telemetry may redraw; it must never trigger a game action. The one
        // write the page makes is saving a layout of its own modules (1.4.41),
        // and there is no game route in it at all.
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "display.js"));
        var writes = source.Split('\n').Where(line => line.Contains("method:")).ToList();
        Assert.Single(writes);
        Assert.Contains("'/api/display/layouts'", writes[0]);
        Assert.DoesNotContain("/api/game", source);
        Assert.DoesNotContain("app.js", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "display.html")));
    }

    // ---------- modules and situations (1.4.41) ----------

    /// <summary>
    /// "Select different cockpit modules, some adapting depending on what the
    /// user is doing, like on foot, in ship" (Nicolas, 2026-12-20). Quantum
    /// Wake's set for each situation is the display as it was, so a pilot who
    /// never opens the settings sees nothing move: the same modules, and the
    /// same grid the stylesheet used to fix.
    /// </summary>
    [Fact]
    public void Quantum_Wakes_set_is_the_display_as_it_was_in_every_shape()
    {
        var page = Display();
        const string ship = "head,contract,flight,quantum,picture,protection,gauges,alerts";
        foreach (var situation in new[] { "cruise", "fight", "landing" })
            Assert.Equal(ship, page.Text($"QwDisplay.selection(null, '{situation}').join()"));
        Assert.Equal("head,contract,picture,body,suit,gauges,alerts", page.Text("QwDisplay.selection(null, 'foot').join()"));

        page.Do("globalThis.__all = { head: 1, left: 1, ship: 1, right: 1, gauges: 1, alerts: 1 };");
        Assert.Equal("minmax(0, 1fr) calc(var(--u) * 48) minmax(0, 1fr)|calc(var(--u) * 12) minmax(0, 1fr) calc(var(--u) * 14) calc(var(--u) * 5)|\"head head head\" \"left ship right\" \"gauges gauges gauges\" \"alerts alerts alerts\"",
            page.Text("(g => [g.columns, g.rows, g.areas].join('|'))(QwDisplay.grid('wide', __all))"));
        Assert.Equal("calc(var(--u) * 27) auto auto auto minmax(calc(var(--u) * 24), 1fr) calc(var(--u) * 22)|calc(var(--u) * 27)|\"ship left right gauges head alerts\"",
            page.Text("(g => [g.columns, g.rows, g.areas].join('|'))(QwDisplay.grid('strip', __all))"));
        Assert.Equal("calc(var(--u) * 28) auto auto minmax(0, 1fr) calc(var(--u) * 22)|auto minmax(0, 1fr)|\"head head head head head\" \"ship left right gauges alerts\"",
            page.Text("(g => [g.columns, g.rows, g.areas].join('|'))(QwDisplay.grid('strip', __all, { deep: true }))"));
        Assert.Equal("auto minmax(0, 1fr) auto auto auto|\"head head\" \"ship ship\" \"left right\" \"gauges gauges\" \"alerts alerts\"",
            page.Text("(g => [g.rows, g.areas].join('|'))(QwDisplay.grid('tall', __all))"));
        Assert.Equal("auto minmax(0, 1fr) auto|\"head\" \"packed\" \"alerts\"",
            page.Text("(g => [g.rows, g.areas].join('|'))(QwDisplay.grid('square', { head: 1, packed: 1, alerts: 1 }))"));
    }

    /// <summary>
    /// Every selection in every shape: a region with nothing in it takes no
    /// track, every region that has something gets one, each row of the
    /// template is as wide as the columns, and something takes the leftover
    /// room so the grid fills the window rather than huddling in a corner -
    /// or, in a strip with nothing made to stretch, the set is kept together
    /// in the middle (1.4.43).
    /// </summary>
    [Fact]
    public void Any_selection_in_any_shape_leaves_no_hole()
    {
        var page = Display();
        var faults = page.Text("""
            (() => {
              const faults = [];
              const check = (shape, regions, opts = {}) => {
                for (let bits = 0; bits < 1 << regions.length; bits++) {
                  const present = {};
                  regions.forEach((r, i) => { if (bits & 1 << i) present[r] = true; });
                  const g = QwDisplay.grid(shape, present, opts);
                  const rows = g.areas.match(/"[^"]*"/g).map(r => r.slice(1, -1).split(' '));
                  // Tracks split on the spaces outside brackets: minmax(calc(...), 1fr) is one.
                  const tracks = text => { const out = ['']; let depth = 0;
                    for (const ch of text) { depth += ch === '(' ? 1 : ch === ')' ? -1 : 0; if (ch === ' ' && !depth) out.push(''); else out[out.length - 1] += ch; }
                    return out.filter(Boolean); };
                  const named = new Set(rows.flat().filter(n => n !== 'mid'));
                  const want = regions.filter(r => present[r]);
                  const name = `${shape}${opts.deep ? '-deep' : ''} ${want.join('+') || 'nothing'}`;
                  if (want.some(r => !named.has(r)) || [...named].some(n => !present[n])) faults.push(name + ': regions ' + [...named].join('+'));
                  if (rows.length !== tracks(g.rows).length) faults.push(name + ': rows');
                  if (rows.some(r => r.length !== tracks(g.columns).length)) faults.push(name + ': ragged');
                  if (!/1fr/.test(g.rows + ' ' + g.columns) && g.justify !== 'center') faults.push(name + ': nothing grows');
                  if (g.justify === 'center' && /1fr/.test(g.columns)) faults.push(name + ': centred and stretched');
                  if (!/^\d+ \/ \d+ \/ \d+ \/ -?\d+$/.test(g.message)) faults.push(name + ': message ' + g.message);
                }
              };
              check('wide', ['head', 'left', 'ship', 'right', 'extra', 'gauges', 'alerts']);
              check('strip', ['head', 'left', 'ship', 'right', 'extra', 'gauges', 'alerts']);
              check('strip', ['head', 'left', 'ship', 'right', 'extra', 'gauges', 'alerts'], { deep: true });
              check('tall', ['head', 'left', 'ship', 'right', 'extra', 'gauges', 'alerts']);
              check('square', ['head', 'packed', 'extra', 'alerts']);
              return faults.slice(0, 12).join('\n');
            })()
            """);
        Assert.Equal("", faults);
    }

    /// <summary>
    /// On foot in a 1920 strip with only the figure, the vitals and the lamp
    /// line, the stretched vitals column put the lamps 1,100 px from them
    /// (1.4.41). Nothing in that set is made to stretch, so it sits together.
    /// </summary>
    [Fact]
    public void A_strip_of_readings_and_lamps_alone_sits_together_in_the_middle()
    {
        var page = Display();
        page.Do("globalThis.__g = (present, deep) => QwDisplay.grid('strip', present, { deep: !!deep });");

        Assert.Equal("center", page.Text("__g({ ship: 1, left: 1, right: 1, alerts: 1 }).justify"));
        Assert.DoesNotContain("1fr", page.Text("__g({ ship: 1, left: 1, right: 1, alerts: 1 }).columns"));
        // Gauges, cards or the headline stretch as they did, and so does anything alone.
        Assert.Equal("", page.Text("__g({ ship: 1, left: 1, gauges: 1, alerts: 1 }).justify"));
        Assert.Equal("", page.Text("__g({ ship: 1, left: 1, extra: 1 }).justify"));
        Assert.Equal("", page.Text("__g({ head: 1, left: 1, alerts: 1 }).justify"));
        Assert.Equal("", page.Text("__g({ alerts: 1 }).justify"));
        Assert.Contains("1fr", page.Text("__g({ alerts: 1 }).columns"));
        // A deep strip's headline has its own row and stretches nothing in this one.
        Assert.Equal("center", page.Text("__g({ head: 1, left: 1, alerts: 1 }, true).justify"));
        // The other shapes are untouched.
        Assert.True(page.Truth("QwDisplay.grid('wide', { left: 1, alerts: 1 }).justify === undefined"));
    }

    /// <summary>
    /// A phone has no room beside the panel (1.4.43): it becomes a sheet
    /// below and the display is drawn above it, where until now the panel
    /// covered the display and a tick could not be seen.
    /// </summary>
    [Fact]
    public void On_a_narrow_screen_the_settings_are_a_sheet_under_the_display()
    {
        var page = Display();
        page.Do("window.innerWidth = 390; window.innerHeight = 844;");
        page.Load("display.js", "bootDisplay();");
        // The stub's style keeps no custom properties, so the scale is caught as it is set.
        page.Do("globalThis.__k = null; document.body.style.setProperty = (name, value) => { if (name === '--k') __k = value; };");
        page.Do("openSettings();");
        Assert.True(page.Truth("document.body.classList.contains('setting-below')"));
        Assert.False(page.Truth("document.body.classList.contains('setting')"));
        Assert.True(page.Truth("$d('settings').classList.contains('below')"));
        Assert.Equal("0.4", page.Text("__k"));

        page.Do("closeSettings();");
        Assert.False(page.Truth("document.body.classList.contains('setting-below')"));
        Assert.Equal("1", page.Text("__k"));

        // With room beside, it is beside as before.
        page.Do("window.innerWidth = 1600; window.innerHeight = 900; openSettings();");
        Assert.True(page.Truth("document.body.classList.contains('setting')"));
        Assert.False(page.Truth("$d('settings').classList.contains('below')"));
    }

    [Fact]
    public void A_set_saved_for_the_fight_leaves_the_others_to_Quantum_Wake()
    {
        var page = Display();
        page.Do("globalThis.__layout = { name: 'Desk', situations: { fight: ['target', 'picture', 'alerts'], foot: [], cruise: ['body', 'bogus', 'head', 'head'] } };");
        // In the modules' own order, whatever order they were ticked in.
        Assert.Equal("picture,alerts,target", page.Text("QwDisplay.selection(__layout, 'fight').join()"));
        Assert.Equal("head,contract,flight,quantum,picture,protection,gauges,alerts", page.Text("QwDisplay.selection(__layout, 'landing').join()"));
        // Everything unticked on foot is the pilot's choice, not a reason to fall back.
        Assert.Equal("", page.Text("QwDisplay.selection(__layout, 'foot').join()"));
        // An id the ship does not offer, or one nobody knows, is ignored.
        Assert.Equal("head", page.Text("QwDisplay.selection(__layout, 'cruise').join()"));
        Assert.False(page.Truth("QwDisplay.isDefault(__layout, 'fight')"));
        Assert.True(page.Truth("QwDisplay.isDefault(__layout, 'landing')"));
        // The new cards are offered in a ship and not on foot.
        Assert.Contains("target", page.Text("QwDisplay.modulesFor('fight').map(m => m.id).join()"));
        Assert.DoesNotContain("target", page.Text("QwDisplay.modulesFor('foot').map(m => m.id).join()"));
        Assert.Equal("You", page.Text("QwDisplay.modulesFor('foot').find(m => m.id === 'picture').name"));
    }

    [Fact]
    public void The_situation_is_the_flight_view_or_the_footing()
    {
        var page = Display();
        foreach (var situation in new[] { "cruise", "fight", "landing", "foot" })
            Assert.Equal(situation, page.Text($$"""
                (() => { const x = QwDisplay.example('{{situation}}');
                  const m = QwDisplay.model({ state: x.state, telemetry: x.reading, flight: QwMfd.flightStep(x.flight, { telemetry: x.reading, locked: !!x.live.status.combat.target }), live: x.live });
                  return QwDisplay.situationOf(m); })()
                """));
        // With nothing to read, the ship's set stands.
        Assert.Equal("cruise", page.Text("QwDisplay.situationOf(QwDisplay.model({ state: nowState }))"));
    }

    /// <summary>
    /// The cards say what they read, and when they read nothing, why: the lock
    /// is the screen reader's (which since 1.4.24 waits for two reads), never
    /// the stream's, and a ship that sends no power switches is said to send
    /// none rather than drawn with every system off.
    /// </summary>
    [Fact]
    public void The_cards_say_what_they_read_and_why_they_read_nothing()
    {
        var page = Display();
        Assert.Equal("unknown", page.Text("QwDisplay.targetCard(undefined).state"));
        Assert.Equal("off", page.Text("QwDisplay.targetCard({ enabled: false }).state"));
        Assert.Equal("none", page.Text("QwDisplay.targetCard({ enabled: true, status: {} }).state"));
        page.Do("globalThis.__lock = t => QwDisplay.targetCard({ enabled: true, status: { combat: { target: { stance: 'hostile', rangeKm: 1.84, speedMs: 176, hull: 'damaged', em: 9800, ir: 6200, crossSection: 14500, candidates: [], ...t } } } }, [{ km: 2.1, at: 0 }, { km: 1.84, at: 3000 }]);");
        Assert.Equal("Cutlass Black|false|closing|87", page.Text("(c => [c.name, c.guessed, c.closure.dir, c.closure.rate].join('|'))(__lock({ name: 'Cutlass Black' }))"));
        Assert.Equal("Likely Gladius · 64%|true", page.Text("(c => [c.name, c.guessed].join('|'))(__lock({ candidates: [{ name: 'Gladius', chance: 0.64 }] }))"));

        Assert.False(page.Truth("QwDisplay.powerCard({ 'vehicle.state.class_name': 'X' }, null).sent"));
        Assert.Equal("Engines,Shields", page.Text("QwDisplay.powerCard({ 'vehicle.state.power.engines': true, 'vehicle.state.power.shield_generators': true, 'vehicle.state.power.weapons': false }, null).systems.filter(s => s.on).map(s => s.name).join()"));
    }

    /// <summary>
    /// The Target card draws the hull by its own outline (1.4.48), the game's
    /// icon or the trace of its model, under the Target page's rule: only a
    /// class the reader gave, a printed name or a guess at 60% or better, and
    /// a guess drawn fainter, as the "Likely" beside it says.
    /// </summary>
    [Fact]
    public void The_target_card_draws_the_hull_by_its_outline_and_a_guess_fainter()
    {
        var page = DisplayPage();
        page.Do("""
            globalThis.__card = t => targetCardNode({ state: 'locked', signature: [], ...t });
            globalThis.__pic = t => __card(t).byClass('hull-pic')[0];
            """);
        Assert.Equal("/api/fleet/outline/RSI_Hermes", page.Text("__pic({ name: 'Hermes', cls: 'RSI_Hermes', guessed: false }).src"));
        Assert.Equal("hull-pic", page.Text("__pic({ name: 'Hermes', cls: 'RSI_Hermes', guessed: false }).className"));
        Assert.Equal("hull-pic guess", page.Text("__pic({ name: 'Likely Hermes · 72%', cls: 'RSI_Hermes', guessed: true }).className"));
        // Odds too close to name one hull: no class, no picture, the words only.
        Assert.Equal(0, page.Count("__card({ name: 'Likely Hermes · 41%', cls: null, guessed: true }).byClass('hull-pic').length"));
    }

    private static Page DisplayPage(string situation = "fight")
    {
        var page = Display();
        page.Do("window.innerWidth = 1920; window.innerHeight = 1080;");
        page.Load("display.js", "bootDisplay();");
        page.Do($$"""
            globalThis.__x = QwDisplay.example('{{situation}}');
            qwd.state = __x.state; qwd.reading = __x.reading; qwd.readAt = Date.now(); qwd.live = __x.live;
            loadLayoutChoice(); wireSettings();
            """);
        return page;
    }

    [Fact]
    public void A_module_switched_off_gives_its_room_to_the_others()
    {
        var page = DisplayPage();
        page.Do("""
            localStorage.setItem('qw-display-own', JSON.stringify({ name: 'Focus', situations: { fight: ['picture', 'protection', 'target', 'alerts'] } }));
            localStorage.setItem('qw-display-layout', OWN_PICK);
            loadLayoutChoice(); applyShape(); render();
            """);
        Assert.Equal("fight", page.Text("$d('display').dataset.situation"));
        // No flight readings, no headline, no gauges: their tracks are gone, not empty.
        Assert.Equal("\"ship right extra\" \"alerts alerts alerts\"", page.Text("$d('display').style.gridTemplateAreas"));
        Assert.True(page.Truth("$d('left').hidden"));
        Assert.True(page.Truth("$d('head').hidden"));
        Assert.True(page.Truth("$d('gauges').hidden"));
        Assert.Contains("Cutlass Black", page.Text("$d('extra').textContent"));
        Assert.Contains("HOSTILE", page.Text("$d('extra').textContent"));
        Assert.Contains("58", page.Text("$d('right').textContent"));
        // Nothing about the example is said: these are the game's own readings here.
        Assert.True(page.Truth("$d('example').hidden"));
    }

    /// <summary>
    /// The settings draw the situation being set, so each tick shows at once;
    /// one the game is not in is drawn from an example and the display says
    /// EXAMPLE over it. Saved, the layout goes to the app with only the
    /// situations the pilot changed.
    /// </summary>
    [Fact]
    public void The_settings_preview_a_situation_and_save_only_what_changed()
    {
        var page = DisplayPage("cruise");
        page.Serve("/api/display/layouts", """{"layouts":[]}""");
        page.Do("applyShape(); render(); $d('settings-open').click();");
        Assert.Equal("cruise", page.Text("$d('display').dataset.situation"));
        Assert.True(page.Truth("$d('example').hidden"));

        page.Do("$d('set-situations').fire('click', { target: { dataset: { situation: 'fight' } } });");
        Assert.Equal("fight", page.Text("$d('display').dataset.situation"));
        Assert.Contains("EXAMPLE", page.Text("$d('example').textContent"));
        Assert.True(page.Truth("$d('extra').hidden"));

        page.Do("$d('set-modules').fire('change', { target: { dataset: { module: 'target' }, checked: true } });");
        Assert.False(page.Truth("$d('extra').hidden"));
        Assert.Contains("Cutlass Black", page.Text("$d('extra').textContent"));
        Assert.Equal("Discard and close", page.Text("$d('set-close').textContent"));

        page.Do("$d('set-name').value = 'Desk fight'; $d('set-save').click();");
        var posted = page.Text("JSON.stringify(JSON.parse(__fetch.calls.filter(c => c.url === '/api/display/layouts' && c.method === 'POST').pop().body).layouts)");
        Assert.Equal("""[{"name":"Desk fight","situations":{"fight":["head","contract","flight","quantum","picture","protection","gauges","alerts","target"]}}]""", posted);
        Assert.Equal("Desk fight", page.Text("qwd.pick"));
        Assert.Equal("Close", page.Text("$d('set-close').textContent"));

        // Closed, the game's own situation is drawn again, and nothing is an example.
        page.Do("$d('set-close').click();");
        Assert.Equal("cruise", page.Text("$d('display').dataset.situation"));
        Assert.True(page.Truth("$d('example').hidden"));
    }

    [Fact]
    public void A_screen_that_cannot_save_keeps_its_own()
    {
        var page = DisplayPage("foot");
        page.Fail("/api/display/layouts", 403, """{"message":"read-only"}""");
        page.Do("""
            applyShape(); render(); $d('settings-open').click();
            $d('set-modules').fire('change', { target: { dataset: { module: 'picture' }, checked: false } });
            $d('set-name').value = 'Tablet'; $d('set-save').click();
            """);
        Assert.Equal("""{"name":"Tablet","situations":{"foot":["head","contract","body","suit","gauges","alerts"]}}""", page.Text("localStorage.getItem('qw-display-own')"));
        Assert.True(page.Truth("qwd.pick === OWN_PICK"));
        Assert.Contains("This screen’s own", page.Text("$d('set-note').textContent"));
        Assert.Contains("This screen’s own", page.Text("$d('set-layout').options.map(o => o.textContent).join('|')"));
        // Worn: the figure is gone and its room with it.
        Assert.True(page.Truth("$d('ship-cell').hidden"));
    }

    /// <summary>
    /// The 3D look is drawn for the box it was mounted in, and the hull does
    /// not change when the window does, so draw3d keeps the view: a resize
    /// has to measure and frame it again, or the canvas is stretched from
    /// the old size. Within one shape too: a wide window made wider is still
    /// wide.
    /// </summary>
    [Fact]
    public void A_resized_window_frames_the_kept_model_again()
    {
        var page = Display();
        page.Do("window.innerWidth = 1920; window.innerHeight = 1080;");
        page.Load("display.js", "bootDisplay();");
        page.Do("""
            qwd.settings.look = '3d';
            window.WebGL2RenderingContext = function () {};
            globalThis.__fits = [];
            // Mounted already, for the hull the telemetry names, so draw3d keeps it.
            model3d = { cls: 'ANVL_Hornet_F7C_Mk2', view: { resize: () => __fits.push('resize'), frameTop: () => __fits.push('frame') } };
            qwd.state = nowState; qwd.reading = __reading(); qwd.readAt = Date.now(); applyShape(); render();
            __fits.length = 0;
            window.innerWidth = 2400; applyShape();
            """);
        Assert.Equal("wide", page.Text("$d('display').dataset.shape"));
        Assert.Equal("resize,frame", page.Text("__fits.join()"));

        page.Do("window.innerWidth = 1920; window.innerHeight = 400; applyShape();");
        Assert.Equal("strip", page.Text("$d('display').dataset.shape"));
        Assert.Equal("resize,frame,resize,frame", page.Text("__fits.join()"));

        // A view already let go is left alone.
        page.Do("model3d.view.disposed = true; applyShape();");
        Assert.Equal(4, (int)page.Number("__fits.length"));
    }

    /// <summary>
    /// See-through (1.4.35) is the desktop window's to ask for, by the URL:
    /// a browser or a tablet keeps the opaque page, since a clear page with
    /// nothing behind it is only a black one.
    /// </summary>
    [Fact]
    public void Only_the_url_makes_the_page_see_through()
    {
        foreach (var (search, clear) in new[] { ("", false), ("?clear=1", true), ("?clear=0", false), ("?still=1", false) })
        {
            var page = Display();
            page.Do($"window.innerWidth = 1920; window.innerHeight = 1080; location.search = '{search}';");
            page.Load("display.js", "bootDisplay();");
            page.Do("loadSettings();");
            Assert.Equal(clear, page.Truth("document.documentElement.classList.contains('clear')"));
        }
        // A saved setting cannot make a tablet see-through.
        Assert.DoesNotContain("saved.clear", File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "display.js")));
    }

    /// <summary>
    /// The ring's hull is asked for by the outline route, which answers with
    /// a hull's own icon or one traced from its model (1.4.37), out of the
    /// cockpit too: a parked Mk V, whose files carry no icon of its own, is
    /// asked for rather than drawn as the generic fighter.
    /// </summary>
    [Fact]
    public void The_ring_asks_for_the_hulls_own_outline_even_with_no_icon_in_the_files()
    {
        var page = Display();
        page.Do("window.innerWidth = 1920; window.innerHeight = 1080;");
        page.Load("display.js", "bootDisplay();");
        page.Do("""
            qwd.state = { ...nowState, situation: null, seat: null,
              shipFacts: { class: 'RSI_Constellation_Mk5_Centaurus', name: 'RSI Constellation Mk V Centaurus', maker: 'Roberts Space Industries', makerFrom: 'files', picture: false, kind: 'Spaceship' } };
            qwd.reading = { available: true, enabled: true, link: 'streaming', ageMs: 30, values: {}, lit: {}, figures: {} }; qwd.readAt = Date.now();
            applyShape(); render();
            """);
        Assert.Equal("none", page.Text("$d('display').dataset.mode"));
        Assert.Contains("/api/fleet/outline/RSI_Constellation_Mk5_Centaurus", page.Text("$d('hull').querySelector('image')?.getAttribute('href')"));
    }

    // ---------- pre-release review, 1.4.55 ----------

    /// <summary>A dive at 80 m with the gear up: PULL UP, GEAR UP and the missile lamp all lit.</summary>
    private static readonly string Diving = Flying
        .Replace("\"vehicle.state.flight.instruments.radar_altitude\":1400", "\"vehicle.state.flight.instruments.radar_altitude\":80")
        .Replace("\"vehicle.state.flight.instruments.vertical_speed_indicator\":3.2", "\"vehicle.state.flight.instruments.vertical_speed_indicator\":-100");

    /// <summary>
    /// Drives the page's own render path on a clock the test moves, wearing
    /// a layout of its own for every ship situation.
    /// </summary>
    private static Page Rendered(string values, int width, int height, string sets)
    {
        var page = Display(values);
        page.Do($"window.innerWidth = {width}; window.innerHeight = {height};");
        page.Load("display.js", "bootDisplay();");
        page.Do($$"""
            localStorage.setItem('qw-display-own', JSON.stringify({ name: 'Test', situations: {{sets}} }));
            localStorage.setItem('qw-display-layout', OWN_PICK);
            loadLayoutChoice();
            globalThis.__t = Date.now(); Date.now = () => __t;
            qwd.state = nowState; qwd.reading = __reading(); qwd.readAt = __t; applyShape(); render();
            // PULL UP shows once the dive has held (QwMfd.TERRAIN_HOLD), and held
            // means a later reading that is lower: the same one again is no dive.
            __t += 400; qwd.readAt = __t;
            qwd.reading = __reading();
            qwd.reading.values['vehicle.state.flight.instruments.radar_altitude'] -= 30;
            render();
            globalThis.__lamps = () => $d('alerts').children.map(n => n.textContent).join('|');
            """);
        return page;
    }

    /// <summary>
    /// The square shape left the lamp row to the packed page, which draws
    /// the lamps in a ship - but there is no packed page when none of its
    /// modules is ticked, and a small window wearing the headline and the
    /// lamps showed an empty row where MISSILE and PULL UP should have been.
    /// The lamps are drawn by exactly one of the two.
    /// </summary>
    [Fact]
    public void A_small_window_with_the_lamps_and_no_packed_page_still_shows_them()
    {
        const string headAndLamps = "{ cruise: ['head', 'alerts'], fight: ['head', 'alerts'], landing: ['head', 'alerts'] }";
        var page = Rendered(Diving, 600, 500, headAndLamps);
        Assert.Equal("square", page.Text("$d('display').dataset.shape"));
        Assert.True(page.Truth("$d('packed').hidden"));
        Assert.False(page.Truth("$d('alerts').hidden"));
        Assert.StartsWith("PULL UP|GEAR UP|MISSILE", page.Text("__lamps()"));

        // With the packed page up, its own band carries them and the row is not drawn as well.
        var packed = Rendered(Diving, 600, 500, "{ cruise: ['head', 'picture', 'alerts'], fight: ['head', 'picture', 'alerts'], landing: ['head', 'picture', 'alerts'] }");
        Assert.False(packed.Truth("$d('packed').hidden"));
        Assert.Contains("PULL UP", packed.Text("$d('packed').textContent"));
        Assert.True(packed.Truth("$d('alerts').hidden"));
        Assert.Equal("", packed.Text("__lamps()"));

        // Every other shape has no packed page: the row draws them, PULL UP first.
        foreach (var (w, h) in new[] { (1920, 1080), (1920, 320), (390, 844) })
            Assert.StartsWith("PULL UP|GEAR UP|MISSILE", Rendered(Diving, w, h, headAndLamps).Text("__lamps()"));
    }

    /// <summary>
    /// On foot the packed page has no lamps, so the row is drawn beside it.
    /// </summary>
    [Fact]
    public void On_foot_in_a_small_window_the_row_draws_the_vitals_lamps()
    {
        var page = Display(OnFoot, State.Replace("situation:'flight'", "situation:'foot'").Replace("seat:{where:'ship'", "seat:{where:'on-foot'"));
        page.Do("window.innerWidth = 600; window.innerHeight = 500;");
        page.Load("display.js", "bootDisplay();");
        page.Do("qwd.state = nowState; qwd.reading = __reading(); qwd.readAt = Date.now(); applyShape(); render();");
        Assert.Equal("foot", page.Text("$d('display').dataset.mode"));
        Assert.False(page.Truth("$d('packed').hidden"));
        Assert.False(page.Truth("$d('alerts').hidden"));
        Assert.Contains("Vitals in the green", page.Text("$d('alerts').textContent"));
    }

    /// <summary>
    /// PULL UP leads: flightAlerts puts it first because nothing is more
    /// urgent than the ground, and gear up near the ground joins after it,
    /// not in front.
    /// </summary>
    [Fact]
    public void Gear_up_low_follows_pull_up_rather_than_leading_it()
    {
        var page = Display(Diving);
        page.Do("globalThis.__falling = { ...QwMfd.flightIdle(), terrain: { since: 0, shownAt: Date.now(), on: true } };");
        Assert.Equal("terrain|gear|misl", page.Text("__model({ flight: __falling }).alerts.lit.slice(0, 3).map(a => a.id).join('|')"));
        // Without the dive held, GEAR UP leads as before.
        Assert.Equal("gear|misl", page.Text("__model().alerts.lit.slice(0, 2).map(a => a.id).join('|')"));
    }

    /// <summary>
    /// A card dropped for room came back only when the window changed shape:
    /// a wide window made wider stayed short of it, though the settings said
    /// "A wider window shows them". The room is measured at every size.
    /// </summary>
    [Fact]
    public void A_card_dropped_for_room_comes_back_when_the_window_grows()
    {
        var page = DisplayPage();
        page.Do("""
            localStorage.setItem('qw-display-own', JSON.stringify({ name: 'Cards', situations: { fight: ['picture', 'target', 'guns', 'power'] } }));
            localStorage.setItem('qw-display-layout', OWN_PICK);
            loadLayoutChoice();
            // The stub lays nothing out: the cards' box is a quarter of the
            // window wide and each card 200 px, so three need 2,400 px.
            Object.defineProperty($d('extra'), 'clientWidth', { get: () => window.innerWidth / 4, configurable: true });
            Object.defineProperty($d('extra'), 'scrollWidth', { get: () => $d('extra').children.length * 200, configurable: true });
            applyShape(); render();
            globalThis.__cards = () => $d('extra').children.map(c => c.className.replace('card ', '').split(' ')[0]).join();
            """);
        Assert.Equal("wide", page.Text("$d('display').dataset.shape"));
        Assert.Equal("target,guns", page.Text("__cards()"));
        Assert.Equal("power", page.Text("[...qwd.squeezed].join()"));

        page.Do("window.innerWidth = 2400; applyShape();");
        Assert.Equal("wide", page.Text("$d('display').dataset.shape"));
        Assert.Equal("target,guns,power", page.Text("__cards()"));

        // And made smaller again, the card goes again.
        page.Do("window.innerWidth = 1920; applyShape();");
        Assert.Equal("target,guns", page.Text("__cards()"));
    }

    /// <summary>
    /// proto3 leaves a false out, so a ship with every system off sends no
    /// power value at all, and the card said "This ship sends no power
    /// switches". Its power message still arrives, empty, and the server's
    /// power-plant lamp is there exactly when it does.
    /// </summary>
    [Fact]
    public void A_ship_powered_down_is_not_said_to_send_no_switches()
    {
        var page = Display();
        Assert.True(page.Truth("QwDisplay.powerCard({ 'vehicle.state.class_name': 'X' }, null, { 'spaceship_power/v_power_toggle': 'off' }).sent"));
        Assert.True(page.Truth("QwDisplay.powerCard({ 'vehicle.state.class_name': 'X' }, null, { 'spaceship_power/v_power_toggle': 'off' }).dark"));
        Assert.False(page.Truth("QwDisplay.powerCard({ 'vehicle.state.class_name': 'X' }, null, {}).sent"));

        var drawn = DisplayPage("cruise");
        drawn.Do("""
            localStorage.setItem('qw-display-own', JSON.stringify({ name: 'Power', situations: { cruise: ['power'] } }));
            localStorage.setItem('qw-display-layout', OWN_PICK);
            loadLayoutChoice();
            const values = Object.fromEntries(Object.entries(__x.reading.values).filter(([k]) => !k.startsWith('vehicle.state.power.')));
            qwd.reading = { ...__x.reading, values, lit: { 'spaceship_power/v_power_toggle': 'off' } };
            applyShape(); render();
            """);
        Assert.Contains("Everything is switched off", drawn.Text("$d('extra').textContent"));
        Assert.DoesNotContain("sends no power", drawn.Text("$d('extra').textContent"));

        // With no power message at all, it is said to send none.
        drawn.Do("qwd.reading = { ...qwd.reading, lit: {} }; render();");
        Assert.Contains("This ship sends no power switches", drawn.Text("$d('extra').textContent"));
    }

    /// <summary>
    /// The headline, the contract and the clock come over the live stream,
    /// and a stream that failed for good left them standing on the last
    /// state with nothing saying so. A failure now opens a fresh stream after
    /// a wait, never two at once, and the display says the link is lost
    /// until a state arrives; a stream that falls silent counts as failed.
    /// </summary>
    [Fact]
    public void A_lost_stream_is_said_and_opened_again_one_at_a_time()
    {
        var page = Display();
        page.Do("window.innerWidth = 1920; window.innerHeight = 1080;");
        page.Load("display.js", "bootDisplay();");
        page.Do("""
            globalThis.__sources = [];
            EventSource = class { constructor(url) { this.url = url; this.closed = false; __sources.push(this); } close() { this.closed = true; } };
            globalThis.__timers = [];
            setTimeout = (fn, ms) => { __timers.push({ fn, ms }); return __timers.length; };
            globalThis.__t = Date.now(); Date.now = () => __t;
            globalThis.__alive = () => __sources.filter(s => !s.closed).length;
            globalThis.__lost = () => $d('display').classList.contains('link-lost');
            qwd.reading = __reading(); qwd.readAt = __t; applyShape();
            startStream();
            __sources[0].onmessage({ data: JSON.stringify(nowState) });
            """);
        Assert.Equal("Flying the F7C Hornet Mk II", page.Text("$d('doing').textContent"));
        Assert.False(page.Truth("__lost()"));

        // The server goes: said at once, the stream closed, one retry waiting.
        page.Do("__sources[0].onerror(); __sources[0].onerror();");
        Assert.True(page.Truth("__lost()"));
        Assert.Contains("No link to Quantum Wake", page.Text("$d('link').textContent"));
        Assert.Equal(0, page.Count("__alive()"));
        Assert.Equal("1000", page.Text("__timers.map(t => t.ms).join()"));

        // The retry fails too, and waits longer.
        page.Do("__timers[0].fn(); __sources[1].onerror();");
        Assert.Equal("1000,2000", page.Text("__timers.map(t => t.ms).join()"));
        Assert.True(page.Truth("__lost()"));

        // Back: one stream, and the lost link no longer said.
        page.Do("__timers[1].fn(); __sources[2].onmessage({ data: JSON.stringify(nowState) });");
        Assert.Equal(1, page.Count("__alive()"));
        Assert.False(page.Truth("__lost()"));
        Assert.True(page.Truth("$d('link').hidden"));

        // Silent past the server's one-second beat: said, and dropped by the watch.
        page.Do("__t += 6000; qwd.readAt = __t; render();");
        Assert.True(page.Truth("__lost()"));
        page.Do("watchStream();");
        Assert.Equal(0, page.Count("__alive()"));
        Assert.Equal("1000,2000,1000", page.Text("__timers.map(t => t.ms).join()"));
    }

    private static Page SettingsWith(string display, string tablets)
    {
        var page = new Page();
        page.Serve("/api/overlay", """{"available":true,"visible":false}""");
        page.Serve("/api/display", display);
        page.Serve("/api/tablets", tablets);
        page.Serve("/api/community", """{"enabled":false,"commodities":0,"fetchedAt":null,"dump":null,"playing":null,"behind":false,"source":"x"}""");
        page.Serve("/api/uex", """{"enabled":false,"prices":0,"fetchedAt":null,"hasCredentials":false}""");
        page.Do("await renderSettings();");
        return page;
    }

    [Fact]
    public void Settings_offers_the_window_when_there_is_one_and_the_page_always()
    {
        var page = SettingsWith("""{"available":true,"visible":false,"page":"/display.html"}""",
            """{"here":true,"listening":true,"network":true,"addresses":["http://192.168.1.20:31337/"],"tablets":[]}""");
        Assert.False(page.Truth("$('#display-toggle').hidden"));
        Assert.Equal("Show the cockpit display", page.Text("$('#display-toggle').textContent"));
        Assert.Contains("http://192.168.1.20:31337/display.html", page.Text("$('#display-where').textContent"));

        // Pressed, it asks the shell for the window: the one write the block makes.
        page.Do("$('#display-toggle').click(); await new Promise(r => setTimeout(r, 0));");
        Assert.Contains("/api/display?visible=true", page.Text("__fetch.calls.filter(c => c.method === 'POST').map(c => c.url).join('|')"));
    }

    [Fact]
    public void Under_the_bare_server_there_is_no_window_but_the_page_is_still_offered()
    {
        var page = SettingsWith("""{"available":false,"visible":false,"page":"/display.html"}""",
            """{"here":true,"listening":false,"network":false,"addresses":[],"tablets":[]}""");
        Assert.True(page.Truth("$('#display-toggle').hidden"));
        Assert.Contains("Open it in this browser", page.Text("$('#display-where').textContent"));
        Assert.Contains("Tablets and phones", page.Text("$('#display-where').textContent"));
    }

    [Fact]
    public void An_open_window_can_be_pinned_and_unpinned_from_Settings()
    {
        // The second way back to a pinned window, beside the tray: a pinned
        // window cannot be clicked.
        var closed = SettingsWith("""{"available":true,"visible":false,"pinned":false,"page":"/display.html"}""", """{"here":true,"listening":false,"addresses":[],"tablets":[]}""");
        Assert.True(closed.Truth("$('#display-pin').hidden"));

        var pinned = SettingsWith("""{"available":true,"visible":true,"pinned":true,"page":"/display.html"}""", """{"here":true,"listening":false,"addresses":[],"tablets":[]}""");
        Assert.False(pinned.Truth("$('#display-pin').hidden"));
        Assert.Equal("Unpin it", pinned.Text("$('#display-pin').textContent"));
        pinned.Do("$('#display-pin').click(); await new Promise(r => setTimeout(r, 0));");
        Assert.Contains("/api/display/pin?pinned=false", pinned.Text("__fetch.calls.filter(c => c.method === 'POST').map(c => c.url).join('|')"));
    }
}
