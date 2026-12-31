namespace Quantumwake.WebTests;

/// <summary>
/// The Instruments card (1.2.113): the MFD's FLIGHT and POWER pictures on the
/// Now page and in the overlay, for a pilot with no Cougar. Same model and
/// same drawing as the panel; shown only while a ship is streaming.
/// </summary>
public sealed class InstrumentsCardTests
{
    private const string Ship = """
        {"vehicle.state.class_name":"ANVL_Hornet_F7C_Mk2","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED",
         "vehicle.state.flight.state.gear":"RETRACTED","vehicle.state.flight.settings.ifcs_coupled.active":true,
         "vehicle.state.flight.instruments.speed":612.4,"vehicle.state.flight.instruments.hydrogen_fuel":0.957,
         "vehicle.state.annunciators.misl":"MAJOR_FLASHING","vehicle.state.annunciators.hit":"NOMINAL",
         "weapons.countermeasures[0].type":"DECOY","weapons.countermeasures[0].amount":46,
         "weapons.countermeasures[1].type":"NOISE","weapons.countermeasures[1].amount":5}
        """;

    // Forty metres over the pad, gear down, sinking: an approach.
    private const string Landing = """
        {"vehicle.state.class_name":"ANVL_Hornet_F7C_Mk2","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED",
         "vehicle.state.flight.state.gear":"DEPLOYED","vehicle.state.flight.instruments.speed":12,
         "vehicle.state.flight.instruments.radar_altitude":40,"vehicle.state.flight.instruments.vertical_speed_indicator":-3}
        """;

    private static string Telemetry(string values, long ageMs = 30, bool available = true) => $$$"""
        {"available":{{{(available ? "true" : "false")}}},"enabled":true,"link":"streaming","ageMs":{{{ageMs}}},
         "values":{{{values}}},"lit":{},"figures":{}}
        """;

    private static Page Seated(string telemetry, string where = "ship")
    {
        var page = new Page();
        page.Serve("/api/telemetry", telemetry);
        page.Do($"telemetryState = {{ available: true }}; nowState = {{ seat: {{ where: '{where}' }} }}; shownView = 'now';");
        page.Do("await refreshInstruments();");
        return page;
    }

    [Fact]
    public void A_streaming_ship_draws_the_flight_picture()
    {
        var page = Seated(Telemetry(Ship));

        Assert.False(page.Truth("__dom.node('#now-instruments-card').hidden"));
        var drawn = page.NodeText("#now-instruments-figure");
        Assert.Contains("SPEED", drawn);
        Assert.Contains("612", drawn);
        Assert.True(page.Truth("__dom.node('#now-instruments-fly').classList.contains('active')"));
    }

    [Fact]
    public void Power_draws_the_ship_its_lamps_and_its_countermeasures()
    {
        var page = Seated(Telemetry(Ship));
        page.Do("instrumentsChosen = 'power'; renderNowInstruments();");

        var drawn = page.NodeText("#now-instruments-figure");
        Assert.Contains("DECOY", drawn);
        Assert.Contains("46", drawn);
        Assert.Contains("MISL", drawn);
        Assert.True(page.Truth("__dom.node('#now-instruments-power').classList.contains('active')"));
    }

    /// <summary>On foot there is no ship to draw; the frame is read only for the balance, and slower.</summary>
    [Fact]
    public void On_foot_it_shows_nothing_and_asks_less_often()
    {
        var page = Seated(Telemetry("""{"actor.state.locomotion":"ON_FOOT","actor.state.uec_balance":1000}"""), where: "on-foot");

        Assert.True(page.Truth("__dom.node('#now-instruments-card').hidden"));
        Assert.Equal(2000, page.Number("nowTelemetryPace()"));
        Assert.Equal(500, page.Number("(nowState = { seat: { where: 'ship' } }, nowTelemetryPace())"));
    }

    /// <summary>An old frame drawn as the ship now would be worse than none.</summary>
    [Fact]
    public void A_stale_frame_hides_the_card()
    {
        var page = Seated(Telemetry(Ship, ageMs: 5000));

        Assert.True(page.Truth("__dom.node('#now-instruments-card').hidden"));
    }

    [Fact]
    public void A_build_without_telemetry_never_asks()
    {
        var page = new Page();
        page.Serve("/api/telemetry", Telemetry(Ship));
        page.Do("telemetryState = { available: false }; nowState = { seat: { where: 'ship' } }; shownView = 'now';");
        page.Do("await refreshInstruments();");

        Assert.True(page.Truth("__dom.node('#now-instruments-card').hidden"));
        Assert.DoesNotContain("GET /api/telemetry", page.Fetched());
    }

    /// <summary>WEAPONS on the card (1.3.16): each gun by the game's name, asked of the server as the MFD asks.</summary>
    [Fact]
    public void Weapons_lists_the_guns_by_the_games_names()
    {
        const string guns = """
            {"vehicle.state.class_name":"DRAK_Clipper","vehicle.state.power.weapons":true,
             "weapons.weapons[0].name":"GATS_BallisticGatling_S3_967422019700","weapons.weapons[0].is_powered":true,
             "weapons.weapons[0].ready_to_fire":true,"weapons.weapons[0].contained_in_preset":true,
             "weapons.weapons[1].name":"AMRS_LaserCannon_S3_967422019711"}
            """;
        var page = new Page();
        page.Serve("/api/telemetry", Telemetry(guns));
        page.Serve("/api/mfd/weapons?cls=GATS_BallisticGatling_S3_967422019700%2CAMRS_LaserCannon_S3_967422019711",
            """{"GATS_BallisticGatling_S3_967422019700":{"name":"Mantis GT-220 Gatling","size":3}}""");
        page.Do("instrumentsChosen = 'weapons'; telemetryState = { available: true }; nowState = { seat: { where: 'ship' } }; shownView = 'now';");
        page.Do("await refreshInstruments(); await new Promise(r => setTimeout(r, 0));");

        var drawn = page.NodeText("#now-instruments-figure");
        Assert.Contains("MANTIS GT-220 GATLING", drawn);
        Assert.Contains("LASER CANNON", drawn);
        Assert.True(page.Truth("__dom.node('#now-instruments-weapons').classList.contains('active')"));
    }

    /// <summary>On an approach the card turns to FLIGHT and comes first, as the MFD does.</summary>
    [Fact]
    public void A_landing_turns_it_to_flight_and_brings_it_forward()
    {
        var page = new Page();
        page.Serve("/api/telemetry", Telemetry(Landing));
        page.Do("instrumentsChosen = 'power'; telemetryState = { available: true }; nowState = { seat: { where: 'ship' } }; shownView = 'now';");
        page.Do("await refreshInstruments();");

        Assert.True(page.Truth("__dom.node('#now-instruments-fly').classList.contains('active')"));
        Assert.True(page.Truth("__dom.node('#now-instruments-card').classList.contains('card-popped')"));
        Assert.Contains("SPEED", page.NodeText("#now-instruments-figure"));
    }
}
