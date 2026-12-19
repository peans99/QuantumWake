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

    /// <summary>
    /// 1.3.59: the answer also lands on the legend that was pressed, where the
    /// pilot is looking - GAME when it ran, the game's reason in a word when
    /// it said no - and nothing at all when the press went by key.
    /// </summary>
    [Theory]
    [InlineData("{ sent: true, route: 'game', key: 'the game' }", "answer-ok", "GAME")]
    [InlineData("{ sent: false, route: 'game', why: 'Not available where you are now.', word: 'not here' }", "answer-no", "NOT HERE")]
    [InlineData("{ sent: false, route: 'game', why: 'Older app' }", "answer-no", "REFUSED")]
    public void The_game_s_answer_lands_on_the_pressed_legend(string answer, string kind, string word)
    {
        var panel = Fly();
        panel.Do($"__fetch.routes['/api/game/press'] = {answer};");

        panel.Press(6);

        Assert.True((bool)panel.Eval($"face[6].button.classList.contains('{kind}')")!);
        Assert.Equal(word, panel.Eval("face[6].button.dataset.answer")?.ToString());
    }

    [Fact]
    public void A_press_that_went_by_key_leaves_no_answer_on_the_legend()
    {
        var panel = Fly();
        panel.Do("__fetch.routes['/api/game/press'] = { sent: true, key: 'N' };");

        panel.Press(6);

        Assert.False((bool)panel.Eval("face[6].button.classList.contains('answer-ok') || face[6].button.classList.contains('answer-no')")!);
    }
}
