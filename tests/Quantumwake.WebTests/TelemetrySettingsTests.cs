namespace Quantumwake.WebTests;

/// <summary>
/// Settings → Game telemetry (1.2.71): off by default, each state of the link
/// said for what it means, the user.cfg line offered only when it is missing,
/// and the live lines drawn only from a stream that is arriving.
/// </summary>
public sealed class TelemetrySettingsTests
{
    private static string State(bool enabled = true, string link = "streaming", bool? cfgOn = true, bool running = true,
        string values = "{}", bool defaultEndpoint = true, bool? mentions = null) => $$$"""
        {"enabled":{{{(enabled ? "true" : "false")}}},"endpoint":"http://127.0.0.1:{{{(defaultEndpoint ? "2942" : "2952")}}}",
         "defaultEndpoint":{{{(defaultEndpoint ? "true" : "false")}}},"link":"{{{link}}}","message":null,"since":null,
         "connects":1,"frames":40,"rate":15.9,"ageMs":30,"sections":[],"values":{{{values}}},"unknown":[],
         "game":{"running":{{{(running ? "true" : "false")}}}},
         "userCfg":{"found":true,"path":"C:\\SC\\LIVE\\user.cfg","on":{{{Json(cfgOn)}}},"serves":{{{Json(cfgOn)}}},"mentions":{{{Json(mentions ?? cfgOn == true)}}},"line":"grpc.client.server.enabled = 1\nserver.game.telemetry.enabled = 1"}}
        """;

    private static string Json(bool? value) => value is null ? "null" : value.Value ? "true" : "false";

    private const string Flying = """
        {"vehicle.state.class_name":"ANVL_Hornet_F7C_Mk2","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED",
         "vehicle.state.flight.state.gear":"RETRACTED","vehicle.state.flight.settings.ifcs_coupled.active":true,
         "vehicle.state.flight.instruments.speed":612.4,"vehicle.state.flight.instruments.hydrogen_fuel":0.957,
         "vehicle.state.annunciators.misl":"MAJOR_FLASHING","vehicle.state.annunciators.hit":"NOMINAL",
         "vehicle.state.annunciators.shld":"MINOR_ON",
         "weapons.countermeasures[0].type":"DECOY","weapons.countermeasures[0].amount":46,
         "weapons.countermeasures[1].type":"NOISE","weapons.countermeasures[1].amount":5,
         "actor.vitals.health.current":100,"actor.vitals.oxygen.current":1,"actor.state.uec_balance":10477490}
        """;

    private static Page Load(string state)
    {
        var page = new Page();
        page.Serve("/api/telemetry", state);
        page.Do("await loadTelemetry();");
        return page;
    }

    /// <summary>
    /// A build without telemetry (1.2.112) has no group for it in Settings,
    /// and the voice note stops naming a switch the pilot cannot find.
    /// </summary>
    [Fact]
    public void A_build_without_it_drops_the_group_and_the_word()
    {
        var page = Load(State(enabled: false, link: "off").Replace("{\"enabled\"", "{\"available\":false,\"enabled\""));

        Assert.True(page.Truth("__dom.node('#settings-telemetry-group').hidden"));
        Assert.False(page.Truth("telemetryOffered()"));

        var offered = Load(State(enabled: false, link: "off"));
        Assert.False(offered.Truth("__dom.node('#settings-telemetry-group').hidden"));
    }

    [Fact]
    public void Off_says_so_and_shows_neither_the_line_nor_values()
    {
        var page = Load(State(enabled: false, link: "off", values: Flying, cfgOn: false));

        Assert.False(page.Truth("__dom.node('#telemetry-enabled').checked"));
        Assert.True(page.Truth("__dom.node('#telemetry-cfg').hidden"));
        Assert.True(page.Truth("__dom.node('#telemetry-now').hidden"));
        Assert.Contains("does not connect to the game", page.NodeText("#telemetry-state"));
    }

    [Fact]
    public void A_missing_line_is_offered_with_a_button_and_named_as_the_reason()
    {
        var page = Load(State(link: "not-listening", cfgOn: false));

        Assert.False(page.Truth("__dom.node('#telemetry-cfg').hidden"));
        Assert.False(page.Truth("__dom.node('#telemetry-cfg-add').hidden"));
        Assert.Equal("grpc.client.server.enabled = 1\nserver.game.telemetry.enabled = 1", page.NodeText("#telemetry-cfg-line"));
        Assert.Contains("Add the lines above", page.NodeText("#telemetry-state"));
    }

    [Fact]
    public void With_the_line_in_and_no_game_it_is_waiting_not_failing()
    {
        var page = Load(State(link: "not-listening", cfgOn: true, running: false));

        Assert.True(page.Truth("__dom.node('#telemetry-cfg-add').hidden"));
        Assert.Contains("Waiting for Star Citizen", page.NodeText("#telemetry-state"));
    }

    [Fact]
    public void A_running_game_with_the_line_but_no_port_says_restart()
    {
        var page = Load(State(link: "not-listening", cfgOn: true, running: true));

        Assert.Contains("restart the game", page.NodeText("#telemetry-state"));
    }

    [Fact]
    public void The_menu_is_connected_and_quiet()
    {
        var page = Load(State(link: "quiet"));

        Assert.Contains("sends nothing until you are in the world", page.NodeText("#telemetry-state"));
        Assert.True(page.Truth("__dom.node('#telemetry-now').hidden"));
    }

    [Fact]
    public void A_stream_shows_the_ship_its_warnings_and_the_balance()
    {
        var page = Load(State(values: Flying));
        var now = page.NodeText("#telemetry-now");

        Assert.Contains("15.9 frames a second", page.NodeText("#telemetry-state"));
        Assert.Contains("ANVL Hornet F7C Mk2 · pilot", now);
        Assert.Contains("retracted", now);
        Assert.Contains("coupled", now);
        Assert.Contains("612 m/s", now);
        Assert.Contains("96%", now);
        Assert.Contains("Missile warning, flashing · Shields caution", now);
        Assert.DoesNotContain("HIT", now);
        Assert.Contains("46 decoys, 5 noise", now);
        Assert.Contains("10,477,490 aUEC", now);
    }

    [Fact]
    public void On_foot_there_is_no_ship_line()
    {
        var page = Load(State(values: """{"actor.state.locomotion":"ON_FOOT","actor.state.uec_balance":1250000}"""));
        var now = page.NodeText("#telemetry-now");

        Assert.Contains("on foot", now);
        Assert.DoesNotContain("Gear", now);
        Assert.DoesNotContain("Speed", now);
    }

    [Fact]
    public void Values_from_a_stream_that_is_not_arriving_are_not_drawn()
    {
        var page = Load(State(link: "stalled", values: Flying));

        Assert.True(page.Truth("__dom.node('#telemetry-now').hidden"));
        Assert.Contains("back at the menu", page.NodeText("#telemetry-state"));
    }

    [Fact]
    public void A_mock_address_is_said_beside_the_state()
    {
        var page = Load(State(defaultEndpoint: false));

        Assert.Contains("reading http://127.0.0.1:2952", page.NodeText("#telemetry-state"));
    }

    [Fact]
    public void The_switch_and_the_button_post_on_their_own()
    {
        var page = Load(State(enabled: false, link: "off"));
        page.Serve("/api/telemetry", State(link: "connecting", cfgOn: false));

        page.Do("""
            __dom.node('#telemetry-enabled').checked = true;
            await __dom.node('#telemetry-enabled').fire('change', { target: __dom.node('#telemetry-enabled') });
            """);
        Assert.Equal("""{"enabled":true}""", page.BodyOf("/api/telemetry"));

        page.Serve("/api/telemetry/user-cfg", State(link: "not-listening", cfgOn: true));
        page.Do("await __dom.node('#telemetry-cfg-add').fire('click', {});");
        Assert.Equal("{}", page.BodyOf("/api/telemetry/user-cfg"));
        Assert.True(page.Truth("__dom.node('#telemetry-cfg-add').hidden"));
    }

    /// <summary>
    /// The lines can come out again (1.2.116), from the same place they went
    /// in, and the page says which file the buttons change.
    /// </summary>
    [Fact]
    public void The_lines_can_be_taken_out_and_the_file_is_named()
    {
        var page = Load(State());

        Assert.False(page.Truth("__dom.node('#telemetry-cfg-remove').hidden"));
        Assert.Contains("LIVE", page.NodeText("#telemetry-cfg-path"));
        page.Serve("/api/telemetry/user-cfg", State(cfgOn: false, mentions: false));
        page.Do("await __dom.node('#telemetry-cfg-remove').fire('click', {});");

        Assert.Contains("DELETE /api/telemetry/user-cfg", page.Fetched());
        Assert.True(page.Truth("__dom.node('#telemetry-cfg-remove').hidden"));
    }

    /// <summary>
    /// Turning Quantum Wake's switch off leaves the game serving it; the lines
    /// stay in view, with the button to take them out, until they are gone.
    /// </summary>
    [Fact]
    public void Off_with_the_lines_still_in_the_file_offers_to_take_them_out()
    {
        var page = Load(State(enabled: false, link: "off", cfgOn: true));

        Assert.False(page.Truth("__dom.node('#telemetry-cfg').hidden"));
        Assert.Contains("still serves", page.NodeText("#telemetry-cfg-state"));
        Assert.True(page.Truth("__dom.node('#telemetry-cfg-add').hidden"));
        Assert.False(page.Truth("__dom.node('#telemetry-cfg-remove').hidden"));
    }

    // Star Citizen 5.0's passphrase (1.3.34): where it came from, never its value.
    private static string WithPass(string state, string source, bool typed = false) =>
        state.TrimEnd()[..^1] + $",\"passphrase\":{{\"source\":\"{source}\",\"typed\":{(typed ? "true" : "false")},\"profile\":\"C:\\\\SC\\\\PTU\\\\user\\\\client\\\\0\\\\Profiles\\\\default\\\\attributes.xml\"}}}}";

    [Fact]
    public void A_passphrase_read_from_the_profile_needs_nothing_doing()
    {
        var page = Load(WithPass(State(), "profile"));

        Assert.False(page.Truth("__dom.node('#telemetry-pass').hidden"));
        Assert.Contains("saved in its profile", page.NodeText("#telemetry-pass-state"));
        Assert.True(page.Truth("__dom.node('#telemetry-pass-paste').hidden"));
    }

    /// <summary>LIVE asks for none: with none found and nothing refused, not a word of it.</summary>
    [Fact]
    public void None_found_on_a_game_that_does_not_ask_says_nothing()
    {
        var page = Load(WithPass(State(), "none"));

        Assert.True(page.Truth("__dom.node('#telemetry-pass').hidden"));
    }

    [Fact]
    public void Switched_off_the_passphrase_is_not_mentioned()
    {
        var page = Load(WithPass(State(enabled: false, link: "off"), "none"));

        Assert.True(page.Truth("__dom.node('#telemetry-pass').hidden"));
    }

    [Fact]
    public void Refused_with_none_found_asks_for_it_to_be_pasted()
    {
        var page = Load(WithPass(State(link: "unauthenticated"), "none"));

        Assert.Contains("none was found", page.NodeText("#telemetry-state"));
        Assert.False(page.Truth("__dom.node('#telemetry-pass').hidden"));
        Assert.False(page.Truth("__dom.node('#telemetry-pass-paste').hidden"));
        Assert.Contains("Game Telemetry Passphrase", page.NodeText("#telemetry-pass-state"));

        var refused = Load(WithPass(State(link: "unauthenticated"), "profile"));
        Assert.Contains("refused the passphrase", refused.NodeText("#telemetry-state"));
    }

    [Fact]
    public void A_pasted_passphrase_is_posted_and_the_box_emptied()
    {
        var page = Load(WithPass(State(link: "unauthenticated"), "none"));

        page.Do("__dom.node('#telemetry-pass-input').value = '  q7Xk2mPa '; __dom.node('#telemetry-pass-save').click();");

        Assert.Contains("\"passphrase\":\"q7Xk2mPa\"", page.BodyOf("/api/telemetry"));
        Assert.Equal("", page.Text("__dom.node('#telemetry-pass-input').value"));
    }

    [Fact]
    public void A_pasted_one_can_be_forgotten()
    {
        var page = Load(WithPass(State(), "typed", typed: true));

        Assert.Contains("you pasted", page.NodeText("#telemetry-pass-state"));
        Assert.False(page.Truth("__dom.node('#telemetry-pass-paste').hidden"));
        Assert.False(page.Truth("__dom.node('#telemetry-pass-forget').hidden"));
        page.Do("__dom.node('#telemetry-pass-forget').click();");
        Assert.Contains("\"passphrase\":\"\"", page.BodyOf("/api/telemetry"));
    }

    /// <summary>
    /// Game actions (1.3.52): offered while telemetry is on, with the line when
    /// user.cfg lacks it and the game's Options path either way.
    /// </summary>
    private static Page LoadActions(bool? actions, string list = """{"build":null,"installed":"5.0.205.26720","current":false,"readAt":null,"error":null,"actions":[]}""", bool enabled = true)
    {
        var state = State(enabled: enabled, link: enabled ? "streaming" : "off")
            .Replace("\"line\":", $"\"actions\":{Json(actions)},\"actionsLine\":\"server.game.telemetry.trigger.actions.enabled = 1\",\"line\":");
        var page = new Page();
        page.Serve("/api/telemetry", state);
        page.Serve("/api/telemetry/actions", list);
        page.Do("await loadTelemetry();");
        return page;
    }

    [Fact]
    public void Game_actions_are_offered_with_their_own_line_and_the_options_path()
    {
        var page = LoadActions(actions: false);

        Assert.False(page.Truth("__dom.node('#telemetry-actions').hidden"));
        Assert.False(page.Truth("__dom.node('#telemetry-actions-add').hidden"));
        Assert.Equal("server.game.telemetry.trigger.actions.enabled = 1", page.NodeText("#telemetry-actions-line"));
        Assert.Contains("Game Telemetry Actions", page.NodeText("#telemetry-actions-state"));
        Assert.Contains("Combat actions are never", page.NodeText("#telemetry-actions-state"));
        Assert.Contains("No list yet", page.NodeText("#telemetry-actions-list"));
    }

    [Fact]
    public void Actions_allowed_in_the_games_options_say_so_and_ask_for_no_line()
    {
        var page = LoadActions(actions: true);
        page.Do("telemetryState.userCfg.actionsBy = 'options'; renderTelemetryActions(telemetryState);");

        Assert.True(page.Truth("__dom.node('#telemetry-actions-add').hidden"));
        Assert.Contains("the game’s own options", page.NodeText("#telemetry-actions-state"));
        Assert.Contains("no line is needed", page.NodeText("#telemetry-actions-state"));
    }

    [Fact]
    public void Allowed_actions_hide_the_button_and_the_kept_list_is_counted()
    {
        var page = LoadActions(actions: true, list: """
            {"build":"5.0.205.24958","installed":"5.0.205.26720","current":false,"readAt":"2026-12-18T20:00:00Z","error":null,
             "actions":[{"name":"v_lights","category":"lights_controller","holdable":false},
                        {"name":"v_invoke_ping","category":"spaceship_radar","holdable":true}]}
            """);

        Assert.True(page.Truth("__dom.node('#telemetry-actions-add').hidden"));
        Assert.Contains("allowed in your user.cfg", page.NodeText("#telemetry-actions-state"));
        var line = page.NodeText("#telemetry-actions-list");
        Assert.Contains("offers 2 actions", line);
        Assert.Contains("build 5.0.205.24958", line);
    }

    [Fact]
    public void With_telemetry_off_game_actions_are_not_offered()
    {
        var page = LoadActions(actions: false, enabled: false);

        Assert.True(page.Truth("__dom.node('#telemetry-actions').hidden"));
    }
}
