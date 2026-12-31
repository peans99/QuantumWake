namespace Quantumwake.WebTests;

/// <summary>The small overlay readout must always return to a known live view.</summary>
public class OverlayGlanceTests
{
    [Fact]
    public void Glance_view_reduces_the_overlay_to_the_strip_and_can_be_left()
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

    /// <summary>The readings that were the overlay's Telemetry tab are a card of Now, on where the layout has it.</summary>
    [Fact]
    public void All_readings_is_a_card_the_layout_switches()
    {
        Assert.False(Laid("""["console","readings"]""").Truth("__dom.node('#now-readings-card').classList.contains('layout-off')"));
        Assert.True(Laid("""["console","feed"]""").Truth("__dom.node('#now-readings-card').classList.contains('layout-off')"));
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
        var offered = new[] { "console", "contract", "gauges", "tonight", "money", "perf", "readings", "briefing", "feed", "party", "job", "checklist", "trip", "trade", "refinery", "event", "target", "fracture" };
        // OverlayLayout.SelectableCards (Quantumwake.Data), which this project does not reference.
        var named = page.Text("[...new Set(Object.values(OVERLAY_PRESETS).filter(Boolean).flatMap(p => p.cards))].join()").Split(',');
        Assert.All(named, n => Assert.Contains(n, offered));
        // And every offered card has a name in the editor, not its id.
        Assert.All(offered, n => Assert.False(string.IsNullOrEmpty(page.Text($"OVERLAY_LABELS['{n}'] || ''")), n));
    }
}
