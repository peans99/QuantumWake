using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// LOADOUT (1.3.60): the WEAPONS guns drawn on the ship the way an F/A-18's
/// stores page draws its stations. Positions come from the install's model;
/// the stream names guns but never their ports, so these pin down how the
/// two are paired and what the page refuses to make up.
/// </summary>
public class MfdLoadoutTests
{
    private static Engine Core()
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        return engine;
    }

    // The Hornet F7C Mk II's stock fit as the model gives it (read from the
    // install on 2026-12-18): two S4 gatlings on wing gimbals and two quad
    // racks of S1 Marksman missiles.
    private const string Hornet = """
        [{ kind: 'gun', port: 'hardpoint_class_2', cls: 'APAR_BallisticGatling_S4', name: 'Revenant Gatling', x: .19, y: .49 },
         { kind: 'gun', port: 'hardpoint_class_2', cls: 'APAR_BallisticGatling_S4', name: 'Revenant Gatling', x: .82, y: .49 },
         { kind: 'rack', port: 'hardpoint_missile_rack_left', cls: 'MRCK_S03_BEHR_Quad_S01', x: .49, y: .47,
           missiles: [1,2,3,4].map(() => ({ cls: 'MISL_S01_IR_BEHR_Marksman', name: 'Marksman I Missile' })) },
         { kind: 'rack', port: 'hardpoint_missile_rack_right', cls: 'MRCK_S03_BEHR_Quad_S01', x: .51, y: .47,
           missiles: [1,2,3,4].map(() => ({ cls: 'MISL_S01_IR_BEHR_Marksman', name: 'Marksman I Missile' })) }]
        """;

    private static string Gun(string cls, string state, bool group = false, int size = 4) =>
        $"{{ cls: '{cls}', name: 'GUN', size: {size}, state: '{state}', group: {(group ? "true" : "false")} }}";

    [Fact]
    public void Guns_of_the_models_class_take_its_ports_and_share_one_state_when_alike()
    {
        var e = Core();
        e.Execute($"var p = QwMfd.loadoutPlan([{Gun("APAR_BallisticGatling_S4", "ready", true)}, {Gun("APAR_BallisticGatling_S4", "ready", true)}], {Hornet});");

        Assert.Equal("ready+,ready+", e.Evaluate("p.guns.map(g => g.state + (g.group ? '+' : '')).join(',')").AsString());
        Assert.Equal(0, e.Evaluate("p.unplaced.length").AsNumber());
    }

    [Fact]
    public void Differing_guns_of_one_class_show_the_count_not_a_guessed_position()
    {
        var e = Core();
        e.Execute($"var p = QwMfd.loadoutPlan([{Gun("APAR_BallisticGatling_S4", "ready")}, {Gun("APAR_BallisticGatling_S4", "off")}], {Hornet});");

        Assert.Equal("mixed 1/2,mixed 1/2", e.Evaluate("p.guns.map(g => g.state + ' ' + g.count).join(',')").AsString());
    }

    [Fact]
    public void A_gun_swapped_for_one_of_the_same_size_is_placed_and_says_so()
    {
        var e = Core();
        e.Execute($"var p = QwMfd.loadoutPlan([{Gun("KLWE_LaserRepeater_S4", "ready")}, {Gun("KLWE_LaserRepeater_S4", "ready")}], {Hornet});");

        Assert.Equal("true,true", e.Evaluate("p.guns.map(g => g.swapped).join(',')").AsString());
        Assert.Equal("ready,ready", e.Evaluate("p.guns.map(g => g.state).join(',')").AsString());
    }

    [Fact]
    public void A_gun_with_no_port_of_its_class_or_size_is_listed_not_placed()
    {
        var e = Core();
        e.Execute($"var p = QwMfd.loadoutPlan([{Gun("BEHR_LaserCannon_S2", "ready", size: 2)}], {Hornet});");

        Assert.Equal(1, e.Evaluate("p.unplaced.length").AsNumber());
        // The model's own guns the stream did not list are drawn, but dim.
        Assert.Equal("unlisted,unlisted", e.Evaluate("p.guns.map(g => g.state).join(',')").AsString());
    }

    [Fact]
    public void Racks_carry_the_fitted_missiles_and_their_size_not_the_racks()
    {
        var e = Core();
        e.Execute($"var p = QwMfd.loadoutPlan([], {Hornet});");

        Assert.Equal("4 Marksman I Missile S1,4 Marksman I Missile S1",
            e.Evaluate("p.racks.map(r => r.missiles.map(m => m.count + ' ' + m.name).join('+') + ' S' + r.size).join(',')").AsString());
        Assert.Equal(8, e.Evaluate("p.missiles").AsNumber());
    }

    [Theory]
    [InlineData("Revenant Gatling", "REVENANT")]
    [InlineData("M4A Cannon", "M4A")]
    [InlineData("Marksman I Missile", "MARKSMAN I")]
    [InlineData("CF-337 Panther Repeater", "CF-337 PANTH…")]
    [InlineData("Attrition-3 Repeater", "ATTRITION-3")]
    public void Stations_are_named_short_as_the_jets_are(string name, string word)
    {
        Assert.Equal(word, Core().Evaluate($"QwMfd.stationWord({System.Text.Json.JsonSerializer.Serialize(name)})").AsString());
    }

    [Fact]
    public void One_button_steps_weapons_guns_and_missiles_round()
    {
        var e = Core();
        Assert.Equal("loadout", e.Evaluate("QwMfd.contextualRight('weapons')[4]").AsString());
        Assert.Equal("missiles", e.Evaluate("QwMfd.contextualRight('loadout')[4]").AsString());
        Assert.Equal("weapons", e.Evaluate("QwMfd.contextualRight('missiles')[4]").AsString());
        // Both keep WEAPONS' own switches down the left.
        Assert.True(e.Evaluate("JSON.stringify(QwMfd.contextualSide('loadout')) === JSON.stringify(QwMfd.contextualSide('weapons'))").AsBoolean());
        Assert.True(e.Evaluate("JSON.stringify(QwMfd.contextualSide('missiles')) === JSON.stringify(QwMfd.contextualSide('weapons'))").AsBoolean());
    }

    [Fact]
    public void The_two_stores_pages_share_one_model_and_differ_in_what_they_show()
    {
        var e = Core();
        const string t = "{ enabled: true, link: 'streaming', values: { 'vehicle.state.class_name': 'ANVL_Hornet_F7C_Mk2' } }";
        Assert.Equal("guns", e.Evaluate($"QwMfd.instrument('loadout', {t}).show").AsString());
        Assert.Equal("missiles", e.Evaluate($"QwMfd.instrument('missiles', {t}).show").AsString());
        Assert.Equal("loadout", e.Evaluate($"QwMfd.instrument('missiles', {t}).kind").AsString());
    }

    [Fact]
    public void Each_missile_is_placed_where_it_hangs()
    {
        var e = Core();
        e.Execute("var p = QwMfd.loadoutPlan([], [{ kind: 'rack', cls: 'MRCK_S03_BEHR_Quad_S01', x: .5, y: .5, missiles: [{ cls: 'MISL_S01_IR_BEHR_Marksman', name: 'Marksman I Missile', x: .45, y: .5 }, { cls: 'MISL_S01_IR_BEHR_Marksman', name: 'Marksman I Missile', x: .55, y: .5 }] }]);");
        Assert.Equal("0.45,0.55", e.Evaluate("p.racks[0].at.map(m => m.x).join(',')").AsString());
    }

    [Fact]
    public void Without_a_model_the_page_says_so_and_points_to_weapons()
    {
        var panel = new Panel();
        panel.Do("""
            extra = { ...extra, telemetry: { enabled: true, link: 'streaming', lit: {}, figures: {}, values: {
              'vehicle.state.class_name': 'ANVL_Hornet_F7C_Mk2', 'vehicle.state.power.weapons': true,
              'weapons.weapons[0].name': 'APAR_BallisticGatling_S4_9000000010', 'weapons.weapons[0].ready_to_fire': true } } };
            navigate('loadout'); render();
            """);

        Assert.Contains("No model of this ship", (string)panel.Eval("byId('instrument').textContent")!);
        Assert.Contains("WEAPONS lists the same guns", (string)panel.Eval("byId('instrument').textContent")!);
    }
}
