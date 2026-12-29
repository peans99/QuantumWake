using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// QUANTUM (1.4.65): "when we enter quantum the MFD would switch to a source
/// to destination window on the left, with a bar from source to destination
/// and a more clearly seen timer" (Nicolas, 2026-12-29). The figures are the
/// stream's; where the jump began is the server's memory of it.
/// </summary>
public class MfdQuantumTests
{
    private static Engine Core()
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        engine.Execute("var t0 = Date.parse('2026-12-29T04:20:00Z');");
        return engine;
    }

    /// <summary>A telemetry answer in a ship, the drive as given, the leg as the server keeps it.</summary>
    private const string Travelling = """
        var tel = (state, extra = {}, leg = null) => ({ enabled: true, link: 'streaming', lit: {}, figures: {}, quantumLeg: leg, values: {
          'vehicle.state.class_name': 'RSI_Zeus_CL', 'vehicle.state.quantum_travel.state': state, ...extra } });
        var leg = { from: 'Stanton Gateway', system: 'Nyx', to: "People's Service Station Theta",
          startedAt: '2026-12-29T04:16:40Z', travelledAt: '2026-12-29T04:16:45Z', startMetres: 54.027e9, startEta: 208 };
        var midway = tel('TRAVELING', {
          'vehicle.state.quantum_travel.destination.display_name': "People's Service Station Theta",
          'vehicle.state.quantum_travel.eta_seconds': 134.4,
          'vehicle.state.quantum_travel.remaining_distance_m': 13.5e9 }, leg);
        """;

    private static string? Text(Engine e, string script) => e.Evaluate(script) is var v && (v.IsNull() || v.IsUndefined()) ? null : v.ToString();

    [Fact]
    public void A_jump_reads_from_where_it_began_to_where_it_goes_with_its_clock()
    {
        var e = Core();
        e.Execute(Travelling + "var m = QwMfd.instrument('quantum', midway, null, null, t0);");

        Assert.Equal("quantum", Text(e, "m.kind"));
        Assert.Equal("travelling", Text(e, "m.phase"));
        Assert.Equal("Stanton Gateway", Text(e, "m.from"));
        Assert.Equal("People's Service Station Theta", Text(e, "m.to"));
        Assert.Equal("2:14", Text(e, "m.eta"));
        Assert.Equal("13.50 Gm", Text(e, "m.left"));
        Assert.Equal("54.03 Gm", Text(e, "m.total"));
        // Three-quarters of the distance is behind the ship.
        Assert.InRange(e.Evaluate("m.progress").AsNumber(), 0.74, 0.76);
    }

    [Fact]
    public void Lining_up_shows_the_spool_and_the_calibration_and_no_clock()
    {
        var e = Core();
        e.Execute(Travelling + """
            var m = QwMfd.instrument('quantum', tel('ALIGNING', {
              'vehicle.state.quantum_travel.spool_ratio': 1, 'vehicle.state.quantum_travel.calibration_ratio': 0.4 },
              { ...leg, travelledAt: null, startMetres: null, startEta: null }), null, null, t0);
            """);

        Assert.Equal("aligning", Text(e, "m.phase"));
        Assert.Equal(100, e.Evaluate("m.spool").AsNumber());
        Assert.Equal(40, e.Evaluate("m.calibration").AsNumber());
        Assert.Null(Text(e, "m.eta"));
    }

    [Fact]
    public void Arriving_says_so_and_how_long_the_jump_took_then_settles_to_the_drive()
    {
        var e = Core();
        e.Execute(Travelling + """
            var done = { ...leg, endedAt: new Date(t0 - 3000).toISOString(), arrived: true };
            var arrived = QwMfd.instrument('quantum', tel('COOLDOWN', {}, done), null, null, t0);
            var later = QwMfd.instrument('quantum', tel('IDLE', {}, done), null, null, t0 + 60000);
            var short = QwMfd.instrument('quantum', tel('IDLE', {}, { ...done, arrived: false }), null, null, t0);
            """);

        Assert.Equal("arrived", Text(e, "arrived.phase"));
        Assert.Equal(1, e.Evaluate("arrived.progress").AsNumber());
        Assert.Equal("idle", Text(e, "later.phase"));
        Assert.Equal("READY", Text(e, "later.drive"));
        Assert.Equal("People's Service Station Theta", Text(e, "later.last.to"));
        Assert.Equal("stopped", Text(e, "short.phase"));
        Assert.Null(Text(e, "short.progress"));
    }

    /// <summary>
    /// The second jump of 2026-12-29 went to the Nyx Gateway with no
    /// destination in the stream; the page says it was not named rather than
    /// leaving the window blank.
    /// </summary>
    [Fact]
    public void An_unnamed_destination_is_said_to_be_unnamed()
    {
        var panel = new Panel();
        panel.Do("""
            feedPolls.telemetry.receivedAt = Date.now();
            extra = { ...extra, telemetry: { enabled: true, link: 'streaming', lit: {}, figures: {},
              quantumLeg: { from: null, system: 'Stanton', to: null, startedAt: new Date().toISOString(), startMetres: 95e9, startEta: 334 },
              values: { 'vehicle.state.class_name': 'RSI_Zeus_CL', 'vehicle.state.quantum_travel.state': 'TRAVELING',
                'vehicle.state.quantum_travel.eta_seconds': 300, 'vehicle.state.quantum_travel.remaining_distance_m': 85e9 } } };
            navigate('quantum'); render();
            """);

        var picture = panel.Text("__dom.node('#instrument').textContent");
        // Over two lines in the window, so read as its two parts.
        Assert.Contains("Open space ·", picture);
        Assert.Contains("Stanton", picture);
        Assert.Contains("Not named", picture);
        Assert.Contains("5:00", picture);
        Assert.Contains("85.00 Gm left", picture);
    }

    [Fact]
    public void Only_a_jump_worth_reading_turns_the_page_and_its_arrival_holds_it_a_moment()
    {
        var e = Core();
        e.Execute(Travelling + """
            var hop = tel('TRAVELING', { 'vehicle.state.quantum_travel.eta_seconds': 2 }, { ...leg, startEta: 2.4 });
            var done = (ago) => tel('IDLE', {}, { ...leg, endedAt: new Date(t0 - ago).toISOString(), arrived: true });
            """);

        Assert.Equal("quantum", Text(e, "QwMfd.quantumWanted(midway, t0)"));
        Assert.Null(Text(e, "QwMfd.quantumWanted(hop, t0)"));
        Assert.Equal("quantum", Text(e, "QwMfd.quantumWanted(done(2000), t0)"));
        Assert.Null(Text(e, "QwMfd.quantumWanted(done(QwMfd.QT_ARRIVED_SHOW + 1), t0)"));
        Assert.Null(Text(e, "QwMfd.quantumWanted({ enabled: true, link: 'streaming', values: {} }, t0)"));
    }

    [Fact]
    public void The_jump_turns_the_frame_that_does_not_follow_the_fight_and_gives_it_back()
    {
        var panel = new Panel();
        panel.Do("""
            follow = 'right'; navigate('nav');
            var __t = Date.now(); lastPress = __t - 60000;
            feedPolls.telemetry.receivedAt = __t;
            extra = { ...extra, telemetry: { enabled: true, link: 'streaming', lit: {}, figures: {},
              quantumLeg: { from: 'ArcCorp', system: 'Stanton', to: 'Hurston', startedAt: new Date(__t).toISOString(), startMetres: 20e9, startEta: 120 },
              values: { 'vehicle.state.class_name': 'RSI_Zeus_CL', 'vehicle.state.quantum_travel.state': 'TRAVELING',
                'vehicle.state.quantum_travel.eta_seconds': 119, 'vehicle.state.quantum_travel.remaining_distance_m': 19.9e9 } } };
            followTheAction(__t);
            followTheAction(__t + 1500);
            """);
        Assert.Equal("quantum", panel.Eval("screen"));
        Assert.Equal(true, panel.Eval("wantsFeed('telemetry')"));

        // Arrived, and the moment over: the pilot's page comes back.
        panel.Do("""
            extra.telemetry = { ...extra.telemetry, quantumLeg: { ...extra.telemetry.quantumLeg, endedAt: new Date(__t + 2000).toISOString(), arrived: true },
              values: { 'vehicle.state.class_name': 'RSI_Zeus_CL', 'vehicle.state.quantum_travel.state': 'IDLE' } };
            feedPolls.telemetry.receivedAt = __t + 20000;
            followTheAction(__t + 20000);
            """);
        Assert.Equal("nav", panel.Eval("screen"));

        // The frame that follows the fight is left alone.
        panel.Do("""
            follow = 'left'; followMemory = QwMfd.followIdle(); navigate('nav');
            extra.telemetry = { ...extra.telemetry, quantumLeg: { ...extra.telemetry.quantumLeg, endedAt: null },
              values: { 'vehicle.state.class_name': 'RSI_Zeus_CL', 'vehicle.state.quantum_travel.state': 'TRAVELING',
                'vehicle.state.quantum_travel.eta_seconds': 60 } };
            feedPolls.telemetry.receivedAt = __t + 30000; lastPress = 0;
            followTheAction(__t + 30000); followTheAction(__t + 32000);
            """);
        Assert.Equal("nav", panel.Eval("screen"));
    }

    [Fact]
    public void Live_offers_quantum_beside_the_target_with_its_reading()
    {
        var e = Core();
        e.Execute(Travelling);

        Assert.Equal("vessel,stores,target,quantum", Text(e, "QwMfd.menuItems('combat').join(',')"));
        Assert.Equal("→ People's Service Station Theta · 2:14", Text(e, "QwMfd.liveLine('quantum', midway)"));
        Assert.Equal("QT READY", Text(e, "QwMfd.liveLine('quantum', tel('IDLE'))"));
        Assert.Equal("game:spaceship_quantum/v_toggle_qdrive_engagement", Text(e, "QwMfd.resolveCommand('side-1', 'quantum')"));
    }
}
