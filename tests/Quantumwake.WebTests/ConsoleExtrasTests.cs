namespace Quantumwake.WebTests;

/// <summary>
/// Fields the console had not read (1.4.8): a ship's transformation, boost
/// engaged and critical, and the pilot's intoxication - each said only when
/// the game sends it.
/// </summary>
public sealed class ConsoleExtrasTests
{
    private const string Flying = """
        "vehicle.state.class_name":"DRAK_Clipper","actor.state.crew_role":"PILOT","actor.state.locomotion":"SEATED","vehicle.state.type":"SPACESHIP",
        "vehicle.state.flight.state.gear":"RETRACTED","vehicle.state.flight.instruments.speed":212.4,
        "vehicle.state.flight.instruments.hydrogen_fuel":0.62,"vehicle.state.flight.instruments.boost.reserves":0.08
        """;

    private static Page Live(string extra)
    {
        var page = new Page();
        page.Do($$"""
            telemetryState = { available: true, enabled: true };
            nowState = { connected: true, inGame: true, gameState: 'playing', where:{source:'log',place:'Lorville',system:'Stanton',chain:['Stanton','Hurston','Lorville'],within:['Hurston','Stanton'],confidence:'High'}, ship: 'Drake Clipper', seat: { where: 'ship', warnings: [], attention: [] } };
            instrumentsReading = { available: true, enabled: true, link: 'streaming', ageMs: 30, values: { {{Flying}}{{extra}} }, lit: {}, figures: {} };
            instrumentsReadAt = Date.now();
            globalThis.__m = nowConsoleModel(nowState, instrumentsReading, instrumentsReadAt);
            """);
        return page;
    }

    private static string Chips(Page page) => page.Text("__m.states.map((c) => c.text + (c.tone ? ':' + c.tone : '')).join('|')");

    [Fact]
    public void Nothing_extra_sent_is_nothing_extra_said()
    {
        var chips = Chips(Live(""));

        Assert.DoesNotContain("BOOST", chips);
        Assert.DoesNotContain("TRANSFORM", chips);
        Assert.DoesNotContain("INTOXICATED", chips);
    }

    [Fact]
    public void Boost_engaged_and_critical_are_chips_and_critical_marks_the_tile()
    {
        var page = Live(""","vehicle.state.flight.instruments.boost.engaged":true,"vehicle.state.flight.instruments.boost.critical":true""");

        var chips = Chips(page);
        Assert.Contains("BOOST:on", chips);
        Assert.Contains("BOOST CRITICAL:warn", chips);
        Assert.Equal("CRITICAL", page.Text("__m.tiles.find((t) => t.id === 'boost').note"));
        Assert.Equal("danger", page.Text("__m.tiles.find((t) => t.id === 'boost').tone"));
    }

    [Theory]
    [InlineData("DEPLOYING", "TRANSFORMING")]
    [InlineData("RETRACTING", "TRANSFORMING")]
    [InlineData("DEPLOYED", "TRANSFORMED")]
    public void A_transformation_under_way_or_deployed_is_said(string state, string chip)
    {
        Assert.Contains(chip + ":on", Chips(Live($$""","vehicle.state.flight.state.transformation":"{{state}}" """)));
    }

    [Fact]
    public void A_transformation_retracted_is_the_ordinary_shape_and_not_said()
    {
        Assert.DoesNotContain("TRANSFORM", Chips(Live(""","vehicle.state.flight.state.transformation":"RETRACTED" """)));
    }

    [Theory]
    [InlineData(1, "MILDLY INTOXICATED")]
    [InlineData(2, "INTOXICATED:warn")]
    [InlineData(3, "OVERDOSED:danger")]
    public void Intoxication_is_a_chip_by_the_games_level(int level, string chip)
    {
        Assert.Contains(chip, Chips(Live($$""","actor.vitals.intoxication_level":{{level}}""")));
    }

    [Fact]
    public void The_telemetry_page_lists_them_too()
    {
        var page = new Page();

        var ship = page.Text("""
            telemetryPaneRows({ 'vehicle.state.class_name': 'RSI_Zeus', 'vehicle.state.flight.instruments.boost.reserves': 0.1,
              'vehicle.state.flight.instruments.boost.engaged': true, 'vehicle.state.flight.state.transformation': 'DEPLOYED' }).ship.map((r) => r.join(': ')).join(' / ')
            """);
        Assert.Contains("Boost: 10%, engaged", ship);
        Assert.Contains("Transformation: deployed", ship);
        Assert.Contains("Intoxicated", page.Text("JSON.stringify(telemetryPaneYou({ 'actor.vitals.intoxication_level': 2 }))"));
    }
}
