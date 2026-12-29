using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// Fewer page changes (1.2.123). "We keep changing the HUD screen, so I'm
/// pondering if we should switch as much as we do" (Nicolas, 2026-12-04).
/// Only the fight turns the page out of the box; landing, mining and on foot
/// light the button that leads there. A reason has to last before it moves
/// the page, the frame settles after giving the page back, and a pilot who
/// presses away keeps their page while that reason lasts.
/// </summary>
public class MfdFollowCalmTests
{
    private static Engine Engine(string switches = "undefined")
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        engine.Execute($$"""
            var t0 = 1000000;
            var memory = QwMfd.followIdle();
            var cue = null;
            var step = (want, screen, now, lastPress, locked) => {
              const r = QwMfd.followStep(memory, { want, screen, now, lastPress: lastPress ?? t0 - 60000,
                locked: locked ?? want === 'target', previous: null, home: 'task', switches: {{switches}} });
              memory = r.memory;
              cue = r.cue;
              return r.go;
            };
            """);
        return engine;
    }

    private static string? Eval(Engine e, string script) => e.Evaluate(script) is var v && v.IsNull() || v.IsUndefined() ? null : v.AsString();

    [Fact]
    public void Out_of_the_box_only_the_fight_turns_the_page()
    {
        var e = Engine();

        // And quantum travel since 1.4.65, which turns the other frame.
        Assert.Equal("fight,quantum", Eval(e, "QwMfd.followSwitches(null).join()"));
        // Landing: the button lights, the page stays.
        Assert.Null(Eval(e, "step('fly', 'nav', t0)"));
        Assert.Null(Eval(e, "step('fly', 'nav', t0 + 60000)"));
        Assert.Equal("fly", Eval(e, "cue"));
        // On foot, the same.
        Assert.Null(Eval(e, "step('body', 'nav', t0 + 70000)"));
        Assert.Null(Eval(e, "step('body', 'nav', t0 + 200000)"));
        // On foot lights FLIGHT, which shows BODY out of the seat (1.2.124).
        Assert.Equal("fly", Eval(e, "cue"));
        // A fight still turns it, at once.
        Assert.Equal("target", Eval(e, "step('target', 'nav', t0 + 201000)"));
        Assert.Null(Eval(e, "cue"));
    }

    [Fact]
    public void A_ticked_reason_has_to_last_before_it_moves_the_page()
    {
        var e = Engine("['fight', 'landing']");

        Assert.Null(Eval(e, "step('fly', 'nav', t0)"));
        Assert.Null(Eval(e, "step('fly', 'nav', t0 + 2000)"));
        // A dip under 300 m that is over in a moment never moved anything.
        Assert.Null(Eval(e, "step(null, 'nav', t0 + 2500)"));
        Assert.Null(Eval(e, "step('fly', 'nav', t0 + 3000)"));
        Assert.Null(Eval(e, "step('fly', 'nav', t0 + 5000)"));
        Assert.Equal("fly", Eval(e, "step('fly', 'nav', t0 + 6000)"));
        // A ticked reason on its way is not cued: the page is coming.
        Assert.Null(Eval(e, "step('fly', 'nav', t0) ?? cue"));
    }

    [Fact]
    public void After_giving_the_page_back_only_a_fight_takes_it_again_for_a_while()
    {
        var e = Engine("['fight', 'landing', 'foot']");

        Eval(e, "step('fly', 'nav', t0)");
        Assert.Equal("fly", Eval(e, "step('fly', 'nav', t0 + 3000)"));
        Eval(e, "step(null, 'fly', t0 + 10000)");
        Assert.Equal("nav", Eval(e, "step(null, 'fly', t0 + 30000)"));
        // Out of the seat at once: five seconds is enough to arm, but the
        // frame has only just handed the page back.
        Eval(e, "step('body', 'nav', t0 + 31000)");
        Assert.Null(Eval(e, "step('body', 'nav', t0 + 40000)"));
        Assert.Equal("fly", Eval(e, "step('body', 'nav', t0 + 45000)"));
        // The fight does not wait.
        e.Execute("memory = QwMfd.followIdle();");
        Eval(e, "step('fly', 'nav', t0)");
        Eval(e, "step('fly', 'nav', t0 + 3000)");
        Eval(e, "step(null, 'fly', t0 + 4000)");
        Assert.Equal("nav", Eval(e, "step(null, 'fly', t0 + 24000)"));
        Assert.Equal("target", Eval(e, "step('target', 'nav', t0 + 25000)"));
    }

    [Fact]
    public void Pressing_away_from_a_fight_keeps_your_page_for_the_rest_of_it()
    {
        var e = Engine();

        Assert.Equal("target", Eval(e, "step('target', 'nav', t0)"));
        // The pilot goes to the map mid-fight.
        Assert.Null(Eval(e, "step('target', 'map', t0 + 2000, t0 + 1500)"));
        Assert.Null(Eval(e, "step('target', 'map', t0 + 30000)"));
        // The lock drops in a turn and comes back: the same fight.
        Assert.Null(Eval(e, "step(null, 'map', t0 + 31000)"));
        Assert.Null(Eval(e, "step('target', 'map', t0 + 34000)"));
        // Over for longer than its grace: the next one is a new fight.
        Assert.Null(Eval(e, "step(null, 'map', t0 + 40000)"));
        Assert.Null(Eval(e, "step(null, 'map', t0 + 47000)"));
        Assert.Equal("target", Eval(e, "step('target', 'map', t0 + 48000)"));
    }

    [Fact]
    public void The_cue_lights_the_page_or_the_nearest_way_to_it()
    {
        var e = Engine();

        Assert.Equal("fly", Eval(e, "QwMfd.cueCommand('fly', ['target', 'fly', 'home'])"));
        Assert.Equal("combat", Eval(e, "QwMfd.cueCommand('fly', ['nav', 'combat', 'home'])"));
        Assert.Equal("home", Eval(e, "QwMfd.cueCommand('fly', ['nav', 'map', 'home'])"));
        // A page that is no longer on the frame lights nothing rather than looping.
        Assert.Null(Eval(e, "QwMfd.cueCommand('body', ['home'])"));
        Assert.Null(Eval(e, "QwMfd.cueCommand(null, ['home'])"));
        // It blinks for a few seconds, then stays lit without blinking.
        Assert.True(e.Evaluate("QwMfd.cueBlinks({ wantSince: t0 }, t0 + 2000)").AsBoolean());
        Assert.False(e.Evaluate("QwMfd.cueBlinks({ wantSince: t0 }, t0 + 9000)").AsBoolean());
    }

    [Fact]
    public void The_frame_lights_the_body_button_on_foot_instead_of_turning_to_it()
    {
        var panel = new Panel();
        panel.Do("""
            follow = panelId;
            navigate('target');
            lastPress = Date.now() - 60000;
            followTheAction(Date.now(), { screenHealth: 'off', live: null,
              telemetry: { enabled: true, link: 'streaming', values: { 'actor.state.locomotion': 'ON_FOOT' } } });
            """);

        Assert.Equal("target", panel.Eval("screen"));
        Assert.Equal("BODY", panel.Text("osbs.filter(n => face[n].button.classList.contains('cue')).map(n => face[n].text.textContent).join()"));
        Assert.True((bool)panel.Eval("osbs.some(n => face[n].button.classList.contains('cue-blink'))")!);

        // Ticked in setup, it turns the page instead, once the walk has lasted.
        panel.Do("""
            hostMessage({ type: 'display', buttons: null, followSwitch: ['fight', 'foot'] });
            const feeds = { screenHealth: 'off', live: null,
              telemetry: { enabled: true, link: 'streaming', values: { 'actor.state.locomotion': 'ON_FOOT' } } };
            followTheAction(Date.now() + 6000, feeds);
            """);
        Assert.Equal("fly", panel.Eval("screen"));
    }

    [Fact]
    public void Setup_offers_a_tick_per_reason_with_the_fight_alone_ticked()
    {
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-setup.html"));
        foreach (var reason in new[] { "fight", "landing", "mining", "foot", "quantum" })
            Assert.Contains($"""<input type="checkbox" value="{reason}">""", html);
        var js = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-setup.js"));
        Assert.Contains("followSwitch: ['fight', 'quantum']", js);
    }
}
