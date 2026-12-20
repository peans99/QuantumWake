namespace Quantumwake.WebTests;

/// <summary>The small overlay readout must always return to a known live view.</summary>
public class OverlayGlanceTests
{
    [Fact]
    public void Glance_view_reduces_the_overlay_to_current_status_and_can_be_left()
    {
        var page = new Page();

        // The test DOM supplies URL for download blobs, not navigation. The
        // shell only needs a mutable query object while it changes its own URL.
        page.Do("window.URL = function () { this.searchParams = { set() {}, delete() {} }; };"
            + "window.scShowView('map'); window.scOverlayGlance(true);");

        Assert.True(page.Truth("document.body.classList.contains('glance')"));
        Assert.True(page.Truth("__dom.node('#view-now').classList.contains('active')"));
        Assert.False(page.Truth("__dom.node('#view-map').classList.contains('active')"));

        page.Do("window.scOverlayGlance(false);");

        Assert.False(page.Truth("document.body.classList.contains('glance')"));
    }

    private static Page Laid(string cards)
    {
        var page = new Page();
        page.Serve("/api/overlay/layout", $$$"""{"reloadToken":1,"current":{"tabs":["now"],"cards":{{{cards}}},"density":"normal"}}""");
        page.Do("await applyOverlayLayout();");
        return page;
    }

    /// <summary>
    /// The Current status card gathered the location, ship, session, handle
    /// and respawn cards, and every layout still names those. Matching on its
    /// own name, which no layout has, switched it off in every overlay - and
    /// left the glance view, which is that card alone, empty.
    /// </summary>
    [Fact]
    public void The_status_card_is_on_when_the_layout_asks_for_any_part_of_it()
    {
        var page = Laid("""["location","ship","feed"]""");

        Assert.False(page.Truth("__dom.node('#now-status-card').classList.contains('layout-off')"));
        Assert.False(page.Truth("__dom.node('#now-feed-card').classList.contains('layout-off')"));
        Assert.True(page.Truth("__dom.node('#now-job-card').classList.contains('layout-off')"));
    }

    [Fact]
    public void A_layout_with_none_of_its_parts_still_switches_the_status_card_off()
    {
        var page = Laid("""["feed","job"]""");

        Assert.True(page.Truth("__dom.node('#now-status-card').classList.contains('layout-off')"));
    }

    /// <summary>
    /// The Instruments card's FLIGHT page draws the gauges' readings again;
    /// with both ticked the overlay showed speed, shields and fuel twice
    /// (1.4.19). The gauges win, and Instruments comes back without them.
    /// </summary>
    [Fact]
    public void The_gauges_and_the_instruments_never_show_the_same_readings_twice()
    {
        var both = Laid("""["console","gauges","instruments"]""");
        Assert.False(both.Truth("__dom.node('#now-gauges-flight').classList.contains('layout-off')"));
        Assert.True(both.Truth("__dom.node('#now-instruments-card').classList.contains('layout-off')"));

        var alone = Laid("""["console","instruments"]""");
        Assert.False(alone.Truth("__dom.node('#now-instruments-card').classList.contains('layout-off')"));
        Assert.True(alone.Truth("__dom.node('#now-gauges-flight').classList.contains('layout-off')"));
    }

    [Fact]
    public void The_contract_is_its_own_card_now_not_the_consoles()
    {
        Assert.True(Laid("""["console"]""").Truth("__dom.node('#now-contract-card').classList.contains('layout-off')"));
        Assert.False(Laid("""["console","contract"]""").Truth("__dom.node('#now-contract-card').classList.contains('layout-off')"));
        // The warning lights stay the console's.
        Assert.False(Laid("""["console"]""").Truth("__dom.node('#console-status').classList.contains('layout-off')"));
    }

    [Fact]
    public void Every_preset_names_only_cards_the_app_offers()
    {
        var page = new Page();
        var offered = new[] { "console", "contract", "gauges", "tonight", "money", "perf", "location", "briefing", "ship", "session", "handle", "feed", "stats", "party", "respawn", "job", "checklist", "trip", "trade", "refinery", "event", "target", "fracture", "instruments" };
        // OverlayLayout.SelectableCards (Quantumwake.Data), which this project does not reference.
        var named = page.Text("[...new Set(Object.values(OVERLAY_PRESETS).filter(Boolean).flatMap(p => p.cards))].join()").Split(',');
        Assert.All(named, n => Assert.Contains(n, offered));
        // And every offered card has a name in the editor, not its id.
        Assert.All(offered, n => Assert.False(string.IsNullOrEmpty(page.Text($"OVERLAY_LABELS['{n}'] || ''")), n));
    }
}
