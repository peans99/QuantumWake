using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// Steady cautions (1.4.25): a lamp that has stood is the ship's state, not
/// news. On the first real 5.0 evening at least one lamp was lit in 89% of
/// in-ship frames - weapons MINOR_ON for a median 151 s a time, shields for
/// 96 s - and FLIGHT's band, the cockpit display and the Now page showed it
/// all evening. The values below are those lamps' real states and run lengths.
/// </summary>
public class WarningLampTests
{
    private static Engine Core()
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        engine.Execute("""
            var ship = extra => ({ enabled: true, link: 'streaming', values: Object.assign({
              'vehicle.state.class_name': 'RSI_Constellation_Mk5_Centaurus', 'vehicle.state.power.shield_generators': true,
              'vehicle.state.shields.level': 0.94, 'vehicle.state.health': 1,
              'vehicle.state.flight.instruments.radar_altitude': 5.9462263e10, 'vehicle.state.flight.instruments.speed': 165.5,
              'vehicle.state.annunciators.pwr': 'NOMINAL', 'vehicle.state.annunciators.hit': 'NOMINAL', 'vehicle.state.annunciators.misl': 'NOMINAL',
              'vehicle.state.annunciators.cool': 'OFF' }, extra || {}) });
            var mem = null;
            var at = (t, now) => { mem = QwMfd.flightStep(mem, { telemetry: t, now }); return QwMfd.flightAlerts(t.values, mem); };
            var said = a => a.lit.map(x => x.name).join(' ') + ' | ' + a.standing.map(x => x.name).join(' ');
            """);
        return engine;
    }

    private static string Eval(Engine e, string script) => e.Evaluate(script).AsString();

    [Fact]
    public void A_steady_caution_pops_when_it_lights_and_is_said_quietly_once_it_has_stood()
    {
        var e = Core();
        e.Execute("var both = ship({ 'vehicle.state.annunciators.wpn': 'MINOR_ON', 'vehicle.state.annunciators.shld': 'MINOR_ON' });");

        Assert.Equal("SHIELDS WEAPONS | ", Eval(e, "said(at(both, 0))"));
        Assert.Equal("SHIELDS WEAPONS | ", Eval(e, "said(at(both, QwMfd.CAUTION_NEWS - 100))"));
        Assert.Equal(" | SHIELDS WEAPONS", Eval(e, "said(at(both, QwMfd.CAUTION_NEWS))"));
        // Still standing at weapons' median run, 151 s.
        Assert.Equal(" | SHIELDS WEAPONS", Eval(e, "said(at(both, 151000))"));
        Assert.Equal("Weapons", Eval(e, "at(both, 151000).standing[1].word"));
    }

    [Fact]
    public void A_warning_or_a_flash_always_pops_and_a_change_is_news_again()
    {
        var e = Core();
        e.Execute("at(ship({ 'vehicle.state.annunciators.wpn': 'MINOR_ON' }), 0); at(ship({ 'vehicle.state.annunciators.wpn': 'MINOR_ON' }), 20000);");

        // Proximity MAJOR_ON, median 3.3 s: it pops beside the standing caution.
        Assert.Equal("PROXIMITY | WEAPONS", Eval(e, "said(at(ship({ 'vehicle.state.annunciators.wpn': 'MINOR_ON', 'vehicle.state.annunciators.prox': 'MAJOR_ON' }), 21000))"));
        // Weapons going MAJOR is news, and back to MINOR is news again for its ten seconds.
        Assert.Equal("WEAPONS | ", Eval(e, "said(at(ship({ 'vehicle.state.annunciators.wpn': 'MAJOR_ON' }), 22000))"));
        Assert.Equal("WEAPONS | ", Eval(e, "said(at(ship({ 'vehicle.state.annunciators.wpn': 'MINOR_ON' }), 22200))"));
        // A flashing caution never stands.
        e.Execute("at(ship({ 'vehicle.state.annunciators.radr': 'MINOR_FLASHING' }), 30000);");
        Assert.Equal("RADAR | ", Eval(e, "said(at(ship({ 'vehicle.state.annunciators.radr': 'MINOR_FLASHING' }), 90000))"));
        // Without the memory, every lit lamp pops, as before.
        Assert.Equal("WEAPONS | ", Eval(e, "said(QwMfd.flightAlerts(ship({ 'vehicle.state.annunciators.wpn': 'MINOR_ON' }).values))"));
    }

    [Fact]
    public void A_flapping_warning_is_one_warning_until_it_has_stayed_out_two_seconds()
    {
        // Proximity on 2026-12-19: MAJOR for under a second, out, back within 2 s.
        var e = Core();
        e.Execute("""
            var prox = s => ship({ 'vehicle.state.annunciators.prox': s });
            var level = a => a.lit.map(x => x.name + ' ' + x.level).join(', ');
            """);

        Assert.Equal("PROXIMITY warning", Eval(e, "level(at(prox('MAJOR_ON'), 0))"));
        Assert.Equal("PROXIMITY warning", Eval(e, "level(at(prox('NOMINAL'), 800))"));
        Assert.Equal("PROXIMITY warning", Eval(e, "level(at(prox('MAJOR_ON'), 1900))"));
        Assert.Equal("PROXIMITY warning", Eval(e, "level(at(prox('NOMINAL'), 2700))"));
        // Two seconds after it last showed (1900), it is gone.
        Assert.Equal("PROXIMITY warning", Eval(e, "level(at(prox('NOMINAL'), 1900 + QwMfd.WARNING_HOLD - 100))"));
        Assert.Equal("", Eval(e, "level(at(prox('NOMINAL'), 1900 + QwMfd.WARNING_HOLD))"));
    }

    [Fact]
    public void A_warning_that_drops_to_a_caution_stays_a_warning_for_the_hold_and_keeps_its_flash()
    {
        // The missile at 05:31:34 UTC: shields MAJOR, MINOR and out inside a tenth of a second.
        var e = Core();
        e.Execute("var level = a => a.lit.map(x => x.name + ' ' + x.level + (x.flash ? ' flashing' : '')).join(', ');");

        Assert.Equal("MISSILE warning flashing, SHIELDS warning", Eval(e, "level(at(ship({ 'vehicle.state.annunciators.misl': 'MAJOR_FLASHING', 'vehicle.state.annunciators.shld': 'MAJOR_ON' }), 0))"));
        Assert.Equal("MISSILE warning flashing, SHIELDS warning", Eval(e, "level(at(ship({ 'vehicle.state.annunciators.misl': 'MAJOR_FLASHING', 'vehicle.state.annunciators.shld': 'MINOR_ON' }), 50))"));
        Assert.Equal("MISSILE warning flashing, SHIELDS warning", Eval(e, "level(at(ship({ 'vehicle.state.annunciators.misl': 'MAJOR_FLASHING', 'vehicle.state.annunciators.shld': 'NOMINAL' }), 100))"));
        // The missile, last shown at 100, is held to 2100 like any warning. A caution after the hold is a caution, and is not counted as standing from while it was held.
        Assert.Equal("SHIELDS caution", Eval(e, "level(at(ship({ 'vehicle.state.annunciators.shld': 'MINOR_ON' }), 100 + QwMfd.WARNING_HOLD))"));
        // Another ship's frame is not this one's memory: nothing is held across it.
        Assert.Equal("", Eval(e, "level(QwMfd.flightAlerts(ship({ 'vehicle.state.annunciators.shld': 'NOMINAL' }).values, mem))"));
    }

    /// <summary>
    /// PULL UP on the glass (1.4.42), the voice's rule of 1.4.30 drawn: the
    /// figures are TelemetryWatchTests', from the 2026-12-19 recording.
    /// </summary>
    [Fact]
    public void A_dive_too_fast_to_stop_shows_pull_up_first_and_only_once_it_has_held()
    {
        var e = Core();
        e.Execute("""
            var fall = (radar, sink, extra) => ship(Object.assign({ 'vehicle.state.flight.instruments.radar_altitude': radar,
              'vehicle.state.flight.instruments.vertical_speed_indicator': sink }, extra || {}));
            var names = a => a.lit.map(x => x.name + (x.flash ? ' flashing' : '')).join(', ');
            """);

        // 100 m/s down: 0.75 g stops it in 680 m. At 700 m it still can.
        Assert.Equal("", Eval(e, "names(at(fall(700, -100), 0))"));
        Assert.Equal("", Eval(e, "names(at(fall(650, -100), 150))"));
        Assert.Equal("PULL UP flashing", Eval(e, "names(at(fall(620, -100), 150 + QwMfd.TERRAIN_HOLD))"));
        // Before any lamp, a missile included.
        Assert.Equal("PULL UP flashing, MISSILE flashing", Eval(e, "names(at(fall(500, -100, { 'vehicle.state.annunciators.misl': 'MAJOR_FLASHING' }), 1000))"));
        // Pulled out: it stays the two seconds every warning does (the missile lamp too, since 1.4.28), then goes.
        Assert.Equal("PULL UP flashing, MISSILE flashing", Eval(e, "names(at(fall(900, 20), 1000 + QwMfd.WARNING_HOLD - 100))"));
        Assert.Equal("", Eval(e, "names(at(fall(900, 20), 1000 + QwMfd.WARNING_HOLD))"));
        // Never without the memory: there is no lamp to take the game's word for.
        Assert.Equal("", Eval(e, "names(QwMfd.flightAlerts(fall(300, -100).values))"));
    }

    [Theory]
    [InlineData(2122, -81.0)]   // 03:22:38 UTC, the evening's firmest approach
    [InlineData(495, -67.4)]
    [InlineData(304, -33.3)]
    [InlineData(87, -24.8)]
    [InlineData(38, -22.5)]
    [InlineData(16, -19.4)]     // a second before is_landed
    public void A_real_approach_shows_no_pull_up(double radar, double sink)
    {
        var e = Core();
        e.Execute($"var f = ship({{ 'vehicle.state.flight.instruments.radar_altitude': {radar.ToString(System.Globalization.CultureInfo.InvariantCulture)}, 'vehicle.state.flight.instruments.vertical_speed_indicator': {sink.ToString(System.Globalization.CultureInfo.InvariantCulture)} }});");

        Assert.False(e.Evaluate("QwMfd.terrainCloses(f.values)").AsBoolean());
        Assert.Equal("", Eval(e, "[0, 200, 400, 600].map(t => at(f, t).lit.map(x => x.id).join()).join('')"));
    }

    [Fact]
    public void One_wild_radar_reading_no_ground_or_a_landed_ship_shows_no_pull_up()
    {
        var e = Core();
        e.Execute("""
            var fall = (radar, sink, extra) => ship(Object.assign({ 'vehicle.state.flight.instruments.radar_altitude': radar,
              'vehicle.state.flight.instruments.vertical_speed_indicator': sink }, extra || {}));
            var ids = a => a.lit.map(x => x.id).join();
            """);

        // 04:04:59.81 UTC: 21.7 m for one 50 ms frame between FLT_MAX and 5.9e10.
        Assert.Equal("", Eval(e, "ids(at(fall(3.4028235e38, 156.9), 0))"));
        Assert.Equal("", Eval(e, "ids(at(fall(21.702095, -168.5823), 50))"));
        Assert.Equal("", Eval(e, "ids(at(fall(5.9462136e10, -168.8404), 100))"));
        Assert.Equal("", Eval(e, "ids(at(fall(5.9462136e10, -169.2), 500))"));
        Assert.False(e.Evaluate("QwMfd.terrainCloses(fall(14, -60, { 'vehicle.state.flight.state.is_landed': true }).values)").AsBoolean());
        Assert.False(e.Evaluate("QwMfd.terrainCloses(ship({ 'vehicle.state.flight.instruments.vertical_speed_indicator': -200 }).values)").AsBoolean());
        // The page's rule is the voice's: the same two figures.
        Assert.Equal(30, (int)e.Evaluate("QwMfd.TERRAIN_SINK").AsNumber());
        Assert.Equal(0.75, e.Evaluate("QwMfd.TERRAIN_G").AsNumber());
    }

    /// <summary>
    /// A page steps one reading more than once: the Now page on its half-second
    /// poll and again on its one-second tick, every page when a stalled stream
    /// hands each poll the same frame. Counted in looks, the 21.7 m frame showed
    /// PULL UP for two seconds (1.4.52).
    /// </summary>
    [Fact]
    public void One_wild_reading_stepped_again_and_again_shows_no_pull_up()
    {
        var e = Core();
        e.Execute("""
            var fall = (radar, sink) => ship({ 'vehicle.state.flight.instruments.radar_altitude': radar,
              'vehicle.state.flight.instruments.vertical_speed_indicator': sink });
            var ids = a => a.lit.map(x => x.id).join();
            var blip = fall(21.702095, -168.5823);
            """);

        Assert.Equal("", Eval(e, "[0, 400, 800, 1200, 1600].map(t => ids(at(blip, t))).join('')"));
        Assert.Equal("", Eval(e, "ids(at(fall(5.9462136e10, -169.2), 2000))"));
    }

    [Fact]
    public void Sinking_as_fast_as_the_ground_falls_away_shows_no_pull_up()
    {
        var e = Core();
        e.Execute("""
            var fall = (radar, sink) => ship({ 'vehicle.state.flight.instruments.radar_altitude': radar,
              'vehicle.state.flight.instruments.vertical_speed_indicator': sink });
            var ids = a => a.lit.map(x => x.id).join();
            """);

        // Down a slope at 35 m/s with a steady 50 m underneath, then creeping down a metre a second.
        Assert.Equal("", Eval(e, "[0,1,2,3,4,5,6,7].map(i => ids(at(fall(50 + i % 2, -35), i * 500))).join('')"));
        Assert.Equal("", Eval(e, "[0,1,2,3,4,5,6,7].map(i => ids(at(fall(49 - i * 0.5, -35), 4000 + i * 500))).join('')"));
        // The same sink with the height really going is a dive.
        Assert.Equal("terrain", Eval(e, "[0,1].map(i => ids(at(fall(48 - i * 17, -35), 8000 + i * 500))).join('')"));
    }

    [Fact]
    public void Routine_cautions_never_start_the_fight_view()
    {
        var e = Core();
        e.Execute("var both = ship({ 'vehicle.state.annunciators.wpn': 'MINOR_ON', 'vehicle.state.annunciators.shld': 'MINOR_ON', 'vehicle.state.annunciators.thr': 'MAJOR_ON' });");
        for (var s = 0; s <= 549; s += 10)
            Assert.Equal("cruise", Eval(e, $"(at(both, {s * 1000}), mem.view)"));
    }

    [Fact]
    public void The_band_says_standing_cautions_in_its_quiet_line()
    {
        var e = Core();
        e.Execute("var both = ship({ 'vehicle.state.annunciators.wpn': 'MINOR_ON', 'vehicle.state.annunciators.shld': 'MINOR_ON' }); at(both, 0); at(both, 15000);");
        Assert.Equal(" | SHIELDS WEAPONS", Eval(e, "said(QwMfd.instrument('fly', both, null, mem).alerts)"));
    }
}

public sealed class LogbookWarningTests
{
    // Tonight's first twelve lamp lines (2026-12-20, 03:04:42 to 03:06:12), as the file keeps them.
    private const string Tonight = """
        [
          { at: '2026-12-20T03:04:42.496Z', topic: 'lights', value: 'none' },
          { at: '2026-12-20T03:04:45.357Z', topic: 'lights', value: 'shld MAJOR_ON' },
          { at: '2026-12-20T03:04:45.407Z', topic: 'lights', value: 'shld MAJOR_ON, wpn MAJOR_ON' },
          { at: '2026-12-20T03:04:45.612Z', topic: 'lights', value: 'shld MAJOR_ON, wpn MINOR_ON' },
          { at: '2026-12-20T03:04:46.752Z', topic: 'lights', value: 'shld MAJOR_ON, thr MAJOR_ON, wpn MINOR_ON' },
          { at: '2026-12-20T03:04:46.854Z', topic: 'lights', value: 'shld MAJOR_ON, wpn MINOR_ON' },
          { at: '2026-12-20T03:04:53.052Z', topic: 'lights', value: 'shld MINOR_ON, wpn MINOR_ON' },
          { at: '2026-12-20T03:05:35.283Z', topic: 'lights', value: 'prox MINOR_ON, shld MINOR_ON, wpn MINOR_ON' },
          { at: '2026-12-20T03:05:35.334Z', topic: 'lights', value: 'prox MAJOR_ON, shld MINOR_ON, wpn MINOR_ON' },
          { at: '2026-12-20T03:05:43.311Z', topic: 'lights', value: 'shld MINOR_ON, wpn MINOR_ON' },
          { at: '2026-12-20T03:06:12.658Z', topic: 'lights', value: 'shld MINOR_ON' },
          { at: '2026-12-20T03:06:12.709Z', topic: 'lights', value: 'none' },
        ]
        """;

    [Fact]
    public void Only_a_warning_coming_on_is_a_line_and_it_is_in_words()
    {
        var page = new Page();
        Assert.Equal("Shields came on|Weapons came on|Thrusters came on|Proximity came on",
            page.Text($"logbookShown({Tonight}).map((e) => e.value).join('|')"));
        // Newest first, as the card asks, gives the same lines.
        Assert.Equal("Proximity came on|Thrusters came on|Weapons came on|Shields came on",
            page.Text($"logbookShown({Tonight}.reverse()).map((e) => e.value).join('|')"));
    }

    [Fact]
    public void Tonight_so_far_keeps_only_being_shot_at_or_a_flash()
    {
        var page = new Page();
        Assert.Equal("", page.Text($"logbookShown({Tonight}).map((e) => tonightLogbookText(e)).filter(Boolean).join('|')"));
        Assert.Equal("Warning: Missile (flashing)", page.Text("""
            logbookShown([{ at: '2026-12-20T03:10:00Z', topic: 'lights', value: 'wpn MINOR_ON' },
              { at: '2026-12-20T03:10:01Z', topic: 'lights', value: 'misl MAJOR_FLASHING, wpn MINOR_ON' }])
              .map((e) => tonightLogbookText(e)).filter(Boolean).join('|')
            """));
    }
}
