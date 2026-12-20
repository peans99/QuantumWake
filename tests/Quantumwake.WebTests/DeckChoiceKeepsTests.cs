namespace Quantumwake.WebTests;

/// <summary>
/// The Stream Deck page keeps what the pilot did (1.4.56): a hand-arranged
/// choice is kept before a suggestion or a saved choice replaces it, a
/// folder's parent survives a save of its name or picture, and the app's
/// limits on folders are said rather than applied silently. Each found in
/// the pre-release review of 1.4.51.
/// </summary>
public sealed class DeckChoiceKeepsTests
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
         "situations":[],
         "looks":[{"id":"flight","title":"Flight","category":"Flying","color":"#77d8f0"},{"id":"combat","title":"Combat","category":"Fighting","color":"#ffa08b"},{"id":"command","title":"Plain","category":"Other","color":"#a6bad0"}],
         "suggestions":[
           {"id":"run","name":"Cargo run","why":"Folders in the order a trip goes.","keep":[],"sections":[{"name":"Take-off","look":"flight","parent":"","keys":["preset/Flight/gear","preset/Flight/qt"]}]},
           {"id":"fight","name":"Dogfight","why":"Targets and weapons on one page.","keep":[],"sections":[{"name":"Fight","look":"combat","parent":"","keys":["preset/Combat/decoy","preset/Combat/noise"]}]}]LIMITS}
        """;

    private static Page DeckPage(string limits = "")
    {
        var page = new Page();
        page.Serve("/api/streamdeck?defaults=false", Deck.Replace("LIMITS", limits));
        page.Serve("/api/setups?kind=deck", "[]");
        page.Do("await loadStreamDeck();");
        return page;
    }

    private static string Pick(string value) =>
        $"__dom.node('#deck-saved').value = '{value}'; await __dom.node('#deck-saved').fire('change');";

    private const string Kept = "__fetch.calls.filter((c) => c.url === '/api/setups' && c.method === 'POST')";

    // ---------- 4. a hand-made choice is kept before a suggestion replaces it ----------

    [Fact]
    public void A_choice_never_saved_is_kept_before_a_suggestion_replaces_it_and_can_be_picked_again()
    {
        var page = DeckPage();
        // Arranged by hand: Combat's noise unticked, as its box in the list does it.
        page.Do("deckSelection.delete('preset/Combat/noise'); renderStreamDeck();");
        var mine = page.Text("[...deckSelection].sort().join()");
        // The app answers the keep with the slot, and lists it from then on.
        page.Serve("/api/setups", """{"id":"k1","kind":"deck","name":"Before Cargo run"}""");
        page.Do("__fetch.routes['/api/setups?kind=deck'] = [{ id: 'k1', kind: 'deck', name: 'Before Cargo run', data: { ...deckChoice(), keptBefore: true } }];");

        page.Do(Pick("suggest:run"));

        Assert.Equal(1, page.Count(Kept + ".length"));
        var sent = $"JSON.parse({Kept}[0].body)";
        Assert.Equal("Before Cargo run", page.Text(sent + ".name"));
        Assert.Equal(mine, page.Text(sent + ".data.actions.slice().sort().join()"));
        Assert.True(page.Truth(sent + ".data.keptBefore === true"));
        // The suggestion is the choice now, and the line under the picker says where the old one went.
        Assert.Equal("Take-off", page.Text("deckSections.map((s) => s.name).join()"));
        Assert.Contains("kept under Saved choices as “Before Cargo run”", page.NodeText("#deck-suggest-why"));
        Assert.Contains("Before Cargo run", page.NodeText("#deck-saved"));

        // Looking at another suggestion without changing this one keeps nothing more: the slot still holds his.
        page.Do(Pick("suggest:fight"));
        Assert.Equal(1, page.Count(Kept + ".length"));

        // And picked, his deck is back.
        page.Do(Pick("k1"));
        Assert.Equal(mine, page.Text("[...deckSelection].sort().join()"));
        Assert.Equal(0, page.Count("deckSections.length"));
    }

    /// <summary>
    /// Keeping can fail, and then the deck that was replaced is gone after
    /// all: the page says so instead of saying nothing. A full list is not
    /// even tried, since the app makes room by dropping the oldest saved
    /// choice, which would be one of the pilot's own.
    /// </summary>
    [Fact]
    public void A_choice_that_could_not_be_kept_is_said_and_a_full_list_is_not_pushed_out_of()
    {
        var page = DeckPage();
        page.Do("deckSelection.delete('preset/Combat/noise'); renderStreamDeck();");
        // The app refuses the save.
        page.Do("__fetch.routes['/api/setups'] = undefined;");
        page.Do(Pick("suggest:run"));
        Assert.Contains("could not be kept", page.Text("__dom.node('#deck-suggest-why').textContent"));

        var full = DeckPage();
        full.Do("deckSelection.delete('preset/Combat/noise'); renderStreamDeck();");
        full.Do("deckSetups = Array.from({ length: 24 }, (_, i) => ({ id: 's' + i, kind: 'deck', name: 'Mine ' + i, data: { actions: ['x' + i] } }));");
        full.Do(Pick("suggest:run"));
        Assert.Equal(0, full.Count(Kept + ".length"));
        Assert.Contains("24 saved choices is the most", full.Text("__dom.node('#deck-suggest-why').textContent"));
    }

    [Fact]
    public void A_choice_already_saved_under_a_name_is_not_kept_again()
    {
        var page = DeckPage();
        page.Do("deckSelection.delete('preset/Combat/noise'); renderStreamDeck();");
        page.Do("__fetch.routes['/api/setups?kind=deck'] = [{ id: 's1', kind: 'deck', name: 'Desk', data: deckChoice() }]; await loadDeckSetups();");

        page.Do(Pick("suggest:run"));

        Assert.Equal(0, page.Count(Kept + ".length"));
        Assert.DoesNotContain("kept under Saved choices", page.NodeText("#deck-suggest-why"));
    }

    // ---------- 6. the folder form's Opens from ----------

    private static string NewFolder(string name, string parent) =>
        $"openDeckSectionForm(); __dom.node('#deck-section-name').value = '{name}'; __dom.node('#deck-section-parent').value = '{parent}'; __dom.node('#deck-section-parent').fire('change'); saveDeckSection();";

    private const string LookClick = "__dom.node('#deck-section-looks').fire('click', { target: { closest: (s) => s === '[data-look]' ? { dataset: { look: 'combat' } } : null } });";

    [Fact]
    public void A_folder_whose_parent_holds_no_ticked_key_keeps_it_on_a_new_picture()
    {
        var page = DeckPage();
        page.Do(NewFolder("Approach", "Flight"));
        // Nothing of Flight's ticked: it is no longer a folder on the deck's tree.
        page.Do("for (const id of ['preset/Flight/gear', 'preset/Flight/qt', 'preset/Flight/atc']) deckSelection.delete(id); renderStreamDeck();");
        Assert.DoesNotContain("Flight", page.Text("deckTree(deckSelected()).folders.join()"));

        page.Do("openDeckSectionForm('Approach');" + LookClick);
        // Its parent is still offered, and still the one picked.
        Assert.True(page.Truth("__dom.node('#deck-section-parent').options.some((o) => o.value === 'Flight')"));
        Assert.Equal("Flight", page.Text("__dom.node('#deck-section-parent').value"));

        page.Do("saveDeckSection();");
        Assert.Equal("Approach|Flight|combat", page.Text("deckSections.map((s) => [s.name, s.parent, s.look].join('|')).join()"));
    }

    [Fact]
    public void The_first_page_picked_stays_picked_through_a_picture()
    {
        var page = DeckPage();
        page.Do(NewFolder("Approach", "Flight"));
        page.Do("openDeckSectionForm('Approach'); __dom.node('#deck-section-parent').value = ''; __dom.node('#deck-section-parent').fire('change');" + LookClick);

        Assert.Equal("", page.Text("__dom.node('#deck-section-parent').value"));
        page.Do("saveDeckSection();");
        Assert.Equal("Approach||combat", page.Text("deckSections.map((s) => [s.name, s.parent, s.look].join('|')).join()"));
    }

    // ---------- 9. the app's limits ----------

    private const string Limits = """, "sectionLimits":{"folders":2,"keys":2}""";

    [Fact]
    public void The_folder_and_the_key_past_the_apps_limits_are_refused_with_the_reason()
    {
        var page = DeckPage(Limits);
        page.Do(NewFolder("Landing", "") + NewFolder("Approach", ""));
        page.Do(NewFolder("Third", ""));
        Assert.Equal("Landing,Approach", page.Text("deckSections.map((s) => s.name).join()"));
        Assert.Contains("You have 2 folders, as many as Quantum Wake keeps", page.NodeText("#deck-section-say"));

        page.Do("deckSectionForm = null; deckPlaceKey('Landing', 'preset/Flight/gear', 1); deckPlaceKey('Landing', 'preset/Flight/qt', 2);");
        Assert.False(page.Truth("deckPlaceKey('Landing', 'preset/Flight/atc', 3)"));
        Assert.Equal("preset/Flight/gear,preset/Flight/qt", page.Text("deckSectionNamed('Landing').keys.join()"));
        Assert.Contains("Landing already holds 2 keys", page.NodeText("#deck-sections-say"));
        Assert.False(page.Truth("__dom.node('#deck-sections-say').hidden"));
    }
}
