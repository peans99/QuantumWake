namespace Quantumwake.WebTests;

/// <summary>
/// The Telemetry view (1.2.118): the overlay's tab for the whole reading -
/// FLIGHT and POWER drawn together, the ship's and the pilot's lines beside
/// them, and only what the frame carried.
/// </summary>
public class TelemetryPaneTests
{
    private const string Ship = """
        {"vehicle.state.class_name":"ANVL_Hornet_F7C_Mk2","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED",
         "vehicle.state.flight.state.gear":"RETRACTED","vehicle.state.flight.instruments.speed":612,
         "vehicle.state.flight.settings.ifcs_coupled.active":true,"vehicle.state.lights_enabled":false,
         "vehicle.state.doors.open_state":"CLOSED","vehicle.state.doors.lock_state":"LOCKED",
         "vehicle.state.power.engines":true,"vehicle.state.power.weapons":true,"vehicle.state.power.shield_generators":true,
         "weapons.countermeasures[0].type":"DECOY","weapons.countermeasures[0].amount":46,
         "weapons.weapons[0].name":"BEHR_LaserCannon_S2_1","weapons.weapons[0].ready_to_fire":true,
         "weapons.weapons[1].name":"BEHR_LaserCannon_S2_2",
         "actor.vitals.health.current":100,"actor.vitals.oxygen.current":1,"actor.vitals.oxygen.max":1,
         "actor.vitals.hunger.current":87.5,"actor.vitals.hunger.max":100,"actor.vitals.heart_rate":68.3,
         "actor.environment.external_temperature":-273.15}
        """;

    private const string OnFoot = """
        {"actor.state.locomotion":"ON_FOOT","actor.vitals.health.current":90,"actor.environment.external_temperature":21,"actor.environment.breathable_atmosphere":true}
        """;

    private static string Telemetry(string values, bool enabled = true, string link = "streaming") => $$$"""
        {"available":true,"enabled":{{{(enabled ? "true" : "false")}}},"link":"{{{link}}}","rate":15.8,"defaultEndpoint":true,"ageMs":30,
         "values":{{{values}}},"lit":{},"figures":{}}
        """;

    private static Page Shown(string telemetry)
    {
        var page = new Page();
        page.Serve("/api/telemetry", telemetry);
        page.Do("telemetryState = { available: true }; shownView = 'telemetry';");
        page.Do("await refreshTelemetryPane();");
        return page;
    }

    [Fact]
    public void A_streaming_ship_draws_both_pictures_and_the_readings()
    {
        var page = Shown(Telemetry(Ship));

        Assert.False(page.Truth("__dom.node('#telemetry-pane').hidden"));
        Assert.Contains("SPEED", page.NodeText("#telemetry-pane-fly"));
        Assert.Contains("DECOY", page.NodeText("#telemetry-pane-power"));
        Assert.False(page.Truth("__dom.node('#telemetry-pane-weapons-card').hidden"));
        Assert.True(page.NodeText("#telemetry-pane-weapons").Length > 0);
        var ship = page.NodeText("#telemetry-pane-ship");
        Assert.Contains("ANVL Hornet F7C Mk2", ship);
        Assert.Contains("closed, locked", ship);
        Assert.Contains("1 of 2 ready", ship);
        var you = page.NodeText("#telemetry-pane-you");
        Assert.Contains("Seated", you);
        Assert.Contains("Pilot", you);
        Assert.Contains("88%", you);
        Assert.Contains("68 bpm", you);
        // The loading placeholder is not a temperature.
        Assert.DoesNotContain("Outside", you);
        Assert.Contains("Receiving", page.NodeText("#telemetry-pane-state"));
    }

    [Fact]
    public void On_foot_it_says_so_instead_of_drawing_a_ship()
    {
        var page = Shown(Telemetry(OnFoot));

        Assert.Contains("Not in a ship", page.NodeText("#telemetry-pane-ship"));
        Assert.True(page.Truth("__dom.node('#telemetry-pane-power-card').hidden"));
        Assert.Contains("21 °C", page.NodeText("#telemetry-pane-you"));
        Assert.Contains("Breathable", page.NodeText("#telemetry-pane-you"));
    }

    [Fact]
    public void The_rings_turn_amber_then_red_where_the_strip_starts_talking()
    {
        // Hydration 20% is under the strip's 30% watch, nutrition 10% under half of it.
        var page = Shown(Telemetry("""
            {"actor.state.locomotion":"ON_FOOT","actor.vitals.health.current":100,"actor.vitals.health.max":100,
             "actor.vitals.thirst.current":20,"actor.vitals.thirst.max":100,"actor.vitals.hunger.current":10,"actor.vitals.hunger.max":100,
             "actor.vitals.heart_rate":120,"actor.environment.breathable_atmosphere":false}
            """));

        Assert.True(page.Truth("__dom.node('#telemetry-pane-you').byClass('you-gauge').find(g => g.className.includes('health')).className.includes('ok')"));
        Assert.True(page.Truth("__dom.node('#telemetry-pane-you').byClass('you-gauge').find(g => g.className.includes('hydration')).className.includes('warn')"));
        Assert.True(page.Truth("__dom.node('#telemetry-pane-you').byClass('you-gauge').find(g => g.className.includes('nutrition')).className.includes('danger')"));
        Assert.Contains("Not breathable", page.NodeText("#telemetry-pane-you"));
        Assert.True(page.Truth("__dom.node('#telemetry-pane-you').byClass('you-tile').find(g => g.className.includes('air')).className.includes('danger')"));
    }

    [Fact]
    public void The_pilot_picks_what_the_page_shows_and_it_is_remembered()
    {
        var page = Shown(Telemetry(Ship));
        // Flight, Power, Weapons, Ship, You and, since 1.4.7, Performance.
        Assert.Equal(6, page.Count("__dom.node('#telemetry-pane-pick').byClass('telemetry-pane-pick-part').length"));

        // Untick Flight and Ship: their cards go, the others stay.
        page.Do("__dom.node('#telemetry-pane-pick').byClass('telemetry-pane-pick-part').find(b => b.dataset.part === 'fly').click();");
        page.Do("__dom.node('#telemetry-pane-pick').byClass('telemetry-pane-pick-part').find(b => b.dataset.part === 'ship').click();");
        Assert.True(page.Truth("__dom.node('#telemetry-pane-fly-card').hidden"));
        Assert.True(page.Truth("__dom.node('#telemetry-pane-ship-card').hidden"));
        Assert.False(page.Truth("__dom.node('#telemetry-pane-you-card').hidden"));
        Assert.False(page.Truth("__dom.node('#telemetry-pane-power-card').hidden"));
        Assert.Equal("[\"fly\",\"ship\"]", page.Text("localStorage.getItem('qw-telemetry-pane-hidden')"));

        // A new frame keeps the pick; Power still goes away on foot whatever the pick.
        page.Serve("/api/telemetry", Telemetry(OnFoot));
        page.Do("await refreshTelemetryPane();");
        Assert.True(page.Truth("__dom.node('#telemetry-pane-fly-card').hidden"));
        Assert.True(page.Truth("__dom.node('#telemetry-pane-power-card').hidden"));
        Assert.False(page.Truth("__dom.node('#telemetry-pane-you-card').hidden"));
        Assert.True(page.Truth("__dom.node('#telemetry-pane-none').hidden"));

        // Ticked back on, it comes back.
        page.Do("__dom.node('#telemetry-pane-pick').byClass('telemetry-pane-pick-part').find(b => b.dataset.part === 'fly').click();");
        Assert.False(page.Truth("__dom.node('#telemetry-pane-fly-card').hidden"));
    }

    [Fact]
    public void Performance_says_how_to_turn_it_on_until_the_game_sends_it()
    {
        var page = Shown(Telemetry(Ship));

        Assert.False(page.Truth("__dom.node('#telemetry-pane-perf-off').hidden"));
        Assert.Contains("Game Telemetry Debug Info", page.NodeText("#telemetry-pane-perf-off"));
        Assert.True(page.Truth("__dom.node('#telemetry-pane-perf').hidden"));

        page.Serve("/api/telemetry", Telemetry(Ship.TrimEnd()[..^1] + ""","game.debug.fps":58.2,"game.debug.frame_time_ms":17.2}"""));
        page.Do("await refreshTelemetryPane();");

        Assert.True(page.Truth("__dom.node('#telemetry-pane-perf-off').hidden"));
        Assert.Contains("58 fps", page.NodeText("#telemetry-pane-perf"));
    }

    [Fact]
    public void Switching_everything_off_says_how_to_get_it_back()
    {
        var page = Shown(Telemetry(Ship));
        page.Do("for (const b of __dom.node('#telemetry-pane-pick').byClass('telemetry-pane-pick-part')) b.click();");

        Assert.False(page.Truth("__dom.node('#telemetry-pane-none').hidden"));
        Assert.Contains("Pick what to show", page.NodeText("#telemetry-pane-none"));
    }

    [Fact]
    public void Switched_off_it_says_where_to_turn_it_on()
    {
        var page = Shown(Telemetry("{}", enabled: false, link: "off"));

        Assert.True(page.Truth("__dom.node('#telemetry-pane').hidden"));
        Assert.Contains("Settings", page.NodeText("#telemetry-pane-state"));
    }

    [Fact]
    public void Elsewhere_it_does_not_ask()
    {
        var page = new Page();
        page.Serve("/api/telemetry", Telemetry(Ship));
        page.Do("telemetryState = { available: true }; shownView = 'now'; await refreshTelemetryPane();");

        Assert.DoesNotContain("GET /api/telemetry", page.Fetched());
    }
}
