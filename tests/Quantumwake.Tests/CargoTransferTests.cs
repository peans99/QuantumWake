using Quantumwake.Core;
using Quantumwake.Core.State;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// 1.2.145: the hangar's cargo transfer clock, read off the kiosk's
/// confirmation and the Fleet Manager - the log writes the purchase and
/// nothing after it.
/// </summary>
/// <remarks>
/// Both frames are this install's, 15 Dec 2026, as the ONNX engine read them:
/// 1,728 SCU of Agricultural Supplies bought at 22:11:42 by the log for the
/// Drake Ironclad at Port Tressler. The kiosk said 00:10:51 at 22:11:50, the
/// Fleet Manager 7m 18s at 22:15:24; both end at 22:22:41-42.
/// </remarks>
public class CargoTransferTests
{
    private static readonly string[] Ships =
        ["Drake Cutlass Red", "Drake Golem", "Drake Ironclad", "Drake Ironclad Assault", "MISC Fortune", "MISC Hull B", "MISC Starfarer"];

    private static readonly string[] Commodities = ["Copper", "Agricultural Supplies", "Dynaflex", "Ammonia"];

    private static readonly TimeSpan Toronto = TimeSpan.FromHours(-5);
    private static readonly DateTimeOffset KioskAt = new(2026, 12, 15, 22, 11, 50, Toronto);
    private static readonly DateTimeOffset FleetAt = new(2026, 12, 15, 22, 15, 24, Toronto);

    private static ScreenFrame Read(ScreenTextLine[] lines) => ScreenFrames.Read(lines, [], Ships, Commodities);

    private static ScreenSighting Sighting(ScreenFrame frame, DateTimeOffset at, string shot = "shot.jpg") =>
        new(shot, at, frame.Kind, "", [], null, null, null, frame.Wallet, frame.Lines, 0,
            Fleet: frame.Fleet, Kiosk: frame.Kiosk, Clock: frame.Clock);

    [Fact]
    public void The_kiosk_confirmation_reads_its_pending_transfer_clock()
    {
        var frame = Read(Frames.KioskPendingTransfer);

        Assert.Equal(ScreenKind.Kiosk, frame.Kind);
        Assert.Equal(new TimeSpan(0, 10, 51), frame.Clock!.Pending);
        Assert.Equal("Drake Ironclad", frame.Clock.Ship);
        Assert.Null(frame.Clock.Estimate);
    }

    [Fact]
    public void A_kiosk_with_no_confirmation_on_it_has_no_clock()
    {
        var lines = Frames.KioskPendingTransfer
            .Where(l => l.Text is not ("ITEMS PENDING TRANSFER" or "00:10:51" or "TRANSACTION COMPLETE" or "SUCCESS" or "ACCEPT"))
            .ToArray();

        var frame = Read(lines);

        Assert.Equal(ScreenKind.Kiosk, frame.Kind);
        Assert.Null(frame.Clock);
    }

    [Theory]
    [InlineData("00:10:51", 0, 10, 51)]
    [InlineData("O0:10:51", 0, 10, 51)]
    [InlineData("01:02:03", 1, 2, 3)]
    [InlineData("0:09:5", null, null, null)]
    [InlineData("00:61:00", null, null, null)]
    [InlineData("ACCEPT", null, null, null)]
    public void The_kiosk_clock_reads_only_as_hours_minutes_and_seconds(string text, int? h, int? m, int? s)
    {
        Assert.Equal(h is null ? null : new TimeSpan(h.Value, m!.Value, s!.Value), ScreenFrames.ClockFigure(text));
    }

    [Fact]
    public void The_fleet_manager_reads_a_ship_being_loaded_with_its_clock()
    {
        var frame = Read(Frames.FleetLoading);

        Assert.Equal(ScreenKind.Fleet, frame.Kind);
        var ironclad = frame.Fleet!.Ships.Single(r => r.Ship == "Drake Ironclad");

        // The INFO cell wraps over four lines, the first of them above the
        // name: all four are the row's.
        Assert.Equal("Processing Automated Cargo Transaction", ironclad.State);
        Assert.True(ironclad.Transferring);
        Assert.Equal("7m 18s", ironclad.Status);
        Assert.Equal(new TimeSpan(0, 7, 18), ironclad.Left);
        Assert.Equal("Port Tressler", ironclad.Location);
        Assert.Equal("Heavy Freight", ironclad.Focus);
        Assert.Equal(2200, ironclad.Cargo);

        // Its neighbours keep their own cells: the Golem's two-line focus and
        // station stay with the Golem, and a "--" status is no clock.
        var golem = frame.Fleet.Ships.Single(r => r.Ship == "Drake Golem");
        Assert.Equal("Stored", golem.State);
        Assert.Equal("Seraphim Station", golem.Location);
        Assert.Equal("Starter/Light Mining", golem.Focus);
        Assert.Null(golem.Status);
        Assert.False(golem.Transferring);

        var fortune = frame.Fleet.Ships.Single(r => r.Ship == "MISC Fortune");
        Assert.Equal("Deliverable", fortune.State);
        Assert.Null(fortune.Left);
    }

    [Theory]
    [InlineData("7m 18s", 0, 7, 18)]
    [InlineData("7m18s", 0, 7, 18)]
    [InlineData("1h 4m", 1, 4, 0)]
    [InlineData("45s", 0, 0, 45)]
    [InlineData("--", null, null, null)]
    [InlineData("", null, null, null)]
    [InlineData("Stored", null, null, null)]
    public void The_fleet_status_countdown_reads_as_hours_minutes_and_seconds(string text, int? h, int? m, int? s)
    {
        Assert.Equal(h is null ? null : new TimeSpan(h.Value, m!.Value, s!.Value), ScreenFrames.Countdown(text));
    }

    [Fact]
    public void The_kiosk_and_the_fleet_manager_time_one_transfer_and_agree()
    {
        var dir = Directory.CreateTempSubdirectory("qw-transfer-").FullName;
        try
        {
            var book = new CargoTransferBook(dir);

            Assert.True(book.Record(KioskAt, Sighting(Read(Frames.KioskPendingTransfer), KioskAt)));
            book.Record(FleetAt, Sighting(Read(Frames.FleetLoading), FleetAt));

            var transfer = Assert.Single(book.All());
            Assert.Equal(2, transfer.Reads);
            Assert.Equal("Drake Ironclad", transfer.Ship);
            Assert.Equal("Port Tressler", transfer.Place);
            Assert.Equal("fleet", transfer.Source);
            Assert.Equal(KioskAt, transfer.FirstReadAt);
            Assert.Equal(new DateTimeOffset(2026, 12, 15, 22, 22, 42, Toronto), transfer.EndsAt);

            // Kept on disk, so a restart mid-load still knows when it ends.
            var again = Assert.Single(new CargoTransferBook(dir).All());
            Assert.Equal(transfer.EndsAt, again.EndsAt);

            // Running until its end, then listed as done for a while, then gone.
            Assert.Single(book.Current(transfer.EndsAt.AddMinutes(-1)));
            Assert.Single(book.Current(transfer.EndsAt.AddMinutes(10)));
            Assert.Empty(book.Current(transfer.EndsAt + CargoTransferBook.Linger + TimeSpan.FromSeconds(1)));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void Another_ship_is_another_transfer_and_a_later_clock_for_the_same_ship_replaces_it()
    {
        var dir = Directory.CreateTempSubdirectory("qw-transfer-").FullName;
        try
        {
            var book = new CargoTransferBook(dir);
            var at = KioskAt;

            book.Record(at, new CargoTransferSighting(TimeSpan.FromMinutes(10), "Drake Ironclad", null, "kiosk"));
            book.Record(at, new CargoTransferSighting(TimeSpan.FromMinutes(10), "MISC Hull B", null, "kiosk"));
            Assert.Equal(2, book.All().Count);

            // A frame that misread a digit is put right by the next one: the
            // same ship's clock is the newer word.
            book.Record(at.AddSeconds(30), new CargoTransferSighting(TimeSpan.FromMinutes(4), "Drake Ironclad", null, "fleet"));
            var ironclad = book.All().Single(t => t.Ship == "Drake Ironclad");
            Assert.Equal(at.AddSeconds(30) + TimeSpan.FromMinutes(4), ironclad.EndsAt);

            // Without a ship on the frame, only a clock ending within a breath
            // of a running one is that one.
            book.Record(at.AddSeconds(2), new CargoTransferSighting(TimeSpan.FromSeconds(598), null, null, "kiosk"));
            Assert.Equal(2, book.All().Count);
            book.Record(at.AddSeconds(2), new CargoTransferSighting(TimeSpan.FromMinutes(30), null, null, "kiosk"));
            Assert.Equal(3, book.All().Count);

            // Once a transfer has finished, the same ship's next clock is a new one.
            book.Record(at.AddMinutes(20), new CargoTransferSighting(TimeSpan.FromMinutes(5), "Drake Ironclad", null, "kiosk"));
            Assert.Equal(2, book.All().Count(t => t.Ship == "Drake Ironclad"));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void A_screenshot_of_either_screen_feeds_the_book_and_a_live_frame_is_left_to_the_live_reader()
    {
        var dir = Directory.CreateTempSubdirectory("qw-transfer-").FullName;
        try
        {
            var store = new ScreenReadingStore(dir);

            store.Add(Sighting(Read(Frames.KioskPendingTransfer), KioskAt, "ScreenShot-2026-12-15_22-11-50-7A1.jpg"));
            Assert.Single(store.Transfers.All());

            // The live reader records every frame itself; a kept one is not counted twice.
            store.Add(Sighting(Read(Frames.FleetLoading), FleetAt, "live-20261216-031524"));
            Assert.Equal(1, store.Transfers.All()[0].Reads);
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    [Fact]
    public void The_purchase_that_started_the_clock_names_the_cargo()
    {
        var bought = new CommodityTrade(new DateTimeOffset(2026, 12, 15, 22, 11, 42, Toronto), "SCShop_Admin_lt_base_g",
            1937170m, 1728, false, null, "9c09556c-a9c7-4af8-893d-7a3cd6152746");
        var earlier = bought with { At = bought.At.AddHours(-1), Quantity = 96 };

        Assert.Equal(bought, NowTransfer.TradeFor(KioskAt, [earlier, bought]));
        // The Fleet Manager read later still finds it, within the quarter hour.
        Assert.Equal(bought, NowTransfer.TradeFor(FleetAt, [earlier, bought]));
        // A clock first read an hour after any purchase names no cargo.
        Assert.Null(NowTransfer.TradeFor(KioskAt.AddHours(2), [earlier, bought]));

        var transfer = new CargoTransfer(KioskAt, FleetAt, new DateTimeOffset(2026, 12, 15, 22, 22, 42, Toronto),
            "Drake Ironclad", "Port Tressler", "fleet", 2);
        var now = Assert.Single(NowTransfer.From([transfer], FleetAt, [bought], _ => "Agricultural Supplies"));
        Assert.Equal(438, now.Left);
        Assert.False(now.Done);
        Assert.Equal("Agricultural Supplies", now.Commodity);
        Assert.Equal(1728, now.Scu);
        Assert.False(now.Sell);

        var done = Assert.Single(NowTransfer.From([transfer], transfer.EndsAt.AddSeconds(5), [bought], _ => null));
        Assert.Equal(0, done.Left);
        Assert.True(done.Done);
    }

    /// <summary>
    /// What Windows' engine made of the confirmation at 22:44:51: the heading,
    /// misspelt, and no clock - nor anything of the kiosk behind it. The texts
    /// are its; the positions are the ONNX read's of the same dialog on the
    /// 22:11:50 frame, since the reading log keeps text and not boxes.
    /// </summary>
    private static readonly ScreenTextLine[] WindowsConfirmation =
    [
        new("TRANSACTION COMPLETE", 1584, 604, 17),
        new("SUCCESS", 1634, 637, 27),
        new("ITENS PENDING TRANSFER", 1586, 689, 14),
        new("ACCEPT", 1668, 793, 18),
        new("78%", 610, 1347, 24),
    ];

    [Fact]
    public void A_confirmation_read_without_its_clock_is_no_clock_but_is_looked_at_again()
    {
        var frame = Read(WindowsConfirmation);
        Assert.Equal(ScreenKind.Unknown, frame.Kind);
        Assert.Null(frame.Clock);

        ScreenPatch? asked = null;
        var lines = CargoClockSecondLook.TakeAsync(WindowsConfirmation, (patch, _, _) =>
        {
            asked = patch;
            return Task.FromResult<IReadOnlyList<ScreenTextLine>>([new("00:10:53", 1640, 716, 22), new("ACCEPT", 1668, 793, 18)]);
        }).GetAwaiter().GetResult();

        // Under the heading, not over the whole frame.
        Assert.NotNull(asked);
        Assert.True(asked!.Top > 689 && asked.Top < 716);

        var again = Read([.. lines]);
        Assert.Equal(new TimeSpan(0, 10, 53), again.Clock!.Pending);
        Assert.Equal(ScreenKind.Unknown, again.Kind);
    }

    [Fact]
    public void A_confirmation_whose_clock_read_is_not_looked_at_twice()
    {
        var asked = false;
        var lines = CargoClockSecondLook.TakeAsync(Frames.KioskPendingTransfer, (_, _, _) =>
        {
            asked = true;
            return Task.FromResult<IReadOnlyList<ScreenTextLine>>([]);
        }).GetAwaiter().GetResult();

        Assert.False(asked);
        Assert.Same(Frames.KioskPendingTransfer, lines);
    }

    /// <summary>
    /// The kiosk's estimate before the sale, as Windows' engine read it on
    /// the live frame of 22:44:14: "UNLOADING TINE 00:" and "10:55" as two
    /// lines. Positions are not kept in the reading log; these put the two
    /// on one row, the label left of the figure.
    /// </summary>
    [Theory]
    [InlineData("UNLOADING TINE 00:", "10:55", true)]
    [InlineData("UNLOADING TIME", "00:10:55", true)]
    [InlineData("LOADING TIME 00:", "10:55", false)]
    public void The_kiosk_estimate_is_read_across_the_two_lines_it_comes_in(string label, string figure, bool unloading)
    {
        ScreenTextLine[] lines =
        [
            .. Frames.KioskPendingTransfer.Where(l => !l.Text.Contains("PENDING") && l.Text != "00:10:51"),
            new("EST.", 2120, 900, 18),
            new(label, 2160, 900, 18),
            new(figure, 2380, 900, 18),
        ];

        var clock = Read(lines).Clock!;

        Assert.Equal(new TimeSpan(0, 10, 55), clock.Estimate);
        Assert.Equal(unloading, clock.Unloading);
        Assert.Null(clock.Pending);
        Assert.Equal("Drake Ironclad", clock.Ship);
    }

    [Fact]
    public void The_estimate_starts_the_clock_when_the_log_writes_the_sale_and_the_confirmation_agrees()
    {
        var dir = Directory.CreateTempSubdirectory("qw-transfer-").FullName;
        try
        {
            var book = new CargoTransferBook(dir);
            var estimateAt = new DateTimeOffset(2026, 12, 15, 22, 44, 14, Toronto);
            var soldAt = new DateTimeOffset(2026, 12, 15, 22, 44, 48, Toronto);

            book.RecordEstimate(new CargoTransferEstimate(estimateAt, new TimeSpan(0, 10, 55), true, "Drake Ironclad"));

            // A purchase is not the sale the estimate was for.
            Assert.False(book.Start(soldAt, sell: false));
            Assert.True(book.Start(soldAt, sell: true));
            Assert.False(book.Start(soldAt, sell: true));

            var started = Assert.Single(book.All());
            Assert.Equal("estimate", started.Source);
            Assert.Equal(new DateTimeOffset(2026, 12, 15, 22, 55, 43, Toronto), started.EndsAt);

            // The confirmation, read again up close, names no ship and lands a
            // second away: the same transfer.
            var shot = new DateTimeOffset(2026, 12, 15, 22, 44, 51, Toronto);
            book.Record(shot, new CargoTransferSighting(new TimeSpan(0, 10, 53), null, null, "kiosk"));
            var transfer = Assert.Single(book.All());
            Assert.Equal(2, transfer.Reads);
            Assert.Equal("Drake Ironclad", transfer.Ship);
            Assert.Equal(new DateTimeOffset(2026, 12, 15, 22, 55, 44, Toronto), transfer.EndsAt);

            // An estimate read longer ago than a pilot stands at a kiosk starts nothing.
            Assert.Null(book.EstimateFor(estimateAt + CargoTransferBook.EstimateLead + TimeSpan.FromMinutes(1), true));
        }
        finally { Directory.Delete(dir, recursive: true); }
    }

    private static class Frames
    {
        /// <summary>ScreenShot-2026-12-15_22-11-50-7A1.jpg</summary>
        public static readonly ScreenTextLine[] KioskPendingTransfer =
        [
            new("CURRENT BALANCE:", 2382, 178, 23),
            new("COMMODITIES", 836, 196, 37),
            new("1,328,975 AUEC", 2416, 207, 24),
            new("SHOP INVENTORY", 2112, 275, 23),
            new("YOUR INVENTORIES", 807, 302, 21),
            new("BUY", 2127, 323, 28),
            new("LOCAL MARKET VALUE", 2305, 325, 24),
            new("DRAKE IRONCLAD", 820, 348, 21),
            new("HIGH INVENTORY", 2200, 393, 21),
            new("SELECT SUB-CATEGORY", 818, 406, 18),
            new("3,109/SCU", 2505, 412, 22),
            new("AVAILABLE CARGO SIZE [SCU]", 2384, 447, 18),
            new("0/16SCU", 1174, 462, 23),
            new("CARGO CAPACITY", 788, 463, 18),
            new("8 16", 2544, 478, 20),
            new("4", 2497, 481, 17),
            new("IN DEMAND", 792, 542, 19),
            new("COPPER", 2208, 548, 29),
            new("SHOP OUANTITY", 2491, 548, 20),
            new("101 SCU", 2521, 568, 27),
            new("ERY LOW INVENTORY", 2213, 579, 21),
            new("NO DEMAND", 791, 580, 23),
            new("3.198/sCU", 2503, 598, 23),
            new("TRANSACTION COMPLETE", 1584, 604, 17),
            new("CANNOT SELL", 790, 617, 25),
            new("AVAILABLE CARGO SIZE [SCU]", 2384, 633, 21),
            new("SUCCESS", 1634, 637, 27),
            new("8 16 2432", 2457, 662, 29),
            new("ITEMS PENDING TRANSFER", 1586, 689, 14),
            new("00:10:51", 1640, 716, 22),
            new("SHOP QUANTITY", 2492, 735, 21),
            new("GRICULTURAL", 2214, 736, 28),
            new("4,272 SCU", 2495, 759, 24),
            new("DUPPLIES", 2208, 764, 29),
            new("1.122/SCU", 2503, 787, 23),
            new("ACCEPT", 1668, 793, 18),
            new("IGH INVENTORY", 2213, 796, 22),
            new("AVAILABLE CARGO SIZE [SCU]", 2385, 830, 21),
            new("8 16 24 32", 2456, 862, 26),
            new("PYNAFLEX", 2206, 933, 29),
            new("SHOP OUANTITY", 2492, 934, 20),
            new("3,000 SCU", 2495, 956, 23),
            new("INVENTORY", 2239, 964, 23),
            new("1.716/SCU", 2504, 985, 23),
            new("AVAILABLE CARGO SIZE (SCU)", 2384, 1019, 23),
            new("162432", 2495, 1050, 30),
            new("AMMONIA", 2204, 1121, 31),
            new("SHOP OUANTITY", 2495, 1124, 20),
            new("12,000 SCU", 2487, 1143, 30),
            new("HAK INVENTORY", 2206, 1153, 23),
            new("783/SCU", 2528, 1176, 21),
            new("F", 593, 1282, 47),
            new("94%", 610, 1347, 24),
            new("86%", 486, 1352, 24),
        ];
    
        /// <summary>ScreenShot-2026-12-15_22-15-24-C3F.jpg</summary>
        public static readonly ScreenTextLine[] FleetLoading =
        [
            new("FLEET MANAGER", 806, 256, 35),
            new("SHOW LOCAL UEHICLES", 1427, 265, 18),
            new("CAPACITY [1/25]", 1879, 265, 21),
            new("SEARCH", 2176, 270, 17),
            new("UEHICLE", 755, 349, 24),
            new("LOCATION", 1201, 351, 23),
            new("INFO", 1478, 352, 22),
            new("STATUS", 1674, 352, 23),
            new("FOCUS", 1932, 352, 24),
            new("CARGO", 2137, 353, 23),
            new("CREW", 2293, 354, 22),
            new("ACTIONS", 2475, 354, 23),
            new("Drake Cutlass Red", 754, 406, 23),
            new("Baijini Point", 1206, 407, 24),
            new("Stored", 1471, 407, 20),
            new("Medical", 1939, 408, 19),
            new("12", 2180, 409, 18),
            new("2", 2334, 409, 19),
            new("Claim", 2522, 448, 18),
            new("Seraphim", 1224, 550, 24),
            new("Starter/Light", 1888, 550, 24),
            new("Drake Golem", 752, 564, 21),
            new("Stored", 1471, 565, 19),
            new("32", 2180, 565, 19),
            new("Station", 1238, 580, 20),
            new("Mining", 1948, 580, 24),
            new("Claim", 2524, 605, 17),
            new("Processing", 1440, 680, 24),
            new("Automated", 1443, 710, 19),
            new("X", 2616, 718, 12),
            new("7m 18s", 1696, 724, 20),
            new("Heavy Freight", 1897, 724, 24),
            new("2200", 2165, 724, 19),
            new("Port Tressler", 1193, 725, 20),
            new("Drake Ironclad", 751, 726, 19),
            new("Cargo", 1477, 740, 24),
            new("Insure", 2452, 751, 24),
            new("Cargo", 2591, 751, 25),
            new("Transaction", 1434, 769, 20),
            new("Transfer", 2572, 771, 21),
            new("Loadout", 2443, 774, 18),
            new("16", 2185, 880, 20),
            new("Light Salvage", 1900, 881, 25),
            new("Deliverable", 1440, 883, 19),
            new("MISc Fortune", 749, 884, 21),
            new("Deliver", 2518, 919, 18),
            new("Medium", 1943, 1025, 20),
            new("2", 2341, 1038, 19),
            new("512", 2176, 1039, 20),
            new("Ruin Station", 1201, 1043, 20),
            new("Stored", 1470, 1043, 19),
            new("MISC HuII B", 747, 1046, 23),
            new("Freight", 1944, 1055, 24),
            new("Claim", 2531, 1077, 18),
            new("Heavy", 1955, 1185, 25),
            new("201", 2176, 1198, 15),
            new("MISC Cta", 744, 1207, 14),
            new("Pe", 603, 1298, 17),
            new("92%", 610, 1345, 23),
            new("84%", 485, 1351, 29),
        ];
    }
}
