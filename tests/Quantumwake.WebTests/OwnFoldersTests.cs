namespace Quantumwake.WebTests;

/// <summary>
/// Folders of the pilot's own (1.4.40): "a sub section of button on stream
/// deck and action giving a set list of icon and categories". Named, given a
/// picture from the folder icons the deck already carries, placed on the
/// first page or inside a top-level folder, and filled with any key - live
/// readings included. One shape for both pages, the one suggestions use.
/// </summary>
public sealed class OwnFoldersTests
{
    private const string Deck = """
        {"ready":true,"profileFound":true,"version":"1.4.40","commands":[
          {"id":"preset/Flight/gear","group":"Flight","label":"Landing\nGear","key":"n","preset":true,"action":"spaceship_movement/v_toggle_landing_system","appearance":{"icon":"gear","color":"#77d8f0"}},
          {"id":"preset/Flight/qt","group":"Flight","label":"Quantum\nJump","key":"b","preset":true,"action":"spaceship_quantum/v_quantum_travel","appearance":{"icon":"quantum","color":"#77d8f0"}},
          {"id":"preset/Flight/atc","group":"Flight","label":"Request\nLanding","key":"x","preset":true,"action":"spaceship_movement/v_atc_request","appearance":{"icon":"flight","color":"#77d8f0"}},
          {"id":"preset/Combat/decoy","group":"Combat","label":"Decoy","key":"h","preset":true,"action":"spaceship_defensive/v_decoy","appearance":{"icon":"combat","color":"#ffa08b"}},
          {"id":"live/radar-altitude","group":"Live Flight","label":"Radar altitude","key":"","preset":true,"live":"radar-altitude","style":"bar"}],
         "parents":{"Live Flight":"Live"},
         "groups":[{"name":"Flight","title":"Flight"},{"name":"Combat","title":"Combat"},{"name":"Live Flight","title":"Live Flight"}],
         "situations":[{"id":"flight","defaults":["preset/Flight/gear"]}],
         "looks":[{"id":"flight","title":"Flight","category":"Flying","color":"#77d8f0"},{"id":"door","title":"Doors","category":"Flying","color":"#e8c38a"},{"id":"combat","title":"Combat","category":"Fighting","color":"#ffa08b"},{"id":"command","title":"Plain","category":"Other","color":"#a6bad0"}],
         "suggestions":[]}
        """;

    private static Page DeckPage()
    {
        var page = new Page();
        page.Serve("/api/streamdeck?defaults=false", Deck);
        page.Serve("/api/setups?kind=deck", "[]");
        page.Do("await loadStreamDeck();");
        return page;
    }

    private const string Looks = "__dom.node('#deck-section-looks').descendants().filter((n) => n.dataset && n.dataset.look)";

    [Fact]
    public void A_folder_is_named_given_a_picture_from_the_list_and_opens_on_its_empty_page()
    {
        var page = DeckPage();
        page.Do("openDeckSectionForm();");
        Assert.False(page.Truth("__dom.node('#deck-section-form').hidden"));
        // The pictures come grouped by category, from the server's list.
        Assert.Equal("flight,door,combat,command", page.Text(Looks + ".map((n) => n.dataset.look).join()"));
        Assert.Contains("Flying", page.NodeText("#deck-section-looks"));

        // One of the app's own names is refused: the deck would build the two as one folder.
        page.Do("__dom.node('#deck-section-name').value = 'flight'; saveDeckSection();");
        Assert.Contains("Quantum Wake", page.NodeText("#deck-section-say"));
        Assert.Equal(0, page.Count("deckSections.length"));

        page.Do("__dom.node('#deck-section-looks').fire('click', { target: { closest: (s) => s === '[data-look]' ? { dataset: { look: 'door' } } : null } });");
        page.Do("__dom.node('#deck-section-name').value = ' Landing '; saveDeckSection();");
        Assert.Equal("Landing|door|", page.Text("deckSections.map((s) => [s.name, s.look, s.parent].join('|')).join()"));
        Assert.True(page.Truth("__dom.node('#deck-section-form').hidden"));
        Assert.Equal("Landing", page.Text("deckPreviewGroup"));
        // It stands on the deck before it holds a key, so there is a page to drop one on.
        Assert.Contains("Landing", page.Text("deckTree(deckSelected()).folders.join()"));
        Assert.Equal("door", page.Text("deckArt({ group: 'Landing' }, true).icon"));
    }

    [Fact]
    public void Keys_and_live_readings_dropped_on_its_page_go_into_it_and_it_is_kept_and_sent()
    {
        var page = DeckPage();
        page.Do("openDeckSectionForm(); __dom.node('#deck-section-name').value = 'Landing'; saveDeckSection();");
        page.Do("deckPlaceKey('Landing', 'preset/Flight/gear', 1); deckPlaceKey('Landing', 'live/radar-altitude', 2);");

        Assert.Equal("preset/Flight/gear,live/radar-altitude", page.Text("deckSectionNamed('Landing').keys.join()"));
        Assert.True(page.Truth("deckSelection.has('live/radar-altitude')"));
        Assert.Equal("<,preset/Flight/gear,live/radar-altitude", page.Text("deckExportPages()['Landing'][0].filter(Boolean).join()"));
        // Flight keeps its other keys; the gear is no longer in it.
        Assert.DoesNotContain("preset/Flight/gear", page.Text("deckExportPages()['Flight'][0].join()"));
        Assert.True(page.Truth("deckChoice().sections[0].keys.length === 2"));
    }

    [Fact]
    public void A_folder_can_open_from_a_top_level_folder()
    {
        var page = DeckPage();
        page.Do("openDeckSectionForm();");
        // The parents on offer: the first page, or a folder on it.
        Assert.Equal(",Flight,Combat", page.Text("__dom.node('#deck-section-parent').options.map((o) => o.value).join()"));
        page.Do("__dom.node('#deck-section-name').value = 'Approach'; __dom.node('#deck-section-parent').value = 'Flight'; saveDeckSection();");
        page.Do("deckPlaceKey('Approach', 'preset/Flight/atc', 1);");

        Assert.Equal("Flight", page.Text("deckTree(deckSelected()).parent['Approach']"));
        Assert.Contains("Approach", page.Text("deckExportPages()['Flight'][0].join()"));
        // Since 1.4.51 a folder inside one of the app's can hold one of his own (NestedFoldersTests).
        page.Do("openDeckSectionForm();");
        Assert.Contains("Approach", page.Text("__dom.node('#deck-section-parent').options.map((o) => o.value).join()"));
    }

    [Fact]
    public void Renaming_keeps_its_keys_and_arrangement_and_removing_it_puts_the_keys_back()
    {
        var page = DeckPage();
        page.Do("openDeckSectionForm(); __dom.node('#deck-section-name').value = 'Landing'; saveDeckSection();");
        page.Do("deckPlaceKey('Landing', 'preset/Flight/gear', 4); deckMoveKey('', 0, 3);");
        Assert.Equal("Landing", page.Text("deckExportPages()[''][0][3]"));

        page.Do("openDeckSectionForm('Landing'); __dom.node('#deck-section-name').value = 'Pad'; saveDeckSection();");
        Assert.Equal("Pad", page.Text("deckExportPages()[''][0][3]"));
        Assert.Equal("preset/Flight/gear", page.Text("deckSectionNamed('Pad').keys.join()"));

        page.Do("removeDeckSection('Pad');");
        Assert.Equal(0, page.Count("deckSections.length"));
        Assert.True(page.Truth("deckSelection.has('preset/Flight/gear')"));
        Assert.Equal("Flight", page.Text("deckFolderOf(deckCommands.find((c) => c.id === 'preset/Flight/gear'))"));
    }

    // ---------- The Actions page ----------

    private static Page ActionsPage()
    {
        var page = new Page();
        page.Serve("/api/streamdeck", Deck);
        page.Serve("/api/streamdeck/state", """{"status":"live","situation":"flight","lit":{}}""");
        page.Serve("/api/tablets", """{"here":true,"listening":false,"network":false,"tablets":[]}""");
        page.Serve("/api/actions/layouts", """{"layouts":[]}""");
        page.Do("""
            localStorage.store = {}; actionsMine = []; actionsEditing = false; actionsFollow = true; actionsDeck = null; actionsNote = null;
            actionsArranging = null; actionsLayouts = []; actionsLayoutPick = ''; actionsOwn = null; actionsDropped = false;
            await loadActions();
            """);
        return page;
    }

    private static string Tap(int cell) =>
        $"__dom.node('#actions-board').fire('click', {{ target: {{ closest: (s) => s === '[data-cell]' ? {{ dataset: {{ cell: '{cell}' }} }} : null }} }});";

    private static string Band(string what, string look = "") =>
        $"__dom.node('#actions-arranger').fire('click', {{ target: {{ closest: (s) => s === '[data-arrange]' ? {{ dataset: {{ arrange: '{what}' }} }} : s === '[data-look]' ? {{ dataset: {{ look: '{look}' }} }} : null }} }});";

    // Trailing gaps are the rest of the last row, not keys.
    private const string Cells = "actionsGridOnScreen().cells.map((c) => c.split('/').pop() || '-').join().replace(/(,-)+$/, '')";

    [Fact]
    public void A_key_picked_up_when_a_folder_is_made_goes_into_it_as_a_deck_of_its_own()
    {
        var page = ActionsPage();
        page.Do("startActionsArranging(); actionsArranging.columns = 3; renderActions();");
        Assert.Equal("gear,qt,atc", page.Text(Cells));
        page.Do(Tap(0) + Band("folder"));
        Assert.False(page.Truth("__dom.node('#actions-folder-form').hidden"));
        // A deck of its own, or inside any deck (1.4.49); the deck on screen first picked.
        Assert.Equal(",Flight,Combat", page.Text("__dom.node('#actions-folder-where').options.map((o) => o.value).join()"));
        Assert.Equal("Flight", page.Text("__dom.node('#actions-folder-where').value"));

        page.Do(Band("look", "combat") + "__dom.node('#actions-folder-name').value = 'Pad'; __dom.node('#actions-folder-where').value = '';" + Band("folder-save"));
        Assert.Equal("Pad|combat|preset/Flight/gear", page.Text("actionsArranging.sections.map((s) => [s.name, s.look, s.keys.join()].join('|')).join()"));
        // Its own deck, on screen, and a chip; the gear left Flight.
        Assert.Equal("section:Pad", page.Text("actionsArranging.deck"));
        Assert.Contains("Pad", page.Text("[...__dom.node('#actions-decks').children].map((c) => c.textContent).join('|')"));
        Assert.False(page.Truth("actionDecks(actionsData).find((d) => d.id === 'Flight').panels.some((p) => p.commands.some((c) => c.id === 'preset/Flight/gear'))"));

        page.Do("__dom.node('#actions-layout-name').value = 'Desk'; await saveActionsArranging();");
        var posted = page.Text("JSON.stringify(JSON.parse(__fetch.calls.filter((c) => c.url === '/api/actions/layouts' && c.method === 'POST').pop().body).layouts[0].sections)");
        Assert.Contains("\"name\":\"Pad\"", posted);
        Assert.Contains("\"look\":\"combat\"", posted);
    }

    [Fact]
    public void A_folder_inside_a_deck_takes_a_key_put_down_on_it_opens_and_taken_off_gives_its_keys_back()
    {
        var page = ActionsPage();
        page.Do("startActionsArranging(); actionsArranging.columns = 3; renderActions();");
        page.Do(Band("folder") + "__dom.node('#actions-folder-name').value = 'Approach'; __dom.node('#actions-folder-where').value = 'Flight';" + Band("folder-save"));
        Assert.Equal("gear,qt,atc,section:Approach", page.Text(Cells));

        // Pick up the request-landing key and put it down on the folder: it goes in.
        page.Do(Tap(2) + Tap(3));
        Assert.Equal("gear,qt,-,section:Approach", page.Text(Cells));
        Assert.Equal("preset/Flight/atc", page.Text("actionsArranging.sections[0].keys.join()"));
        Assert.Equal(0, page.Count("__fetch.calls.filter((c) => c.url === '/api/game/press').length"));

        // Picked up, the folder opens to arrange what is inside.
        page.Do(Tap(3));
        Assert.False(page.Truth("__dom.node('#actions-folder-open').hidden"));
        page.Do(Band("open"));
        Assert.Equal("section:Approach", page.Text("actionDeckShown(actionDecks(actionsData))"));
        Assert.Equal("atc", page.Text(Cells));

        // Back in Flight, the folder taken off gives its key back.
        page.Do("actionsOpenDeck('Flight');" + Tap(3) + Band("take-off"));
        Assert.Equal(0, page.Count("actionsArranging.sections.length"));
        Assert.True(page.Truth("actionDecks(actionsData).find((d) => d.id === 'Flight').panels.some((p) => p.commands.some((c) => c.id === 'preset/Flight/atc'))"));
    }

    private const string Where = "__dom.node('#actions-folder-where').options.map((o) => o.value + '=' + o.textContent).join('|')";

    [Fact]
    public void Where_offers_every_deck_it_can_open_from_not_only_the_one_on_screen()
    {
        var page = ActionsPage();
        page.Do("startActionsArranging(); actionsArranging.columns = 3; renderActions();");
        page.Do(Band("folder") + "__dom.node('#actions-folder-name').value = 'Pad'; __dom.node('#actions-folder-where').value = '';" + Band("folder-save"));
        // On Pad's own deck: Pad is offered as a home, and Flight and Combat too.
        page.Do("actionsOpenDeck('Combat');" + Band("folder"));
        Assert.Equal("=Its own deck|Pad=Inside Pad|Flight=Inside Flight|Combat=Inside Combat", page.Text(Where));
        Assert.Equal("Combat", page.Text("__dom.node('#actions-folder-where').value"));

        // Made inside Flight from the Combat deck: it is a key in Flight, not Combat.
        page.Do("__dom.node('#actions-folder-name').value = 'Pads'; __dom.node('#actions-folder-where').value = 'Flight';" + Band("folder-save"));
        Assert.Equal("Pads", page.Text("actionsArranging.sections.find((s) => s.parent === 'Flight').name"));
        Assert.True(page.Truth("actionDecks(actionsData).find((d) => d.id === 'Flight').panels.some((p) => p.commands.some((c) => c.id === 'section:Pads'))"));

        // Since 1.4.51 a folder inside a deck is a home for a third, listed after its deck by the way to it.
        page.Do("actionsOpenDeck('section:Pads');" + Band("folder"));
        Assert.Equal("=Its own deck|Pad=Inside Pad|Flight=Inside Flight|Pads=Inside Flight › Pads|Combat=Inside Combat", page.Text(Where));
        Assert.Equal("Pads", page.Text("__dom.node('#actions-folder-where').value"));
        page.Do(Band("folder-cancel"));
        // A folder is not offered to itself.
        page.Do("actionsOpenDeck('section:Pad'); openActionsFolderForm('Pad');");
        Assert.Equal("=Its own deck|Flight=Inside Flight|Pads=Inside Flight › Pads|Combat=Inside Combat", page.Text(Where));
    }

    [Fact]
    public void Both_pages_refuse_the_same_names()
    {
        var page = new Page();
        Assert.Contains("Quantum Wake", page.Text("sectionNameProblem('Follow Me')"));
        Assert.Contains("already", page.Text("sectionNameProblem('pad', { sections: [{ name: 'Pad' }] })"));
        Assert.Equal("", page.Text("sectionNameProblem('Pad', { sections: [{ name: 'Pad' }], editing: 'Pad' })"));
        Assert.Contains("24", page.Text("sectionNameProblem('A name far too long for any key')"));
    }
}
