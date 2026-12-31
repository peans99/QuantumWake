namespace Quantumwake.WebTests;

/// <summary>The seat reading in the overlay strip, and the warning lights in words (1.2.95).</summary>
public class NowSeatTests
{
    private const string Ship = "{where:'ship',speed:615,hydrogen:0.42,boost:null,gear:'RETRACTED',landed:false,coupled:true,"
        + "warnings:[{name:'PROX',level:'major',flashing:false},{name:'SHLD',level:'minor',flashing:true}],guns:2,gunsReady:1,decoys:48,noise:5,"
        + "health:1,oxygen:1,nutrition:0.726,hydration:0.22,heartRate:null,"
        + "attention:[{kind:'hydrogen',text:'Hydrogen 42%',tone:'warn'},{kind:'hydration',text:'Hydration 22%',tone:'warn'}]}";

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

    /// <summary>
    /// The lamps in words follow flightAlerts when the frame is to hand (1.4.30):
    /// a caution that has stood ten seconds is said quietly, and a warning that
    /// went out a moment ago is still said, as on FLIGHT and the console.
    /// </summary>
    [Fact]
    public void With_the_frame_the_card_keeps_the_rule_the_rest_share()
    {
        var page = new Page();
        page.Do("""
            var lamp = (s) => ({ 'vehicle.state.class_name': 'ANVL_Hornet_F7C_Mk2', 'vehicle.state.annunciators.wpn': 'MINOR_ON', 'vehicle.state.annunciators.misl': s });
            var __read = (s, t) => { telemetryReading = { enabled: true, link: 'streaming', values: lamp(s) }; stepFlightFocus(telemetryReading, t);
              return lampSentence(seatLampAlerts({ where: 'ship', warnings: [], attention: [] }, telemetryReading.values, flightFocus)).text; };
            """);

        Assert.Equal("Missile warning, flashing · Weapons caution", page.Text("__read('MAJOR_FLASHING', 1000)"));
        // The missile went out half a second ago: still a warning (1.4.28).
        Assert.Equal("Missile warning, flashing · Weapons caution", page.Text("__read('NOMINAL', 1500)"));
        // Weapons has stood since the first frame: quiet now (1.4.25), and the missile is gone.
        Assert.Equal("Steady caution: Weapons", page.Text("__read('NOMINAL', 12000)"));
    }

    /// <summary>Without the frame, the server's own list of lamps says the same words.</summary>
    [Fact]
    public void The_servers_lamps_are_said_in_the_same_words()
    {
        var page = new Page();

        Assert.Equal("Proximity warning · Shields caution, flashing", page.Text($"lampSentence(seatLampAlerts({Ship})).text"));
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
