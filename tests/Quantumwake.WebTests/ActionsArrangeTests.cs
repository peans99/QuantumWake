namespace Quantumwake.WebTests;

/// <summary>
/// Arranging the Actions page's keys into the pilot's own grid (1.4.26): the
/// Stream Deck preview's model - a run of cells with gaps, a drop on a key
/// swaps, on a gap moves - saved by name in the app, a tablet's own kept in
/// its browser, and never a press while arranging.
/// </summary>
public sealed class ActionsArrangeTests
{
    private const string Deck = """
        {"ready":true,"commands":[
          {"id":"preset/Flight/gear","group":"Flight","label":"Landing\nGear","key":"n","preset":true,"action":"spaceship_movement/v_toggle_landing_system","appearance":{"icon":"gear","color":"#77d8f0"}},
          {"id":"preset/Flight/qt","group":"Flight","label":"Quantum\nJump","key":"b","preset":true,"action":"spaceship_quantum/v_quantum_travel","appearance":{"icon":"quantum","color":"#77d8f0"}},
          {"id":"preset/Flight/nav","group":"Flight","label":"NAV\nMode","key":"","preset":true,"problem":"No key in Star Citizen","action":"spaceship_movement/v_nav_mode","appearance":{"icon":"flight","color":"#77d8f0"}},
          {"id":"preset/Ship Systems/power","group":"Ship Systems","label":"Power\nAll","key":"u","preset":true,"action":"spaceship_power/v_power_toggle","appearance":{"icon":"power","color":"#77d8f0"}},
          {"id":"preset/Doors/open","group":"Doors","label":"Open\nDoors","key":"o","preset":true,"action":"vehicle_general/v_open_all_doors","appearance":{"icon":"door","color":"#77d8f0"}},
          {"id":"lights/v_lights","group":"Lights","label":"Lights","key":"l","preset":false,"action":"lights_controller/v_lights","appearance":{"icon":"light","color":"#77d8f0"}},
          {"id":"player/mobiglas","group":"On foot","label":"mobiGlas","key":"f1","preset":false,"action":"player/mobiglas","appearance":{"icon":"command","color":"#77d8f0"}}],
         "parents":{"Doors":"Ship Systems"},
         "groups":[],
         "situations":[{"id":"foot","defaults":["player/mobiglas"]}]}
        """;

    private const string Flying = """{"status":"live","situation":"flight","lit":{"spaceship_movement/v_toggle_landing_system":"on"}}""";

    private static Page Loaded(string state = Flying, string layouts = """{"layouts":[]}""", string setup = "")
    {
        var page = new Page();
        page.Serve("/api/streamdeck", Deck);
        page.Serve("/api/streamdeck/state", state);
        page.Serve("/api/tablets", """{"here":true,"listening":false,"network":false,"tablets":[]}""");
        page.Serve("/api/actions/layouts", layouts);
        page.Do($$"""
            localStorage.store = {}; actionsMine = []; actionsEditing = false; actionsFollow = true; actionsDeck = null; actionsNote = null;
            actionsArranging = null; actionsLayouts = []; actionsLayoutPick = ''; actionsOwn = null; actionsDropped = false;
            {{setup}}
            await loadActions();
            """);
        return page;
    }

    /// <summary>A tap on a cell of the board, as the browser would deliver it.</summary>
    private static string Tap(int cell) =>
        $"__dom.node('#actions-board').fire('click', {{ target: {{ closest: (s) => s === '[data-cell]' ? {{ dataset: {{ cell: '{cell}' }} }} : s === '[data-command]' ? {{ dataset: {{ command: 'preset/Flight/gear' }} }} : null }} }});";

    private static string Band(string what) =>
        $"__dom.node('#actions-arranger').fire('click', {{ target: {{ closest: (s) => s === '[data-arrange]' ? {{ dataset: {{ arrange: '{what}' }} }} : null }} }});";

    private const string Cells = "actionsGridOnScreen().cells.map((c) => c.split('/').pop() || '-').join()";

    private const string Presses = "__fetch.calls.filter((c) => c.url === '/api/game/press').length";

    [Fact]
    public void Arranging_starts_from_quantum_wakes_order_with_each_panel_on_a_row_of_its_own()
    {
        var page = Loaded();
        page.Do("actionsDeck = 'Ship Systems'; actionsFollow = false; startActionsArranging(); actionsArranging.columns = 3; renderActions();");

        Assert.Equal("power,-,-,open,-,-", page.Text(Cells));
        // One more row is open below, so a key can be stacked under the last.
        Assert.Equal(9, page.Count("__dom.node('#actions-board').querySelectorAll('.actions-grid')[0].children.length"));
    }

    [Fact]
    public void A_tap_picks_up_and_puts_down_and_never_presses()
    {
        var page = Loaded();
        page.Serve("/api/game/press", """{"sent":true,"route":"game"}""");
        page.Do("startActionsArranging(); actionsArranging.columns = 3; renderActions();");
        Assert.Equal("gear,qt,nav", page.Text(Cells));

        page.Do(Tap(0));
        Assert.Equal(0, page.Count("actionsArranging.selected"));
        Assert.Contains("Landing Gear is picked up", page.NodeText("#actions-arrange-hint"));

        // Onto a key: the two swap.
        page.Do(Tap(2));
        Assert.Equal("nav,qt,gear", page.Text(Cells));
        // Onto a gap in the open row below: stacked under the key above it.
        page.Do(Tap(1) + Tap(4));
        Assert.Equal("nav,-,gear,-,qt,-", page.Text(Cells));

        Assert.Equal(0, page.Count(Presses));
    }

    [Fact]
    public void The_pips_and_a_greyed_out_key_press_nothing_while_arranging_either()
    {
        var page = Loaded();
        page.Do("startActionsArranging(); renderActions();");
        page.Do("__dom.node('#actions-board').fire('click', { target: { closest: (s) => s === '[data-command]' ? { dataset: { command: 'preset/Flight/gear' } } : null } });");

        Assert.Equal(0, page.Count(Presses));
        // A key with no binding can still be moved.
        Assert.True(page.Truth("[...__dom.node('#actions-board').querySelectorAll('.unbound')].every((k) => !k.disabled && k.classList.contains('arranging'))"));
    }

    [Fact]
    public void The_arrows_carry_a_picked_up_key_and_delete_takes_it_off()
    {
        var page = Loaded();
        page.Do("startActionsArranging(); actionsArranging.columns = 3; renderActions();");
        string Key(string key, int cell) =>
            $"__dom.node('#actions-board').fire('keydown', {{ key: '{key}', preventDefault() {{}}, target: {{ closest: (s) => s === '[data-cell]' ? {{ dataset: {{ cell: '{cell}' }} }} : null }} }});";

        // Not picked up: the arrows only walk the cells.
        page.Do(Key("ArrowRight", 0));
        Assert.Equal("gear,qt,nav", page.Text(Cells));
        Assert.Equal(1, page.Count("actionsArranging.focus"));

        page.Do(Tap(0) + Key("ArrowDown", 0) + Key("ArrowRight", 3));
        Assert.Equal("-,qt,nav,-,gear,-", page.Text(Cells));
        Assert.Equal(4, page.Count("actionsArranging.selected"));

        page.Do(Key("Delete", 4));
        Assert.Equal("-,qt,nav", page.Text(Cells));
        // The band's buttons do the same for a finger with no arrow keys.
        page.Do(Tap(2) + Band("left"));
        Assert.Equal("-,nav,qt", page.Text(Cells));
    }

    [Fact]
    public void Any_command_can_be_added_into_the_empty_cell_picked()
    {
        var page = Loaded();
        page.Do("startActionsArranging(); actionsArranging.columns = 3; renderActions();");
        page.Do(Tap(4) + Band("add") + "__dom.node('#actions-find').value = 'light'; renderActionsFound();");
        Assert.Contains("Lights", page.NodeText("#actions-found"));

        page.Do("__dom.node('#actions-picker').fire('click', { target: { closest: (s) => s === '[data-add]' ? { dataset: { add: 'lights/v_lights' } } : null } });");
        Assert.Equal("gear,qt,nav,-,v_lights,-", page.Text(Cells));
        // Already there, so no longer offered; nor is anything pressing the same action.
        page.Do("renderActionsFound();");
        Assert.DoesNotContain("Lights", page.NodeText("#actions-found"));
    }

    [Fact]
    public void A_grid_is_saved_in_the_app_by_name_and_worn()
    {
        var page = Loaded();
        page.Do("startActionsArranging(); actionsArranging.columns = 3; renderActions();");
        page.Do(Tap(0) + Tap(4) + Band("wider"));
        Assert.Equal("-,qt,nav,-,-,gear,-,-", page.Text(Cells));

        page.Do("__dom.node('#actions-layout-name').value = '  Desk ';");
        page.Serve("/api/actions/layouts", """{"layouts":[{"name":"Desk","decks":{"Flight":{"columns":4,"cells":["","preset/Flight/qt","preset/Flight/nav","","","preset/Flight/gear","",""],"seen":["preset/Flight/gear","preset/Flight/qt","preset/Flight/nav"]}}}]}""");
        page.Do("await saveActionsArranging();");

        var posted = page.Text("JSON.stringify(JSON.parse(" + "__fetch.calls.filter((c) => c.url === '/api/actions/layouts' && c.method === 'POST').pop().body).layouts[0])");
        Assert.Contains("\"name\":\"Desk\"", posted);
        Assert.Contains("\"columns\":4", posted);
        Assert.Contains("\"cells\":[\"\",\"preset/Flight/qt\",\"preset/Flight/nav\",\"\",\"\",\"preset/Flight/gear\",\"\",\"\"]", posted);
        Assert.False(page.Truth("Boolean(actionsArranging)"));
        Assert.Equal("Desk", page.Text("localStorage.getItem('qw-actions-layout')"));
        Assert.Equal(0, page.Count(Presses));
    }

    private const string DeskLayout = """
        {"layouts":[{"name":"Desk","decks":{"Flight":{"columns":3,"cells":["preset/Flight/qt","","","","preset/Flight/gear",""],"seen":["preset/Flight/gear","preset/Flight/qt","preset/Flight/nav"]}}}]}
        """;

    [Fact]
    public void After_a_reload_the_grid_is_there_with_its_gaps_and_its_lamps()
    {
        var page = Loaded(layouts: DeskLayout, setup: "localStorage.setItem('qw-actions-layout', 'Desk'); actionsLayoutPick = 'Desk';");

        Assert.Equal("qt,-,-,-,gear,-", page.Text("[...__dom.node('#actions-board').querySelectorAll('.actions-grid')[0].children].map((c) => (c.dataset.command || '-').split('/').pop()).join()"));
        Assert.Equal(4, page.Count("__dom.node('#actions-board').querySelectorAll('.actions-gap').length"));
        // The lamp still lights the key wherever it stands.
        Assert.True(page.Truth("__dom.node('#actions-board').querySelectorAll('.lamp-on')[0].dataset.command === 'preset/Flight/gear'"));
        Assert.Contains("Desk", page.NodeText("#actions-layout-pick"));
        Assert.False(page.Truth("__dom.node('#actions-layout-pick').hidden"));
    }

    [Fact]
    public void A_key_the_pilot_took_off_stays_off_and_one_the_deck_gained_goes_after_the_last()
    {
        var page = Loaded(layouts: DeskLayout, setup: "localStorage.setItem('qw-actions-layout', 'Desk'); actionsLayoutPick = 'Desk';");
        // nav was seen and is not in the grid: the pilot took it off.
        Assert.Equal("qt,-,-,-,gear,-", page.Text("actionsGridOnScreen().cells.map((c) => c.split('/').pop() || '-').join()"));

        // A deck key the grid never saw joins after the last key, not into a gap.
        page.Do("globalThis.__g = actionsSettleGrid({ columns: 3, cells: ['preset/Flight/qt', '', '', '', 'preset/Flight/gear'], seen: ['preset/Flight/qt', 'preset/Flight/gear'] }, actionDecks(actionsData).find((d) => d.id === 'Flight'));");
        Assert.Equal("qt,-,-,-,gear,nav", page.Text("__g.cells.map((c) => c.split('/').pop() || '-').join()"));
        // A command that no longer exists leaves its gap rather than pulling the rest forward.
        page.Do("globalThis.__g = actionsSettleGrid({ columns: 3, cells: ['gone/key', 'preset/Flight/qt'], seen: ['preset/Flight/gear', 'preset/Flight/qt', 'preset/Flight/nav'] }, actionDecks(actionsData).find((d) => d.id === 'Flight'));");
        Assert.Equal("-,qt,-", page.Text("__g.cells.map((c) => c.split('/').pop() || '-').join()"));
    }

    [Fact]
    public void Fewer_keys_in_a_row_keeps_each_key_where_it_was_and_moves_the_rest_to_the_end()
    {
        var page = Loaded();
        page.Do("globalThis.__g = actionsGridColumns({ columns: 4, cells: ['a', '', 'b', 'c', '', 'd', '', ''] }, 3);");

        Assert.Equal("a,-,b,-,d,c", page.Text("__g.cells.map((c) => c || '-').join()"));
        Assert.Equal(3, page.Count("__g.columns"));
    }

    [Fact]
    public void Following_the_game_still_moves_between_decks_but_not_while_arranging()
    {
        var page = Loaded(layouts: DeskLayout, setup: "localStorage.setItem('qw-actions-layout', 'Desk'); actionsLayoutPick = 'Desk';");
        Assert.True(page.Truth("__dom.node('#actions-board').querySelectorAll('.actions-grid').length === 1"));

        page.Do("""actionsState = { status: 'live', situation: 'foot', lit: {} }; renderActions();""");
        Assert.Equal("foot", page.Text("actionDeckShown(actionDecks(actionsData))"));
        // A deck the layout did not arrange keeps Quantum Wake's panels.
        Assert.True(page.Truth("__dom.node('#actions-board').querySelectorAll('.actions-grid').length === 0"));

        page.Do("""startActionsArranging(); actionsState = { status: 'live', situation: 'flight', lit: {} }; renderActions();""");
        Assert.Equal("foot", page.Text("actionDeckShown(actionDecks(actionsData))"));
        // Picking another deck while arranging does not switch following off.
        page.Do("__dom.node('#actions-decks').fire('click', { target: { closest: () => ({ dataset: { deck: 'Ship Systems' } }) } });");
        Assert.Equal("Ship Systems", page.Text("actionDeckShown(actionDecks(actionsData))"));
        Assert.True(page.Truth("actionsFollow"));

        page.Do(Band("cancel"));
        Assert.Equal("Flight", page.Text("actionDeckShown(actionDecks(actionsData))"));
    }

    [Fact]
    public void Back_to_the_default_puts_the_deck_back_in_quantum_wakes_panels()
    {
        var page = Loaded(layouts: DeskLayout, setup: "localStorage.setItem('qw-actions-layout', 'Desk'); actionsLayoutPick = 'Desk';");
        page.Do("startActionsArranging();" + Band("default"));

        Assert.False(page.Truth("'Flight' in actionsArranging.decks"));
        page.Serve("/api/actions/layouts", """{"layouts":[{"name":"Desk","decks":{}}]}""");
        page.Do("await saveActionsArranging();");

        Assert.Equal("{}", page.Text("JSON.stringify(JSON.parse(__fetch.calls.filter((c) => c.url === '/api/actions/layouts' && c.method === 'POST').pop().body).layouts[0].decks)"));
        Assert.True(page.Truth("__dom.node('#actions-board').querySelectorAll('.actions-grid').length === 0"));
    }

    [Fact]
    public void A_device_the_app_will_not_take_writes_from_keeps_its_grid_itself()
    {
        var page = Loaded();
        page.Do("startActionsArranging(); actionsArranging.columns = 3;" + Tap(0) + Tap(5));
        page.Fail("/api/actions/layouts", 403, """{"message":"read-only"}""");
        page.Do("__dom.node('#actions-layout-name').value = 'Tablet'; await saveActionsArranging();");

        Assert.Contains("\"Flight\"", page.Text("localStorage.getItem('qw-actions-own')"));
        Assert.Equal("-,qt,nav,-,-,gear", page.Text("actionsGridOnScreen().cells.map((c) => c.split('/').pop() || '-').join()"));
        Assert.Contains("This screen’s own", page.NodeText("#actions-layout-pick"));
        Assert.Contains("Kept on this device", page.NodeText("#actions-note"));
    }

    [Fact]
    public void Your_keys_arranged_change_this_browsers_list_and_cancel_puts_it_back()
    {
        var page = Loaded(setup: "actionsMine = ['player/mobiglas'];");
        page.Do("actionsDeck = 'mine'; actionsFollow = false; startActionsArranging(); actionsArranging.columns = 3; renderActions();");
        page.Do("openActionsPicker(true); __dom.node('#actions-find').value = 'light'; renderActionsFound();");
        page.Do("__dom.node('#actions-picker').fire('click', { target: { closest: (s) => s === '[data-add]' ? { dataset: { add: 'lights/v_lights' } } : null } });");

        Assert.Equal("[\"player/mobiglas\",\"lights/v_lights\"]", page.Text("localStorage.getItem('qw-actions-mine')"));
        page.Do(Band("cancel"));
        Assert.Equal("[\"player/mobiglas\"]", page.Text("localStorage.getItem('qw-actions-mine')"));
    }
}
