namespace Quantumwake.WebTests;

/// <summary>
/// "A set list of icon and categories" (1.4.46): a folder of the pilot's
/// belongs to one category from a fixed list, the way the app divides its own
/// folders. The category gives it its colour and the folders it stands with;
/// the pictures are every icon the deck's keys are drawn with, grouped by
/// category and drawn in the colour the folder will wear.
/// </summary>
public sealed class FolderCategoriesTests
{
    private const string Deck = """
        {"ready":true,"profileFound":true,"version":"1.4.46","commands":[
          {"id":"preset/Flight/gear","group":"Flight","label":"Landing\nGear","key":"n","preset":true,"action":"spaceship_movement/v_toggle_landing_system","appearance":{"icon":"gear","color":"#77d8f0"}},
          {"id":"preset/Scan/ping","group":"Scan","label":"Ping","key":"tab","preset":true,"action":"spaceship_radar/v_invoke_ping","appearance":{"icon":"scan","color":"#8cb8ff"}},
          {"id":"preset/Mining/fire","group":"Mining","label":"Laser","key":"m","preset":true,"action":"spaceship_mining/v_fire","appearance":{"icon":"mining","color":"#f4cd65"}},
          {"id":"preset/Combat/decoy","group":"Combat","label":"Decoy","key":"h","preset":true,"action":"spaceship_defensive/v_decoy","appearance":{"icon":"combat","color":"#ffa08b"}}],
         "parents":{},
         "groups":[{"name":"Flight","title":"Flight"},{"name":"Scan","title":"Scan"},{"name":"Mining","title":"Mining"},{"name":"Combat","title":"Combat"}],
         "situations":[{"id":"flight","defaults":["preset/Flight/gear"]}],
         "categories":[{"id":"flying","title":"Flying","color":"#77d8f0","folder":"flight"},{"id":"fighting","title":"Fighting","color":"#ffa08b","folder":"combat"},
           {"id":"scanning","title":"Scanning","color":"#8cb8ff","folder":"scan"},{"id":"mining","title":"Mining","color":"#f4cd65","folder":"mining"},
           {"id":"other","title":"Other","color":"#b2c5e5","folder":"utilities"}],
         "looks":[{"id":"flight","title":"Flight","category":"flying","color":"#77d8f0"},{"id":"quantum","title":"Quantum","category":"flying","color":"#77d8f0"},
           {"id":"combat","title":"Combat","category":"fighting","color":"#ffa08b"},{"id":"target","title":"Target","category":"fighting","color":"#ffa08b"},
           {"id":"scan","title":"Scan","category":"scanning","color":"#8cb8ff"},{"id":"mining","title":"Mining","category":"mining","color":"#f4cd65"},
           {"id":"command","title":"Plain","category":"other","color":"#b2c5e5"}],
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

    private static string Click(string attribute, string value) =>
        $"__dom.node('#deck-section-looks').fire('click', {{ target: {{ closest: (s) => s === '[data-{attribute}]' ? {{ dataset: {{ {attribute}: '{value}' }} }} : null }} }});";

    private const string Buttons = "__dom.node('#deck-section-looks').descendants().filter((n) => n.dataset && n.dataset.{0})";

    [Fact]
    public void The_form_offers_the_fixed_categories_and_every_picture_grouped_under_them()
    {
        var page = DeckPage();
        page.Do("openDeckSectionForm();");
        Assert.Equal("flying,fighting,scanning,mining,other", page.Text(string.Format(Buttons, "category") + ".map((n) => n.dataset.category).join()"));
        Assert.Equal("flight,quantum,combat,target,scan,mining,command", page.Text(string.Format(Buttons, "look") + ".map((n) => n.dataset.look).join()"));
        // A new folder starts as Other, plain.
        Assert.Equal("other|command", page.Text("deckSectionForm.category + '|' + deckSectionForm.look"));
    }

    [Fact]
    public void A_picture_picked_first_brings_its_category_and_a_category_picked_after_keeps_the_picture()
    {
        var page = DeckPage();
        page.Do("openDeckSectionForm();" + Click("look", "scan"));
        Assert.Equal("scanning|scan", page.Text("deckSectionForm.category + '|' + deckSectionForm.look"));
        // A folder called Scanning, for mining: the scanner picture stays, the colour is Mining's.
        page.Do(Click("category", "mining"));
        Assert.Equal("mining|scan", page.Text("deckSectionForm.category + '|' + deckSectionForm.look"));
        page.Do("__dom.node('#deck-section-name').value = 'Scanning'; saveDeckSection();");
        Assert.Equal("Scanning|scan|mining", page.Text("deckSections.map((s) => [s.name, s.look, s.category].join('|')).join()"));
        Assert.Equal("scan|#f4cd65", page.Text("(() => { const a = deckArt({ group: 'Scanning' }, true); return a.icon + '|' + a.color; })()"));
    }

    [Fact]
    public void A_category_picked_first_brings_its_first_picture_until_one_is_picked()
    {
        var page = DeckPage();
        page.Do("openDeckSectionForm();" + Click("category", "fighting"));
        Assert.Equal("fighting|combat", page.Text("deckSectionForm.category + '|' + deckSectionForm.look"));
        page.Do(Click("look", "target") + Click("category", "flying"));
        Assert.Equal("flying|target", page.Text("deckSectionForm.category + '|' + deckSectionForm.look"));
    }

    [Fact]
    public void Folders_of_one_category_stand_together_on_the_deck_and_in_the_list_under_its_heading()
    {
        var page = DeckPage();
        page.Do("""
            deckSetSections([
              { name: 'Approach', look: 'flight', category: 'flying', keys: ['preset/Flight/gear'] },
              { name: 'Rocks', look: 'mining', category: 'mining', keys: ['preset/Mining/fire'] },
              { name: 'Jump', look: 'quantum', category: 'flying', keys: [] }]);
            deckSelection = new Set(['preset/Flight/gear', 'preset/Mining/fire']);
            renderStreamDeck();
            """);
        Assert.Equal("Approach,Jump,Rocks", page.Text("deckTree(deckSelected()).folders.slice(0, 3).join()"));
        Assert.Equal("Approach,Jump,Rocks", page.Text("deckExportPages()[''][0].filter(Boolean).slice(0, 3).join()"));
        // The list: a heading in the category's colour, then its folders.
        Assert.Equal("Flying|Approach|Jump|Mining|Rocks", page.Text("__dom.node('#deck-sections-list').children.map((n) => n.className === 'deck-section-category' ? n.textContent : n.querySelector('strong').textContent).join('|')"));
        Assert.Equal("#f4cd65", page.Text("__dom.node('#deck-sections-list').children[3].style['--section-color']"));
        // Stored as he made them.
        Assert.Equal("Approach,Rocks,Jump", page.Text("deckChoice().sections.map((s) => s.name).join()"));
    }

    [Fact]
    public void A_folder_saved_before_categories_takes_the_one_its_picture_is_offered_under_and_keeps_its_picture()
    {
        var page = DeckPage();
        page.Do("applyDeckChoice({ model: '15', selection: ['preset/Combat/decoy'], sections: [{ name: 'Trouble', look: 'combat', parent: '', keys: ['preset/Combat/decoy'] }] }); renderStreamDeck();");
        Assert.Equal("combat|#ffa08b", page.Text("(() => { const a = deckArt({ group: 'Trouble' }, true); return a.icon + '|' + a.color; })()"));
        // Nothing is invented for it in what is saved: it takes its picture's category wherever it is read.
        Assert.False(page.Truth("'category' in deckChoice().sections[0]"));
    }

    [Fact]
    public void The_export_carries_each_folders_face_and_a_page_that_cannot_draw_one_still_exports()
    {
        var page = DeckPage();
        page.Serve("/api/streamdeck/profile", "{}");
        page.Do("""
            deckSetSections([{ name: 'Scanning', look: 'scan', category: 'mining', keys: ['preset/Scan/ping'] }]);
            deckSelection = new Set(['preset/Scan/ping']); renderStreamDeck();
            """);
        // No canvas in the test page: no faces, and no error.
        page.Do("globalThis.__faces = JSON.stringify(await sectionFaces(deckSections, deckSectionAppearance));");
        Assert.Equal("{}", page.Text("__faces"));
        page.Do("try { await __dom.node('#deck-download').fire('click'); } catch (e) { }");
        Assert.Contains("\"sections\":[{\"name\":\"Scanning\",\"look\":\"scan\",\"category\":\"mining\"", page.BodyOf("/api/streamdeck/profile"));
        Assert.Contains("\"pictures\":{}", page.BodyOf("/api/streamdeck/profile"));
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

    private static string Band(string what, string attribute = "x", string value = "") =>
        $"__dom.node('#actions-arranger').fire('click', {{ target: {{ closest: (s) => s === '[data-arrange]' ? {{ dataset: {{ arrange: '{what}' }} }} : s === '[data-{attribute}]' ? {{ dataset: {{ {attribute}: '{value}' }} }} : null }} }});";

    [Fact]
    public void On_the_actions_page_a_folder_takes_a_category_and_its_chip_and_key_wear_its_colour()
    {
        var page = ActionsPage();
        page.Do("startActionsArranging(); renderActions();");
        page.Do(Band("folder"));
        Assert.Contains("Mining", page.NodeText("#actions-folder-looks"));
        page.Do(Band("look", "look", "scan") + Band("category", "category", "mining")
            + "__dom.node('#actions-folder-name').value = 'Scanning'; __dom.node('#actions-folder-where').value = '';" + Band("folder-save"));
        Assert.Equal("Scanning|scan|mining", page.Text("actionsArranging.sections.map((s) => [s.name, s.look, s.category].join('|')).join()"));
        var chip = "[...__dom.node('#actions-decks').children].find((c) => c.textContent === 'Scanning')";
        Assert.Equal("#f4cd65", page.Text(chip + ".style['--section-color']"));

        // Inside a deck, its folder key wears the picture in the category's colour.
        page.Do(Band("folder") + Band("look", "look", "target")
            + "__dom.node('#actions-folder-name').value = 'Threats'; __dom.node('#actions-folder-where').value = 'Combat';" + Band("folder-save"));
        Assert.Equal("target|#ffa08b", page.Text("(() => { const k = actionDecks(actionsData).find((d) => d.id === 'Combat').panels.flatMap((p) => p.commands).find((c) => c.folder === true); return k.appearance.icon + '|' + k.appearance.color; })()"));
    }
}
