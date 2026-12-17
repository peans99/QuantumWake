namespace Quantumwake.WebTests;

/// <summary>
/// 1.2.148: Routes in four panes - Plan, Run, Your prices, Recon - with the
/// settings a job takes once (route filters, stations and capital, a new
/// recon) in prompts over the page. Asked for because the page had grown to
/// ten sections down one scroll.
/// </summary>
public class RoutesPanesTests
{
    private static string Active(Page page, string id) => page.Text($"__dom.node('#{id}').classList.contains('active') ? 'on' : 'off'");

    [Fact]
    public void One_pane_shows_at_a_time_and_the_choice_is_remembered()
    {
        var page = new Page();
        page.Do("showRoutesPane('prices');");

        Assert.Equal("on", Active(page, "routes-pane-prices"));
        Assert.Equal("off", Active(page, "routes-pane-plan"));
        Assert.Equal("off", Active(page, "routes-pane-run"));
        Assert.Equal("off", Active(page, "routes-pane-recon"));
        Assert.Equal("prices", page.Text("localStorage.getItem('qw-routes-pane')"));

        page.Do("showRoutesPane('nonsense');");
        Assert.Equal("on", Active(page, "routes-pane-plan"));
    }

    [Fact]
    public void A_prompt_opens_from_its_button_and_Done_puts_it_away()
    {
        var page = new Page();
        Assert.True(page.Truth("__dom.node('#routes-filters-prompt').hidden = true"));

        page.Do("__dom.node('#routes-filters-open').click();");
        Assert.False(page.Truth("__dom.node('#routes-filters-prompt').hidden"));

        // Opening another closes the first: one prompt over the page at a time.
        page.Do("__dom.node('#kiosk-prompt').hidden = true; __dom.node('#kiosk-prompt-open').click();");
        Assert.False(page.Truth("__dom.node('#kiosk-prompt').hidden"));
        Assert.True(page.Truth("__dom.node('#routes-filters-prompt').hidden"));

        page.Do("__dom.node('#kiosk-prompt-done').click();");
        Assert.True(page.Truth("__dom.node('#kiosk-prompt').hidden"));

        // The recon's capital button opens the same stations-and-capital prompt.
        page.Do("__dom.node('#recon-capital-open').click();");
        Assert.False(page.Truth("__dom.node('#kiosk-prompt').hidden"));
    }

    [Fact]
    public void Asking_for_a_suggestion_puts_the_recon_prompt_away_so_the_answer_shows()
    {
        var page = new Page();
        page.Do("__dom.node('#recon-prompt').hidden = true; __dom.node('#recon-new').click();");
        Assert.False(page.Truth("__dom.node('#recon-prompt').hidden"));

        page.Do("__dom.node('#recon-suggest').click();");
        Assert.True(page.Truth("__dom.node('#recon-prompt').hidden"));
    }

    [Fact]
    public void The_filters_button_counts_the_filters_moved_off_where_they_start()
    {
        var page = new Page();
        page.Do("""
            __dom.node('#routes-evidence').value = 'reported';
            __dom.node('#routes-safety').value = 'any';
            __dom.node('#routes-pad').value = 'any';
            renderRouteFilterCount();
            """);
        Assert.Equal("", page.NodeText("#routes-filters-count"));

        page.Do("""
            __dom.node('#routes-safety').value = 'avoid-lawless';
            __dom.node('#routes-pad').value = 'xl';
            __dom.node('#routes-fresh-only').checked = true;
            renderRouteFilterCount();
            """);
        Assert.Equal("· 3 on", page.NodeText("#routes-filters-count"));
    }

    [Fact]
    public void The_summary_says_what_the_price_book_and_recon_plan_with()
    {
        var page = new Page();
        page.Do("""
            kioskBook = { stations: [{ place: 'Port Tressler' }, { place: 'Everus Harbor' }, { place: 'Seraphim Station' }] };
            kioskPicked = ['Port Tressler', 'Everus Harbor'];
            __dom.node('#kiosk-capital').value = '1800000';
            __dom.node('#kiosk-hold').value = '1200';
            __dom.node('#kiosk-age').value = '24';
            __dom.node('#kiosk-fill').value = '0.25';
            __dom.node('#kiosk-min-profit').value = '';
            renderKioskSummary();
            """);

        Assert.Equal(
            "2 of 3 stations · 1,800,000 aUEC · 1,200 SCU · prices up to a day old · loads from a quarter of the hold",
            page.NodeText("#kiosk-summary"));
        Assert.Equal("For 1,800,000 aUEC and 1,200 SCU", page.NodeText("#recon-summary"));
    }

    [Fact]
    public void The_run_pane_says_when_nothing_is_flown_and_its_tab_lights_when_something_is()
    {
        var page = new Page();
        page.Do("tradeRun = null; renderTradeRun();");
        Assert.False(page.Truth("__dom.node('#trade-run-none').hidden"));
        Assert.Equal("", page.NodeText("#routes-tab-run"));

        page.Do("""
            tradeRun = { stops: ['Port Tressler', 'Everus Harbor'], legs: [], planned: [], delivered: [], aboard: [], wallet: 1800000,
              next: { kind: 'buy', units: 1200, commodity: 'Ammonia', place: 'Port Tressler', to: 'Everus Harbor' },
              realized: 0, started: new Date().toISOString() };
            renderTradeRun();
            """);
        Assert.True(page.Truth("__dom.node('#trade-run-none').hidden"));
        Assert.Equal("●", page.NodeText("#routes-tab-run"));
    }

    [Fact]
    public void A_recon_under_way_hides_the_new_recon_row_and_shows_its_progress_on_the_tab()
    {
        var page = new Page();
        page.Do("reconStatus = null; reconSuggestion = null; renderRecon();");
        Assert.False(page.Truth("__dom.node('#recon-start').hidden"));
        Assert.Equal("", page.NodeText("#routes-tab-recon"));

        page.Do("""
            reconStatus = { done: 3, total: 15, stops: [], stopsDone: 0, next: 'Seraphim Station',
              created: new Date().toISOString(), capital: 1800000, hold: 1200, ship: 'Drake Ironclad' };
            renderRecon();
            """);
        Assert.True(page.Truth("__dom.node('#recon-start').hidden"));
        Assert.Equal("3/15", page.NodeText("#routes-tab-recon"));
    }
}
