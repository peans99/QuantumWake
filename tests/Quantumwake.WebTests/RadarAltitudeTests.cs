using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// Radar altitude as the real game sends it (1.4.20). The first real 5.0
/// evening (2026-12-20, 31,799 frames in a ship) sent it in every frame:
/// float.MaxValue 12,943 times, about 5.946e10 m 4,779 times, and a height
/// from 0.66 m to 22.6 km otherwise, with a single frame of 127 km. The pages
/// had assumed float.MaxValue was the only "no ground", so the MFD drew
/// "59462263.0 km" across the ship. These hold every surface to one rule: a
/// radar altitude past QwMfd.RADAR_CEILING is no height at all, and any figure
/// that does arrive fits its cell.
/// </summary>
public sealed class RadarAltitudeTests
{
    // The values from the recording, not its frames.
    private const string FarAway = "5.9462263e10";
    private const string FloatMax = "3.4028234663852886e38";

    private static Engine Core()
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        engine.Execute("""
            var ship = extra => ({ enabled: true, link: 'streaming', values: Object.assign({
              'vehicle.state.class_name': 'RSI_Constellation_Mk5_Centaurus', 'vehicle.state.power.shield_generators': true,
              'vehicle.state.flight.instruments.speed': 165.5, 'vehicle.state.flight.state.gear': 'RETRACTED',
              'vehicle.state.flight.instruments.vertical_speed_indicator': -111.4 }, extra || {}) });
            """);
        return engine;
    }

    private static string? Eval(Engine e, string script) => e.Evaluate(script) is var v && v.IsNull() ? null : v.AsString();

    [Theory]
    [InlineData(FarAway)]
    [InlineData(FloatMax)]
    public void A_radar_altitude_past_the_ceiling_is_no_height_anywhere_it_is_read(string radar)
    {
        var e = Core();
        var t = $"ship({{ 'vehicle.state.flight.instruments.radar_altitude': {radar} }})";
        Assert.True(e.Evaluate($"QwMfd.instrument('fly', {t}).height === null").AsBoolean());
        Assert.True(e.Evaluate($"QwMfd.instrument('fly', {t}).climb === null").AsBoolean());
        Assert.True(e.Evaluate($"QwMfd.instrument('fly', {t}).gauge.radar === null").AsBoolean());
        Assert.True(e.Evaluate($"QwMfd.instrument('fly', {t}).gauge.high === null").AsBoolean());
        // Sinking at 111 m/s with the gear up: no approach and no GEAR UP, there is no ground.
        Assert.False(e.Evaluate($"QwMfd.instrument('fly', {t}).gauge.gearUpLow").AsBoolean());
        Assert.Equal("cruise", Eval(e, $"QwMfd.instrument('fly', {t}).view"));
        Assert.Equal("—", Eval(e, $"QwMfd.instrument('fly', {t}).tiles[1].value"));
    }

    [Fact]
    public void Under_the_ceiling_it_is_a_height_and_sea_level_stays_as_sent()
    {
        var e = Core();
        // The highest steady reading of the evening, and the single 127 km frame.
        Assert.Equal("22.6|km|true", Eval(e, $"(m => [QwMfd.heightText(m.height.metres), QwMfd.heightUnit(m.height.metres), m.height.radar].join('|'))(QwMfd.instrument('fly', ship({{ 'vehicle.state.flight.instruments.radar_altitude': 22582 }})))"));
        Assert.Equal("127.2|km", Eval(e, "(m => [QwMfd.heightText(m.height.metres), QwMfd.heightUnit(m.height.metres)].join('|'))(QwMfd.instrument('fly', ship({ 'vehicle.state.flight.instruments.radar_altitude': 127175 })))"));
        // No ground under the radar, a sea-level height sent beside it: that height, said as sea level.
        Assert.Equal("32127|false", Eval(e, $"(m => [m.height.metres, m.height.radar].join('|'))(QwMfd.instrument('fly', ship({{ 'vehicle.state.flight.instruments.radar_altitude': {FarAway}, 'vehicle.state.flight.instruments.altitude': 32127 }})))"));
        // The approach still works off a real height: 14 m was the evening's tenth percentile.
        Assert.True(e.Evaluate("QwMfd.instrument('fly', ship({ 'vehicle.state.flight.instruments.radar_altitude': 14, 'vehicle.state.flight.instruments.vertical_speed_indicator': -2 })).gauge.gearUpLow").AsBoolean());
        Assert.Equal("landing", Eval(e, "QwMfd.instrument('fly', ship({ 'vehicle.state.flight.instruments.radar_altitude': 14, 'vehicle.state.flight.instruments.vertical_speed_indicator': -2 })).view"));
        Assert.Equal(250000, e.Evaluate("QwMfd.RADAR_CEILING").AsNumber());
    }

    [Theory]
    [InlineData(0.66, "1", "m")]
    [InlineData(999.4, "999", "m")]
    [InlineData(1126.6, "1.13", "km")]
    [InlineData(22582, "22.6", "km")]
    [InlineData(249999, "250.0", "km")]
    [InlineData(2.34803e10, "23.5", "Gm")]
    [InlineData(5.9462263e10, "59.5", "Gm")]
    [InlineData(3.4028234663852886e38, ">999", "Gm")]
    [InlineData(-12, "-12", "m")]
    public void A_height_is_never_more_than_five_characters(double metres, string text, string unit)
    {
        var e = Core();
        var parts = Eval(e, $"QwMfd.heightParts({metres.ToString("R", System.Globalization.CultureInfo.InvariantCulture)}).join('|')")!;
        Assert.Equal($"{text}|{unit}", parts);
        Assert.True(text.Length <= 5);
    }

    [Theory]
    [InlineData(FarAway)]
    [InlineData(FloatMax)]
    public void The_packed_page_gives_the_room_to_the_drive_and_clips_its_columns(string radar)
    {
        var panel = new Panel();
        panel.Do($$"""
            extra = { ...extra, telemetry: { enabled: true, link: 'streaming', lit: {}, figures: {}, values: {
              'vehicle.state.class_name': 'RSI_Constellation_Mk5_Centaurus', 'vehicle.state.power.shield_generators': true,
              'vehicle.state.flight.instruments.radar_altitude': {{radar}}, 'vehicle.state.flight.instruments.speed': 165,
              'vehicle.state.quantum_travel.state': 'IDLE' } } };
            navigate('fly');
            render();
            """);
        var text = panel.Text("byId('instrument').textContent");
        Assert.DoesNotContain("R-ALT", text);
        Assert.DoesNotContain("59462263", text);
        Assert.Contains("QUANTUMREADY", text);
        // Both side columns are clipping boxes, whatever ends up in them.
        Assert.Equal(2, (double)panel.Eval("byId('instrument').querySelectorAll('.col-clip').length")!);
    }

    [Fact]
    public void The_cockpit_display_and_the_Now_tiles_drop_the_height_too()
    {
        var values = $$"""
            {"vehicle.state.class_name":"RSI_Constellation_Mk5_Centaurus","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED","vehicle.state.type":"SPACESHIP",
             "vehicle.state.flight.instruments.speed":165.5,"vehicle.state.flight.instruments.radar_altitude":{{FarAway}},
             "vehicle.state.flight.instruments.vertical_speed_indicator":-0.01,"vehicle.state.quantum_travel.state":"IDLE"}
            """;
        var page = new Page();
        page.Load("display-core.js");
        page.Do($$"""
            telemetryState = { available: true, enabled: true };
            nowState = { connected:true, inGame:true, gameState:'playing', where:{source:'log',place:'New Babbage',chain:['New Babbage'],within:[],confidence:'High'}, situation:'flight', handle:'Citizen', deaths:0, incapacitations:0, recentEvents:[],
              ship:'RSI Constellation Mk V Centaurus', seat:{where:'ship',warnings:[],attention:[]} };
            instrumentsReading = { available: true, enabled: true, link: 'streaming', ageMs: 30, values: {{values}}, lit: {}, figures: {} };
            instrumentsReadAt = Date.now();
            """);
        // The Now page's console model: no altitude tile, no climb tile.
        var tiles = page.Text("nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt).tiles.map(t => t.id).join()");
        Assert.DoesNotContain("altitude", tiles);
        Assert.DoesNotContain("vertical", tiles);
        Assert.Contains("speed", tiles);
        // The cockpit display's model: no height either.
        Assert.Equal("true", page.Text("String(QwDisplay.model({ state: nowState, telemetry: instrumentsReading, flight: QwMfd.flightIdle() }).fly.height === null)"));
    }
}
