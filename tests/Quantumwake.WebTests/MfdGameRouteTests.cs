namespace Quantumwake.WebTests;

/// <summary>
/// S2 (1.3.54): an MFD button the game runs through its own action call says
/// so, says the game's no when it refuses, and is not dimmed for having no key.
/// </summary>
public class MfdGameRouteTests
{
    private const string GSafe = "spaceship_movement/v_ifcs_toggle_gforce_safety";

    private static Panel Fly()
    {
        var panel = new Panel();
        panel.Do("navigate('fly');");
        return panel;
    }

    [Fact]
    public void A_press_the_game_ran_says_so_rather_than_naming_a_key()
    {
        var panel = Fly();
        panel.Do("__fetch.routes['/api/game/press'] = { sent: true, route: 'game', key: 'the game' };");

        panel.Press(6);

        Assert.Contains("GEAR: done in the game", panel.Strip);
    }

    [Fact]
    public void A_press_the_game_refused_says_why_and_is_not_called_keyless()
    {
        var panel = Fly();
        panel.Do("__fetch.routes['/api/game/press'] = { sent: false, route: 'game', why: 'Not available where you are now.' };");

        panel.Press(6);

        Assert.Contains("GEAR: the game said no. Not available where you are now.", panel.Strip);
        Assert.DoesNotContain("has no key", panel.Strip);
    }

    [Fact]
    public void An_action_the_game_runs_is_not_dimmed_for_having_no_key()
    {
        var panel = Fly();
        panel.Do($"noKey = new Set(['{GSafe}']); drawLabels();");
        panel.Do("__fetch.routes['/api/game/actions?ids=' + encodeURIComponent(QwMfd.pageGameActions().join(','))] = "
            + $"[{{ id: '{GSafe}', canPress: false, game: true }}];");

        panel.Do("refreshGameKeys();");

        Assert.False((bool)panel.Eval("noKey.has('" + GSafe + "')")!);
        Assert.False((bool)panel.Eval("face[20].button.classList.contains('no-key')")!);
    }
}
