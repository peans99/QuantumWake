namespace Quantumwake.WebTests;

/// <summary>
/// Tonight so far read as a story (1.4.47): the same legs told as
/// paragraphs, chosen with a switch on the card. Against the same real
/// evening as <see cref="TonightStoryTests"/>; what the prose says has to be
/// what the legs say, because it is written from them.
/// </summary>
public sealed class TonightProseTests
{
    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    private static Page Evening(bool live = false)
    {
        var page = new Page();
        page.Do($$"""
            var __book = {{Fixture("tonight-2026-12-19-logbook.json")}};
            var __feed = {{Fixture("tonight-2026-12-19-evening.json")}};
            var __clock = function (t) { return new Date(t - 5 * 3600000).toISOString().slice(11, 16); };
            globalThis.__s = tonightStory(__book, __feed, { since: Date.parse('2026-12-20T02:18:42Z'), now: Date.parse('2026-12-20T05:35:00Z'), live: {{(live ? "true" : "false")}}, clock: __clock,
              shipNames: { RSI_Constellation_Mk5_Centaurus: 'RSI Constellation Mk V Centaurus', ANVL_Hornet_F7CM_Mk2: 'Anvil F7C-M Super Hornet Mk II', MRAI_Pulse: 'Mirai Pulse' } });
            globalThis.__p = tonightProse(__s, { clock: __clock });
            globalThis.__para = function (n) { return __p.paragraphs[n].parts.map(function (x) { return x.text; }).join(' '); };
            globalThis.__prose = __p.paragraphs.map(function (p, n) { return __para(n); }).join('\n');
            """);
        return page;
    }

    [Fact]
    public void The_evening_is_seven_paragraphs_a_flight_and_where_it_came_to_in_each()
    {
        var page = Evening();

        Assert.Equal("7", page.Text("String(__p.paragraphs.length)"));
        Assert.Equal("At 21:20 you were on foot at New Babbage, for 44 min. You came into the game on a US East server.", page.Text("__para(0)"));
        Assert.Equal(
            "At 22:04 you were in the RSI Constellation Mk V Centaurus at New Babbage, and 7 min later at Port Tressler. "
            + "You jumped from New Babbage to Port Tressler: 53 s from aligning to arriving. "
            + "Then you were on foot at Port Tressler for 7 min.",
            page.Text("__para(1)"));
        Assert.StartsWith("At 23:52 you were in the main menu for 2 min. You joined another server, US East. Then you were on foot at Area18 for 7 min.", page.Text("__para(5)"));
    }

    /// <summary>
    /// The prose is not a second reading of the logbook: every sentence a leg
    /// says is in it, in the leg's words or the paragraph's, and every leg's
    /// length opens its part.
    /// </summary>
    [Fact]
    public void Every_sentence_and_every_length_of_the_legs_is_in_the_prose()
    {
        var page = Evening();

        Assert.Equal("0", page.Text("""
            String(__s.legs.reduce(function (missing, l) {
              var told = __s.legs.length && __prose;
              return missing + l.said.filter(function (x) { return told.indexOf(x.prose || x.text) < 0; }).length + (told.indexOf(l.span) < 0 ? 1 : 0);
            }, 0))
            """));
        Assert.Equal("12", page.Text("String(__p.paragraphs.reduce(function (n, p) { return n + p.parts.filter(function (x) { return x.lead; }).length; }, 0))"));
    }

    [Fact]
    public void The_missile_reads_as_a_sentence_and_still_joins_its_countermeasures_by_time()
    {
        var page = Evening();

        Assert.Contains(
            "At 00:31, by Comm Array ST2-28, Cellin, a missile warning came on for 6 s; 2 decoys and 2 noise were fired by the time it went out.",
            page.Text("__prose"));
        Assert.Contains("At 00:01 you were in the Anvil F7C-M Super Hornet Mk II at Area18, and 33 min later at Seraphim Station.", page.Text("__prose"));
    }

    [Fact]
    public void A_stop_that_paid_more_than_once_is_totalled_as_its_heading_is()
    {
        var page = Evening();

        Assert.Contains("You bought 3 items at Pharmacy for 422,405 aUEC.", page.Text("__para(3)"));
        Assert.EndsWith("In all 542,686 aUEC went out.", page.Text("__para(3)"));
    }

    [Fact]
    public void While_the_game_streams_the_last_paragraph_is_now()
    {
        var page = Evening(live: true);

        Assert.Equal("true", page.Text("String(__p.paragraphs[6].now)"));
        Assert.StartsWith("Since 00:01 you have been in the Anvil F7C-M Super Hornet Mk II, from Area18 to Seraphim Station so far, 33 min now.", page.Text("__para(6)"));
    }

    [Fact]
    public void Legs_are_the_default_and_a_browser_that_chose_the_story_keeps_it()
    {
        var page = new Page();
        page.Do($$"""
            var __entries = {{Fixture("tonight-2026-12-19-logbook.json")}};
            nowTonightBook = { entries: __entries.reverse() };
            nowTonightEvening = { entries: {{Fixture("tonight-2026-12-19-evening.json")}} };
            nowState = { sessionStarted: '2026-12-20T02:18:42Z', recentEvents: [] };
            renderNowRight(nowState);
            """);

        Assert.False(page.Truth("__dom.node('#now-tonight-telling').hidden"));
        Assert.Equal("true", page.Text("__dom.node('#now-tonight-telling-legs').getAttribute('aria-pressed')"));
        Assert.False(page.Truth("__dom.node('#now-tonight-story').hidden"));
        Assert.True(page.Truth("__dom.node('#now-tonight-prose').hidden"));

        page.Do("__dom.node('#now-tonight-telling-story').click();");

        Assert.Equal("story", page.Text("localStorage.getItem('qw-tonight-telling')"));
        Assert.Equal("true", page.Text("__dom.node('#now-tonight-telling-story').getAttribute('aria-pressed')"));
        Assert.True(page.Truth("__dom.node('#now-tonight-story').hidden"));
        Assert.False(page.Truth("__dom.node('#now-tonight-prose').hidden"));
        // The first paragraph, the middle four folded, the last two.
        Assert.Equal("3", page.Text("String(__dom.node('#now-tonight-prose').byClass('now-prose-para').length)"));
        Assert.StartsWith("4 more paragraphs, ", page.Text("__dom.node('#now-tonight-prose').byClass('now-leg-open')[0].textContent"));

        page.Do("__dom.node('#now-tonight-telling-legs').click();");
        Assert.Equal("legs", page.Text("localStorage.getItem('qw-tonight-telling')"));
        Assert.False(page.Truth("__dom.node('#now-tonight-story').hidden"));
    }

    [Fact]
    public void Without_the_logbook_there_is_nothing_to_switch()
    {
        var page = new Page();
        page.Do("nowTonightBook = null; nowState = { sessionStarted: '2026-12-20T02:18:42Z', recentEvents: [] }; nowTonightTelling = 'story'; renderNowRight(nowState);");

        Assert.True(page.Truth("__dom.node('#now-tonight-telling').hidden"));
        Assert.True(page.Truth("__dom.node('#now-tonight-prose').hidden"));
    }
}
