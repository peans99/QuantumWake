using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// The commodity kiosk: what a shop stocks, and at what price per what.
/// </summary>
/// <remarks>
/// The frame behind these is not from this install - see
/// <see cref="ScreenKioskFixtures"/> - so what is defended is the reading and
/// the refusals, not any number of this pilot's. The refusals are the point:
/// a price carries the unit it was printed in and is never converted, and the
/// kiosk's abbreviated balance never becomes a figure.
/// </remarks>
public class ScreenKioskTests
{
    private static readonly string[] Commodities =
        ["Hephaestanite", "Corundum", "Titanium", "Carbon", "Dymantium", "Aluminum", "Quartz",
         // As the install's catalogue names them: every ammunition size is "Ship Ammunition".
         "Scrap", "Methane", "Ship Ammunition",
         // The LOCAL MARKET VALUE frames of 6 Dec 2026.
         "Ammonia", "Fluorine", "Waste", "Processed Food", "Hydrogen", "Stims"];

    private static readonly string[] Ships = ["MISC Hull A", "Drake Caterpillar", "Drake Corsair"];

    private static ScreenFrame Read(ScreenTextLine[] lines) =>
        ScreenFrames.Read(lines, [], Ships, Commodities);

    private sealed class Beliefs : IScreenBeliefs
    {
        public (string Id, string Name, string? System)? WhereAt(DateTimeOffset at) => null;
        public (string Id, string Name, string? System)? PlaceNamed(string read) => null;
        public IReadOnlyList<string>? OpenContractsAt(DateTimeOffset at) => null;
        public decimal? LedgerRunningAt(DateTimeOffset at) => null;
        public IReadOnlyList<string> StockParts(string ship) => [];
        public IReadOnlyList<string> FlownShips() => [];
    }

    [Fact]
    public void A_kiosk_is_recognised_with_its_side_its_ship_and_its_hold()
    {
        var frame = Read(ScreenKioskFixtures.BuySide);

        Assert.Equal(ScreenKind.Kiosk, frame.Kind);
        var kiosk = frame.Kiosk!;

        Assert.True(kiosk.Buying);
        Assert.Equal(0, kiosk.CargoUsed);
        Assert.Equal(64, kiosk.CargoCapacity);

        // "usc HULL A" for the MISC Hull A: the name did not read, and is kept
        // as read rather than reached for.
        Assert.Null(kiosk.Ship);
        Assert.Contains("HULL A", kiosk.ShipRead);
    }

    [Fact]
    public void Every_anchored_row_gives_its_commodity_stock_and_state()
    {
        var kiosk = Read(ScreenKioskFixtures.BuySide).Kiosk!;

        Assert.Equal(3, kiosk.Rows.Count);
        Assert.Equal(["Hephaestanite", "Corundum", "Titanium"], kiosk.Rows.Select(r => r.Commodity));
        Assert.All(kiosk.Rows, r => Assert.Equal("SCU", r.QuantityUnit));
        Assert.Equal([5000, 6000, 6000], kiosk.Rows.Select(r => r.Quantity));
        Assert.All(kiosk.Rows, r => Assert.Contains("INVENTORY", r.State));
    }

    /// <summary>
    /// The whole reason this screen is worth reading, and the whole danger of
    /// it: two commodities on one screen priced in different quantities.
    /// </summary>
    [Fact]
    public void A_price_carries_the_unit_it_was_printed_in_and_nothing_converts_it()
    {
        var kiosk = Read(ScreenKioskFixtures.BuySide).Kiosk!;

        var hephaestanite = kiosk.Rows.Single(r => r.Commodity == "Hephaestanite");
        Assert.Equal("UNITS", hephaestanite.PriceUnit);

        // 2.19700002K, the game's own float noise, multiplied by its suffix
        // and not rounded away.
        Assert.Equal(2197, hephaestanite.Price!.Value, precision: 2);

        var corundum = kiosk.Rows.Single(r => r.Commodity == "Corundum");
        Assert.Equal("SCU", corundum.PriceUnit);
        Assert.Equal(296, corundum.Price);
    }

    [Fact]
    public void A_price_the_engine_did_not_return_is_absent_rather_than_borrowed_from_the_row_above()
    {
        var titanium = Read(ScreenKioskFixtures.BuySide).Kiosk!.Rows.Single(r => r.Commodity == "Titanium");

        Assert.Null(titanium.Price);
        Assert.Null(titanium.PriceUnit);
        Assert.Equal(6000, titanium.Quantity);
    }

    /// <summary>
    /// This kiosk rounds the balance. Taking a figure from the rounded one
    /// would give the wallet check a baseline wrong by whatever the
    /// abbreviation hid, and every later drift would inherit it.
    /// </summary>
    [Fact]
    public void An_abbreviated_kiosk_balance_is_kept_as_printed_and_never_becomes_a_number()
    {
        var kiosk = Read(ScreenKioskFixtures.BuySide).Kiosk!;

        Assert.Contains("AUEC", kiosk.BalanceRead);
        Assert.Null(kiosk.Balance);

        // Nor does it reach the wallet check by the other door.
        var frame = Read(ScreenKioskFixtures.BuySide);
        Assert.DoesNotContain(ScreenChecks.Check(frame, DateTimeOffset.UtcNow, new Beliefs(), null),
            c => c.Subject == "Wallet" && c.Verdict == "new");
    }

    /// <summary>
    /// This install's own kiosk, 10 Sep 2026: the balance printed in full, in
    /// the regular face - the first time the figure has read on any screen.
    /// It is the wallet, and it goes through the wallet check like the bar's
    /// would, which is how the Ledger gets a balance at all.
    /// </summary>
    [Fact]
    public void A_balance_printed_in_full_is_the_wallet()
    {
        var frame = Read(ScreenKioskFixtures.OwnBuySide);

        Assert.Equal(ScreenKind.Kiosk, frame.Kind);
        Assert.Equal(2_092_773, frame.Kiosk!.Balance);
        Assert.Equal(2_092_773, frame.Wallet?.Balance);

        var check = Assert.Single(ScreenChecks.Check(frame, DateTimeOffset.UtcNow, new Beliefs(), null),
            c => c.Subject == "Wallet");
        Assert.Equal("new", check.Verdict);
        Assert.Contains("2,092,773", check.Claim);
    }

    /// <summary>
    /// Every shape the two kiosks have printed, and the shapes that must not
    /// pass: a suffix stands for digits that are not there.
    /// </summary>
    [Theory]
    [InlineData("Ä2,092, 773 AUEC", 2_092_773L)]
    [InlineData("¤2,092,773 AUEC", 2_092_773L)]
    [InlineData("2.092.773 aUEC", 2_092_773L)]
    [InlineData("n 512 AUEC", 512L)]
    [InlineData("Ä1.583n AUEC", null)]
    [InlineData("¤1,583M AUEC", null)]
    [InlineData("¤2.1K AUEC", null)]
    [InlineData("2,092,773", null)]
    [InlineData("CURRENT BALANCE:", null)]
    public void Only_a_balance_with_every_digit_on_it_is_a_figure(string read, long? expected)
    {
        Assert.Equal(expected, ScreenFrames.FullFigure(read));
    }

    [Fact]
    public void The_check_reports_a_kiosk_as_new_and_says_the_two_units_are_kept_apart()
    {
        var frame = Read(ScreenKioskFixtures.BuySide);

        var check = Assert.Single(ScreenChecks.Check(frame, DateTimeOffset.UtcNow, new Beliefs(), null),
            c => c.Subject == "Kiosk");

        Assert.Equal("new", check.Verdict);
        Assert.Contains("never carry a shop's price", check.Belief);
        Assert.Contains("never converted", check.Note);
        Assert.Contains("2,197 per UNITS", check.Claim);
    }

    /// <summary>
    /// The pilot's own panel prints a ship and a cargo grid on the very rows
    /// the shop prints its commodities. Reading across both named the cargo
    /// grid as a commodity, at a price.
    /// </summary>
    [Fact]
    public void Nothing_from_the_pilots_own_panel_is_read_as_a_commodity()
    {
        var kiosk = Read(ScreenKioskFixtures.BuySide).Kiosk!;

        Assert.DoesNotContain(kiosk.Rows, r => r.Read.Contains("CARGO", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(kiosk.Rows, r => r.Read.Contains("HULL", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void A_sell_side_kiosk_is_filed_as_one_and_claims_no_rows_it_cannot_read()
    {
        var frame = Read(ScreenKioskFixtures.SellSide);

        Assert.Equal(ScreenKind.Kiosk, frame.Kind);
        Assert.False(frame.Kiosk!.Buying);
        Assert.Empty(frame.Kiosk.Rows);

        // Filed and kept whole, which is what a reader gets written from.
        Assert.Contains("DYMANTIUM", frame.Lines);
        Assert.Equal(576, frame.Kiosk.CargoCapacity);
    }

    /// <summary>
    /// This install's own kiosk, as the 1.2.22 reader takes it: the buy side
    /// (the shop's rows say so, though YOUR INVENTORIES heads the left panel
    /// too), all seven rows, each size its own commodity, and the padded and
    /// dotted figures read whole. The first reader filed it as selling, kept
    /// five rows and priced Methane at 3.312.
    /// </summary>
    [Fact]
    public void This_installs_kiosk_reads_as_the_buy_side_with_every_row()
    {
        var kiosk = Read(ScreenKioskFixtures.OwnBuySide).Kiosk!;

        Assert.True(kiosk.Buying);
        Assert.Equal(ScreenFrames.KioskReader, kiosk.Reader);
        Assert.Equal(
            ["Scrap", "Methane", "Ship Ammunition - Size 1", "Ship Ammunition - Size 2",
             "Ship Ammunition - Size 3", "Ship Ammunition - Size 4", "Ship Ammunition - Size 5"],
            kiosk.Rows.Select(r => r.Commodity));
        Assert.Equal([2040d, 18000, 12000, 12000, 12000, 12000, 12000], kiosk.Rows.Select(r => r.Quantity ?? -1));

        var price = kiosk.Rows.ToDictionary(r => r.Commodity!, r => r.Price);
        Assert.Equal(3312, price["Methane"]);
        Assert.Equal(6868, price["Ship Ammunition - Size 1"]);
        Assert.Equal(7126, price["Ship Ammunition - Size 2"]);
    }

    /// <summary>
    /// ", 641/SCU" was 7,641 with its first group gone. Refused, not taken as
    /// 641: a price short by a thousands group is the plausible wrong answer.
    /// What the frame cannot show - 384 for 7,384, 43,265 for ¤3,265 - is left
    /// for the UEX check in <see cref="KioskPrices"/>.
    /// </summary>
    [Fact]
    public void A_figure_that_opens_on_a_separator_is_refused()
    {
        var kiosk = Read(ScreenKioskFixtures.OwnBuySide).Kiosk!;

        Assert.Null(kiosk.Rows.Single(r => r.Commodity == "Ship Ammunition - Size 4").Price);
        Assert.Equal(384, kiosk.Rows.Single(r => r.Commodity == "Ship Ammunition - Size 3").Price);
        Assert.Equal(43265, kiosk.Rows.Single(r => r.Commodity == "Scrap").Price);
    }

    [Fact]
    public void A_suffix_keeps_the_point_a_decimal_point()
    {
        var hephaestanite = Read(ScreenKioskFixtures.BuySide).Kiosk!.Rows.Single(r => r.Commodity == "Hephaestanite");
        Assert.Equal(2197.00002, hephaestanite.Price!.Value, 3);
    }

    [Fact]
    public void A_screen_merely_saying_commodities_is_not_a_kiosk()
    {
        var frame = Read([new("COMMODITIES", 100, 40, 54), new("WELCOME TO PORT OLISAR", 100, 200, 30)]);

        Assert.NotEqual(ScreenKind.Kiosk, frame.Kind);
    }

    /// <summary>
    /// The LOCAL MARKET VALUE tab, which printed no SHOP QUANTITY and so gave
    /// no rows at all until 1.2.134: Aluminum was on screen at ¤3,500 and the
    /// pilot was told nothing. It is what the counter pays, so the selling side.
    /// </summary>
    [Fact]
    public void The_local_market_value_tab_is_the_selling_side_read_row_by_row()
    {
        var kiosk = Read(ScreenKioskFixtures.MarketAluminum).Kiosk!;

        Assert.False(kiosk.Buying);
        Assert.Equal(["Ammonia", "Aluminum", "Corundum", "Fluorine"], kiosk.Rows.Select(r => r.Commodity));

        var aluminum = kiosk.Rows.Single(r => r.Commodity == "Aluminum");
        Assert.Equal((2564d, "SCU", 3500d, "SCU"), (aluminum.Quantity, aluminum.QuantityUnit, aluminum.Price, aluminum.PriceUnit));
        Assert.EndsWith("INVENTORY", aluminum.State);

        // "o SCU", "Äl, 000" and "Ä4, IOO", as the picture prints them.
        Assert.Equal((0d, 1000d), (kiosk.Rows[0].Quantity, kiosk.Rows[0].Price));
        Assert.Equal(4100d, kiosk.Rows.Single(r => r.Commodity == "Corundum").Price);

        // ".300/SCU" lost Fluorine's leading 1: no price rather than ¤300.
        Assert.Null(kiosk.Rows.Single(r => r.Commodity == "Fluorine").Price);
    }

    /// <summary>
    /// The top of the same list: a heading whose icon read as a letter, and a
    /// price that lost its leading digit and must not be taken.
    /// </summary>
    [Fact]
    public void The_sellable_cargo_list_is_a_kiosk_even_with_a_mark_before_its_heading()
    {
        var frame = Read(ScreenKioskFixtures.MarketSellable);

        Assert.Equal(ScreenKind.Kiosk, frame.Kind);
        Assert.False(frame.Kiosk!.Buying);
        Assert.Equal(
            [("Waste", 450d), ("Processed Food", 1500d), ("Hydrogen", 1100d)],
            frame.Kiosk.Rows.Where(r => r.Price is not null).Select(r => (r.Commodity!, r.Price!.Value)));
        Assert.Null(frame.Kiosk.Rows.Single(r => r.Commodity == "Stims").Price);
        Assert.All(frame.Kiosk.Rows, r => Assert.Equal(0d, r.Quantity));
    }

    /// <summary>
    /// The buy tab still reads as it did: the market tab's rows are only
    /// looked for when no row carries SHOP QUANTITY.
    /// </summary>
    [Fact]
    public void The_buy_tab_is_untouched_by_the_market_tab()
    {
        var kiosk = Read(ScreenKioskFixtures.OwnBuySide).Kiosk!;
        Assert.True(kiosk.Buying);
        Assert.NotEmpty(kiosk.Rows);
    }
}
