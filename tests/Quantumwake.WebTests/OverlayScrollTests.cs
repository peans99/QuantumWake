namespace Quantumwake.WebTests;

/// <summary>
/// A lock or a landing scrolls the overlay to its card, and the page is put
/// back when that ends: a pinned overlay cannot be scrolled back by hand.
/// Pinned, it has no scrollbar either.
/// </summary>
public class OverlayScrollTests
{
    /// <summary>On <paramref name="view"/>, 120 px down; bringing a card up goes to 477, as was measured.</summary>
    private static Page At(string view, string search = "?overlay=1")
    {
        var page = new Page(search: search);
        page.Do($$"""
            globalThis.up = '{{view}}';
            window.scrollY = 120;
            window.scrollTo = (x, y) => { window.scrollY = y; };
            showView = (name) => { up = name; window.scrollY = 0; };
            const plain = document.querySelector.bind(document);
            document.querySelector = (s) => s === '#tabs button.active[data-view]' ? { dataset: { view: up } } : plain(s);
            for (const id of ['#now-target-card', '#now-gauges-flight'])
              __dom.node(id).scrollIntoView = () => { window.scrollY = 477; };
            overlayApplied = { popTarget: true, cards: ['target', 'gauges'] };
            globalThis.clock = 1000000;
            Date.now = () => clock;
            globalThis.lock = (on, at) => {
              clock = 1000000 + at * 1000;
              liveState = { enabled: true, status: { combat: { target: on ? { name: 'Gladius' } : null } } };
              popTargetCard();
            };
            globalThis.land = (on, at) => popLandingGauges(on, 1000000 + at * 1000);
            """);
        return page;
    }

    private static double Scroll(Page page) => page.Number("window.scrollY");

    [Theory]
    [InlineData("lock")]
    [InlineData("land")]
    public void When_the_reason_is_over_the_page_goes_back_to_where_it_was(string reason)
    {
        var page = At("now");
        page.Do($"{reason}(true, 0);");
        Assert.Equal(477, Scroll(page));
        page.Do($"{reason}(false, 5);");
        Assert.Equal(477, Scroll(page)); // the grace: a lock dropped in a turn
        page.Do($"{reason}(false, 26);");
        Assert.Equal(120, Scroll(page));
    }

    [Fact]
    public void Another_page_it_came_from_is_back_at_its_own_scroll()
    {
        var page = At("map");
        page.Do("lock(true, 0); lock(false, 5); lock(false, 26);");
        Assert.Equal("map", page.Text("up"));
        Assert.Equal(120, Scroll(page));
    }

    [Theory]
    [InlineData("wheel", "{}", 300)]
    [InlineData("keydown", "{ key: 'PageDown' }", 300)]
    [InlineData("mousedown", "{ clientX: 335 }", 300)] // on the scrollbar
    [InlineData("mousedown", "{ clientX: 100 }", 120)] // on the page, which scrolls nothing
    [InlineData("keydown", "{ key: 'a' }", 120)]
    public void Scrolled_by_hand_meanwhile_it_stays_where_the_pilot_put_it(string kind, string what, double ends)
    {
        var page = At("now");
        page.Do($"document.documentElement.clientWidth = 330; lock(true, 0); document.fire('{kind}', {what}); window.scrollY = 300;");
        page.Do("lock(false, 5); lock(false, 26);");
        Assert.Equal(ends, Scroll(page));
    }

    [Fact]
    public void A_landing_inside_a_fight_goes_back_once_and_to_the_first_place()
    {
        var page = At("now");
        page.Do("lock(true, 0); land(true, 2); lock(false, 5); lock(false, 26);");
        Assert.Equal(477, Scroll(page)); // still landing
        page.Do("land(false, 30); land(false, 51);");
        Assert.Equal(120, Scroll(page));
    }

    [Fact]
    public void A_pilot_who_turned_to_another_page_and_back_is_left_alone()
    {
        var page = At("now");
        page.Do("lock(true, 0); showView('map'); lock(true, 3); showView('now'); window.scrollY = 40; lock(false, 5); lock(false, 26);");
        Assert.Equal(40, Scroll(page));
    }

    [Fact]
    public void The_dashboard_in_a_browser_is_not_scrolled_back()
    {
        var page = At("now", "");
        page.Do("lock(true, 0); window.scrollY = 300; lock(false, 5); lock(false, 26);");
        Assert.Equal(300, Scroll(page));
    }

    [Fact]
    public void Pinned_it_has_no_scrollbar()
    {
        var page = At("now");
        page.Do("window.scOverlayPinned(true);");
        Assert.True(page.Truth("document.documentElement.classList.contains('overlay-pinned')"));
        page.Do("window.scOverlayPinned(false);");
        Assert.False(page.Truth("document.documentElement.classList.contains('overlay-pinned')"));

        var css = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "app.css"));
        Assert.Matches(@"html\.overlay-pinned[^{]*\{\s*scrollbar-width: none;", css);
    }
}
