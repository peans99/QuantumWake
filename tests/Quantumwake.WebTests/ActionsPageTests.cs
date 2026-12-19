namespace Quantumwake.WebTests;

/// <summary>
/// The Actions page (1.3.76): the Stream Deck's folders as touch keys for a
/// second screen or a tablet, lit from the game's telemetry and pressed the
/// way the deck presses - through the game first, the key when it cannot.
/// </summary>
public sealed class ActionsPageTests
{
    private const string Deck = """
        {"ready":true,"commands":[
          {"id":"preset/Flight/gear","group":"Flight","label":"Landing\nGear","key":"n","activation":"tap","preset":true,"hold":0,"holdFor":0,"action":"spaceship_movement/v_toggle_landing_system","appearance":{"icon":"gear","color":"#77d8f0"}},
          {"id":"preset/Flight/qt","group":"Flight","label":"Quantum\nJump","key":"b","activation":"delayed_press","preset":true,"hold":800,"holdFor":0,"action":"spaceship_quantum/v_quantum_travel","appearance":{"icon":"quantum","color":"#77d8f0"}},
          {"id":"preset/Ship Systems/power","group":"Ship Systems","label":"Power\nAll","key":"u","activation":"press","preset":true,"hold":0,"holdFor":0,"action":"spaceship_power/v_power_toggle","appearance":{"icon":"power","color":"#77d8f0"}},
          {"id":"preset/Doors/open","group":"Doors","label":"Open\nDoors","key":"","activation":"press","preset":true,"problem":"No key in Star Citizen","action":"vehicle_general/v_open_all_doors","appearance":{"icon":"door","color":"#77d8f0"}},
          {"id":"preset/Live Flight/speed","group":"Live Flight","label":"Speed","key":"","preset":true,"live":"speed","appearance":{"icon":"flight","color":"#77d8f0"}},
          {"id":"player/mobiglas","group":"On foot","label":"mobiGlas","key":"f1","activation":"press","preset":false,"hold":0,"holdFor":0,"action":"player/mobiglas","appearance":{"icon":"command","color":"#77d8f0"}}],
         "parents":{"Doors":"Ship Systems","Live Flight":"Live"},
         "groups":[{"name":"Flight","title":"Flight"},{"name":"Ship Systems","title":"Ship Systems"},{"name":"Doors","title":"Doors"}],
         "situations":[{"id":"flight","defaults":["preset/Flight/gear"]},{"id":"foot","defaults":["player/mobiglas"]}]}
        """;

    private static Page Loaded(string state = """{"status":"live","situation":"flight","lit":{"spaceship_movement/v_toggle_landing_system":"on"}}""")
    {
        var page = new Page();
        page.Serve("/api/streamdeck", Deck);
        page.Serve("/api/streamdeck/state", state);
        page.Do("localStorage.store = {}; actionsFollow = true; actionsDeck = null; actionsNote = null; await loadActions();");
        return page;
    }

    [Fact]
    public void The_decks_are_the_top_folders_with_their_children_and_on_foot_but_no_live_readings()
    {
        var page = Loaded();

        Assert.Equal("Flight,Ship Systems,foot", page.Text("actionDecks(actionsData).map((d) => d.id).join()"));
        Assert.Equal("Ship Systems,Doors", page.Text("actionDecks(actionsData).find((d) => d.id === 'Ship Systems').panels.map((p) => p.title).join()"));
        Assert.Equal("player/mobiglas", page.Text("actionDecks(actionsData).find((d) => d.id === 'foot').panels[0].commands.map((c) => c.id).join()"));
    }

    [Fact]
    public void Following_shows_the_deck_for_what_you_are_doing_and_a_pick_by_hand_stops_it()
    {
        var page = Loaded("""{"status":"live","situation":"foot","lit":{}}""");
        Assert.Equal("foot", page.Text("actionDeckShown(actionDecks(actionsData))"));

        page.Do("__dom.node('#actions-decks').fire('click', { target: { closest: () => ({ dataset: { deck: 'Ship Systems' } }) } });");
        Assert.Equal("Ship Systems", page.Text("actionDeckShown(actionDecks(actionsData))"));
        Assert.False(page.Truth("actionsFollow"));
    }

    [Fact]
    public void A_key_the_game_reports_is_lit_and_a_held_one_says_hold()
    {
        var page = Loaded();

        Assert.Equal("on", page.Text("actionLamp(actionsData.commands[0])"));
        var board = page.NodeText("#actions-board");
        Assert.Contains("Landing Gear", board);
        Assert.Contains("hold", board);
        Assert.True(page.Truth("[...__dom.node('#actions-board').querySelectorAll('.lamp-on')].length === 1"));
        Assert.Equal("Lamps live from the game", page.NodeText("#actions-link"));
    }

    [Fact]
    public void A_key_with_no_binding_is_shown_but_cannot_be_pressed()
    {
        var page = Loaded("""{"status":"offline","situation":null,"lit":{}}""");
        page.Do("actionsFollow = false; actionsDeck = 'Ship Systems'; renderActions();");

        Assert.Contains("1 without a key", page.NodeText("#actions-board"));
        Assert.True(page.Truth("[...__dom.node('#actions-board').querySelectorAll('.unbound')].every((k) => k.disabled)"));
        Assert.Equal("Lamps need game telemetry", page.NodeText("#actions-link"));
    }

    [Fact]
    public void A_press_names_the_game_action_and_a_refusal_is_said()
    {
        var page = Loaded();
        page.Serve("/api/game/press", """{"sent":false,"key":"n","why":"Star Citizen is not the window in front"}""");

        page.Do("await pressAction(actionsData.commands[0]);");

        Assert.Contains("spaceship_movement/v_toggle_landing_system", page.BodyOf("/api/game/press"));
        Assert.Equal("Landing Gear was not pressed: Star Citizen is not the window in front", page.NodeText("#actions-note"));
    }

    [Fact]
    public void A_press_that_goes_through_clears_the_note()
    {
        var page = Loaded();
        page.Do("actionsNote = { tone: 'warn', text: 'old' };");
        page.Serve("/api/game/press", """{"sent":true,"route":"game"}""");

        page.Do("await pressAction(actionsData.commands[0]);");

        Assert.True(page.Truth("__dom.node('#actions-note').hidden"));
    }

    [Fact]
    public void From_a_device_that_is_not_paired_the_page_says_to_pair_it()
    {
        var page = Loaded();
        page.Fail("/api/game/press", 403, """{"message":"read-only"}""");

        page.Do("await pressAction(actionsData.commands[0]);");

        Assert.Contains("not press them until it is paired", page.NodeText("#actions-note"));
    }
}

/// <summary>Pairing a tablet from the Actions page (1.3.77).</summary>
public sealed class ActionsPairingTests
{
    private static Page Loaded(string tablets)
    {
        var page = new Page();
        page.Serve("/api/streamdeck", """{"ready":true,"commands":[{"id":"preset/Flight/gear","group":"Flight","label":"Landing\nGear","key":"n","preset":true,"action":"spaceship_movement/v_toggle_landing_system","appearance":{"icon":"gear","color":"#77d8f0"}}],"parents":{},"groups":[],"situations":[]}""");
        page.Serve("/api/streamdeck/state", """{"status":"offline","lit":{}}""");
        page.Serve("/api/tablets", tablets);
        page.Do("localStorage.store = {}; actionsNote = null; await loadActions(); await loadActionsTablets();");
        return page;
    }

    [Fact]
    public void A_device_that_is_not_paired_is_asked_for_the_code()
    {
        var page = Loaded("""{"here":false,"listening":true,"paired":false}""");

        Assert.Contains("type the six digits", page.NodeText("#actions-tablets"));
        Assert.True(page.Truth("Boolean(__dom.node('#actions-pair-code'))"));
    }

    [Fact]
    public void The_code_is_traded_for_a_secret_that_every_press_then_carries()
    {
        var page = Loaded("""{"here":false,"listening":true,"paired":false}""");
        page.Serve("/api/tablets/pair", """{"id":"ab12cd34","name":"iPad","token":"s3cret"}""");
        page.Serve("/api/tablets", """{"here":false,"listening":true,"paired":true}""");

        page.Do("await pairActionsDevice('12 34 56');");
        Assert.Contains("\"code\":\"123456\"", page.BodyOf("/api/tablets/pair"));
        Assert.Contains("Paired with the PC", page.NodeText("#actions-tablets"));
        Assert.Equal("s3cret", page.Text("localStorage.getItem('qw-tablet-token')"));

        page.Serve("/api/game/press", """{"sent":true,"route":"game"}""");
        page.Do("await pressAction(actionsData.commands[0]);");
        Assert.Equal("s3cret", page.Text("__fetch.calls.filter((c) => c.url === '/api/game/press').pop().headers['X-Quantumwake-Tablet']"));
    }

    [Fact]
    public void A_device_the_pc_forgot_drops_its_secret_and_is_told()
    {
        var page = Loaded("""{"here":false,"listening":true,"paired":true}""");
        page.Do("localStorage.setItem('qw-tablet-token', 'old');");
        page.Fail("/api/game/press", 403, """{"message":"read-only"}""");

        page.Do("await pressAction(actionsData.commands[0]);");

        Assert.Contains("no longer paired", page.NodeText("#actions-note"));
        Assert.True(page.Truth("localStorage.getItem('qw-tablet-token') === null"));
    }

    [Fact]
    public void The_pc_shows_the_code_the_address_and_the_paired_devices()
    {
        var page = Loaded("""
            {"here":true,"listening":true,"network":true,"addresses":["http://192.168.1.20:31337/"],
             "code":"482913","codeExpiresAt":"2026-12-19T20:05:00Z",
             "tablets":[{"id":"ab12cd34","name":"iPad · Safari","pairedAt":"2026-12-19T19:00:00Z"}]}
            """);

        var panel = page.NodeText("#actions-tablets");
        Assert.Contains("482913", panel);
        Assert.Contains("http://192.168.1.20:31337/", panel);
        Assert.Contains("iPad · Safari", panel);
        Assert.Contains("Tablets · 1 paired", panel);
    }

    [Fact]
    public void Turning_the_network_on_says_it_takes_a_restart()
    {
        var page = Loaded("""{"here":true,"listening":false,"network":true,"tablets":[]}""");

        Assert.Contains("next start", page.NodeText("#actions-tablets"));
        Assert.DoesNotContain("Pair a device", page.NodeText("#actions-tablets"));
    }

    [Fact]
    public void The_device_name_says_what_it_is()
    {
        var page = Loaded("""{"here":true,"listening":false,"network":false,"tablets":[]}""");

        Assert.Equal("iPad · Safari", page.Text("actionsDeviceName('Mozilla/5.0 (iPad; CPU OS 18_0 like Mac OS X) AppleWebKit/605.1.15 Version/18.0 Mobile/15E148 Safari/604.1')"));
        Assert.Equal("Android tablet · Chrome", page.Text("actionsDeviceName('Mozilla/5.0 (Linux; Android 14; SM-X710) AppleWebKit/537.36 Chrome/131.0 Safari/537.36')"));
    }
}
