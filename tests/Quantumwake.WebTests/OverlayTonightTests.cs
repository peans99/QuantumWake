namespace Quantumwake.WebTests;

/// <summary>
/// Tonight so far on the overlay (1.4.45). The widget's copy of the card
/// never loaded the logbook, so it stayed the game log's lines - "Quantum to
/// 1004158582810" four times over - while the Now page told legs. It now
/// tells the same story by the same function, asking only for what its
/// layout shows and no more often than the page.
/// </summary>
public sealed class OverlayTonightTests
{
    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    /// <summary>The logbook as the card asks for it since 1.4.52: from the session's start, whole, not the list's newest thousand.</summary>
    private static readonly string Book =
        $"/api/telemetry/logbook?days=1&since={DateTimeOffset.Parse("2026-12-20T02:18:42Z").ToUnixTimeMilliseconds()}";

    /// <summary>The overlay page, with his evening served as the endpoints answer it: the logbook newest first.</summary>
    private static Page Overlay(string cards)
    {
        var page = new Page(search: "?overlay=1");
        page.Do($$"""
            __fetch.routes['{{Book}}'] = { entries: {{Fixture("tonight-2026-12-19-logbook.json")}}.reverse(),
              ships: { RSI_Constellation_Mk5_Centaurus: 'RSI Constellation Mk V Centaurus', ANVL_Hornet_F7CM_Mk2: 'Anvil F7C-M Super Hornet Mk II' } };
            __fetch.routes['/api/now/evening'] = { entries: {{Fixture("tonight-2026-12-19-evening.json")}} };
            __fetch.routes['/api/ledger/money?days=1'] = { gained: 0, spent: 0, hours: 0 };
            nowState = { sessionStarted: '2026-12-20T02:18:42Z', recentEvents: [] };
            """);
        page.Serve("/api/overlay/layout", $$$"""{"reloadToken":1,"current":{"tabs":["now"],"cards":{{{cards}}},"density":"normal"}}""");
        return page;
    }

    private static int Asked(Page page, string url) => page.Fetched().Count(c => c == $"GET {url}");

    [Fact]
    public void The_overlay_tells_the_evening_in_legs_once_its_layout_shows_the_card()
    {
        var page = Overlay("""["console","tonight"]""");

        // Before the layout comes, no card is known to be off: nothing is asked.
        page.Do("await loadNowRight(true);");
        Assert.Equal(0, Asked(page, Book));

        page.Do("await applyOverlayLayout();");

        Assert.Equal(1, Asked(page, Book));
        Assert.Equal(1, Asked(page, "/api/now/evening"));
        Assert.False(page.Truth("__dom.node('#now-tonight-story').hidden"));
        Assert.True(page.Truth("__dom.node('#now-tonight-list').hidden"));
        // The last two legs and the ten before them folded: where the evening is now.
        Assert.Equal("2", page.Text("String(__dom.node('#now-tonight-story').byClass('now-leg').length)"));
        Assert.StartsWith("10 earlier legs, ", page.Text("__dom.node('#now-tonight-story').byClass('now-leg-open')[0].textContent"));
        Assert.Equal("Anvil F7C-M Super Hornet Mk II", page.Text("__dom.node('#now-tonight-story').byClass('title')[1].textContent"));
    }

    [Fact]
    public void A_card_the_layout_leaves_off_is_not_asked_for()
    {
        var page = Overlay("""["console","money"]""");
        page.Do("await applyOverlayLayout();");

        Assert.Equal(0, Asked(page, Book));
        Assert.Equal(0, Asked(page, "/api/now/evening"));
        Assert.Equal(1, Asked(page, "/api/ledger/money?days=1"));

        var bare = Overlay("""["console","contract"]""");
        bare.Do("await applyOverlayLayout(); await loadNowRight(true);");
        Assert.DoesNotContain(bare.Fetched(), c => c.Contains("/api/telemetry/logbook") || c.Contains("/api/now/evening") || c.Contains("/api/ledger/money"));
    }

    [Fact]
    public void The_overlay_asks_no_more_often_than_the_page()
    {
        var page = Overlay("""["tonight"]""");
        page.Do("await applyOverlayLayout(); await loadNowRight(); await loadNowRight(); await applyOverlayLayout();");

        // Every state frame calls it; twice a minute is the most it goes out.
        Assert.Equal(1, Asked(page, Book));
    }

    [Fact]
    public void The_story_is_told_again_only_when_what_it_is_told_from_changes()
    {
        var page = Overlay("""["tonight"]""");
        page.Do("""
            await applyOverlayLayout();
            await loadNowRight(true);
            globalThis.__a = nowStoryModel(nowState, nowTonightBook, nowTonightEvening);
            renderNowRight(nowState);
            globalThis.__b = nowStoryModel(nowState, nowTonightBook, nowTonightEvening);
            nowTonightBook = Object.assign({}, nowTonightBook);
            globalThis.__c = nowStoryModel(nowState, nowTonightBook, nowTonightEvening);
            """);

        // A frame of the live stream with nothing new in the logbook or the
        // feed is the same story, not the same story told again.
        Assert.True(page.Truth("__a !== null && __a === __b"));
        Assert.True(page.Truth("__c !== __b && __c.legs.length === __b.legs.length"));
    }
}
