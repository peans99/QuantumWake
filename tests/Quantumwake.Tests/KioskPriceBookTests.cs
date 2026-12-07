using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// The kiosk price book (1.2.135): every kiosk frame kept, read back as
/// station visits, and routes planned through the stations a pilot picks.
/// Prices are the Everus Harbor sell tab of 2026-12-06 (Aluminum 3,500, Party
/// Favors 5,100) and buy-side figures made up to the same scale.
/// </summary>
public sealed class KioskPriceBookTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 6, 20, 0, 0, TimeSpan.Zero);
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qw-kiosk-book-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private static KioskRow Row(string commodity, double price, double? stock = null) =>
        new(commodity, commodity, null, stock, stock is null ? null : "SCU", price, "SCU");

    private static KioskReading Tab(bool buying, params KioskRow[] rows) =>
        new(buying, null, null, null, null, null, rows, ScreenFrames.KioskReader);

    private static ScreenSighting Shot(string name, DateTimeOffset at, KioskReading kiosk) =>
        new(name, at, ScreenKind.Kiosk, "a kiosk", [], null, null, null, null, [], 0, Kiosk: kiosk);

    // ---- the book ----

    [Fact]
    public void Identical_live_frames_fold_into_one_with_a_count()
    {
        var book = new KioskPriceBook(_dir);
        var sell = Tab(false, Row("Aluminum", 3500, 120));

        Assert.True(book.Record(KioskPriceBook.Live, T0, sell));
        Assert.False(book.Record(KioskPriceBook.Live, T0.AddSeconds(2), sell));
        Assert.False(book.Record(KioskPriceBook.Live, T0.AddSeconds(4), sell));

        var frame = Assert.Single(book.Frames());
        Assert.Equal(3, frame.Frames);
        Assert.Equal(T0, frame.At);
        Assert.Equal(T0.AddSeconds(4), frame.Last);
    }

    [Fact]
    public void A_scrolled_list_is_a_second_frame_not_a_replacement()
    {
        // What the screen log loses: the live reader keeps the best-scoring
        // frame of a visit, and the rows below the fold never score better.
        var book = new KioskPriceBook(_dir);
        book.Record(KioskPriceBook.Live, T0, Tab(false, Row("Aluminum", 3500), Row("Party Favors", 5100)));
        book.Record(KioskPriceBook.Live, T0.AddSeconds(3), Tab(false, Row("Hephaestanite", 4600)));

        Assert.Equal(2, book.Frames().Count);
    }

    [Fact]
    public void Prices_per_unit_older_readers_and_sideless_tabs_are_not_kept()
    {
        var book = new KioskPriceBook(_dir);
        var perUnit = new KioskRow("Medical Supplies", "Medical Supplies", null, null, null, 450, "UNITS");

        Assert.False(book.Record(KioskPriceBook.Live, T0, Tab(true, perUnit)));
        Assert.False(book.Record(KioskPriceBook.Live, T0, new KioskReading(true, null, null, null, null, null, [Row("Scrap", 3265)], 1)));
        Assert.False(book.Record(KioskPriceBook.Live, T0, new KioskReading(null, null, null, null, null, null, [Row("Scrap", 3265)], ScreenFrames.KioskReader)));
        Assert.Empty(book.Frames());
    }

    [Fact]
    public void A_screenshot_read_again_replaces_its_own_prices()
    {
        var book = new KioskPriceBook(_dir);
        book.Record("shot.jpg", T0, Tab(false, Row("Party Favors", 100)));
        book.Record("shot.jpg", T0, Tab(false, Row("Party Favors", 5100)));

        Assert.Equal(5100, Assert.Single(Assert.Single(book.Frames()).Rows).Price);
    }

    [Fact]
    public void The_book_survives_a_restart()
    {
        new KioskPriceBook(_dir).Record(KioskPriceBook.Live, T0, Tab(true, Row("Scrap", 3265, 800)));

        var again = new KioskPriceBook(_dir);
        Assert.True(again.Existed);
        Assert.Equal(800, Assert.Single(Assert.Single(again.Frames()).Rows).Stock);
    }

    [Fact]
    public void The_screen_log_feeds_the_book_and_seeds_it_from_readings_kept_before_it()
    {
        var store = new ScreenReadingStore(_dir);
        store.Add(Shot("a.jpg", T0, Tab(false, Row("Aluminum", 3500))));
        Assert.Single(store.Prices.Frames());

        // A dismissed reading takes its prices out; believing it puts them back.
        store.Dismiss("a.jpg", true);
        Assert.Empty(store.Prices.Frames());
        store.Dismiss("a.jpg", false);
        Assert.Single(store.Prices.Frames());

        // The first start with a book: the kiosk already in the log is in it.
        File.Delete(Path.Combine(_dir, "kiosk-price-book.json"));
        Assert.Single(new ScreenReadingStore(_dir).Prices.Frames());
    }

    // ---- visits and stations ----

    private static (string, string?)? Place(DateTimeOffset at) =>
        at < T0.AddHours(1) ? ("Everus Harbor", "Stanton")
        : at < T0.AddHours(2) ? ("Baijini Point", "Stanton")
        : null;

    private static IReadOnlyList<UexMarketRow> NoUex(string _) => [];

    private static KioskBookReport Read(KioskPriceBook book, Func<string, IReadOnlyList<UexMarketRow>>? market = null) =>
        KioskMarket.Read(book.Frames(), Place, _ => null, market ?? NoUex);

    [Fact]
    public void A_sell_price_carries_the_demand_uex_has_for_that_counter_matched_by_id()
    {
        // UEX's price table calls the counter "Everus Harbor", its terminal
        // list "Admin - Everus Harbor": matched by name, nothing was found.
        var book = new KioskPriceBook(_dir);
        book.Record(KioskPriceBook.Live, T0, Tab(false, Row("Aluminum", 3500)));
        var seen = T0.AddHours(-2);
        IReadOnlyList<UexMarketRow> Market(string _) =>
        [
            new(25, "Everus Harbor", 0, 3500, SellScu: 40, Seen: seen.ToUnixTimeSeconds()),
            new(12, "TDD Area 18", 0, 3800, SellScu: 900),
        ];

        var quote = Assert.Single(Assert.Single(KioskMarket.Read(book.Frames(), Place,
            _ => "Admin - Everus Harbor", Market, terminalIdFor: _ => 25).Stations).Sell);

        Assert.Equal((40.0, seen), (quote.Demand!.Value, quote.DemandAt!.Value));
        Assert.Equal("matches", quote.Verdict);
    }

    [Fact]
    public void A_misread_on_one_frame_is_outvoted_by_the_frames_that_read_it_right()
    {
        // 2026-12-06: the Windows engine read Party Favors 5,100 as "100/SCU"
        // on one frame. The newest frame must not get to decide.
        var book = new KioskPriceBook(_dir);
        var right = Tab(false, Row("Party Favors", 5100));
        book.Record(KioskPriceBook.Live, T0, right);
        book.Record(KioskPriceBook.Live, T0.AddSeconds(2), right);
        book.Record(KioskPriceBook.Live, T0.AddSeconds(4), Tab(false, Row("Party Favors", 100)));

        var quote = Assert.Single(Assert.Single(Read(book).Stations).Sell);
        Assert.Equal(5100, quote.Price);
        Assert.Equal(2, quote.Frames);
        Assert.Equal(1, quote.Disagreed);
    }

    [Fact]
    public void A_tie_goes_to_the_price_uex_does_not_call_a_misread()
    {
        // The Nyx Castra screenshots of 10 Sep 2026: Scrap read 43,265 on one
        // frame and 3,265 on another. Newest-wins took the misread.
        var book = new KioskPriceBook(_dir);
        book.Record("a.jpg", T0, Tab(true, Row("Scrap", 3265)));
        book.Record("b.jpg", T0.AddSeconds(5), Tab(true, Row("Scrap", 43265)));

        var quote = Assert.Single(Assert.Single(Read(book, _ => [new UexMarketRow(1, "Nyx", 3265, 0)]).Stations).Buy);
        Assert.Equal(3265, quote.Price);
        Assert.Equal("matches", quote.Verdict);
        Assert.Equal(1, quote.Disagreed);
    }

    [Fact]
    public void Visits_split_by_place_and_count_what_changed_since_the_last_one()
    {
        var book = new KioskPriceBook(_dir);
        book.Record(KioskPriceBook.Live, T0, Tab(false, Row("Aluminum", 3500)));
        book.Record(KioskPriceBook.Live, T0.AddMinutes(1), Tab(true, Row("Scrap", 3265)));
        book.Record(KioskPriceBook.Live, T0.AddMinutes(70), Tab(false, Row("Aluminum", 3600)));
        book.Record(KioskPriceBook.Live, T0.AddMinutes(40), Tab(false, Row("Aluminum", 3550)));

        var report = Read(book);

        Assert.Equal(3, report.Visits.Count);
        var newest = report.Visits[0];
        Assert.Equal("Baijini Point", newest.Place);
        Assert.Null(newest.Changed);

        var revisit = report.Visits[1];
        Assert.Equal("Everus Harbor", revisit.Place);
        Assert.Equal(1, revisit.Changed);

        var first = report.Visits[2];
        Assert.Equal(1, first.Buy);
        Assert.Equal(1, first.Sell);

        var everus = report.Stations.Single(s => s.Place == "Everus Harbor");
        Assert.Equal(3550, Assert.Single(everus.Sell).Price);
        Assert.Equal(3265, Assert.Single(everus.Buy).Price);
    }

    [Fact]
    public void A_kiosk_no_session_places_is_counted_but_credited_to_no_station()
    {
        var book = new KioskPriceBook(_dir);
        book.Record(KioskPriceBook.Live, T0.AddHours(5), Tab(false, Row("Aluminum", 3500)));

        var report = Read(book);
        Assert.Equal(1, report.Unplaced);
        Assert.Empty(report.Stations);
        Assert.Null(Assert.Single(report.Visits).Place);
    }

    [Fact]
    public void A_price_uex_puts_beyond_a_factor_of_two_is_called_a_misread()
    {
        var book = new KioskPriceBook(_dir);
        book.Record(KioskPriceBook.Live, T0, Tab(false, Row("Aluminum", 35)));

        var quote = Assert.Single(Assert.Single(Read(book, _ => [new UexMarketRow(1, "Everus", 0, 3500)]).Stations).Sell);
        Assert.Equal("misread", quote.Verdict);
        Assert.Equal(3500, quote.Uex);
    }

    // ---- routes ----

    private static KioskQuote Q(string commodity, bool buying, double price, double? stock = null, DateTimeOffset? at = null) =>
        new(commodity, buying, price, stock, at ?? T0, 1, 0, null, "unchecked");

    private static KioskStation Station(string place, IReadOnlyList<KioskQuote> buy, IReadOnlyList<KioskQuote> sell) =>
        new(place, "Stanton", null, T0, buy, sell);

    private static readonly KioskStation[] Three =
    [
        Station("A", [Q("Scrap", true, 1000, 500), Q("Gold", true, 6000, 500)], [Q("Agricium", false, 2600)]),
        Station("B", [Q("Agricium", true, 2000, 500)], [Q("Scrap", false, 1500), Q("Gold", false, 7000)]),
        Station("C", [], [Q("Scrap", false, 1200)]),
    ];

    [Fact]
    public void The_wallet_decides_which_load_is_best()
    {
        // 100 SCU hold. Gold earns 1,000 a SCU and Scrap 500, but 120,000
        // aUEC buys only 20 SCU of Gold: Scrap's full hold earns more.
        var poor = KioskRoutes.Plan(Three, ["A", "B"], 120_000, 100, null, T0);
        var bestPoor = poor.Legs[0];
        Assert.Equal("Scrap", bestPoor.Commodity);
        Assert.Equal(100, bestPoor.Units);
        Assert.Equal("hold", bestPoor.LimitedBy);
        var gold = poor.Legs.Single(l => l.Commodity == "Gold");
        Assert.Equal(20, gold.Units);
        Assert.Equal("capital", gold.LimitedBy);

        var rich = KioskRoutes.Plan(Three, ["A", "B"], 1_000_000, 100, null, T0);
        Assert.Equal("Gold", rich.Legs[0].Commodity);
        Assert.Equal(100_000, rich.Legs[0].Profit);
    }

    [Fact]
    public void The_shops_stock_caps_a_load()
    {
        var leg = KioskRoutes.Size("A", "B", Q("Scrap", true, 1000, 40), Q("Scrap", false, 1500), 1_000_000, 100);
        Assert.Equal(40, leg.Units);
        Assert.Equal("stock", leg.LimitedBy);
    }

    [Fact]
    public void The_buyers_demand_caps_a_sale_and_is_named()
    {
        var leg = KioskRoutes.Size("A", "B", Q("Scrap", true, 1000, 400),
            Q("Scrap", false, 1500) with { Demand = 29, DemandAt = T0 }, 1_000_000, 96);

        Assert.Equal(29, leg.Units);
        Assert.Equal("demand", leg.LimitedBy);
        Assert.Equal(29, leg.SellDemand);
        Assert.Equal(29 * 500, leg.Profit);
    }

    [Fact]
    public void A_full_hold_is_named_before_a_wallet_that_buys_exactly_as_much()
    {
        var leg = KioskRoutes.Size("A", "B", Q("Scrap", true, 1000), Q("Scrap", false, 1500), 96_000, 96);

        Assert.Equal(("hold", 96), (leg.LimitedBy, leg.Units));
    }

    [Fact]
    public void A_load_the_market_keeps_small_is_left_out_of_runs_but_one_the_wallet_keeps_small_is_not()
    {
        // Gold pays twice Scrap's margin, but its buyer takes 10 SCU of a
        // 100 SCU hold: below a quarter, so not worth flying.
        var stations = new[]
        {
            Station("A", [Q("Scrap", true, 1000, 500), Q("Gold", true, 6000, 500)], []),
            Station("B", [], [Q("Scrap", false, 1500), Q("Gold", false, 7000) with { Demand = 10 }]),
        };

        var plan = KioskRoutes.Plan(stations, null, 1_000_000, 100, null, T0, minFill: 0.25);
        Assert.Equal("Scrap", Assert.Single(plan.Runs).Legs.Single().Commodity);
        Assert.Equal(1, plan.Thin);
        Assert.True(plan.Legs.Single(l => l.Commodity == "Gold").Thin);
        Assert.Equal("Scrap", plan.Legs[0].Commodity);

        // 20,000 aUEC buys 20 SCU of Scrap: small, but the wallet's doing.
        var poor = KioskRoutes.Plan(stations, null, 20_000, 100, null, T0, minFill: 0.25);
        Assert.Contains(poor.Runs, r => r.Legs[0].Commodity == "Scrap");
    }

    [Fact]
    public void A_least_profit_per_hop_leaves_out_what_pays_less()
    {
        var plan = KioskRoutes.Plan(Three, ["A", "B"], 1_000_000, 100, null, T0, minProfit: 60_000);

        Assert.All(plan.Runs.SelectMany(r => r.Legs), l => Assert.True(l.Profit >= 60_000));
        Assert.True(plan.Thin > 0);
    }

    [Fact]
    public void A_loop_carries_both_ways_and_the_second_hop_spends_what_the_first_earned()
    {
        var plan = KioskRoutes.Plan(Three, ["A", "B"], 120_000, 100, null, T0);

        var loop = plan.Runs.First(r => r.Loop);
        Assert.Equal(["A", "B", "A"], loop.Stops);
        Assert.Equal("Scrap", loop.Legs[0].Commodity);
        Assert.Equal("Agricium", loop.Legs[1].Commodity);
        // 120,000 + 50,000 earned buys 85 SCU of Agricium at 2,000.
        Assert.Equal(85, loop.Legs[1].Units);
        Assert.Equal(50_000 + 85 * 600, loop.Profit);
        Assert.Equal(plan.Runs[0], loop);
    }

    [Fact]
    public void Misread_and_stale_prices_stay_out_and_are_counted()
    {
        var stations = new[]
        {
            Station("A", [Q("Scrap", true, 1000, 500) with { Verdict = "misread" }, Q("Gold", true, 6000, 500, T0.AddDays(-3))], []),
            Station("B", [], [Q("Scrap", false, 1500), Q("Gold", false, 7000)]),
        };

        var plan = KioskRoutes.Plan(stations, null, 1_000_000, 100, TimeSpan.FromHours(24), T0);
        Assert.Empty(plan.Legs);
        Assert.Equal(1, plan.Misread);
        Assert.Equal(1, plan.Stale);
    }

    [Fact]
    public void A_chosen_station_no_kiosk_covers_is_named()
    {
        var plan = KioskRoutes.Plan(Three, ["A", "B", "Port Olisar"], 100_000, 100, null, T0);
        Assert.Equal(["Port Olisar"], plan.Missing);
        Assert.Equal(["A", "B"], plan.Stations);
    }

    [Fact]
    public void The_pilots_own_sale_raises_a_demand_uex_put_lower()
    {
        // 2026-12-07: 320 SCU of Aluminum sold at Everus Harbor in one request,
        // where UEX said the counter takes 24.
        var at = new DateTimeOffset(2026, 12, 7, 4, 41, 0, TimeSpan.Zero);
        KioskQuote Sell(string c, double? demand) => new(c, false, 3500, null, at, 3, 0, null, "unchecked", demand, at.AddDays(-1));
        var stations = new[] { new KioskStation("Everus Harbor", "Stanton", null, at,
            [], [Sell("Aluminum", 24), Sell("Ammonia", 2000), Sell("Gold", null)]) };
        var sold = new Dictionary<(string, string), (int, DateTimeOffset)>
        {
            [("Everus Harbor", "Aluminum")] = (320, at),
            [("Everus Harbor", "Ammonia")] = (1408, at),
            [("Everus Harbor", "Gold")] = (10, at),
        };

        var lifted = KioskMarket.LiftDemand(stations, sold)[0].Sell;

        Assert.Equal((320.0, true), (lifted[0].Demand!.Value, lifted[0].DemandSold));
        Assert.Equal((2000.0, false), (lifted[1].Demand!.Value, lifted[1].DemandSold));
        Assert.Null(lifted[2].Demand);
    }
}
