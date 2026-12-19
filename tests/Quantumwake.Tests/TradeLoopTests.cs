using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// Loops (1.2.149): circuits through the recon's stations, offered once each
/// and followed lap after lap rather than planned run by run.
/// </summary>
public class TradeLoopTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 17, 20, 0, 0, TimeSpan.Zero);

    private static KioskQuote Q(string commodity, bool buying, double price, double? stock = null, double? demand = null) =>
        new(commodity, buying, price, stock, T0, 3, 0, null, "unchecked", demand);

    // A ring A → B → C → A, one load each way, and a shorter A ⇄ B circuit
    // that pays more a lap than nothing but less a hop than the ring.
    private static readonly KioskStation[] Stations =
    [
        new("A", "Stanton", null, T0, [Q("Scrap", true, 1000, 500)], [Q("Gold", false, 6000), Q("Agricium", false, 2300)]),
        new("B", "Stanton", null, T0, [Q("Agricium", true, 2000, 500)], [Q("Scrap", false, 1500)]),
        new("C", "Stanton", null, T0, [Q("Gold", true, 5000, 500)], [Q("Agricium", false, 2600)]),
    ];

    private static KioskLeg Leg(string from, string to, string commodity, double buy, double sell, int units) =>
        new(from, to, commodity, buy, sell, sell - buy, units, units * buy, units * (sell - buy), "hold", null, T0, T0, T0);

    private static TradeRun Loop() => new(T0, 1_000_000, 96, ["A", "B", "C"],
        [Leg("A", "B", "Scrap", 1000, 1500, 96), Leg("B", "C", "Agricium", 2000, 2600, 96), Leg("C", "A", "Gold", 5000, 6000, 96)],
        Recon: true, Loop: true);

    private static TradeRunTrade Buy(int minutes, string place, string commodity, int units, double amount) =>
        new(T0.AddMinutes(minutes), commodity, place, units, amount, false);

    private static TradeRunTrade Sell(int minutes, string place, string commodity, int units, double amount) =>
        new(T0.AddMinutes(minutes), commodity, place, units, amount, true);

    private static string? Kiosk(string place) => $"Admin - {place}";

    [Fact]
    public void A_circuit_found_from_each_of_its_stations_is_offered_once_starting_where_the_pilot_is()
    {
        var plan = KioskRoutes.Plan(Stations, null, 1_000_000, 96, null, T0, legs: 0, runs: 6, loopsOnly: true, startAt: "B");

        Assert.All(plan.Runs, r => Assert.True(r.Loop));
        Assert.Equal(2, plan.Runs.Count);
        Assert.Equal(["B", "C", "A", "B"], plan.Runs[0].Stops);
        Assert.Equal(["B", "A", "B"], plan.Runs[1].Stops);
    }

    [Fact]
    public void Loops_rank_by_profit_a_hop_not_a_lap()
    {
        var plan = KioskRoutes.Plan(Stations, null, 1_000_000, 96, null, T0, legs: 0, runs: 6, loopsOnly: true);

        // The ring makes 201,600 in three hops, 67,200 a hop; A ⇄ B makes
        // 76,800 in two, 38,400 a hop.
        Assert.Equal(201_600, plan.Runs[0].Profit);
        Assert.Equal(3, plan.Runs[0].Legs.Count);
        Assert.Equal(76_800, plan.Runs[1].Profit);
    }

    [Fact]
    public void A_loop_not_yet_begun_starts_its_first_lap_at_the_first_station()
    {
        var status = TradeRuns.Progress(Loop(), [], Stations, Kiosk, T0);

        Assert.True(status.Loop);
        Assert.Equal((1, 1, 3), (status.Lap, status.LapHop, status.HopsLeft));
        Assert.Equal(("buy", "Scrap", "A", "B"), (status.Next.Kind, status.Next.Commodity, status.Next.Place, status.Next.To));
        Assert.Equal(["A", "B", "C", "A"], status.Rest!.Stops);
        Assert.True(status.Rest.Loop);
    }

    [Fact]
    public void A_load_aboard_goes_to_the_next_station_on_the_ring_not_the_best_buyer()
    {
        // C pays 1,600 for Scrap and B 1,500: a run sends it to C, a loop
        // keeps to A → B.
        KioskStation[] dearer =
        [
            Stations[0], Stations[1],
            Stations[2] with { Sell = [.. Stations[2].Sell, Q("Scrap", false, 1600)] },
        ];
        var run = TradeRuns.Progress(Loop() with { Loop = false }, [Buy(5, "A", "Scrap", 96, 96_000)], dearer, Kiosk, T0);
        var loop = TradeRuns.Progress(Loop(), [Buy(5, "A", "Scrap", 96, 96_000)], dearer, Kiosk, T0);

        Assert.Equal("C", run.Next.Place);
        Assert.Equal(("sell", "B", 1500.0), (loop.Next.Kind, loop.Next.Place, loop.Next.Price!.Value));
    }

    [Fact]
    public void A_finished_lap_starts_the_next_one_instead_of_ending()
    {
        var trades = new[]
        {
            Buy(5, "A", "Scrap", 96, 96_000), Sell(20, "B", "Scrap", 96, 144_000),
            Buy(22, "B", "Agricium", 96, 192_000), Sell(40, "C", "Agricium", 96, 249_600),
            Buy(42, "C", "Gold", 96, 480_000), Sell(60, "A", "Gold", 96, 576_000),
        };

        var status = TradeRuns.Progress(Loop(), trades, Stations, Kiosk, T0);

        Assert.Equal((2, 1, 3), (status.Lap, status.LapHop, status.HopsLeft));
        Assert.Equal(("buy", "Scrap", "A"), (status.Next.Kind, status.Next.Commodity, status.Next.Place));
        Assert.Equal([201_600.0, 0.0], status.Laps!);
        Assert.Equal(1_201_600, status.Wallet);
    }

    [Fact]
    public void Halfway_round_the_next_hop_starts_where_the_last_delivery_went()
    {
        var trades = new[] { Buy(5, "A", "Scrap", 96, 96_000), Sell(20, "B", "Scrap", 96, 144_000) };

        var status = TradeRuns.Progress(Loop(), trades, Stations, Kiosk, T0);

        Assert.Equal((1, 2, 2), (status.Lap, status.LapHop, status.HopsLeft));
        Assert.Equal(("buy", "Agricium", "B", "C"), (status.Next.Kind, status.Next.Commodity, status.Next.Place, status.Next.To));
        Assert.Equal(["B", "C", "A", "B"], status.Rest!.Stops);
        Assert.Equal([48_000.0], status.Laps!);
    }

    [Fact]
    public void A_lap_ends_at_the_loops_first_station_not_after_so_many_deliveries()
    {
        // An off-ring shuttle first: A → B and B → A (Agricium, which A
        // buys), then Scrap bought at A again. Two deliveries, one of them
        // home: lap 2, and the Scrap aboard is hop 1 of it.
        var trades = new[]
        {
            Buy(5, "A", "Scrap", 96, 96_000), Sell(20, "B", "Scrap", 96, 144_000),
            Buy(22, "B", "Agricium", 96, 192_000), Sell(40, "A", "Agricium", 96, 220_800),
            Buy(45, "A", "Scrap", 96, 96_000),
        };

        var status = TradeRuns.Progress(Loop(), trades, Stations, Kiosk, T0);

        Assert.Equal(("sell", "B"), (status.Next.Kind, status.Next.Place));
        Assert.Equal((2, 1, 3), (status.Lap, status.LapHop, status.HopsLeft));
        Assert.Equal([76_800.0, 0.0], status.Laps!);
    }

    [Fact]
    public void A_small_load_on_a_loop_is_carried_whatever_was_called_worth_flying()
    {
        // C takes 20 SCU of Agricium: thin by a half-hold floor, but the hop
        // to C is flown either way.
        KioskStation[] small =
        [
            Stations[0], Stations[1],
            Stations[2] with { Sell = [Q("Agricium", false, 2600, null, 20)] },
        ];
        var trades = new[] { Buy(5, "A", "Scrap", 96, 96_000), Sell(20, "B", "Scrap", 96, 144_000) };

        var status = TradeRuns.Progress(Loop() with { MinFill = 0.5 }, trades, small, Kiosk, T0);

        Assert.Equal(("buy", "Agricium", 20), (status.Next.Kind, status.Next.Commodity, status.Next.Units));
    }

    [Fact]
    public void A_hop_the_latest_prices_no_longer_pay_for_keeps_its_planned_load()
    {
        // C has stopped buying Agricium for more than B sells it.
        KioskStation[] moved =
        [
            Stations[0], Stations[1],
            Stations[2] with { Sell = [Q("Agricium", false, 1900)] },
        ];
        var trades = new[] { Buy(5, "A", "Scrap", 96, 96_000), Sell(20, "B", "Scrap", 96, 144_000) };

        var status = TradeRuns.Progress(Loop(), trades, moved, Kiosk, T0);

        Assert.Equal(("buy", "Agricium", "B", "C"), (status.Next.Kind, status.Next.Commodity, status.Next.Place, status.Next.To));
    }
}
