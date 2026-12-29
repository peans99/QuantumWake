using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// The FLIGHT page (1.2.83, Landing until then): big figures from the game's
/// telemetry, and the frame that follows the action turning to it near the
/// ground (1.2.77).
/// </summary>
public class MfdFlightTests
{
    private static Engine Engine()
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        // A telemetry answer as /api/telemetry gives it, with the values the
        // real stream uses; MAX is float.MaxValue, the stream's "no reading".
        engine.Execute("""
            var MAX = 3.4028234663852886e38;
            var tel = (values, link) => ({ enabled: true, link: link || 'streaming', values });
            var ship = (extra) => Object.assign({
              'vehicle.state.class_name': 'MISC_Hull_B',
              'vehicle.state.flight.state.gear': 'RETRACTED',
              'vehicle.state.flight.instruments.radar_altitude': MAX,
              'vehicle.state.flight.instruments.speed': 600 }, extra || {});
            var show = (t) => { const m = QwMfd.instrument('fly', t);
              return [m.status + m.warnings.map(w => ' ! ' + w).join('')].concat(m.tiles.map(x => x.label + ' ' + x.value + (x.unit ? ' ' + x.unit : ''))).join(' | '); };
            """);
        return engine;
    }

    private static bool Wanted(Engine e, string values) => e.Evaluate($"QwMfd.landingWanted(tel(ship({values})))").AsBoolean();

    [Fact]
    public void An_approach_below_three_hundred_metres_wants_the_flight_page()
    {
        var e = Engine();

        Assert.True(Wanted(e, "{ 'vehicle.state.flight.instruments.radar_altitude': 180, 'vehicle.state.flight.instruments.vertical_speed_indicator': -6 }"));
        // The gear out over the pad, hovering, counts too.
        Assert.True(Wanted(e, "{ 'vehicle.state.flight.instruments.radar_altitude': 40, 'vehicle.state.flight.state.gear': 'DEPLOYED' }"));
    }

    [Fact]
    public void A_take_off_climbing_away_with_the_gear_still_down_does_not()
    {
        var e = Engine();

        // Landing only (1.2.107): lift-off used to turn the frame to FLIGHT.
        Assert.False(Wanted(e, "{ 'vehicle.state.flight.instruments.radar_altitude': 40, 'vehicle.state.flight.state.gear': 'DEPLOYED', 'vehicle.state.flight.instruments.vertical_speed_indicator': 4 }"));
        Assert.False(Wanted(e, "{ 'vehicle.state.flight.instruments.radar_altitude': 200, 'vehicle.state.flight.state.gear': 'RETRACTING', 'vehicle.state.flight.instruments.vertical_speed_indicator': 30 }"));
    }

    [Fact]
    public void A_lit_missile_or_hit_light_alone_does_not_open_target()
    {
        // 1.2.107 to 1.3.67 it did, and Target then said NOTHING LOCKED: the
        // stream has no target, so only a lock read off the screen opens it.
        var e = Engine();
        string? Want(string values) =>
            e.Evaluate($"QwMfd.followWant(null, 1000, tel(ship({values})))") is var v && v.IsNull() ? null : v.AsString();

        Assert.Null(Want("{ 'vehicle.state.annunciators.misl': 'MAJOR_FLASHING' }"));
        Assert.Null(Want("{ 'vehicle.state.annunciators.hit': 'MAJOR_ON' }"));
        // A fight on the approach is a landing as far as the page goes.
        Assert.Equal("fly", Want("{ 'vehicle.state.annunciators.hit': 'MINOR_ON', 'vehicle.state.flight.instruments.radar_altitude': 150, 'vehicle.state.flight.instruments.vertical_speed_indicator': -5 }"));
    }

    [Fact]
    public void Space_height_a_pad_or_a_level_pass_with_gear_up_do_not()
    {
        var e = Engine();

        Assert.False(Wanted(e, "{}"));   // radar altitude MAX: no ground below
        Assert.False(Wanted(e, "{ 'vehicle.state.flight.instruments.radar_altitude': 900, 'vehicle.state.flight.instruments.vertical_speed_indicator': -20 }"));
        Assert.False(Wanted(e, "{ 'vehicle.state.flight.instruments.radar_altitude': 7, 'vehicle.state.flight.state.is_landed': true, 'vehicle.state.flight.state.gear': 'DEPLOYED' }"));
        Assert.False(Wanted(e, "{ 'vehicle.state.flight.instruments.radar_altitude': 120 }"));
    }

    [Fact]
    public void Without_a_stream_nothing_is_wanted()
    {
        var e = Engine();

        Assert.False(e.Evaluate("QwMfd.landingWanted(null)").AsBoolean());
        Assert.False(e.Evaluate("QwMfd.landingWanted(tel(ship({ 'vehicle.state.flight.instruments.radar_altitude': 50, 'vehicle.state.flight.instruments.vertical_speed_indicator': -3 }), 'stalled'))").AsBoolean());
        Assert.False(e.Evaluate("QwMfd.landingWanted({ enabled: false, link: 'off', values: {} })").AsBoolean());
    }

    [Fact]
    public void The_follow_rule_turns_to_flight_without_screen_reading()
    {
        var e = Engine();
        var want = e.Evaluate("QwMfd.followWant(null, 1000, tel(ship({ 'vehicle.state.flight.instruments.radar_altitude': 150, 'vehicle.state.flight.instruments.vertical_speed_indicator': -5 })))");

        Assert.Equal("fly", want.AsString());
        // A lock still comes first.
        Assert.Equal("target", e.Evaluate("""
            QwMfd.followWant({ available: true, enabled: true, status: { combat: { target: { name: 'X' }, callouts: [] } } }, 1000,
              tel(ship({ 'vehicle.state.flight.instruments.radar_altitude': 150, 'vehicle.state.flight.instruments.vertical_speed_indicator': -5 })))
            """).AsString());
    }

    [Fact]
    public void The_centre_reads_the_approach_in_big_figures_and_flags_gear_still_up_low()
    {
        var e = Engine();
        var approach = e.Evaluate("show(tel(ship({ 'vehicle.state.flight.instruments.radar_altitude': 62.4, 'vehicle.state.flight.instruments.vertical_speed_indicator': -3.25, 'vehicle.state.flight.instruments.speed': 18.6 })))").AsString();

        Assert.Equal("FLYING ! GEAR UP | SPEED 19 m/s | RADAR ALT 62 m | V/S -3.3 m/s | G 0.0", approach);
    }

    [Fact]
    public void On_the_pad_it_says_landed_and_flags_a_lit_proximity_light()
    {
        var e = Engine();
        const string onPad = "tel(ship({ 'vehicle.state.flight.instruments.radar_altitude': 7, 'vehicle.state.flight.state.is_landed': true, 'vehicle.state.flight.state.gear': 'DEPLOYED', 'vehicle.state.annunciators.prox': 'MAJOR_ON', 'vehicle.state.flight.instruments.speed': 0 }))";
        var pad = e.Evaluate($"show({onPad})").AsString();

        // PROXIMITY is a lamp, flagged at the foot with the other lit lamps since 1.4.16.
        Assert.StartsWith("LANDED | SPEED 0 m/s | RADAR ALT 7 m", pad);
        Assert.Equal("PROXIMITY warning", e.Evaluate($"(a => a.name + ' ' + a.level)(QwMfd.instrument('fly', {onPad}).alerts.lit[0])").AsString());
    }

    [Fact]
    public void In_space_it_shows_a_dash_rather_than_a_huge_number()
    {
        var e = Engine();
        var space = e.Evaluate("show(tel(ship()))").AsString();

        Assert.Contains("RADAR ALT — | V/S —", space);
        Assert.DoesNotContain("e+38", space);
    }

    /// <summary>
    /// A build without telemetry (1.2.112) keeps FLIGHT and POWER as pages of
    /// switches: no instrument to wait for, no Settings switch to send anyone to,
    /// and no lamp on their legends that could only ever be dark.
    /// </summary>
    [Fact]
    public void A_build_without_telemetry_keeps_the_switches_and_drops_the_wait()
    {
        var e = Engine();

        foreach (var page in new[] { "fly", "power", "weapons" })
        {
            var message = e.Evaluate($"QwMfd.instrument('{page}', {{ available: false, enabled: false }}).message").AsString();
            Assert.Contains("press these switches", message);
            Assert.DoesNotContain("telemetry", message);
        }
        Assert.True(e.Evaluate("QwMfd.liveFeed('fly', { telemetry: { available: false } }) === null").AsBoolean());
        Assert.Equal("off", e.Evaluate("QwMfd.liveFeed('fly', { telemetry: { enabled: false } })").AsString());
    }

    [Fact]
    public void Without_a_ship_the_centre_is_one_line_saying_why()
    {
        var e = Engine();

        Assert.Contains("Turn on game telemetry in Settings", e.Evaluate("QwMfd.instrument('fly', null).message").AsString());
        Assert.Contains("Waiting for the game", e.Evaluate("QwMfd.instrument('fly', tel({}, 'quiet')).message").AsString());
        Assert.Equal("Not in a ship.", e.Evaluate("QwMfd.instrument('power', tel({ 'actor.state.locomotion': 'ON_FOOT' })).message").AsString());
        Assert.True(e.Evaluate("QwMfd.instrument('nav', tel(ship())) === null").AsBoolean());
    }

    [Fact]
    public void Flight_takes_Landings_slot_and_the_retired_pages_lead_to_the_new_ones()
    {
        var e = Engine();

        // Existing pages keep their numbers: FLIGHT sits where Landing was.
        Assert.Equal(21, e.Evaluate("QwMfd.pageIds.indexOf('charge')").AsNumber());
        Assert.Equal(22, e.Evaluate("QwMfd.pageIds.indexOf('fly')").AsNumber());
        Assert.Equal(23, e.Evaluate("QwMfd.pageIds.indexOf('power')").AsNumber());
        // Live leads Home since 1.3.62: the menu used in the seat.
        Assert.Equal("combat", e.Evaluate("QwMfd.resolveCommand('menu-1','home')").AsString());
        // Two submenus and the two pages a fight needs (1.3.64), then QUANTUM (1.4.65).
        Assert.Equal("vessel,stores,target,quantum", e.Evaluate("QwMfd.menuItems('combat').join(',')").AsString());
        Assert.Equal("fly,power,shields", e.Evaluate("QwMfd.menuItems('vessel').join(',')").AsString());
        Assert.Equal(24, e.Evaluate("QwMfd.pageIds.indexOf('shields')").AsNumber());
        // BODY is FLIGHT out of the seat since 1.2.124; a frame left on it opens FLIGHT.
        Assert.Equal(-1, e.Evaluate("QwMfd.pageIds.indexOf('body')").AsNumber());
        Assert.Equal("fly", e.Evaluate("QwMfd.restoreScreen({ screen: 'body' }, 'nav')").AsString());
        // A button or a frame saved on a retired page opens its successor.
        Assert.Equal("fly", e.Evaluate("QwMfd.resolveCommand('land', 'nav')").AsString());
        // Shields is a page of its own again since 1.2.106, not POWER.
        Assert.Equal("shields", e.Evaluate("QwMfd.resolveCommand('shields', 'nav')").AsString());
        Assert.Equal("power", e.Evaluate("QwMfd.restoreScreen({ screen: 'systems' })").AsString());
    }

    [Fact]
    public void The_speed_dial_picks_a_scale_the_speed_sits_under_and_the_tape_gives_the_last_metres_room()
    {
        var e = Engine();

        Assert.Equal(50, e.Evaluate("QwMfd.speedScale(36)").AsNumber());
        Assert.Equal(100, e.Evaluate("QwMfd.speedScale(48)").AsNumber());   // past 92 % of 50: next scale
        Assert.Equal(1000, e.Evaluate("QwMfd.speedScale(659)").AsNumber());
        Assert.Equal(2500, e.Evaluate("QwMfd.speedScale(9000)").AsNumber());
        Assert.Equal(0, e.Evaluate("QwMfd.altitudeAt(0)").AsNumber());
        Assert.Equal(1, e.Evaluate("QwMfd.altitudeAt(5000)").AsNumber());
        // Logarithmic: the bottom 30 m take half the tape.
        Assert.InRange(e.Evaluate("QwMfd.altitudeAt(30)").AsNumber(), .45, .55);
    }

    [Fact]
    public void The_drawn_instruments_get_the_readings_as_numbers()
    {
        var e = Engine();
        e.Execute("""
            var g = QwMfd.instrument('fly', tel(ship({ 'vehicle.state.flight.instruments.radar_altitude': 74,
              'vehicle.state.flight.instruments.vertical_speed_indicator': -47.8, 'vehicle.state.flight.instruments.speed': 36,
              'vehicle.state.flight.state.gear': 'DEPLOYING', 'vehicle.state.flight.instruments.g_meter.current': 1.4,
              'vehicle.state.flight.instruments.g_meter.max': 4.6 }))).gauge;
            """);

        Assert.Equal("36|74|-47.8|DEPLOYING|1.4|4.6|50", e.Evaluate("[g.speed, g.radar, g.climb, g.gear, g.g, g.gMax, g.speedScale].join('|')").AsString());
        Assert.True(e.Evaluate("QwMfd.instrument('fly', tel(ship())).gauge.radar === null").AsBoolean());
    }

    [Fact]
    public void High_above_the_tape_the_height_reads_in_kilometres()
    {
        // 1.2.106: at 18 km the landing tape said ">1k" and nothing more.
        var e = Engine();
        e.Execute("""
            var at = metres => QwMfd.instrument('fly', tel(ship({ 'vehicle.state.flight.instruments.radar_altitude': metres })));
            var high = at(18250).gauge.high;
            """);

        Assert.Equal("18250|true|25", e.Evaluate("[high.metres, high.radar, high.scale].join('|')").AsString());
        Assert.Contains("RADAR ALT 18.3 km", e.Evaluate("show(tel(ship({ 'vehicle.state.flight.instruments.radar_altitude': 18250 })))").AsString());
        Assert.True(e.Evaluate("at(640).gauge.high === null").AsBoolean());
        Assert.Equal(5, e.Evaluate("QwMfd.highScale(1200)").AsNumber());
        Assert.Equal(250, e.Evaluate("QwMfd.highScale(400000)").AsNumber());
        // No radar but a height above sea level: that, called ALT rather than R-ALT.
        Assert.Equal("42000|false", e.Evaluate("""
            (h => [h.metres, h.radar].join('|'))(QwMfd.instrument('fly', tel(ship({ 'vehicle.state.flight.instruments.altitude': 42000 }))).gauge.high)
            """).AsString());
        // Both "no reading": the tape says NO GROUND as before.
        Assert.True(e.Evaluate("QwMfd.instrument('fly', tel(ship({ 'vehicle.state.flight.instruments.altitude': MAX }))).gauge.high === null").AsBoolean());
    }
}
