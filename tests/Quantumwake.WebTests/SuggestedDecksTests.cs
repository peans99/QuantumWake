namespace Quantumwake.WebTests;

/// <summary>
/// Quantum Wake's suggested groupings (1.4.39): offered on the Stream Deck
/// page beside the pilot's saved choices and on the Actions page beside his
/// layouts, from one definition the server sends both. A suggestion is a set
/// of folders of its own; a key named in one stands there and not in its own.
/// </summary>
public sealed class SuggestedDecksTests
{
    private const string Deck = """
        {"ready":true,"profileFound":true,"version":"1.4.39","commands":[
          {"id":"preset/Flight/gear","group":"Flight","label":"Landing\nGear","key":"n","preset":true,"action":"spaceship_movement/v_toggle_landing_system","appearance":{"icon":"gear","color":"#77d8f0"}},
          {"id":"preset/Flight/qt","group":"Flight","label":"Quantum\nJump","key":"b","preset":true,"action":"spaceship_quantum/v_quantum_travel","appearance":{"icon":"quantum","color":"#77d8f0"}},
          {"id":"preset/Flight/nav","group":"Flight","label":"NAV\nMode","key":"","preset":true,"problem":"No key in Star Citizen","action":"spaceship_movement/v_nav_mode","appearance":{"icon":"flight","color":"#77d8f0"}},
          {"id":"preset/Combat/decoy","group":"Combat","label":"Decoy","key":"h","preset":true,"action":"spaceship_defensive/v_decoy","appearance":{"icon":"combat","color":"#ffa08b"}},
          {"id":"preset/Combat/noise","group":"Combat","label":"Noise","key":"j","preset":true,"action":"spaceship_defensive/v_noise","appearance":{"icon":"combat","color":"#ffa08b"}},
          {"id":"preset/Ship Systems/power","group":"Ship Systems","label":"Power\nAll","key":"u","preset":true,"action":"spaceship_power/v_power_toggle","appearance":{"icon":"power","color":"#7be08c"}},
          {"id":"preset/Power/pip_wpn_up","group":"Power","label":"WPN\n+","key":"f5","preset":true,"action":"spaceship_power/v_wpn_up","appearance":{"icon":"weapons","color":"#ffa08b"}},
          {"id":"preset/Mining/fire","group":"Mining","label":"Laser","key":"m","preset":true,"action":"spaceship_mining/v_fire","appearance":{"icon":"mining","color":"#f4cd65"}},
          {"id":"live/speed","group":"Live Flight","label":"Speed","key":"","preset":true,"live":"speed","style":"bar"},
          {"id":"player/mobiglas","group":"On Foot - All","label":"mobiGlas","key":"f1","preset":false,"action":"player/mobiglas","appearance":{"icon":"command","color":"#a6bad0"}}],
         "parents":{"Power":"Ship Systems","Live Flight":"Live"},
         "groups":[],
         "situations":[{"id":"flight","defaults":["preset/Flight/gear"]},{"id":"foot","defaults":["player/mobiglas"]}],
         "looks":[{"id":"flight","title":"Flight","category":"Flying","color":"#77d8f0"},{"id":"combat","title":"Combat","category":"Fighting","color":"#ffa08b"},{"id":"ground","title":"Ground and on foot","category":"Ground","color":"#c4d98b"}],
         "suggestions":[
           {"id":"run","name":"Cargo run","why":"Folders in the order a trip goes.","keep":[],"sections":[
             {"name":"Take-off & landing","look":"flight","parent":"","keys":["preset/Flight/gear","preset/Flight/nav","live/speed"],"follow":["flight"]},
             {"name":"Unpressable","look":"flight","parent":"","keys":["preset/Flight/nav"]},
             {"name":"On foot","look":"ground","parent":"","keys":["player/mobiglas"],"follow":["foot"]}]},
           {"id":"fight","name":"Dogfight","why":"Targets and weapons on one page.","keep":["Power"],"sections":[
             {"name":"Fight","look":"combat","parent":"","keys":["preset/Combat/decoy","preset/Combat/noise"],"follow":["combat"]}]}]}
        """;

    private static Page DeckPage()
    {
        var page = new Page();
        page.Serve("/api/streamdeck?defaults=false", Deck);
        page.Serve("/api/setups?kind=deck", "[]");
        page.Do("await loadStreamDeck();");
        return page;
    }

    private static string Pick(string value) =>
        $"__dom.node('#deck-saved').value = '{value}'; await __dom.node('#deck-saved').fire('change');";

    [Fact]
    public void The_deck_offers_the_suggestions_as_the_apps_above_the_pilots_own_saves()
    {
        var page = DeckPage();
        var text = page.Text("__dom.node('#deck-saved').descendants().map((n) => n.tagName === 'optgroup' ? '[' + n.label + ']' : n.textContent).join('|')");
        Assert.Contains("[Suggested by Quantum Wake]|Cargo run|Dogfight", text);
        Assert.True(page.Truth("__dom.node('#deck-suggest-why').hidden"));
    }

    [Fact]
    public void Picking_one_fills_the_choice_with_its_folders_and_the_keys_the_deck_can_press()
    {
        var page = DeckPage();
        page.Do(Pick("suggest:run"));

        // NAV has no binding: it stays in the folder, off the deck; a folder of nothing pressable is left off.
        Assert.Equal("live/speed,player/mobiglas,preset/Flight/gear", page.Text("[...deckSelection].sort().join()"));
        Assert.Equal("Take-off & landing|On foot", page.Text("deckSections.map((s) => s.name).join('|')"));
        // Mining is not part of it, and Flight is not on the deck: its key stands in the suggestion's folder.
        Assert.Equal("Take-off & landing,On foot", page.Text("deckTree(deckSelected()).folders.join()"));
        Assert.Contains("Folders in the order a trip goes.", page.NodeText("#deck-suggest-why"));
        Assert.False(page.Truth("__dom.node('#deck-suggest-why').hidden"));
        // Kept with the choice, and sent with the profile, so the deck is the preview.
        Assert.True(page.Truth("deckChoice().sections.length === 2"));
        Assert.Equal("Take-off & landing", page.Text("deckExportPages()[''][0][0]"));
        Assert.Equal("<,preset/Flight/gear,live/speed", page.Text("deckExportPages()['Take-off & landing'][0].filter(Boolean).join()"));
    }

    [Fact]
    public void A_suggestion_keeps_the_apps_own_folders_it_names_whole()
    {
        var page = DeckPage();
        page.Do(Pick("suggest:fight"));
        Assert.Equal("preset/Combat/decoy,preset/Combat/noise,preset/Power/pip_wpn_up", page.Text("[...deckSelection].sort().join()"));
        Assert.Equal("Fight,Power", page.Text("deckTree(deckSelected()).folders.join()"));
        // The folder wears the picture it was given.
        Assert.Equal("combat", page.Text("deckArt({ group: 'Fight' }, true).icon"));
    }

    [Fact]
    public void A_key_dropped_on_one_of_its_folders_moves_into_it_and_off_it_goes_back_to_its_own()
    {
        var page = DeckPage();
        page.Do(Pick("suggest:fight"));
        page.Do("deckPreviewGroup = 'Fight'; renderDeckPreview(); deckPlaceKey('Fight', 'preset/Flight/qt', 3);");
        Assert.Equal("preset/Combat/decoy,preset/Combat/noise,preset/Flight/qt", page.Text("deckSectionNamed('Fight').keys.join()"));
        Assert.Equal("Fight", page.Text("deckFolderOf(deckCommands.find((c) => c.id === 'preset/Flight/qt'))"));

        page.Do("deckTakeOff('Fight', deckFolderPages('Fight', deckSelected(), '15').flat().indexOf('preset/Flight/qt'));");
        Assert.False(page.Truth("deckSelection.has('preset/Flight/qt')"));
        Assert.Equal("Flight", page.Text("deckFolderOf(deckCommands.find((c) => c.id === 'preset/Flight/qt'))"));
    }

    // ---------- The Actions page ----------

    private static Page ActionsPage(string state = """{"status":"live","situation":"flight","lit":{}}""")
    {
        var page = new Page();
        page.Serve("/api/streamdeck", Deck);
        page.Serve("/api/streamdeck/state", state);
        page.Serve("/api/tablets", """{"here":true,"listening":false,"network":false,"tablets":[]}""");
        page.Serve("/api/actions/layouts", """{"layouts":[]}""");
        page.Do("""
            localStorage.store = {}; actionsMine = []; actionsEditing = false; actionsFollow = true; actionsDeck = null; actionsNote = null;
            actionsArranging = null; actionsLayouts = []; actionsLayoutPick = ''; actionsOwn = null; actionsDropped = false;
            await loadActions();
            """);
        return page;
    }

    private const string Chips = "[...__dom.node('#actions-decks').children].map((c) => c.textContent).join('|')";

    [Fact]
    public void The_actions_page_offers_the_same_suggestions_and_wearing_one_makes_its_folders_the_decks()
    {
        var page = ActionsPage();
        var picker = page.Text("__dom.node('#actions-layout-pick').descendants().map((n) => n.tagName === 'optgroup' ? '[' + n.label + ']' : n.textContent).join('|')");
        Assert.Contains("[Suggested by Quantum Wake]|Cargo run|Dogfight", picker);

        page.Do("pickActionsLayout('suggest:run');");
        // Its folders, nothing else of the app's, and Your keys as always.
        Assert.Equal("Take-off & landing|Unpressable|On foot|Your keys", page.Text(Chips));
        // Following the game opens the folder that follows flight, not the app's Flight.
        Assert.Equal("section:Take-off & landing", page.Text("actionDeckShown(actionDecks(actionsData))"));
        // The key with no binding is there, greyed; the reading draws as the deck's live key.
        Assert.Equal(1, page.Count("__dom.node('#actions-board').querySelectorAll('.unbound').length"));
        Assert.Equal(1, page.Count("__dom.node('#actions-board').querySelectorAll('.actions-live').length"));
        Assert.Contains("Folders in the order a trip goes.", page.NodeText("#actions-layout-why"));
    }

    [Fact]
    public void A_key_in_a_folder_of_the_layout_is_not_also_in_its_own_deck()
    {
        var page = ActionsPage();
        page.Do("pickActionsLayout('suggest:fight');");
        Assert.Equal("Fight|Ship Systems|Your keys", page.Text(Chips));
        Assert.False(page.Truth("actionDecks(actionsData).some((d) => d.id === 'Combat')"));
        // The pips lead the folder that follows a fight, as they lead Combat.
        Assert.True(page.Truth("actionDecks(actionsData).find((d) => d.id === 'section:Fight').panels[0].pips === true"));
    }

    [Fact]
    public void Arranging_a_suggestion_starts_a_copy_of_the_pilots_own_and_never_changes_it()
    {
        var page = ActionsPage();
        page.Do("pickActionsLayout('suggest:fight'); startActionsArranging();");
        Assert.Equal("My Dogfight", page.Text("__dom.node('#actions-layout-name').value"));

        // Its own name is the app's.
        page.Do("__dom.node('#actions-layout-name').value = 'dogfight'; await saveActionsArranging();");
        Assert.Contains("one of Quantum Wake", page.NodeText("#actions-arrange-note"));
        Assert.Equal(0, page.Count("__fetch.calls.filter((c) => c.url === '/api/actions/layouts' && c.method === 'POST').length"));

        page.Do("__dom.node('#actions-layout-name').value = 'My Dogfight'; await saveActionsArranging();");
        var posted = page.Text("JSON.stringify(JSON.parse(__fetch.calls.filter((c) => c.url === '/api/actions/layouts' && c.method === 'POST').pop().body).layouts[0])");
        Assert.Contains("\"name\":\"My Dogfight\"", posted);
        Assert.Contains("\"sections\":[{\"name\":\"Fight\"", posted);
        Assert.Contains("\"keep\":[\"Power\"]", posted);
        Assert.Contains("\"from\":\"fight\"", posted);
    }

    [Fact]
    public void A_folder_inside_a_deck_is_a_key_that_opens_it_and_a_way_back()
    {
        var page = ActionsPage();
        page.Do("""
            actionsOwn = { name: 'Mine', decks: {}, sections: [{ name: 'Landing', look: 'flight', parent: 'Flight', keys: ['preset/Flight/gear'] }] };
            pickActionsLayout(ACTIONS_OWN_PICK);
            """);
        // Flight keeps its other keys and gains the folder key; the folder has no chip of its own.
        Assert.DoesNotContain("Landing", page.Text(Chips));
        Assert.Equal(1, page.Count("__dom.node('#actions-board').querySelectorAll('.actions-folder').length"));
        page.Do("__dom.node('#actions-board').fire('click', { target: { closest: (s) => s === '[data-open-deck]' ? { dataset: { openDeck: 'section:Landing' } } : null } });");
        Assert.Equal("section:Landing", page.Text("actionDeckShown(actionDecks(actionsData))"));
        Assert.Contains("Flight", page.Text("__dom.node('#actions-board').querySelectorAll('.actions-up')[0].textContent"));
        // Its deck's chip stays lit while it is open.
        Assert.Equal("Flight", page.Text("[...__dom.node('#actions-decks').children].find((c) => c.getAttribute('aria-pressed') === 'true').textContent"));
    }
}
