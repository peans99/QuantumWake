using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// The Landing page (1.2.77): rows from the game's telemetry, and the frame
/// that follows the action turning to it near the ground.
/// </summary>
public class MfdLandingTests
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
            var rows = (t) => QwMfd.rows(QwMfd.pageIds.indexOf('land'), {}, null, false, { extra: { telemetry: t } });
            var text = (t) => rows(t).map(r => r[0] + ': ' + r[1] + (r[3] ? ' [' + r[3] + ']' : '')).join(' | ');
            """);
        return engine;
    }

    private static bool Wanted(Engine e, string values) => e.Evaluate($"QwMfd.landingWanted(tel(ship({values})))").AsBoolean();

    [Fact]
    public void An_approach_below_three_hundred_metres_wants_the_landing_page()
    {
        var e = Engine();

        Assert.True(Wanted(e, "{ 'vehicle.state.flight.instruments.radar_altitude': 180, 'vehicle.state.flight.instruments.vertical_speed_indicator': -6 }"));
        // The gear out near the ground, as just after lift-off, counts too.
        Assert.True(Wanted(e, "{ 'vehicle.state.flight.instruments.radar_altitude': 40, 'vehicle.state.flight.state.gear': 'DEPLOYED', 'vehicle.state.flight.instruments.vertical_speed_indicator': 4 }"));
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
    public void The_follow_rule_turns_to_landing_without_screen_reading()
    {
        var e = Engine();
        var want = e.Evaluate("QwMfd.followWant(null, 1000, tel(ship({ 'vehicle.state.flight.instruments.radar_altitude': 150, 'vehicle.state.flight.instruments.vertical_speed_indicator': -5 })))");

        Assert.Equal("land", want.AsString());
        // A lock still comes first.
        Assert.Equal("target", e.Evaluate("""
            QwMfd.followWant({ available: true, enabled: true, status: { combat: { target: { name: 'X' }, callouts: [] } } }, 1000,
              tel(ship({ 'vehicle.state.flight.instruments.radar_altitude': 150, 'vehicle.state.flight.instruments.vertical_speed_indicator': -5 })))
            """).AsString());
    }

    [Fact]
    public void The_rows_read_the_approach_and_flag_gear_still_up_low()
    {
        var e = Engine();
        var approach = e.Evaluate("text(tel(ship({ 'vehicle.state.flight.instruments.radar_altitude': 62.4, 'vehicle.state.flight.instruments.vertical_speed_indicator': -3.25, 'vehicle.state.flight.instruments.speed': 18.6 })))").AsString();

        Assert.StartsWith("RADAR ALTITUDE: 62 m", approach);
        Assert.Contains("VERTICAL SPEED: -3.3 m/s", approach);
        Assert.Contains("GEAR: retracted · still up [warn]", approach);
        Assert.Contains("SPEED: 19 m/s", approach);
    }

    [Fact]
    public void On_the_pad_it_says_landed_and_lists_vtol_and_a_lit_proximity_light()
    {
        var e = Engine();
        var pad = e.Evaluate("text(tel(ship({ 'vehicle.state.flight.instruments.radar_altitude': 7, 'vehicle.state.flight.state.is_landed': true, 'vehicle.state.flight.state.gear': 'DEPLOYED', 'vehicle.state.flight.state.vtol': 'DEPLOYED', 'vehicle.state.annunciators.prox': 'MAJOR_ON', 'vehicle.state.flight.instruments.speed': 0 })))").AsString();

        Assert.StartsWith("LANDED: On the ground", pad);
        Assert.Contains("GEAR: deployed |", pad);
        Assert.Contains("VTOL: deployed", pad);
        Assert.Contains("PROXIMITY: Warning [warn]", pad);
    }

    [Fact]
    public void Warnings_come_straight_under_the_altitude_so_the_overview_shows_them()
    {
        var e = Engine();
        var shown = e.Evaluate("""
            QwMfd.readingView('land', rows(tel(ship({ 'vehicle.state.flight.instruments.radar_altitude': 98,
              'vehicle.state.flight.instruments.vertical_speed_indicator': -57, 'vehicle.state.annunciators.prox': 'MAJOR_ON' }))), false)
              .rows.map(r => r[0]).join(',')
            """).AsString();

        Assert.Equal("RADAR ALTITUDE,GEAR,PROXIMITY", shown);
    }

    [Fact]
    public void In_space_it_says_out_of_range_rather_than_a_huge_number()
    {
        var e = Engine();
        var space = e.Evaluate("text(tel(ship()))").AsString();

        Assert.StartsWith("RADAR ALTITUDE: Out of radar range", space);
        Assert.Contains("VERTICAL SPEED: No reading", space);
        Assert.DoesNotContain("e+38", space);
    }

    [Fact]
    public void Without_telemetry_the_page_says_what_it_needs()
    {
        var e = Engine();

        Assert.Contains("Settings → Game telemetry", e.Evaluate("text(null)").AsString());
        Assert.Contains("Waiting for the game", e.Evaluate("text(tel({}, 'quiet'))").AsString());
        Assert.Contains("Not in a ship", e.Evaluate("text(tel({ 'actor.state.locomotion': 'ON_FOOT' }))").AsString());
    }

    [Fact]
    public void Landing_sits_in_the_Live_menu_and_the_old_ids_still_resolve()
    {
        var e = Engine();

        Assert.True(e.Evaluate("QwMfd.validScreen('land')").AsBoolean());
        // Existing pages keep their numbers: Land is added at the end.
        Assert.Equal(21, e.Evaluate("QwMfd.pageIds.indexOf('charge')").AsNumber());
        Assert.Equal(22, e.Evaluate("QwMfd.pageIds.indexOf('land')").AsNumber());
        Assert.Equal("combat", e.Evaluate("QwMfd.resolveCommand('menu-5','home')").AsString());
    }
}
