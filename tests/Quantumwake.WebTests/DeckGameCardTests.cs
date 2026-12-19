namespace Quantumwake.WebTests;

/// <summary>The Stream Deck page's Pressed by the game card (1.4.3).</summary>
public sealed class DeckGameCardTests
{
    [Fact]
    public void Ready_it_counts_the_deck_and_offers_the_duplicate_keys()
    {
        var page = new Page();

        var lines = page.Text("""
            deckGameLines({ ready: true, keys: [{ id: 'a/b', label: 'Doors', key: 'RCtrl + Numpad 0' }], back: [] },
              deckGameCounts([{ game: true }, { game: true }, { game: false }])).join(' | ')
            """);

        Assert.Contains("runs 2 of the 3 commands on your deck itself", lines);
        Assert.Contains("1 still press a key", lines);
        Assert.Contains("1 key the app gave is a second way", lines);
    }

    [Fact]
    public void Not_ready_it_says_only_what_is_missing()
    {
        var page = new Page();

        Assert.Equal("Start the game.", page.Text("deckGameLines({ ready: false, why: 'Start the game.', keys: [{}] }, { game: 0, key: 1, total: 1 }).join(' | ')"));
    }

    [Fact]
    public void A_change_waiting_for_the_game_is_not_offered_again()
    {
        var page = new Page();

        page.Do("""
            deckGame = { ready: true, keys: [{ id: 'a/b', label: 'Doors', key: 'RCtrl + Numpad 0' }], back: [{ id: 'c/d', label: 'Gear', key: 'RCtrl + Numpad 9' }],
              pending: { to: 'game', command: 'pp_rebindkeys layout_quantumwake-game-runs_exported.xml' } };
            renderDeckGame();
            """);

        Assert.Contains("pp_rebindkeys layout_quantumwake-game-runs_exported.xml", page.NodeText("#deck-game-state"));
        Assert.Equal("true", page.Text("String($('#deck-game-go').hidden)"));
        Assert.Equal("true", page.Text("String($('#deck-game-back').hidden)"));

        page.Do("deckGame = { ...deckGame, pending: null }; renderDeckGame();");
        Assert.Equal("false", page.Text("String($('#deck-game-go').hidden)"));
        Assert.Contains("Doors · RCtrl + Numpad 0", page.NodeText("#deck-game-list"));
        Assert.Contains("Gear · RCtrl + Numpad 9, taken off", page.NodeText("#deck-game-list"));
        Assert.Equal("Take this key off", page.NodeText("#deck-game-go"));
    }
}
