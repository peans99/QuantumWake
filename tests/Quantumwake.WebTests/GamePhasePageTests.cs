namespace Quantumwake.WebTests;

/// <summary>
/// The game's own state on the Now page (1.4.6): a menu or a loading screen is
/// said rather than sat through on the last place, and without the game block
/// the page reads exactly as before.
/// </summary>
public sealed class GamePhasePageTests
{
    private const string Here = "connected:true, inGame:true, "
        + "where:{source:'log',place:'Lorville',system:'Stanton',chain:['Stanton','Hurston','Lorville'],within:['Hurston','Stanton'],confidence:'High'}, ship:'Drake Clipper', situation:'foot', seat:{where:'on-foot',attention:[]}";

    private static string Model(Page page, string game, string expression, string gameState = "playing")
    {
        // In the menu or loading the server sends no place (NowWhere).
        page.Do($"globalThis.__m = nowConsoleModel({{ {Here}{(game.Length > 0 ? ", game: " + game : "")}, gameState: '{gameState}'{(gameState == "playing" ? "" : ", where: null")} }});");
        return page.Text(expression);
    }

    [Fact]
    public void Without_the_game_block_nothing_changes()
    {
        var page = new Page();

        Assert.Equal("Stanton|Hurston|Lorville", Model(page, "", "__m.where.join('|')"));
        Assert.Equal("On foot", page.Text("__m.seat"));
        Assert.Equal("", page.Text("__m.states.map((c) => c.text).join('|')"));
    }

    [Fact]
    public void The_main_menu_and_a_loading_screen_are_said()
    {
        var page = new Page();

        Assert.Equal("Main menu", Model(page, "{ state: 'FRONT_END' }", "__m.where.join('|')", "menu"));
        Assert.Equal("in the main menu", page.Text("__m.seat"));
        Assert.Equal("MAIN MENU", page.Text("__m.states.map((c) => c.text).join('|')"));
        // The log's confidence belongs to the log's place, not to the menu.
        Assert.Equal("from the game", page.Text("__m.confidence"));

        Assert.Equal("Loading", Model(page, "{ state: 'LOADING', mode: 'SC_Default' }", "__m.where.join('|')", "loading"));
        Assert.Equal("loading", page.Text("__m.seat"));
        Assert.Equal("LOADING", page.Text("__m.states.map((c) => c.text).join('|')"));
    }

    [Fact]
    public void The_pause_menu_and_arena_commander_are_chips_on_the_place()
    {
        var page = new Page();

        Assert.Equal("Stanton|Hurston|Lorville", Model(page, "{ state: 'IN_GAME', mode: 'SC_Default', menuOpen: true }", "__m.where.join('|')"));
        Assert.Equal("MENU OPEN", page.Text("__m.states.map((c) => c.text).join('|')"));
        Assert.Equal("On foot", page.Text("__m.seat"));

        Model(page, "{ state: 'IN_GAME', mode: 'EA_VanduulSwarm' }", "1");
        Assert.Equal("ARENA · VANDUUL SWARM", page.Text("__m.states.map((c) => c.text).join('|')"));
        Assert.Equal("On foot", page.Text("__m.seat"));
        Assert.Equal("Arena: Vanduul Swarm", page.Text("gamePhaseWords({ gameState: 'playing', game: { state: 'IN_GAME', mode: 'EA_VanduulSwarm' } }).doing"));
    }

    [Fact]
    public void A_closed_game_is_closed_whatever_its_last_frame_said()
    {
        var page = new Page();

        Assert.Equal("null", page.Text("String(gamePhaseWords({ gameState: 'closed', game: { state: 'FRONT_END' } }))"));
    }

    [Fact]
    public void The_logbook_names_the_universe_and_the_menu()
    {
        var page = new Page();

        Assert.Equal("Game", page.Text("logbookLine({ at: '2026-12-19T20:00:00Z', topic: 'game', value: 'in game · SC_Default · menu open' }).topic"));
        Assert.Equal("in game · universe · menu open", page.Text("logbookLine({ at: '2026-12-19T20:00:00Z', topic: 'game', value: 'in game · SC_Default · menu open' }).value"));
    }
}
