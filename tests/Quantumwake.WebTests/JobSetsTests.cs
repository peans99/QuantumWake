namespace Quantumwake.WebTests;

/// <summary>
/// Mining run and Salvage run (1.4.44) on the Actions page, and what made
/// them work there: a command picked from the game's whole catalogue (Set
/// Mining Operator Mode, a beam spacing key, the On foot deck's helmet) is
/// pressed by its own id. The server names an action only for a preset or a
/// live key, and the page used to grey every other key, or, when the
/// catalogue command carried the name of the deck folder it joins, draw it as
/// a folder key that opened nothing.
/// </summary>
public sealed class JobSetsTests
{
    private const string Deck = """
        {"ready":true,"profileFound":true,"version":"1.4.44","commands":[
          {"id":"preset/Mining/mining_mode","group":"Mining","label":"Mining\nMode","key":"","preset":true,"problem":"No supported keyboard or mouse binding.","action":"seat_general/v_toggle_mining_mode","appearance":{"icon":"mining","color":"#f4cd65"}},
          {"id":"preset/Mining/mining_fire","group":"Mining","label":"Laser\nOn/Off","key":"ralt+f2","preset":true,"action":"spaceship_mining/v_toggle_mining_laser_fire","appearance":{"icon":"mining","color":"#f4cd65"}},
          {"id":"seat_general/v_set_mining_mode","group":"Vehicles - Seats and Operator Modes","label":"Set Mining Operator Mode","key":"","preset":false,"game":true,"folder":"Combat","appearance":{"icon":"mining","color":"#b2c5e5"}},
          {"id":"player/toggleEquipHelmet","group":"On Foot - All","label":"Helmet","key":"h","preset":false,"appearance":{"icon":"command","color":"#a6bad0"}},
          {"id":"live/modes","group":"Live Flight","label":"Modes","key":"b","preset":true,"live":"modes","style":"text","action":"spaceship_movement/v_master_mode_cycle_long"},
          {"id":"live/balance","group":"Live Session","label":"aUEC","key":"","preset":true,"live":"balance","style":"number"}],
         "parents":{"Live Flight":"Live","Live Session":"Live"},
         "groups":[],
         "situations":[{"id":"mining","defaults":["preset/Mining/mining_fire"]},{"id":"foot","defaults":["player/toggleEquipHelmet"]}],
         "looks":[{"id":"mining","title":"Mining","category":"Work","color":"#f4cd65"}],
         "suggestions":[
           {"id":"mining","name":"Mining run","why":"From the game's mining commands and the app's Mining folder, not from your own trips.","keep":[],"sections":[
             {"name":"Laser","look":"mining","parent":"","keys":["preset/Mining/mining_mode","seat_general/v_set_mining_mode","preset/Mining/mining_fire","live/modes","live/balance"],"follow":["mining"]}]}]}
        """;

    private static Page ActionsPage(string situation = "mining")
    {
        var page = new Page();
        page.Serve("/api/streamdeck", Deck);
        page.Serve("/api/streamdeck/state", $$$"""{"status":"live","situation":"{{{situation}}}","lit":{}}""");
        page.Serve("/api/tablets", """{"here":true,"listening":false,"network":false,"tablets":[]}""");
        page.Serve("/api/actions/layouts", """{"layouts":[]}""");
        page.Serve("/api/game/press", """{"sent":true,"route":"game"}""");
        page.Do("""
            localStorage.store = {}; actionsMine = []; actionsEditing = false; actionsFollow = true; actionsDeck = null; actionsNote = null;
            actionsArranging = null; actionsLayouts = []; actionsLayoutPick = ''; actionsOwn = null; actionsDropped = false;
            await loadActions();
            """);
        return page;
    }

    private const string Keys = "[...__dom.node('#actions-board').querySelectorAll('.actions-key')].map((k) => (k.disabled ? 'x ' : '') + (k.dataset.command || 'folder:' + k.dataset.openDeck)).join('|')";

    [Fact]
    public void Wearing_the_mining_run_opens_its_laser_folder_while_mining_and_every_key_with_a_way_to_press_it_presses()
    {
        var page = ActionsPage();
        page.Do("pickActionsLayout('suggest:mining');");

        Assert.Equal("section:Laser", page.Text("actionDeckShown(actionDecks(actionsData))"));
        // The toggle has no key and greys; the Set key, which the game runs, is a key and not a folder;
        // the reading with no action is a reading.
        Assert.Equal("x preset/Mining/mining_mode|seat_general/v_set_mining_mode|preset/Mining/mining_fire|live/modes|x live/balance", page.Text(Keys));
        Assert.Contains("not from your own trips", page.NodeText("#actions-layout-why"));

        page.Do("await pressAction(actionsData.commands.find((c) => c.id === 'seat_general/v_set_mining_mode'));");
        Assert.Contains("\"id\":\"seat_general/v_set_mining_mode\"", page.BodyOf("/api/game/press"));
    }

    [Fact]
    public void The_on_foot_deck_presses_catalogue_keys_by_their_own_id()
    {
        var page = ActionsPage("foot");
        page.Do("actionsDeck = 'foot'; actionsFollow = false; renderActions();");
        Assert.Equal("player/toggleEquipHelmet", page.Text(Keys));
        page.Do("await pressAction(actionsData.commands.find((c) => c.id === 'player/toggleEquipHelmet'));");
        Assert.Contains("\"id\":\"player/toggleEquipHelmet\"", page.BodyOf("/api/game/press"));
    }

    [Fact]
    public void A_preset_and_a_live_key_keep_the_action_the_server_named()
    {
        var page = ActionsPage();
        Assert.Equal("spaceship_mining/v_toggle_mining_laser_fire", page.Text("actionsData.commands.find((c) => c.id === 'preset/Mining/mining_fire').action"));
        Assert.Equal("spaceship_movement/v_master_mode_cycle_long", page.Text("actionsData.commands.find((c) => c.id === 'live/modes').action"));
        Assert.False(page.Truth("Boolean(actionsData.commands.find((c) => c.id === 'live/balance').action)"));
        // An unmatched preset stays without one: it has nothing to press.
        Assert.Equal("seat_general/v_toggle_mining_mode", page.Text("actionsData.commands.find((c) => c.id === 'preset/Mining/mining_mode').action"));
    }
}
