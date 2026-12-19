using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// WEAPONS (1.3.14): every gun the telemetry lists, by the game's name for it,
/// ready or not, and in the current weapon group or not, with the settings the
/// game reports beside them. Nothing the stream does not send.
/// </summary>
public class MfdWeaponsTests
{
    private const string Stagger = "spaceship_weapons/v_weapon_staggered_fire_toggle";
    private const string GroupNext = "spaceship_weapons/v_weapon_preset_next";
    private const string WeaponPower = "spaceship_power/v_power_toggle_weapons";

    private static Engine Core()
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        return engine;
    }

    // The Clipper's guns as the stream sent them on 2026-12-03, one held back
    // and one left out of the group so each state shows.
    private const string Clipper = """
        { enabled: true, link: 'streaming', lit: {}, figures: {}, values: {
          'vehicle.state.class_name': 'DRAK_Clipper', 'vehicle.state.power.weapons': true,
          'weapons.settings.gimbals_locked': true,
          'weapons.weapons[0].name': 'GATS_BallisticGatling_S3_967422019700', 'weapons.weapons[0].is_powered': true,
          'weapons.weapons[0].ready_to_fire': true, 'weapons.weapons[0].contained_in_preset': true,
          'weapons.weapons[1].name': 'AMRS_LaserCannon_S3_967422019711', 'weapons.weapons[1].is_powered': true,
          'weapons.weapons[1].contained_in_preset': true,
          'weapons.weapons[2].name': 'AMRS_LaserCannon_S3_967422019664',
          'weapons.countermeasures[0].type': 'DECOY', 'weapons.countermeasures[0].amount': 48,
          'weapons.countermeasures[1].type': 'NOISE', 'weapons.countermeasures[1].amount': 2 } }
        """;

    [Fact]
    public void Each_gun_says_whether_it_is_ready_and_in_the_group()
    {
        var e = Core();
        e.Execute($"var m = QwMfd.instrument('weapons', {Clipper}, {{ 'GATS_BallisticGatling_S3_967422019700': {{ name: 'Mantis GT-220 Gatling', size: 3 }} }});");

        Assert.Equal("weapons", e.Evaluate("m.kind").AsString());
        Assert.Equal("MANTIS GT-220 GATLING|3|ready|true", e.Evaluate("[m.guns[0].name, m.guns[0].size, m.guns[0].state, m.guns[0].group].join('|')").AsString());
        // Powered but not ready, then a gun whose flags the stream left out: off.
        Assert.Equal("held|true", e.Evaluate("[m.guns[1].state, m.guns[1].group].join('|')").AsString());
        Assert.Equal("off|false", e.Evaluate("[m.guns[2].state, m.guns[2].group].join('|')").AsString());
        Assert.Equal("1|true|true|false", e.Evaluate("[m.ready, m.powered, m.gimbalsLocked, m.stagger].join('|')").AsString());
        Assert.Equal("DECOY 48|NOISE 2 warn", e.Evaluate("m.counts.map(c => c.label + ' ' + c.value + (c.warn ? ' warn' : '')).join('|')").AsString());
        // No group name sent, none shown.
        Assert.True(e.Evaluate("m.group === null").AsBoolean());
    }

    [Fact]
    public void A_gun_the_server_has_not_named_reads_its_class_as_words()
    {
        var e = Core();
        Assert.Equal("LASER CANNON", e.Evaluate("QwMfd.weaponLabel(QwMfd.weaponClass('AMRS_LaserCannon_S3_967422019711'))").AsString());
        Assert.Equal("AMRS_LaserCannon_S3", e.Evaluate("QwMfd.weaponClass('AMRS_LaserCannon_S3_967422019711')").AsString());
        // A short number on the end is the class's own.
        Assert.Equal("Turret_Mount_01", e.Evaluate("QwMfd.weaponClass('Turret_Mount_01')").AsString());

        e.Execute($"var m = QwMfd.instrument('weapons', {Clipper});");
        Assert.Equal("LASER CANNON|3", e.Evaluate("[m.guns[1].name, m.guns[1].size].join('|')").AsString());
        Assert.Equal("GATS_BallisticGatling_S3_967422019700,AMRS_LaserCannon_S3_967422019711,AMRS_LaserCannon_S3_967422019664",
            e.Evaluate($"QwMfd.weaponNamesWanted({Clipper}).join(',')").AsString());
    }

    [Fact]
    public void The_group_name_shows_when_the_game_sends_one()
    {
        var e = Core();
        e.Execute("""
            var m = QwMfd.instrument('weapons', { enabled: true, link: 'streaming', values: {
              'vehicle.state.class_name': 'DRAK_Clipper', 'weapons.preset_name': ' Guns ', 'weapons.settings.staggered_fire': true } });
            """);
        Assert.Equal("Guns|true|0", e.Evaluate("[m.group, m.stagger, m.guns.length].join('|')").AsString());
    }

    [Fact]
    public void Without_a_ship_the_page_says_why()
    {
        var e = Core();
        Assert.Equal("Not in a ship.", e.Evaluate("QwMfd.instrument('weapons', { enabled: true, link: 'streaming', values: {} }).message").AsString());
        Assert.Contains("Turn on game telemetry", e.Evaluate("QwMfd.instrument('weapons', { enabled: false }).message").AsString());
    }

    [Fact]
    public void It_is_on_the_Live_menu_and_on_Power_and_its_buttons_are_weapon_switches()
    {
        var e = Core();
        // Under Live's Stores since 1.3.64, first of the three; POWER links to it too.
        Assert.Equal("weapons,loadout,missiles", e.Evaluate("QwMfd.menuItems('stores').join(',')").AsString());
        Assert.Equal("home/combat/stores/weapons", e.Evaluate("QwMfd.trail('weapons').join('/')").AsString());
        Assert.Equal("weapons", e.Evaluate("QwMfd.resolveCommand('side-4', 'power')").AsString());
        Assert.Equal("game:" + WeaponPower, e.Evaluate("QwMfd.resolveCommand('right-1', 'weapons')").AsString());
        Assert.Equal("game:" + GroupNext, e.Evaluate("QwMfd.resolveCommand('right-2', 'weapons')").AsString());
        Assert.Equal("game:" + Stagger, e.Evaluate("QwMfd.resolveCommand('right-4', 'weapons')").AsString());
        // The fifth goes to LOADOUT (1.3.60); "details" had nothing to show on this page.
        Assert.Equal("loadout", e.Evaluate("QwMfd.resolveCommand('right-5', 'weapons')").AsString());
        Assert.Contains(Stagger, e.Evaluate("QwMfd.pageGameActions().join(',')").AsString());
        // The page's title and place in the stable list.
        Assert.Equal("Weapons", e.Evaluate("QwMfd.title('weapons')").AsString());
        Assert.Equal(25, e.Evaluate("QwMfd.pageIds.indexOf('weapons')").AsNumber());
    }

    [Fact]
    public void The_page_draws_each_gun_by_the_name_the_server_gives()
    {
        var panel = new Panel();
        panel.Do("""
            __fetch.routes['/api/mfd/weapons?cls=GATS_BallisticGatling_S3_967422019700%2CAMRS_LaserCannon_S3_967422019711%2CAMRS_LaserCannon_S3_967422019664'] = {
              'GATS_BallisticGatling_S3_967422019700': { name: 'Mantis GT-220 Gatling', size: 3, type: 'WeaponGun' },
              'AMRS_LaserCannon_S3_967422019711': { name: 'Omnisky IX Cannon', size: 3, type: 'WeaponGun' },
              'AMRS_LaserCannon_S3_967422019664': { name: 'Omnisky IX Cannon', size: 3, type: 'WeaponGun' } };
            navigate('weapons');
            """);
        panel.Do($"extra = {{ ...extra, telemetry: {Clipper} }}; render();");
        // The names arrive after the first draw; the next frame uses them.
        panel.Do("render();");

        var text = panel.Text("byId('instrument').textContent");
        Assert.Contains("MANTIS GT-220 GATLING", text);
        Assert.Contains("OMNISKY IX CANNON", text);
        Assert.Contains("1/3 READY", text);
        Assert.Contains("NOT READY", text);
        Assert.Contains("GIMBAL LOCKED", text);
        Assert.Contains("DECOY 48", text);
        Assert.Equal("weapons", panel.Text("byId('instrument').className"));
        // Asked once for the loadout, not once a frame.
        panel.Do("render(); render();");
        Assert.Equal(1.0, panel.Eval("__fetch.calls.filter(c => c.url.startsWith('/api/mfd/weapons')).length"));
    }

    [Fact]
    public void A_gun_left_unnamed_is_asked_about_again_later_not_every_frame()
    {
        // The server answers nothing while it is still reading the catalogue.
        var panel = new Panel();
        panel.Do("__fetch.routes['/api/mfd/weapons?cls=AMRS_LaserCannon_S3_1'] = {}; navigate('weapons');");
        panel.Do("""
            extra = { ...extra, telemetry: { enabled: true, link: 'streaming', lit: {}, figures: {}, values: {
              'vehicle.state.class_name': 'DRAK_Clipper', 'weapons.weapons[0].name': 'AMRS_LaserCannon_S3_1' } } };
            render(); render();
            """);
        Assert.Contains("LASER CANNON", panel.Text("byId('instrument').textContent"));
        Assert.Equal(1.0, panel.Eval("__fetch.calls.filter(c => c.url.startsWith('/api/mfd/weapons')).length"));

        panel.Do("__fetch.routes['/api/mfd/weapons?cls=AMRS_LaserCannon_S3_1'] = { 'AMRS_LaserCannon_S3_1': { name: 'Omnisky IX Cannon', size: 3 } };"
            + "weaponNamesAt -= WEAPON_NAMES_RETRY; render(); render();");
        Assert.Contains("OMNISKY IX CANNON", panel.Text("byId('instrument').textContent"));
        Assert.Equal(2.0, panel.Eval("__fetch.calls.filter(c => c.url.startsWith('/api/mfd/weapons')).length"));
    }
}
