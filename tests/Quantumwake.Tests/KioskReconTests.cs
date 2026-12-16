using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// The price recon (1.2.136): stations picked from UEX's table as a set,
/// checks that tick off the price book, hand marks, and the run priced from
/// what was seen.
/// </summary>
public class KioskReconTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 7, 18, 0, 0, TimeSpan.Zero);

    private static UexMarketRow Row(int id, string terminal, decimal buy, decimal sell) =>
        new(id, terminal, buy, sell, Seen: Now.AddHours(-6).ToUnixTimeSeconds());

    // Four Stanton counters and one in Pyro. A→B carries Gold, B→C Steel,
    // C→A Scrap: a loop where every stop has something to carry onward. D
    // only ever buys, and Pyro's counter pays the most for Gold of all.
    private static readonly Dictionary<string, (string Place, string? System)> Places = new()
    {
        ["Admin - Alpha"] = ("Alpha Station", "Stanton"),
        ["Admin - Bravo"] = ("Bravo Station", "Stanton"),
        ["Admin - Charlie"] = ("Charlie Station", "Stanton"),
        ["Admin - Delta"] = ("Delta Station", "Stanton"),
        ["Admin - Ruin"] = ("Ruin Station", "Pyro"),
    };

    private static List<KeyValuePair<string, List<UexMarketRow>>> Table() =>
    [
        new("Gold", [Row(1, "Admin - Alpha", 6000, 0), Row(2, "Admin - Bravo", 0, 7000), Row(4, "Admin - Delta", 0, 6100), Row(5, "Admin - Ruin", 0, 9000)]),
        new("Steel", [Row(2, "Admin - Bravo", 1000, 0), Row(3, "Admin - Charlie", 0, 1600)]),
        new("Scrap", [Row(3, "Admin - Charlie", 500, 0), Row(1, "Admin - Alpha", 0, 900)]),
    ];

    private static (string, string?)? PlaceOf(string terminal) =>
        Places.TryGetValue(terminal, out var p) ? p : null;

    private static ReconSuggestion Suggest(string? system = "Stanton", int stops = 3, int? from = null, double capital = 1_000_000) =>
        KioskRecon.Suggest(Table(), PlaceOf, capital, 100, system, from, stops, Now);

    [Fact]
    public void Stations_are_chosen_so_every_stop_has_a_load_to_carry_onward()
    {
        var got = Suggest();

        Assert.Equal(["Alpha Station", "Bravo Station", "Charlie Station"], got.Stops.Select(s => s.Place).Order());
        Assert.DoesNotContain(got.Stops, s => s.Place == "Delta Station");
        Assert.NotNull(got.Expected);
        Assert.True(got.Expected!.Loop);
        Assert.Equal(got.Expected.Stops[0], got.Stops[0].Place);
    }

    [Fact]
    public void Ticked_stations_keep_the_suggestion_among_them_whatever_the_system()
    {
        // Ruin pays the most for Gold, and is in Pyro: ticked, it is in reach
        // even though the system asked is Stanton; Bravo and Charlie are not.
        var got = KioskRecon.Suggest(Table(), PlaceOf, 1_000_000, 100, "Stanton", null, 4, Now,
            only: ["Alpha Station", "Ruin Station", "Delta Station"]);

        Assert.Equal(3, got.Picked);
        Assert.All(got.Stops, s => Assert.Contains(s.Place, new[] { "Alpha Station", "Ruin Station", "Delta Station" }));
        Assert.Contains(got.Stops, s => s.Place == "Ruin Station");
        Assert.DoesNotContain(got.Stops, s => s.Place is "Bravo Station" or "Charlie Station");
    }

    [Fact]
    public void Each_stop_lists_both_ends_of_the_loads_through_it()
    {
        var got = Suggest();
        var bravo = got.Stops.Single(s => s.Place == "Bravo Station");

        Assert.Contains(bravo.Checks, c => c is { Commodity: "Gold", Buying: false, Uex: 7000.0 });
        Assert.Contains(bravo.Checks, c => c is { Commodity: "Steel", Buying: true, Uex: 1000.0 });
        Assert.Contains("sells at Charlie Station for 1,600", bravo.Checks.Single(c => c.Buying).Why);
    }

    [Fact]
    public void The_system_filter_keeps_the_far_counter_out_and_any_system_lets_it_in()
    {
        Assert.DoesNotContain(Suggest().Stops, s => s.Place == "Ruin Station");
        Assert.Contains(Suggest(system: null, stops: 2).Stops, s => s.Place == "Ruin Station");
    }

    [Fact]
    public void A_system_with_nothing_in_it_falls_back_to_every_system_and_says_so()
    {
        var got = Suggest(system: "Nyx");

        Assert.True(got.SystemDropped);
        Assert.NotEmpty(got.Stops);
    }

    [Fact]
    public void Starting_from_a_counter_puts_it_first()
    {
        var got = Suggest(from: 3);

        Assert.Equal("Charlie Station", got.Stops[0].Place);
    }

    [Fact]
    public void A_buyer_that_takes_too_little_does_not_pull_a_station_into_the_recon()
    {
        // Ruin pays 9,000 for Gold but takes 40 SCU: 40 × 3,000 = 120,000
        // beats Alpha→Bravo's 100 × 1,000. Below half the hold, it is not
        // worth flying, and Bravo is chosen instead.
        var table = Table();
        table[0] = new("Gold", [Row(1, "Admin - Alpha", 6000, 0), Row(2, "Admin - Bravo", 0, 7000),
            Row(5, "Admin - Ruin", 0, 9000) with { SellScu = 40 }]);

        var any = KioskRecon.Suggest(table, PlaceOf, 1_000_000, 100, null, null, 2, Now);
        var worth = KioskRecon.Suggest(table, PlaceOf, 1_000_000, 100, null, null, 2, Now, minFill: 0.5);

        Assert.Contains(any.Stops, s => s.Place == "Ruin Station");
        Assert.DoesNotContain(worth.Stops, s => s.Place == "Ruin Station");
        Assert.Contains(worth.Stops, s => s.Place == "Bravo Station");
    }

    [Fact]
    public void The_run_uex_expects_sells_no_more_than_the_buyer_takes()
    {
        var table = Table();
        table[1] = new("Steel", [Row(2, "Admin - Bravo", 1000, 0), Row(3, "Admin - Charlie", 0, 1600) with { SellScu = 30 }]);

        var got = KioskRecon.Suggest(table, PlaceOf, 1_000_000, 100, "Stanton", null, 3, Now);

        var steel = got.Expected!.Legs.Single(l => l.Commodity == "Steel");
        Assert.Equal(("demand", 30), (steel.LimitedBy, steel.Units));
    }

    private static ReconTask Task() =>
        new(Now.AddMinutes(-30), 100_000, 96, "C2 Hercules", "Stanton", Suggest().Stops, []);

    private static KioskStation Kiosk(string place, DateTimeOffset at, params (string Commodity, bool Buying, double Price)[] quotes) =>
        new(place, "Stanton", null, at,
            [.. quotes.Where(q => q.Buying).Select(q => new KioskQuote(q.Commodity, true, q.Price, null, at, 3, 0, null, "unchecked"))],
            [.. quotes.Where(q => !q.Buying).Select(q => new KioskQuote(q.Commodity, false, q.Price, null, at, 3, 0, null, "unchecked"))]);

    private static int? NoTerminal(string place) => null;

    [Fact]
    public void A_kiosk_read_since_the_recon_began_ticks_its_checks_and_an_older_one_does_not()
    {
        var stations = new[]
        {
            Kiosk("Bravo Station", Now.AddMinutes(-5), ("Gold", false, 7200), ("Steel", true, 990), ("Waste", true, 50)),
            Kiosk("Alpha Station", Now.AddHours(-5), ("Gold", true, 6000)),
        };

        var status = KioskRecon.Status(Task(), stations, NoTerminal);
        var bravo = status.Stops.Single(s => s.Place == "Bravo Station");
        var alpha = status.Stops.Single(s => s.Place == "Alpha Station");

        Assert.All(bravo.Checks, c => Assert.Equal("read", c.State));
        Assert.Equal(7200, bravo.Checks.Single(c => c.Commodity == "Gold").Price);
        Assert.Equal(1, bravo.Extra);
        Assert.Equal("Bravo Station", bravo.KioskPlace);
        Assert.All(alpha.Checks, c => Assert.Equal("todo", c.State));
        Assert.Equal(Now.AddHours(-5), alpha.LastRead);
        Assert.Equal(1, status.StopsDone);
        Assert.NotEqual("Bravo Station", status.Next);
    }

    [Fact]
    public void A_kiosk_is_matched_by_its_counter_when_the_names_differ()
    {
        var bravoId = Task().Stops.Single(s => s.Place == "Bravo Station").TerminalId;
        var stations = new[] { Kiosk("Bravo", Now.AddMinutes(-5), ("Steel", true, 990)) };

        var status = KioskRecon.Status(Task(), stations, place => place == "Bravo" ? bravoId : null);

        Assert.Equal("read", status.Stops.Single(s => s.Place == "Bravo Station").Checks.Single(c => c.Buying).State);
    }

    [Fact]
    public void Hand_marks_count_and_a_later_kiosk_read_wins_over_them()
    {
        var task = Task();
        var alpha = task.Stops.Single(s => s.Place == "Alpha Station");
        var charlie = task.Stops.Single(s => s.Place == "Charlie Station");
        task = task with
        {
            Marks =
            [
                new ReconMark(alpha.TerminalId, "Gold", true, 5900, false, Now.AddMinutes(-20)),
                new ReconMark(charlie.TerminalId, "Steel", false, null, true, Now.AddMinutes(-20)),
            ],
        };
        var stations = new[] { Kiosk("Alpha Station", Now.AddMinutes(-2), ("Gold", true, 6050)) };

        var status = KioskRecon.Status(task, stations, NoTerminal);

        var gold = status.Stops.Single(s => s.Place == "Alpha Station").Checks.Single(c => c.Commodity == "Gold");
        Assert.Equal(("read", 6050.0), (gold.State, gold.Price!.Value));
        Assert.Equal("missing", status.Stops.Single(s => s.Place == "Charlie Station").Checks.Single(c => c.Commodity == "Steel").State);
    }

    [Fact]
    public void The_run_is_priced_from_the_kiosks_and_the_typed_prices_alone()
    {
        var task = Task();
        var bravo = task.Stops.Single(s => s.Place == "Bravo Station");
        task = task with { Marks = [new ReconMark(bravo.TerminalId, "Gold", false, 6900, false, Now.AddMinutes(-10))] };
        var stations = new[] { Kiosk("Alpha Station", Now.AddMinutes(-15), ("Gold", true, 6100)) };

        var usable = KioskRecon.Stations(task, stations, NoTerminal);
        var plan = KioskRoutes.Plan(usable, null, 100_000, 96, null, Now);

        var leg = Assert.Single(plan.Runs).Legs.Single();
        Assert.Equal(("Alpha Station", "Bravo Station", 6100.0, 6900.0), (leg.From, leg.To, leg.BuyPrice, leg.SellPrice));
        Assert.Equal(16, leg.Units);   // 100,000 / 6,100
        Assert.DoesNotContain(usable, s => s.Place == "Charlie Station");
    }

    [Fact]
    public void Marking_a_price_missing_takes_an_old_kiosk_reading_of_it_out_of_the_run()
    {
        var task = Task();
        var alpha = task.Stops.Single(s => s.Place == "Alpha Station");
        task = task with { Marks = [new ReconMark(alpha.TerminalId, "Gold", true, null, true, Now.AddMinutes(-10))] };
        var stations = new[] { Kiosk("Alpha Station", Now.AddDays(-2), ("Gold", true, 6000), ("Scrap", false, 900)) };

        var usable = KioskRecon.Stations(task, stations, NoTerminal).Single();

        Assert.Empty(usable.Buy);
        Assert.Single(usable.Sell);
    }

    [Fact]
    public void The_store_keeps_the_recon_and_its_marks_across_a_restart()
    {
        var dir = Path.Combine(Path.GetTempPath(), "qw-recon-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new ReconStore(dir);
            var task = store.Start(Task());
            var stop = task.Stops[0];
            var check = stop.Checks[0];

            Assert.True(store.Mark(stop.TerminalId, check.Commodity, check.Buying, 1234, false, Now));
            Assert.False(store.Mark(999, "Gold", true, 1, false, Now));

            var again = new ReconStore(dir).Current!;
            Assert.Equal(task.Stops.Count, again.Stops.Count);
            Assert.Equal(1234, Assert.Single(again.Marks).Price);

            // Neither a price nor "missing" takes the mark back.
            store.Mark(stop.TerminalId, check.Commodity, check.Buying, null, false, Now);
            Assert.Empty(store.Current!.Marks);

            Assert.True(store.Drop(stop.TerminalId));
            Assert.DoesNotContain(store.Current!.Stops, s => s.TerminalId == stop.TerminalId);

            store.Clear();
            Assert.Null(new ReconStore(dir).Current);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
