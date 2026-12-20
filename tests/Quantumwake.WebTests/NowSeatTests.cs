namespace Quantumwake.WebTests;

/// <summary>The "In the seat" reading on the Now page and its strip line (1.2.95).</summary>
public class NowSeatTests
{
    private const string Ship = "{where:'ship',speed:615,hydrogen:0.42,boost:null,gear:'RETRACTED',landed:false,coupled:true,"
        + "warnings:[{name:'PROX',level:'major',flashing:false},{name:'SHLD',level:'minor',flashing:true}],guns:2,gunsReady:1,decoys:48,noise:5,"
        + "health:1,oxygen:1,nutrition:0.726,hydration:0.22,heartRate:null,"
        + "attention:[{kind:'hydrogen',text:'Hydrogen 42%',tone:'warn'},{kind:'hydration',text:'Hydration 22%',tone:'warn'}]}";

    [Fact]
    public void A_ship_shows_the_cockpit_figures_and_colours_what_is_low()
    {
        var page = new Page();
        page.Do($"renderNowSeat({Ship});");

        var text = page.NodeText("#now-seat");
        Assert.Contains("Speed615 m/s", text);
        Assert.Contains("Hydrogen42%", text);
        Assert.Contains("Flightflying · coupled · gear retracted", text);
        Assert.Contains("Guns1 of 2 ready", text);
        Assert.Contains("Countermeasures48 decoys, 5 noise", text);
        Assert.Contains("Hydration22%", text);
        Assert.Contains("Nutrition73%", text);
        Assert.Equal("In the seat", page.NodeText("#now-seat-label"));
        // In words, warning before caution, as FLIGHT's band says them (1.4.30).
        Assert.Equal("Proximity warning · Shields caution, flashing", page.NodeText("#now-seat-lamps"));
        Assert.True(page.Truth("__dom.node('#now-seat-lamps').classList.contains('warn')"));
        Assert.True(page.Truth("__dom.node('#now-seat').querySelectorAll('.seat-warn').length === 2"));
        Assert.False(page.Truth("__dom.node('#now-status-card [data-status-field=\"seat\"]').hidden"));
    }

    [Fact]
    public void On_foot_it_is_the_body_only()
    {
        var page = new Page();
        page.Do("renderNowSeat({where:'on-foot',health:0.98,oxygen:1,hydration:1,nutrition:0.844,heartRate:111,warnings:[],attention:[]});");

        var text = page.NodeText("#now-seat");
        Assert.Equal("On foot", page.NodeText("#now-seat-label"));
        Assert.Contains("Heart111 bpm", text);
        Assert.DoesNotContain("Speed", text);
        Assert.Equal("", page.NodeText("#now-seat-lamps"));
    }

    [Fact]
    public void Without_telemetry_the_reading_is_hidden()
    {
        var page = new Page();
        page.Do($"renderNowSeat({Ship}); renderNowSeat(null);");

        Assert.True(page.Truth("__dom.node('#now-status-card [data-status-field=\"seat\"]').hidden"));
    }

    [Fact]
    public void The_strip_gets_a_line_only_while_something_is_low()
    {
        var page = new Page();
        page.Serve("/api/briefing", "{}");
        page.Serve("/api/trips", "[]");
        const string here = "connected:true, inGame:true, location:'Port Tressler', recentEvents:[]";

        Assert.True(page.Truth($"overlayStripLines({{ {here}, seat:{{where:'ship',attention:[]}} }}, null, null, null, null).seat === null"));
        Assert.Equal("Hydrogen 42% · Hydration 22%",
            page.Text($"overlayStripLines({{ {here}, seat:{Ship} }}, null, null, null, null).seat.text"));
        Assert.Equal("danger",
            page.Text($"overlayStripLines({{ {here}, seat:{{where:'ship',attention:[{{kind:'lamp',text:'HIT',tone:'danger'}},{{kind:'hydrogen',text:'Hydrogen 42%',tone:'warn'}}]}} }}, null, null, null, null).seat.tone"));
    }

    [Fact]
    public void A_reading_turned_off_stays_off_and_a_new_one_starts_on()
    {
        var page = new Page();

        // Saved before 1.2.95 kept a list of what it knew: the new reading is shown.
        page.Do("localStorage.store = {}; localStorage.setItem('qw-now-status-fields', '[\"location\",\"ship\"]'); readVisibleStatusFields();");
        Assert.True(page.Truth("visibleStatusFields.has('seat') && visibleStatusFields.has('respawn')"));

        // Saved with that list: what was turned off stays off. Before, every
        // load turned "Wake up at" back on.
        page.Do("localStorage.setItem('qw-now-status-known', JSON.stringify(NOW_STATUS_FIELDS)); readVisibleStatusFields();");
        Assert.False(page.Truth("visibleStatusFields.has('seat') || visibleStatusFields.has('respawn')"));
    }

    /// <summary>
    /// The card's lamps follow flightAlerts when the frame is to hand (1.4.30):
    /// a caution that has stood ten seconds is said quietly, and a warning that
    /// went out a moment ago is still said, as on FLIGHT and the console.
    /// </summary>
    [Fact]
    public void With_the_frame_the_card_keeps_the_rule_the_rest_share()
    {
        var page = new Page();
        page.Do("""
            var lamp = (s) => ({ 'vehicle.state.class_name': 'ANVL_Hornet_F7C_Mk2', 'vehicle.state.annunciators.wpn': 'MINOR_ON', 'vehicle.state.annunciators.misl': s });
            var __read = (s, t) => { instrumentsReading = { enabled: true, link: 'streaming', values: lamp(s) }; stepFlightFocus(instrumentsReading, t);
              renderNowSeat({ where: 'ship', warnings: [], attention: [] }); return __dom.node('#now-seat-lamps').textContent; };
            """);

        Assert.Equal("Missile warning, flashing · Weapons caution", page.Text("__read('MAJOR_FLASHING', 1000)"));
        // The missile went out half a second ago: still a warning (1.4.28).
        Assert.Equal("Missile warning, flashing · Weapons caution", page.Text("__read('NOMINAL', 1500)"));
        // Weapons has stood since the first frame: quiet now (1.4.25), and the missile is gone.
        Assert.Equal("Steady caution: Weapons", page.Text("__read('NOMINAL', 12000)"));
        Assert.False(page.Truth("__dom.node('#now-seat-lamps').classList.contains('warn')"));
    }

    [Fact]
    public void The_strip_names_a_lamp_in_words()
    {
        var page = new Page();
        const string here = "connected:true, inGame:true, location:'Port Tressler', recentEvents:[]";

        Assert.Equal("Missile warning · Hydrogen 42%",
            page.Text($"overlayStripLines({{ {here}, seat:{{where:'ship',attention:[{{kind:'lamp',text:'MISL',tone:'danger'}},{{kind:'hydrogen',text:'Hydrogen 42%',tone:'warn'}}]}} }}, null, null, null, null).seat.text"));
    }
}
