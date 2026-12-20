namespace Quantumwake.WebTests;

/// <summary>
/// The Actions page's arranging keeps what the pilot did (1.4.56): a folder's
/// home picked in its form survives the once-a-second redraw, a key that
/// leaves a folder comes back to its deck, a tablet's own folders survive a
/// reload, a save never lands on another layout unasked, a drop on a folder
/// key goes into it, and the app's limits are said rather than applied
/// silently on save. Each found in the pre-release review of 1.4.51.
/// </summary>
public sealed class ActionsArrangeKeepsTests
{
    private const string Deck = """
        {"ready":true,"profileFound":true,"version":"1.4.51","commands":[
          {"id":"preset/Flight/gear","group":"Flight","label":"Landing\nGear","key":"n","preset":true,"action":"spaceship_movement/v_toggle_landing_system","appearance":{"icon":"gear","color":"#77d8f0"}},
          {"id":"preset/Flight/qt","group":"Flight","label":"Quantum\nJump","key":"b","preset":true,"action":"spaceship_quantum/v_quantum_travel","appearance":{"icon":"quantum","color":"#77d8f0"}},
          {"id":"preset/Flight/atc","group":"Flight","label":"Request\nLanding","key":"x","preset":true,"action":"spaceship_movement/v_atc_request","appearance":{"icon":"flight","color":"#77d8f0"}},
          {"id":"preset/Combat/decoy","group":"Combat","label":"Decoy","key":"h","preset":true,"action":"spaceship_defensive/v_decoy","appearance":{"icon":"combat","color":"#ffa08b"}}],
         "parents":{},
         "groups":[{"name":"Flight","title":"Flight"},{"name":"Combat","title":"Combat"}],
         "situations":[{"id":"flight","defaults":["preset/Flight/gear"]}],
         "looks":[{"id":"flight","title":"Flight","category":"Flying","color":"#77d8f0"},{"id":"combat","title":"Combat","category":"Fighting","color":"#ffa08b"},{"id":"command","title":"Plain","category":"Other","color":"#a6bad0"}],
         "suggestions":[]LIMITS}
        """;

    private static Page Loaded(string layouts = """{"layouts":[]}""", string limits = "")
    {
        var page = new Page();
        page.Serve("/api/streamdeck", Deck.Replace("LIMITS", limits));
        page.Serve("/api/streamdeck/state", """{"status":"live","situation":"flight","lit":{}}""");
        page.Serve("/api/tablets", """{"here":true,"listening":false,"network":false,"tablets":[]}""");
        page.Serve("/api/actions/layouts", layouts);
        page.Do("""
            localStorage.store = {}; actionsMine = []; actionsEditing = false; actionsFollow = true; actionsDeck = null; actionsNote = null;
            actionsArranging = null; actionsLayouts = []; actionsLayoutPick = ''; actionsOwn = null; actionsDropped = false;
            await loadActions();
            """);
        return page;
    }

    private static Page Arranging(string layouts = """{"layouts":[]}""", string limits = "")
    {
        var page = Loaded(layouts, limits);
        page.Do("startActionsArranging(); actionsArranging.columns = 3; renderActions();");
        return page;
    }

    private static string Tap(int cell) =>
        $"__dom.node('#actions-board').fire('click', {{ target: {{ closest: (s) => s === '[data-cell]' ? {{ dataset: {{ cell: '{cell}' }} }} : null }} }});";

    private static string Band(string what, string look = "") =>
        $"__dom.node('#actions-arranger').fire('click', {{ target: {{ closest: (s) => s === '[data-arrange]' ? {{ dataset: {{ arrange: '{what}' }} }} : s === '[data-look]' ? {{ dataset: {{ look: '{look}' }} }} : null }} }});";

    private static string Folder(string name, string where) =>
        Band("folder") + $"__dom.node('#actions-folder-name').value = '{name}'; __dom.node('#actions-folder-where').value = '{where}'; __dom.node('#actions-folder-where').fire('change');" + Band("folder-save");

    private static string Where(string value) =>
        $"__dom.node('#actions-folder-where').value = '{value}'; __dom.node('#actions-folder-where').fire('change');";

    // Trailing gaps are the rest of the last row, not keys.
    private const string Cells = "actionsGridOnScreen().cells.map((c) => c.split('/').pop() || '-').join().replace(/(,-)+$/, '')";

    private const string Posts = "__fetch.calls.filter((c) => c.url === '/api/actions/layouts' && c.method === 'POST')";

    // ---------- 1. the folder form's Where ----------

    [Fact]
    public void Where_keeps_the_pilots_pick_through_the_once_a_second_redraw_and_is_not_rebuilt_under_him()
    {
        var page = Arranging();
        page.Do(Band("folder") + Where("Combat"));
        page.Do("globalThis.__first = __dom.node('#actions-folder-where').options[0];");

        // The lamps' redraw, as setInterval runs it.
        page.Do("renderActions(); renderActions();");

        Assert.Equal("Combat", page.Text("__dom.node('#actions-folder-where').value"));
        // The same list, not a new one: a rebuilt select closes the dropdown the pilot has open.
        Assert.True(page.Truth("__dom.node('#actions-folder-where').options[0] === __first"));

        page.Do("__dom.node('#actions-folder-name').value = 'Pad';" + Band("look", "combat") + Band("folder-save"));
        Assert.Equal("Pad|Combat|combat", page.Text("actionsArranging.sections.map((s) => [s.name, s.parent, s.look].join('|')).join()"));
    }

    [Fact]
    public void Editing_a_folder_its_own_deck_picked_stays_picked_through_a_redraw_and_a_picture()
    {
        var page = Arranging();
        page.Do(Folder("Pad", "Flight"));
        page.Do("openActionsFolderForm('Pad');" + Where(""));
        page.Do("renderActions();" + Band("look", "flight") + "renderActions();");

        Assert.Equal("", page.Text("__dom.node('#actions-folder-where').value"));
        page.Do(Band("folder-save"));
        Assert.Equal("Pad||flight", page.Text("actionsArranging.sections.map((s) => [s.name, s.parent, s.look].join('|')).join()"));
    }

    // ---------- 2. keys coming back to their deck ----------

    [Fact]
    public void A_key_whose_folder_is_removed_comes_back_to_its_arranged_deck()
    {
        var page = Arranging();
        Assert.Equal("gear,qt,atc", page.Text(Cells));
        // The gear picked up when the folder is made goes into it, and leaves its gap in Flight.
        page.Do(Tap(0) + Folder("Pad", ""));
        page.Do("actionsOpenDeck('Flight');");
        Assert.Equal("-,qt,atc", page.Text(Cells));

        page.Do("actionsOpenDeck('section:Pad');" + Band("folder-edit") + Band("folder-remove"));
        page.Do("actionsOpenDeck('Flight');");

        // Back after the last key, as a key the deck gained goes; it was promised back, not lost.
        Assert.Equal("-,qt,atc,gear", page.Text(Cells));
        page.Do("__dom.node('#actions-layout-name').value = 'Desk'; await saveActionsArranging();");
        Assert.Contains("preset/Flight/gear", page.Text($"JSON.stringify(JSON.parse({Posts}.pop().body).layouts[0].decks.Flight.cells)"));
    }

    [Fact]
    public void A_key_taken_off_a_folder_comes_back_to_its_arranged_deck()
    {
        var page = Arranging();
        page.Do(Folder("Approach", "Flight"));
        Assert.Equal("gear,qt,atc,section:Approach", page.Text(Cells));
        // The request-landing key put down on the folder goes in.
        page.Do(Tap(2) + Tap(3));
        Assert.Equal("gear,qt,-,section:Approach", page.Text(Cells));

        page.Do("actionsOpenDeck('section:Approach');" + Tap(0) + Band("take-off"));
        page.Do("actionsOpenDeck('Flight');");
        Assert.Equal("gear,qt,-,section:Approach,atc", page.Text(Cells));
    }

    [Fact]
    public void A_folder_moved_to_another_deck_and_back_stands_in_its_deck_again()
    {
        var page = Arranging();
        page.Do(Folder("Approach", "Flight"));
        // Arranged by hand, so Flight's grid is kept and remembers the keys it has seen.
        page.Do(Tap(0) + Tap(5));
        Assert.Equal("-,qt,atc,section:Approach,-,gear", page.Text(Cells));

        page.Do("openActionsFolderForm('Approach');" + Where("Combat") + Band("folder-save"));
        Assert.Equal("-,qt,atc,-,-,gear", page.Text(Cells));
        // Flight changed while the folder was away, so its grid is kept without it.
        page.Do(Tap(1) + Tap(4));
        Assert.Equal("-,-,atc,-,qt,gear", page.Text(Cells));
        page.Do("openActionsFolderForm('Approach');" + Where("Flight") + Band("folder-save"));

        Assert.Contains("section:Approach", page.Text(Cells));
    }

    // ---------- 3. this screen's own, after a reload ----------

    [Fact]
    public void This_screens_own_layout_comes_back_with_its_folders_after_a_reload()
    {
        var page = Arranging();
        page.Do(Tap(0) + Folder("Pad", "Flight"));
        page.Fail("/api/actions/layouts", 403, """{"message":"read-only"}""");
        page.Do("__dom.node('#actions-layout-name').value = 'Tablet'; await saveActionsArranging();");

        // A reload: everything in memory gone, read back from this browser's storage as app.js does on load.
        page.Do("""
            actionsOwn = readActionsOwn(); actionsArranging = null; actionsLayouts = [];
            actionsLayoutPick = localStorage.getItem('qw-actions-layout'); actionsDeck = null; renderActions();
            """);

        Assert.Equal("Pad|Flight|preset/Flight/gear", page.Text("actionsOwn.sections.map((s) => [s.name, s.parent, s.keys.join()].join('|')).join()"));
        // The gear is in its folder, and the folder is a key in Flight, not a forgotten one.
        Assert.False(page.Truth("actionDecks(actionsData).find((d) => d.id === 'Flight').panels.some((p) => p.commands.some((c) => c.id === 'preset/Flight/gear'))"));
        Assert.True(page.Truth("actionDecks(actionsData).find((d) => d.id === 'Flight').panels.some((p) => p.commands.some((c) => c.id === 'section:Pad'))"));
    }

    // ---------- 5. saving over another layout ----------

    private const string Two = """{"layouts":[{"name":"My layout","decks":{}},{"name":"Desk","decks":{}}]}""";

    [Fact]
    public void A_name_he_did_not_type_is_numbered_rather_than_landing_on_one_of_his()
    {
        var page = Arranging(Two);
        Assert.Equal("My layout 2", page.Text("__dom.node('#actions-layout-name').value"));

        page.Do("await saveActionsArranging();");
        Assert.Equal(1, page.Count(Posts + ".length"));
        Assert.Equal("My layout 2|My layout|Desk", page.Text($"JSON.parse({Posts}.pop().body).layouts.map((l) => l.name).join('|')"));
    }

    [Fact]
    public void A_typed_name_of_another_layout_needs_a_second_press_that_says_replace()
    {
        var page = Arranging(Two);
        page.Do("__dom.node('#actions-layout-name').value = 'desk'; await saveActionsArranging();");

        Assert.Equal(0, page.Count(Posts + ".length"));
        Assert.Contains("already have a layout called Desk", page.NodeText("#actions-arrange-note"));
        Assert.Equal("Replace Desk", page.NodeText("#actions-layout-save"));
        // Still so after the redraw.
        page.Do("renderActions();");
        Assert.Equal("Replace Desk", page.NodeText("#actions-layout-save"));

        // Another name, and it is a plain save again.
        page.Do("__dom.node('#actions-layout-name').value = 'Bridge'; __dom.node('#actions-layout-name').fire('input');");
        Assert.Equal("Save layout", page.NodeText("#actions-layout-save"));

        page.Do("__dom.node('#actions-layout-name').value = 'Desk'; await saveActionsArranging();");
        Assert.Equal(0, page.Count(Posts + ".length"));
        page.Do("await saveActionsArranging();");
        Assert.Equal("Desk|My layout", page.Text($"JSON.parse({Posts}.pop().body).layouts.map((l) => l.name).join('|')"));
    }

    [Fact]
    public void A_layout_saved_under_its_own_name_while_editing_it_replaces_it_at_once()
    {
        var page = Loaded(Two);
        page.Do("pickActionsLayout('Desk'); startActionsArranging();");
        Assert.Equal("Desk", page.Text("__dom.node('#actions-layout-name').value"));

        page.Do("await saveActionsArranging();");
        Assert.Equal("Desk|My layout", page.Text($"JSON.parse({Posts}.pop().body).layouts.map((l) => l.name).join('|')"));
    }

    // ---------- 7 and 8. dragging ----------

    /// <summary>Drags the key in one cell onto another with the mouse, through the page's own pointer handlers.</summary>
    private static string Drag(int from, int to, string between = "") => $$"""
        globalThis.__cells = __dom.node('#actions-board').querySelectorAll('.actions-grid')[0].children;
        globalThis.__from = __cells[{{from}}]; globalThis.__to = __cells[{{to}}];
        __from.cloneNode = () => new __from.constructor('button');
        __dom.node('#actions-board').contains = () => true;
        document.elementFromPoint = () => ({ closest: () => __to });
        __dom.node('#actions-board').fire('pointerdown', { button: 0, pointerId: 7, pointerType: 'mouse', clientX: 10, clientY: 200, target: { closest: () => __from } });
        document.fire('pointermove', { pointerId: 7, clientX: 60, clientY: 200, preventDefault() {} });
        {{between}}
        document.fire('pointerup', { pointerId: 7, clientX: 60, clientY: 200 });
        """;

    [Fact]
    public void A_key_dropped_on_a_folder_key_goes_into_the_folder_as_a_tap_puts_it()
    {
        var page = Arranging();
        page.Do(Folder("Approach", "Flight"));
        Assert.Equal("gear,qt,atc,section:Approach", page.Text(Cells));

        page.Do(Drag(2, 3));

        Assert.Equal("gear,qt,-,section:Approach", page.Text(Cells));
        Assert.Equal("preset/Flight/atc", page.Text("actionsArranging.sections[0].keys.join()"));
        // A drop on a plain key still swaps the two.
        page.Do(Drag(0, 1));
        Assert.Equal("qt,gear,-,section:Approach", page.Text(Cells));
    }

    [Fact]
    public void A_drop_after_a_keyboard_save_ended_the_arranging_does_nothing()
    {
        var page = Arranging();
        page.Do(Drag(0, 0, between: "__dom.node('#actions-layout-name').value = 'Desk'; await saveActionsArranging();"));

        Assert.False(page.Truth("Boolean(actionsArranging)"));
        Assert.False(page.Truth("Boolean(actionsDrag)"));
        Assert.Equal(1, page.Count(Posts + ".length"));
    }

    // ---------- 9. the app's limits ----------

    private const string Limits = """, "sectionLimits":{"folders":2,"keys":2}""";

    [Fact]
    public void The_folder_past_the_apps_limit_is_refused_with_the_reason()
    {
        var page = Arranging(limits: Limits);
        page.Do(Folder("Pad", "Flight") + Folder("Approach", "Flight"));
        page.Do(Folder("Third", "Flight"));

        Assert.Equal("Pad,Approach", page.Text("actionsArranging.sections.map((s) => s.name).join()"));
        Assert.Contains("You have 2 folders, as many as Quantum Wake keeps", page.NodeText("#actions-arrange-note"));
        Assert.False(page.Truth("__dom.node('#actions-folder-form').hidden"));
    }

    [Fact]
    public void The_key_past_a_folders_limit_is_refused_with_the_reason_and_stays_where_it_was()
    {
        var page = Arranging(limits: Limits);
        page.Do(Folder("Approach", "Flight"));
        page.Do(Tap(0) + Tap(3));
        page.Do(Tap(1) + Tap(3));
        Assert.Equal("-,-,atc,section:Approach", page.Text(Cells));

        page.Do(Tap(2) + Tap(3));
        Assert.Equal("-,-,atc,section:Approach", page.Text(Cells));
        Assert.Equal("preset/Flight/gear,preset/Flight/qt", page.Text("actionsArranging.sections[0].keys.join()"));
        Assert.Contains("Approach already holds 2 keys", page.NodeText("#actions-arrange-note"));

        // Nor from the list of every command, inside the folder.
        page.Do("actionsOpenDeck('section:Approach'); actionsArrangeAdd('preset/Combat/decoy');");
        Assert.Equal("preset/Flight/gear,preset/Flight/qt", page.Text("actionsArranging.sections[0].keys.join()"));
    }
}
