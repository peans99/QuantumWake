namespace Quantumwake.WebTests;

/// <summary>The Now page following what the pilot is doing (1.4.4).</summary>
public sealed class NowFollowTests
{
    [Fact]
    public void The_situations_cards_lead_and_the_rest_keep_the_pilots_order()
    {
        var page = new Page();

        Assert.Equal("fracture|instruments|trade|briefing|feed|job",
            page.Text("nowFollowedOrder(['briefing', 'instruments', 'feed', 'trade', 'fracture', 'job'], 'mining').join('|')"));
        Assert.Equal("briefing|job|instruments",
            page.Text("nowFollowedOrder(['instruments', 'briefing', 'job'], 'foot').join('|')"));
        // No situation, or following off: the pilot's order untouched.
        Assert.Equal("instruments|briefing", page.Text("nowFollowedOrder(['instruments', 'briefing'], null).join('|')"));
        Assert.Equal("instruments|briefing|job", page.Text("nowFollowedOrder(['instruments', 'briefing', 'job'], 'foot', false).join('|')"));
    }

    [Fact]
    public void Instruments_follow_the_fight_until_the_pilot_picks_a_page()
    {
        var page = new Page();

        Assert.Equal("weapons", page.Text("instrumentsPageFor('power', 'combat', null)"));
        Assert.Equal("fly", page.Text("instrumentsPageFor('power', 'flight', null)"));
        Assert.Equal("power", page.Text("instrumentsPageFor('power', 'combat', 'combat')"));
        Assert.Equal("power", page.Text("instrumentsPageFor('power', 'mining', null)"));
        Assert.Equal("power", page.Text("instrumentsPageFor('power', 'combat', null, false)"));
    }

    [Fact]
    public void The_console_takes_the_games_own_word_for_place_law_and_contract()
    {
        var page = new Page();

        page.Do("""
            globalThis.__m = nowConsoleModel({ inGame: true, gameState: 'playing', location: 'Somewhere', confidence: 'Low', situation: 'foot',
              where: { source: 'game', place: 'Riker Memorial', system: 'Stanton', chain: ['Stanton', 'ArcCorp', 'Area18', 'Riker Memorial'], within: ['Area18', 'ArcCorp'] },
              gameSays: { law: 'ArcCorp', armistice: true, crimeStat: 1,
                contract: { title: 'Deliver supplies', giver: 'Covalex', objective: 'Pick up the crates', done: 1, total: 3, endsAt: '2026-12-19T21:30:00Z' } } },
              null, null, Date.parse('2026-12-19T20:05:00Z'));
            """);

        Assert.Equal("ArcCorp|Area18|Riker Memorial", page.Text("__m.where.join('|')"));
        Assert.Equal("from the game", page.Text("__m.confidence"));
        Assert.Equal("On foot", page.Text("__m.seat"));
        Assert.Equal("ARMISTICE|CRIME STAT 1", page.Text("__m.states.map((c) => c.text).join('|')"));
        // The law sits on the headline's place line and the contract has its
        // own strip since 1.4.11; the model still carries both, word for word.
        Assert.Equal("ArcCorp", page.Text("__m.law"));
        Assert.Equal("true", page.Text("String(__m.armistice)"));
        page.Do("globalThis.__c = nowContractModel({ gameSays: { contract: { title: 'Deliver supplies', giver: 'Covalex', objective: 'Pick up the crates', done: 1, total: 3, endsAt: '2026-12-19T21:30:00Z' } } }, Date.parse('2026-12-19T20:05:00Z'));");
        Assert.Equal("Deliver supplies · Covalex · Pick up the crates · 1/3 · 1 h 25 min",
            page.Text("[__c.title, __c.giver, __c.objective, __c.done + '/' + __c.total, __c.left].join(' · ')"));
    }
}
