namespace Quantumwake.WebTests;

/// <summary>
/// Layouts on the Now page (1.4.13): Quantum Wake's as it ships, the pilot's
/// own saved by name in the app, one worn for a situation while Follow the
/// game is on, and a page arranged before layouts existed carried over as the
/// first saved one.
/// </summary>
public sealed class NowLayoutTests
{
    [Fact]
    public void A_layout_made_for_the_situation_is_worn_while_following_and_the_pick_otherwise()
    {
        var page = new Page();
        page.Do("""
            globalThis.__l = [{ name: 'Desk', cards: [], hidden: [], use: '' }, { name: 'Rocks', cards: [], hidden: [], use: 'mining' }];
            """);

        Assert.Equal("Rocks", page.Text("nowLayoutFor(__l, 'Desk', 'mining', true)"));
        Assert.Equal("Desk", page.Text("nowLayoutFor(__l, 'Desk', 'mining', false)"));
        Assert.Equal("Desk", page.Text("nowLayoutFor(__l, 'Desk', 'flight', true)"));
        // A pick that was deleted on another screen is Quantum Wake's, not a blank page.
        Assert.Equal("", page.Text("nowLayoutFor(__l, 'Gone', null, true)"));
    }

    [Fact]
    public void A_card_the_layout_never_saw_arrives_as_quantum_wakes_layout_has_it()
    {
        var page = new Page();
        page.Do("""
            globalThis.__a = nowLayoutArrangement({ cards: ['panel', 'feed'], hidden: ['feed'] }, ['contract', 'panel', 'tonight', 'feed', 'gauges-flight']);
            """);

        Assert.Equal("contract,panel,tonight,feed,gauges-flight", page.Text("__a.order.join()"));
        Assert.Equal("feed,gauges-flight", page.Text("[...__a.hidden].sort().join()"));
    }

    [Fact]
    public void Following_puts_the_situations_cards_after_the_strip_the_panel_and_the_evening()
    {
        var page = new Page();

        Assert.Equal("contract,panel,tonight,money,trip,feed,refinery",
            page.Text("nowFollowedOrder(['contract', 'panel', 'tonight', 'money', 'feed', 'trip', 'refinery'], 'flight', true).join()"));
        // Without the anchors it is as before: the situation's cards first.
        Assert.Equal("trip,feed", page.Text("nowFollowedOrder(['feed', 'trip'], 'flight', true).join()"));
    }

    [Fact]
    public void A_layout_worn_for_the_situation_or_an_edit_in_progress_is_not_rearranged()
    {
        var page = new Page();
        page.Do("""
            nowLayouts = [{ name: 'Fly', cards: [], hidden: [], use: 'flight' }];
            nowLayoutWorn = 'Fly'; nowSituation = 'flight'; nowFollow = true;
            """);
        Assert.Equal("feed,trip", page.Text("nowFollowedOrder(['feed', 'trip'], 'flight', true).join()"));

        page.Do("nowLayoutWorn = ''; nowEditing = { name: '', order: [], hidden: [] };");
        Assert.Equal("feed,trip", page.Text("nowFollowedOrder(['feed', 'trip'], 'flight', true).join()"));
    }

    [Fact]
    public void Saving_posts_the_page_as_arranged_under_its_name_and_replaces_a_renamed_one()
    {
        var page = new Page();
        page.Do("""
            nowLayouts = [{ name: 'Old name', cards: ['feed'], hidden: [], use: '' }, { name: 'Other', cards: ['job'], hidden: [], use: 'foot' }];
            nowCardOrder = ['trip', 'feed', 'readings', 'briefing', 'job', 'checklist', 'trade'];
            hiddenNowCards = new Set(['readings', 'job']);
            startNowEdit();
            nowEditing.name = 'Old name';
            __dom.node('#now-layout-name').value = 'Hauling';
            __dom.node('#now-layout-use').value = 'flight';
            __fetch.routes['/api/now/layouts'] = { layouts: [{ name: 'Hauling', cards: [], hidden: [], use: 'flight' }, { name: 'Other', cards: ['job'], hidden: [], use: 'foot' }] };
            saveNowEdit();
            """);

        var posted = page.Text("JSON.stringify(JSON.parse(__fetch.calls.filter((c) => c.url === '/api/now/layouts' && c.method === 'POST').pop().body).layouts.map((l) => [l.name, l.use, l.cards[0], l.hidden.slice().sort().join('+')]))");
        Assert.Equal("""[["Hauling","flight","trip","job+readings"],["Other","foot","job",""]]""", posted);
        Assert.Equal("Hauling", page.Text("nowLayoutPick"));
        Assert.Equal("null", page.Text("String(nowEditing)"));
    }

    [Fact]
    public void Quantum_wakes_name_is_not_taken_and_an_empty_name_is_asked_for()
    {
        var page = new Page();
        page.Do("""
            startNowEdit();
            __dom.node('#now-layout-name').value = '  ';
            saveNowEdit();
            """);
        Assert.Contains("name", page.NodeText("#now-layout-note"));

        page.Do("__dom.node('#now-layout-name').value = 'Quantum Wake’s'; saveNowEdit();");
        Assert.Contains("another name", page.NodeText("#now-layout-note"));
        Assert.Equal("0", page.Text("String(__fetch.calls.filter((c) => c.method === 'POST').length)"));
    }

    [Fact]
    public void Cancel_puts_the_page_back_as_it_was_before_editing()
    {
        var page = new Page();
        page.Do("""
            nowCardOrder = ['feed', 'trip']; hiddenNowCards = new Set(['job']);
            startNowEdit();
            nowCardOrder = ['trip', 'feed']; hiddenNowCards = new Set();
            cancelNowEdit();
            """);

        Assert.Equal("job", page.Text("[...hiddenNowCards].join()"));
        Assert.False(page.Truth("__dom.node('#view-now').classList.contains('now-editing')"));
        Assert.True(page.Truth("__dom.node('#now-layout-editor').hidden"));
    }

    [Fact]
    public void A_page_arranged_before_layouts_becomes_my_layout_once()
    {
        var page = new Page();
        page.Do("""
            nowArrangedBefore = true;
            nowLayouts = [{ name: 'My layout', cards: [], hidden: [], use: '' }];
            nowCardOrder = ['feed', 'trip', 'readings', 'briefing', 'job', 'checklist', 'trade'];
            hiddenNowCards = new Set(['trade']);
            __fetch.routes['/api/now/layouts'] = { layouts: [{ name: 'My layout 2', cards: ['feed'], hidden: ['trade'], use: '' }, { name: 'My layout', cards: [], hidden: [], use: '' }] };
            migrateNowArrangement();
            """);

        Assert.Equal("My layout 2", page.Text("JSON.parse(__fetch.calls.filter((c) => c.method === 'POST').pop().body).layouts[0].name"));
        Assert.Equal("My layout 2", page.Text("nowLayoutPick"));

        page.Do("migrateNowArrangement();");
        Assert.Equal("1", page.Text("String(__fetch.calls.filter((c) => c.method === 'POST').length)"));
    }

    [Fact]
    public void A_fresh_browser_is_not_given_a_layout_of_its_own()
    {
        var page = new Page();
        page.Do("nowArrangedBefore = false; nowLayouts = []; migrateNowArrangement();");

        Assert.Equal("0", page.Text("String(__fetch.calls.filter((c) => c.method === 'POST').length)"));
        Assert.Equal("", page.Text("nowLayoutPick"));
    }

    [Fact]
    public void Add_a_card_is_offered_only_while_editing()
    {
        var page = new Page();
        page.Do("hiddenNowCards = new Set(['feed']); renderHiddenNowCards();");
        Assert.True(page.Truth("__dom.node('#now-card-visibility').hidden"));

        page.Do("startNowEdit();");
        Assert.False(page.Truth("__dom.node('#now-card-visibility').hidden"));
        Assert.Contains("feed", page.NodeText("#now-hidden-card-list"));
    }

    [Fact]
    public void A_screen_the_app_will_not_take_a_layout_from_keeps_its_own_arrangement()
    {
        var page = new Page();
        page.Do("""
            nowArrangedBefore = true;
            nowCardOrder = ['trade', 'feed', 'trip', 'readings', 'briefing', 'job', 'checklist'];
            hiddenNowCards = new Set(['feed']);
            __fetch.routes['/api/now/layouts'] = { layouts: [], situations: [] };
            const __get = globalThis.fetch;
            globalThis.fetch = (url, options) => (options && options.method === 'POST')
              ? Promise.resolve({ ok: false, status: 403, json: () => Promise.resolve({}) })
              : __get(url, options);
            loadNowLayouts();
            """);

        Assert.Equal("trade", page.Text("nowCardOrder[0]"));
        Assert.Equal("feed", page.Text("[...hiddenNowCards].join()"));
        Assert.Equal("null", page.Text("String(localStorage.getItem(NOW_LAYOUT_MIGRATED_KEY))"));
        Assert.Contains("This screen", page.NodeText("#now-layout-pick"));
        // Following the game leaves it alone too.
        page.Do("followNowLayout();");
        Assert.Equal("trade", page.Text("nowCardOrder[0]"));
    }
}
