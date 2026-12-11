using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// A run as it is flown (1.2.138): deliveries read from the kiosk
/// transactions the log records, and the rest planned again from there.
/// </summary>
public class TradeRunTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 7, 20, 0, 0, TimeSpan.Zero);

    private static KioskQuote Q(string commodity, bool buying, double price, double? stock = null, double? demand = null) =>
        new(commodity, buying, price, stock, T0, 3, 0, null, "unchecked", demand);

    // A sells Scrap, B buys it and sells Agricium, C buys Agricium for more.
    private static readonly KioskStation[] Stations =
    [
        new("A", "Stanton", null, T0, [Q("Scrap", true, 1000, 500)], [Q("Agricium", false, 2400)]),
        new("B", "Stanton", null, T0, [Q("Agricium", true, 2000, 500)], [Q("Scrap", false, 1500)]),
        new("C", "Stanton", null, T0, [], [Q("Agricium", false, 2600, null, 50), Q("Scrap", false, 1200)]),
    ];

    private static KioskLeg Leg(string from, string to, string commodity, double buy, double sell, int units) =>
        new(from, to, commodity, buy, sell, sell - buy, units, units * buy, units * (sell - buy), "hold", null, T0, T0, T0);

    private static TradeRun Run() => new(T0, 100_000, 96, ["A", "B", "C"],
        [Leg("A", "B", "Scrap", 1000, 1500, 96), Leg("B", "C", "Agricium", 2000, 2600, 48)]);

    private static TradeRunTrade Buy(int minutes, string place, string commodity, int units, double amount) =>
        new(T0.AddMinutes(minutes), commodity, place, units, amount, false);

    private static TradeRunTrade Sell(int minutes, string place, string commodity, int units, double amount) =>
        new(T0.AddMinutes(minutes), commodity, place, units, amount, true);

    private static string? Kiosk(string place) => $"Admin - {place}";

    [Fact]
    public void Before_anything_is_bought_the_first_step_is_the_first_hop_with_its_kiosk()
    {
        var status = TradeRuns.Progress(Run(), [], Stations, Kiosk, T0);

        Assert.Equal(("buy", "Scrap", "A", "Admin - A", 96), (status.Next.Kind, status.Next.Commodity, status.Next.Place, status.Next.Kiosk, status.Next.Units));
        Assert.Equal("B", status.Next.To);
        Assert.Equal(2, status.HopsLeft);
        Assert.Equal(100_000, status.Wallet);
    }

    [Fact]
    public void A_load_aboard_is_to_be_sold_where_the_kiosks_pay_most()
    {
        var status = TradeRuns.Progress(Run(), [Buy(5, "A", "Scrap", 96, 96_000)], Stations, Kiosk, T0);

        var load = Assert.Single(status.Aboard);
        Assert.Equal(96, load.Units);
        Assert.Equal(("sell", "B", 1500.0), (status.Next.Kind, status.Next.Place, status.Next.Price!.Value));
        Assert.Equal(4_000, status.Wallet);
    }

    [Fact]
    public void A_hold_sold_box_by_box_is_one_delivery_and_the_rest_is_planned_from_there()
    {
        // Four sells of 24 SCU at B, as the 2026-08-26 log sold a hold.
        var trades = new[]
        {
            Buy(5, "A", "Scrap", 96, 96_000),
            Sell(20, "B", "Scrap", 24, 36_000), Sell(20, "B", "Scrap", 24, 36_000),
            Sell(21, "B", "Scrap", 24, 36_000), Sell(21, "B", "Scrap", 24, 36_000),
        };

        var status = TradeRuns.Progress(Run(), trades, Stations, Kiosk, T0);

        var delivery = Assert.Single(status.Delivered);
        Assert.Equal(("Scrap", "A", "B", 96, 48_000.0), (delivery.Commodity, delivery.From, delivery.To, delivery.Units, delivery.Profit!.Value));
        Assert.Empty(status.Aboard);
        Assert.Equal(148_000, status.Wallet);
        Assert.Equal(1, status.HopsLeft);
        Assert.Equal("B", status.Position);

        // Planned again with 148,000: C pays 2,600 for Agricium but takes 50
        // SCU, so the load is 50, not the 48 the plan was sized for.
        Assert.Equal(("buy", "Agricium", "B", 50, "C"), (status.Next.Kind, status.Next.Commodity, status.Next.Place, status.Next.Units, status.Next.To));
        Assert.Equal("demand", status.Rest!.Legs[0].LimitedBy);
    }

    [Fact]
    public void A_load_no_kiosk_has_a_price_for_falls_back_to_where_the_plan_sold_it()
    {
        // Bought somewhere off the plan: no station read buys Gold.
        var run = Run() with { Legs = [Leg("A", "C", "Gold", 5000, 6000, 10)] };
        var status = TradeRuns.Progress(run, [Buy(5, "A", "Gold", 10, 50_000)], Stations, Kiosk, T0);

        Assert.Equal(("sell", "C", "Admin - C", 6000.0), (status.Next.Kind, status.Next.Place, status.Next.Kiosk, status.Next.Price!.Value));
    }

    [Fact]
    public void What_is_left_aboard_after_a_sale_can_be_sold_where_the_pilot_stands()
    {
        // The 2026-12-07 shape: bought at A, most of it sold at B, the rest
        // still aboard at B - and B is the best buyer.
        var trades = new[] { Buy(5, "A", "Scrap", 96, 96_000), Sell(20, "B", "Scrap", 60, 90_000) };

        var status = TradeRuns.Progress(Run(), trades, Stations, Kiosk, T0);

        Assert.Equal(36, Assert.Single(status.Aboard).Units);
        Assert.Equal(("sell", "B"), (status.Next.Kind, status.Next.Place));
    }

    [Fact]
    public void A_load_off_the_plan_left_aboard_goes_back_where_it_sold_on_this_run()
    {
        // 2026-12-07: 1,408 SCU of Ammonia sold at Everus Harbor and 224
        // still aboard; no kiosk read there showed Ammonia and the plan was
        // for Aluminum.
        var trades = new[] { Buy(5, "A", "Ammonia", 100, 78_000), Sell(20, "B", "Ammonia", 80, 85_000) };

        var status = TradeRuns.Progress(Run(), trades, Stations, Kiosk, T0);

        Assert.Equal(("sell", "B", 20), (status.Next.Kind, status.Next.Place, status.Next.Units));
        Assert.Equal(1062.5, status.Next.Price);
    }

    [Fact]
    public void A_sale_of_cargo_aboard_before_the_run_has_no_profit_to_claim()
    {
        var status = TradeRuns.Progress(Run(), [Sell(3, "B", "Scrap", 10, 15_000)], Stations, Kiosk, T0);

        var delivery = Assert.Single(status.Delivered);
        Assert.Null(delivery.Profit);
        Assert.Equal(0, status.Realized);
        Assert.Equal(115_000, status.Wallet);
    }

    [Fact]
    public void Every_planned_hop_delivered_is_a_finished_run()
    {
        var trades = new[]
        {
            Buy(5, "A", "Scrap", 96, 96_000), Sell(20, "B", "Scrap", 96, 144_000),
            Buy(25, "B", "Agricium", 50, 100_000), Sell(45, "C", "Agricium", 50, 130_000),
        };

        var status = TradeRuns.Progress(Run(), trades, Stations, Kiosk, T0);

        Assert.Equal("done", status.Next.Kind);
        Assert.Equal(78_000, status.Realized);
        Assert.Equal(2, status.Delivered.Count);
    }

    [Fact]
    public void Trades_before_the_run_began_are_not_its_own()
    {
        var status = TradeRuns.Progress(Run(), [Buy(-30, "A", "Scrap", 96, 96_000)], Stations, Kiosk, T0);

        Assert.Empty(status.Aboard);
        Assert.Equal("buy", status.Next.Kind);
    }

    [Fact]
    public void The_store_keeps_the_run_across_a_restart()
    {
        var dir = Path.Combine(Path.GetTempPath(), "qw-run-" + Guid.NewGuid().ToString("N"));
        try
        {
            new TradeRunStore(dir).Start(Run());
            var again = new TradeRunStore(dir).Current!;
            Assert.Equal(2, again.Legs.Count);
            Assert.Equal("Agricium", again.Legs[1].Commodity);

            new TradeRunStore(dir).Clear();
            Assert.Null(new TradeRunStore(dir).Current);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
