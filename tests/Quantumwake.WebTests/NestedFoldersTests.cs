namespace Quantumwake.WebTests;

/// <summary>
/// Folders inside his own folders (1.4.51): "allow also user to create sub
/// section of button on stream deck and action". Three levels at most - the
/// first page, a folder on it, one inside that, one inside that - on both
/// pages by the same rule as DeckSections.MaxLevel, and the deck built as
/// the preview shows it.
/// </summary>
public sealed class NestedFoldersTests
{
    private const string Deck = """
        {"ready":true,"profileFound":true,"version":"1.4.51","commands":[
          {"id":"preset/Flight/gear","group":"Flight","label":"Landing\nGear","key":"n","preset":true,"action":"spaceship_movement/v_toggle_landing_system","appearance":{"icon":"gear","color":"#77d8f0"}},
          {"id":"preset/Flight/qt","group":"Flight","label":"Quantum\nJump","key":"b","preset":true,"action":"spaceship_quantum/v_quantum_travel","appearance":{"icon":"quantum","color":"#77d8f0"}},
          {"id":"preset/Flight/atc","group":"Flight","label":"Request\nLanding","key":"x","preset":true,"action":"spaceship_movement/v_atc_request","appearance":{"icon":"flight","color":"#77d8f0"}},
          {"id":"preset/Combat/decoy","group":"Combat","label":"Decoy","key":"h","preset":true,"action":"spaceship_defensive/v_decoy","appearance":{"icon":"combat","color":"#ffa08b"}},
          {"id":"preset/Combat/noise","group":"Combat","label":"Noise","key":"j","preset":true,"action":"spaceship_defensive/v_noise","appearance":{"icon":"combat","color":"#ffa08b"}}],
         "parents":{},
         "groups":[{"name":"Flight","title":"Flight"},{"name":"Combat","title":"Combat"}],
         "situations":[{"id":"flight","defaults":["preset/Flight/gear"]}],
         "categories":[{"id":"flying","title":"Flying","color":"#77d8f0","folder":"flight"},{"id":"other","title":"Other","color":"#b2c5e5","folder":"utilities"}],
         "looks":[{"id":"flight","title":"Flight","category":"flying","color":"#77d8f0"},{"id":"command","title":"Plain","category":"other","color":"#b2c5e5"}],
         "suggestions":[]}
        """;

    // ---------- The Stream Deck page ----------

    private static Page DeckPage()
    {
        var page = new Page();
        page.Serve("/api/streamdeck?defaults=false", Deck);
        page.Serve("/api/setups?kind=deck", "[]");
        page.Do("await loadStreamDeck();");
        // Flight holds a key of its own, so it stands as a folder rather than giving its place to the one inside it.
        page.Do("deckSelection = new Set(['preset/Flight/gear']); renderStreamDeck();");
        return page;
    }

    private static string Make(string name, string parent) =>
        $"openDeckSectionForm(); __dom.node('#deck-section-name').value = '{name}'; __dom.node('#deck-section-parent').value = '{parent}'; saveDeckSection();";

    private const string Offered = "__dom.node('#deck-section-parent').options.map((o) => o.value + '=' + o.textContent).join('|')";

    [Fact]
    public void A_folder_inside_a_folder_inside_a_folder_and_no_deeper()
    {
        var page = DeckPage();
        page.Do(Make("Approach", "Flight") + "deckPlaceKey('Approach', 'preset/Flight/atc', 1);");
        page.Do(Make("Pads", "Approach") + "deckPlaceKey('Pads', 'preset/Flight/qt', 1);");
        Assert.Equal("Approach:Flight,Pads:Approach", page.Text("deckSections.map((s) => s.name + ':' + s.parent).join()"));
        Assert.Equal("Approach", page.Text("deckTree(deckSelected()).parent['Pads']"));
        Assert.Equal("Flight", page.Text("deckTree(deckSelected()).parent['Approach']"));
        // Built as shown: Pads is a key on Approach's page, its key on its own.
        Assert.Contains("Pads", page.Text("deckExportPages()['Approach'][0].join()"));
        Assert.Contains("preset/Flight/qt", page.Text("deckExportPages()['Pads'][0].join()"));

        // A new folder can open from Approach (level 2) but not from Pads (level 3).
        page.Do("openDeckSectionForm();");
        var offered = page.Text(Offered);
        Assert.Contains("Approach=Flight › Approach", offered);
        Assert.DoesNotContain("Pads=", offered);
        Assert.Contains("Flight=Flight", offered);
        Assert.Contains("=The first page", offered);
    }

    [Fact]
    public void A_folder_that_holds_one_moves_only_where_both_still_fit_and_never_into_itself()
    {
        var page = DeckPage();
        page.Do(Make("Approach", "Flight") + Make("Pads", "Approach") + Make("Ramp", ""));
        page.Do("openDeckSectionForm('Approach');");
        var offered = page.Text(Offered);
        // Approach holds Pads: inside Ramp, Pads would be level 3 - fine; inside nothing deeper.
        Assert.Contains("Ramp=", offered);
        Assert.Contains("Flight=", offered);
        Assert.DoesNotContain("Approach=", offered);
        Assert.DoesNotContain("Pads=", offered);
        Assert.Equal("Flight", page.Text("__dom.node('#deck-section-parent').value"));
    }

    [Fact]
    public void The_preview_walks_in_through_each_folder_and_back_out_the_same_way()
    {
        var page = DeckPage();
        page.Do(Make("Approach", "Flight") + Make("Pads", "Approach"));
        // Made, it opens on its page, with the way to it.
        Assert.Equal("Pads", page.Text("deckPreviewGroup"));
        Assert.Equal("Flight › Approach › Pads", page.NodeText("#deck-preview-location"));
        page.Do("deckPreviewBack();");
        Assert.Equal("Approach", page.Text("deckPreviewGroup"));
        page.Do("deckPreviewBack();");
        Assert.Equal("Flight", page.Text("deckPreviewGroup"));
    }

    [Fact]
    public void Taking_a_folder_off_takes_everything_inside_it_however_deep()
    {
        var page = DeckPage();
        page.Do(Make("Approach", "Flight") + "deckPlaceKey('Approach', 'preset/Flight/atc', 1);");
        page.Do(Make("Pads", "Approach") + "deckPlaceKey('Pads', 'preset/Flight/qt', 1);");
        var at = page.Count("deckExportPages()['Flight'][0].indexOf('Approach')");
        page.Do($"deckTakeOff('Flight', {at});");
        Assert.False(page.Truth("deckSelection.has('preset/Flight/atc') || deckSelection.has('preset/Flight/qt')"));
        Assert.True(page.Truth("deckSelection.has('preset/Flight/gear')"));
    }

    [Fact]
    public void A_choice_saved_with_a_folder_four_deep_is_built_three_deep_at_most_by_the_server_and_previewed_as_kept()
    {
        // The page shows what it was given; the server's Tidy is what keeps it to three (StreamDeckSectionsTests).
        var page = DeckPage();
        page.Do("deckSetSections([{ name: 'A', look: 'flight', parent: '' }, { name: 'B', look: 'flight', parent: 'A' }, { name: 'C', look: 'flight', parent: 'B' }]); renderStreamDeck();");
        Assert.Equal("3", page.Text("String(sectionLevel('C', deckSections))"));
        Assert.Equal("2", page.Text("String(sectionHeight('A', deckSections))"));
        Assert.Equal("1", page.Text("String(sectionLevel('Nobody', deckSections))"));
        // A ring reads as the first page and still ends.
        page.Do("deckSetSections([{ name: 'X', look: 'flight', parent: 'Y' }, { name: 'Y', look: 'flight', parent: 'X' }]); renderStreamDeck();");
        Assert.Equal(2, page.Count("deckTree(deckSelected()).folders.filter((f) => f === 'X' || f === 'Y').length"));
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
            localStorage.store = {}; actionsMine = []; actionsEditing = false; actionsFollow = false; actionsDeck = null; actionsNote = null;
            actionsArranging = null; actionsLayouts = []; actionsLayoutPick = ''; actionsOwn = null; actionsDropped = false;
            await loadActions();
            """);
        return page;
    }

    private static string Band(string what) =>
        $"__dom.node('#actions-arranger').fire('click', {{ target: {{ closest: (s) => s === '[data-arrange]' ? {{ dataset: {{ arrange: '{what}' }} }} : null }} }});";

    private static string Folder(string name, string where) =>
        Band("folder") + $"__dom.node('#actions-folder-name').value = '{name}'; __dom.node('#actions-folder-where').value = '{where}';" + Band("folder-save");

    private const string Where = "__dom.node('#actions-folder-where').options.map((o) => o.value + '=' + o.textContent).join('|')";

    [Fact]
    public void On_the_actions_page_a_folder_opens_inside_a_folder_inside_a_deck_with_the_way_back_at_each()
    {
        var page = ActionsPage();
        page.Do("startActionsArranging(); renderActions();");
        page.Do(Folder("Approach", "Flight"));
        page.Do("actionsOpenDeck('section:Approach');" + Band("folder"));
        // Approach is offered, by the way to it; a deck of its own too.
        Assert.Contains("Approach=Inside Flight › Approach", page.Text(Where));
        page.Do("__dom.node('#actions-folder-name').value = 'Pads'; __dom.node('#actions-folder-where').value = 'Approach';" + Band("folder-save"));

        var decks = "actionDecks(actionsData)";
        Assert.Equal("section:Approach", page.Text(decks + ".find((d) => d.id === 'section:Pads').parent"));
        Assert.True(page.Truth(decks + ".find((d) => d.id === 'section:Approach').panels.some((p) => p.commands.some((c) => c.id === 'section:Pads' && c.folder === true))"));

        // Open Pads: the way back is to Approach, and Flight's chip stays lit.
        page.Do("actionsOpenDeck('section:Pads'); renderActions();");
        Assert.Equal("section:Approach", page.Text("__dom.node('#actions-board').children[0].dataset.openDeck"));
        Assert.Equal("Flight", page.Text("[...__dom.node('#actions-decks').children].find((c) => c.getAttribute('aria-pressed') === 'true').dataset.deck"));

        // Pads is level 3: nothing opens from it.
        page.Do(Band("folder"));
        Assert.DoesNotContain("Pads=", page.Text(Where));
        page.Do(Band("folder-cancel"));

        // Saved with the layout, it is kept as made.
        page.Do("__dom.node('#actions-layout-name').value = 'Deep'; await saveActionsArranging();");
        var posted = page.Text("JSON.stringify(JSON.parse(__fetch.calls.filter((c) => c.url === '/api/actions/layouts' && c.method === 'POST').pop().body).layouts[0].sections.map((s) => [s.name, s.parent]))");
        Assert.Equal("[[\"Approach\",\"Flight\"],[\"Pads\",\"Approach\"]]", posted);
    }
}
