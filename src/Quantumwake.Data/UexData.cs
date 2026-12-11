using Quantumwake.Core;
using System.Net.Http.Json;
using System.Text.Json;

namespace Quantumwake.Data;

/// <summary>Best known prices for one commodity, from UEX community reports.</summary>
public sealed record UexPrice(
    decimal BestSell,
    string? BestSellTerminal,
    decimal BestBuy,
    string? BestBuyTerminal,
    int Terminals)
{
    /// <summary>15-day average sell across terminals, for trend context.</summary>
    public decimal AvgSell { get; init; }

    /// <summary>
    /// When UEX last saw the best-sell price reported - the age a trader
    /// judges the number by. Null on caches digested before the field existed.
    /// </summary>
    public DateTimeOffset? SeenAt { get; init; }
}

/// <summary>One commodity's price at one terminal.</summary>
/// <param name="BuyScu">Stock available to buy, SCU. 0 on caches digested before the field existed.</param>
/// <param name="SellScu">Demand the terminal accepts when selling to it, SCU. Same caveat.</param>
/// <param name="Seen">Unix seconds of UEX's date_modified for this row. 0 on older caches.</param>
public sealed record UexMarketRow(
    int TerminalId, string Terminal, decimal Buy, decimal Sell, decimal BuyScu = 0, decimal SellScu = 0,
    long Seen = 0);

/// <summary>One commodity's price and stock at one counter, at one moment.</summary>
/// <param name="Sell">What the counter pays you per SCU; 0 when it does not buy.</param>
/// <param name="Buy">What it charges you per SCU; 0 when it does not sell.</param>
/// <param name="Demand">SCU it will still take off you.</param>
/// <param name="Stock">SCU it has on the shelf.</param>
public sealed record UexHistoryPoint(
    DateTimeOffset At, decimal Sell, decimal Buy, decimal Demand, decimal Stock);

/// <summary>One counter's history for one commodity, oldest first.</summary>
public sealed record UexTerminalHistory(
    int TerminalId, string Terminal, IReadOnlyList<UexHistoryPoint> Points);

/// <summary>
/// What a commodity has been doing lately, across a sample of its counters.
/// </summary>
/// <param name="Sampled">Counters actually fetched.</param>
/// <param name="Terminals">Counters trading it at all - the sample's denominator.</param>
public sealed record UexHistory(
    string Commodity,
    int Sampled,
    int Terminals,
    IReadOnlyList<UexTerminalHistory> Series);

/// <summary>Cheapest in-game purchase of a vehicle.</summary>
public sealed record UexVehiclePrice(decimal Price, string Terminal);

/// <summary>One item's buy price at one terminal - where a part is stocked.</summary>
public sealed record UexItemRow(string Terminal, decimal Buy);

/// <summary>One UEX-priced haul, with its reported availability kept separate from its estimate.</summary>
/// <param name="Units">SCU used for the estimated outlay and profit, after every known cap.</param>
/// <param name="DesiredUnits">SCU the hold and wallet would target before market availability.</param>
/// <param name="Availability">Whether both sides reported a full load, a partial load, or an unknown capacity.</param>
public sealed record UexRoute(
    string Commodity,
    string BuyAt,
    decimal BuyPrice,
    string SellAt,
    decimal SellPrice,
    decimal MarginPerScu,
    decimal Units,
    decimal Profit,
    decimal Outlay,
    string LimitedBy,
    decimal DesiredUnits,
    decimal? BuyStockScu,
    decimal? SellDemandScu,
    string BuyAvailability,
    string SellAvailability,
    string Availability,
    DateTimeOffset? BuySeenAt,
    DateTimeOffset? SellSeenAt,
    string Freshness,
    IReadOnlyList<UexRouteFallback> FallbackSells);

/// <summary>A less lucrative buyer for the same load when the first choice fails.</summary>
public sealed record UexRouteFallback(
    string Terminal,
    decimal SellPrice,
    decimal? DemandScu,
    DateTimeOffset? SeenAt,
    string Freshness);

/// <summary>A two-leg commodity circuit that returns to the terminal where it began.</summary>
public sealed record UexCircuit(
    UexRoute Outbound,
    string ReturnCommodity,
    string ReturnBuyAt,
    decimal ReturnBuyPrice,
    string ReturnSellAt,
    decimal ReturnSellPrice,
    decimal ReturnUnits,
    decimal ReturnProfit);

/// <summary>A buy-here, sell-there margin from one starting terminal.</summary>
public sealed record UexOpportunity(
    string Commodity,
    decimal BuyHere,
    decimal SellThere,
    string SellTerminal,
    decimal MarginPerScu);

/// <summary>One row this install could report to UEX: a real logged sale.</summary>
/// <param name="TerminalId">The matched UEX terminal, or null when the place could not be matched.</param>
public sealed record UexPushRow(
    DateTimeOffset At,
    string Commodity,
    string Place,
    decimal UnitPrice,
    int Scu,
    int? CommodityId,
    int? TerminalId,
    string? TerminalName);

/// <summary>
/// The optional UEX integration: live crowd-sourced prices in, and - with the
/// user's own UEX credentials - this install's logged sale prices back out.
/// </summary>
/// <remarks>
/// <para>
/// A third party, and a different kind of data: where scunpacked is the game's
/// own static tables, UEX is crowd-sourced market state that goes stale in
/// hours. Both directions are opt-in and off by default. Reading fetches one
/// public endpoint on the user's click; reporting requires the user's own UEX
/// application token and secret key, pasted into Settings and stored only in
/// local app data, and every push is an explicit button press showing what
/// will be sent first.
/// </para>
/// <para>
/// The push is the interesting half: every kiosk sale in Game.log carries an
/// exact unit price at a known terminal and time, which is precisely what UEX
/// datarunners type in by hand. A log-reading app can contribute the numbers
/// it already has.
/// </para>
/// </remarks>
public sealed class UexData
{
    public const string PricesUrl = "https://api.uexcorp.space/2.0/commodities_prices_all";
    public const string TerminalsUrl = "https://api.uexcorp.space/2.0/terminals?type=commodity";
    public const string SubmitUrl = "https://api.uexcorp.space/2.0/data_submit";
    public const string VehiclePricesUrl = "https://api.uexcorp.space/2.0/vehicles_purchases_prices_all";
    public const string ItemPricesUrl = "https://api.uexcorp.space/2.0/items_prices_all";

    /// <summary>
    /// Per-counter price and stock history. Takes id_terminal and id_commodity
    /// and serves nothing without the first, which is why a commodity-wide
    /// trend has to be sampled rather than simply asked for.
    /// </summary>
    public const string PriceHistoryUrl = "https://api.uexcorp.space/2.0/commodities_prices_history";

    /// <summary>
    /// How long a fetched history is reused. Long, because these move on the
    /// scale of days and the alternative is a burst of requests every time
    /// somebody clicks back into a commodity.
    /// </summary>
    public static readonly TimeSpan HistoryFreshFor = TimeSpan.FromHours(6);

    /// <summary>
    /// Fetched histories, with the sample size each was taken at.
    /// </summary>
    /// <remarks>
    /// The size is kept because two callers want different ones: the Market
    /// panel's strip asks for a counter or two, the commodity page asks for
    /// eight. Without it the strip would poison the page's cache with a thinner
    /// answer than it asked for. A cached sample serves any request no larger
    /// than itself, so opening the page first makes the strip free.
    /// </remarks>
    private readonly Dictionary<string, (DateTimeOffset At, int PerSide, UexHistory History)> _historyCache =
        new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Guards the swap between a fetched table and the one in use.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Held around the commit and around Disable, never across a network call.
    /// The tables are replaced wholesale rather than edited, so a reader taking
    /// one of them without the lock gets a whole table rather than a
    /// half-written one - reference assignment is atomic.
    /// </para>
    /// <para>
    /// What that does <em>not</em> buy, and it is worth being straight about:
    /// the query methods read these fields without the lock, so one that
    /// touches two of them - <see cref="ItemMarket"/> reads both the item map
    /// and the price matrix - can pair a table from before a refresh with one
    /// from after. There is no read barrier either. The consequence is a list
    /// that briefly mixes two snapshots taken hours apart, which is within the
    /// error a crowd-sourced price already carries; locking every read to avoid
    /// it would cost more than it is worth. Anything where that would matter
    /// belongs inside the lock, as the history cache is.
    /// </para>
    /// </remarks>
    private readonly Lock _gate = new();

    /// <summary>Bumped by Disable, so a fetch begun before it stands down.</summary>
    private int _generation;

    private readonly string _directory;

    private Dictionary<string, UexPrice> _prices = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, int> _commodityIds = new(StringComparer.OrdinalIgnoreCase);
    private List<(int Id, string Name)> _terminals = [];

    /// <summary>Every commodity price row per terminal - the route advisor's raw material.</summary>
    private Dictionary<string, List<UexMarketRow>> _matrix = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Every in-game shop selling each vehicle name (compact), cheapest first:
    /// the first is the fleet's value, the whole list is where to go and buy one.
    /// </summary>
    private Dictionary<string, List<UexVehiclePrice>> _vehicles = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Cheapest buy per item uuid, for kit and stash value.</summary>
    private Dictionary<string, decimal> _itemPrices = new(StringComparer.OrdinalIgnoreCase);

    /// <summary>Every terminal stocking each item uuid - where to actually buy a part.</summary>
    private Dictionary<string, List<UexItemRow>> _itemMarket = new(StringComparer.OrdinalIgnoreCase);

    public UexData(string? directory = null)
    {
        _directory = directory ?? AppPaths.In("uex");

        TryLoad();
    }

    private string PricesPath => Path.Combine(_directory, "prices.json");
    private string IdsPath => Path.Combine(_directory, "commodity-ids.json");
    private string TerminalsPath => Path.Combine(_directory, "terminals.json");
    private string MetaPath => Path.Combine(_directory, "meta.json");
    private string CredentialsPath => Path.Combine(_directory, "credentials.json");
    private string MatrixPath => Path.Combine(_directory, "matrix.json");
    private string VehiclesPath => Path.Combine(_directory, "vehicles.json");
    private string ItemPricesPath => Path.Combine(_directory, "item-prices.json");
    private string ItemMarketPath => Path.Combine(_directory, "item-market.json");

    public bool IsEnabled => _prices.Count > 0;
    public int Count => _prices.Count;
    public DateTimeOffset? FetchedAt { get; private set; }

    public bool HasCredentials => File.Exists(CredentialsPath);

    /// <summary>Best prices for a commodity display name, or null.</summary>
    public UexPrice? Best(string commodityName) =>
        _prices.TryGetValue(commodityName, out var price) ? price : null;

    /// <summary>
    /// Cheapest known in-game purchase of a vehicle, matched by name. UEX names
    /// carry no manufacturer ("Corsair", "Starlancer MAX") while our display
    /// names do ("Drake Corsair"), so the manufacturer word is stripped when
    /// the full name misses.
    /// </summary>
    public UexVehiclePrice? VehiclePrice(string? vehicleName) =>
        VehicleShops(vehicleName) is { Count: > 0 } shops ? shops[0] : null;

    /// <summary>
    /// Every shop selling a vehicle, cheapest first, matched as
    /// <see cref="VehiclePrice"/> matches. Empty when none does.
    /// </summary>
    public IReadOnlyList<UexVehiclePrice> VehicleShops(string? vehicleName)
    {
        if (string.IsNullOrWhiteSpace(vehicleName))
            return [];

        if (_vehicles.TryGetValue(Compact(vehicleName), out var exact))
            return exact;

        var words = vehicleName.Trim().Split(' ', 2);
        if (words.Length == 2 && _vehicles.TryGetValue(Compact(words[1]), out var stripped))
            return stripped;

        return [];
    }

    /// <summary>Cheapest known buy price for an item, by the game's entity uuid.</summary>
    public decimal? ItemPrice(string? uuid) =>
        uuid is not null && _itemPrices.TryGetValue(uuid, out var price) ? price : null;

    /// <summary>
    /// What an item usually costs: the median buy price across every terminal
    /// stocking it. Null when nothing stocks it.
    /// </summary>
    /// <remarks>
    /// Median rather than mean, and deliberately not <see cref="ItemPrice"/>.
    /// The cheapest is what you would pay having flown to the right terminal,
    /// which is a different question from what a thing is worth, and one odd
    /// row makes it wildly unrepresentative: this install's MaxLift Tractor
    /// Beam is stocked by 103 terminals at about 19,175 and by one at 1,975,
    /// so the cheapest understates it tenfold. A mean would still be dragged
    /// by that row; a median ignores it.
    ///
    /// Falls back to the cheapest when the per-terminal rows are missing but a
    /// price is known, so an item is never left unpriced over a gap in the
    /// market table alone.
    /// </remarks>
    public decimal? TypicalItemPrice(string? uuid)
    {
        var rows = ItemMarket(uuid);
        if (rows.Count == 0)
            return ItemPrice(uuid);

        var sorted = rows.Select(row => row.Buy).Order().ToArray();
        var middle = sorted.Length / 2;

        return sorted.Length % 2 == 1
            ? sorted[middle]
            : (sorted[middle - 1] + sorted[middle]) / 2;
    }

    /// <summary>Every terminal stocking an item, by uuid. Empty when unknown.</summary>
    public IReadOnlyList<UexItemRow> ItemMarket(string? uuid) =>
        uuid is not null && _itemMarket.TryGetValue(uuid, out var rows) ? rows : [];

    /// <summary>
    /// Trading opportunities from one place: what its terminal sells, and where
    /// each of those goods fetches the most. Empty when the place matches no
    /// UEX terminal - which the caller should say rather than hide.
    /// </summary>
    public List<UexOpportunity> Opportunities(string place, int limit = 6)
    {
        var terminal = MatchTerminal(place);
        if (terminal is null)
            return [];

        var opportunities = new List<UexOpportunity>();

        foreach (var (commodity, rows) in _matrix)
        {
            var here = rows.FirstOrDefault(r => r.TerminalId == terminal.Value.Id && r.Buy > 0);
            if (here is null)
                continue;

            var bestElsewhere = rows
                .Where(r => r.TerminalId != terminal.Value.Id && r.Sell > 0)
                .OrderByDescending(r => r.Sell)
                .FirstOrDefault();

            if (bestElsewhere is null || bestElsewhere.Sell <= here.Buy)
                continue;

            opportunities.Add(new UexOpportunity(
                commodity, here.Buy, bestElsewhere.Sell, bestElsewhere.Terminal,
                bestElsewhere.Sell - here.Buy));
        }

        return [.. opportunities.OrderByDescending(o => o.MarginPerScu).Take(limit)];
    }

    /// <summary>The matched UEX terminal name for a place, for the UI to show.</summary>
    public string? TerminalFor(string place) => MatchTerminal(place)?.Name;

    /// <summary>UEX's id for the counter a place matches, the key a recon stop and a kiosk visit meet on.</summary>
    public int? TerminalIdFor(string place) => MatchTerminal(place)?.Id;

    /// <summary>
    /// The terminal list's name for a counter - "Admin - Seraphim", where the
    /// price table says "Seraphim" - which is what the kiosk is called in game.
    /// </summary>
    public string? TerminalName(int id) => _terminals.FirstOrDefault(t => t.Id == id) is { Name: { } name } ? name : null;

    /// <summary>
    /// Every commodity's rows, for a caller that weighs counters against each
    /// other rather than asking about one - the price recon picks a set of
    /// stations, which no single-route question answers.
    /// </summary>
    public IReadOnlyList<KeyValuePair<string, List<UexMarketRow>>> MarketTable() => [.. _matrix];

    /// <summary>
    /// Every counter named by the enabled price tables.
    /// </summary>
    /// <remarks>
    /// The map needs locations rather than prices when answering "where can I
    /// shop?". Exposing only the terminal names keeps that answer honest: it
    /// says a UEX-listed counter is present, not that any particular item is
    /// currently in stock.
    /// </remarks>
    public IReadOnlyList<string> KnownTerminals() =>
    [
        .. _terminals.Select(t => t.Name)
            .Concat(_matrix.Values.SelectMany(rows => rows.Select(row => row.Terminal)))
            .Concat(_itemMarket.Values.SelectMany(rows => rows.Select(row => row.Terminal)))
            .Distinct(StringComparer.OrdinalIgnoreCase)
    ];

    /// <summary>
    /// The best hauls in the price table: for each commodity, the cheapest
    /// place to buy against the dearest place to sell.
    /// </summary>
    /// <remarks>
    /// What UEX does well already - except for the two things it cannot know.
    /// The hold is a real ship out of the player's own fleet, and the capital
    /// is what they actually have, so the ranking is by what THIS run would
    /// earn rather than by margin per SCU in the abstract. A run capped by
    /// money rather than by space says so, which is the difference between a
    /// route and a daydream.
    /// </remarks>
    public List<UexRoute> Routes(
        double scu,
        decimal capital,
        string? from = null,
        int limit = 25,
        bool reliableFirst = true,
        bool freshOnly = false,
        string evidence = "any")
    {
        var origin = from is { Length: > 0 } ? MatchTerminal(from) : null;
        var routes = new List<UexRoute>();

        // A cache written before UEX's date_modified was stored carries Seen = 0
        // on every row, so every route reads "unknown" and the filter would drop
        // all of them - an empty table on exactly the installs with the longest
        // history, blaming the location for a question the cache cannot answer.
        // Honour the filter only where there is a timestamp to honour it with.
        freshOnly &= _matrix.Values.Any(rows => rows.Any(r => r.Seen > 0));

        foreach (var (commodity, rows) in _matrix)
        {
            var buy = rows
                .Where(r => r.Buy > 0 && (origin is null || r.TerminalId == origin.Value.Id))
                .OrderBy(r => r.Buy)
                .FirstOrDefault();

            if (buy is null)
                continue;

            var sell = rows
                .Where(r => r.Sell > 0 && r.TerminalId != buy.TerminalId)
                .OrderByDescending(r => r.Sell)
                .FirstOrDefault();

            if (sell is null || sell.Sell <= buy.Buy)
                continue;

            var margin = sell.Sell - buy.Buy;

            // The hold, the wallet and the shop's own stock all cap a run;
            // whichever bites first is the one worth naming. With no ship
            // named, everything is priced per SCU rather than shown as
            // nothing - the page has to say something before it is configured.
            var byHold = scu > 0 ? (decimal)scu : 1;
            var byWallet = buy.Buy > 0 ? Math.Floor(capital / buy.Buy) : 0;
            var byStock = buy.BuyScu > 0 ? buy.BuyScu : decimal.MaxValue;

            var units = byHold;
            var limiter = scu > 0 ? "hold" : "per SCU";

            if (capital > 0 && byWallet < units)
            {
                units = byWallet;
                limiter = "capital";
            }

            // Keep the intended load before the market caps it. A zero in this
            // feed predates capacity reporting, so it is unknown rather than a
            // reason to call an uncapped projection a full-load opportunity.
            var desiredUnits = units;

            if (byStock < units)
            {
                units = byStock;
                limiter = "stock";
            }

            var byDemand = sell.SellScu > 0 ? sell.SellScu : decimal.MaxValue;
            if (byDemand < units)
            {
                units = byDemand;
                limiter = "demand";
            }

            if (units <= 0)
                continue;

            var buyAvailability = CapacityState(buy.BuyScu, desiredUnits);
            var sellAvailability = CapacityState(sell.SellScu, desiredUnits);
            var availability = RouteAvailability(buyAvailability, sellAvailability);
            if (!IncludesEvidence(evidence, availability))
                continue;

            var freshness = Freshness(buy.Seen, sell.Seen);
            if (freshOnly && freshness != "fresh")
                continue;

            // The backup is deliberately a different counter, not a second
            // price from the same shop. It is useful only when a player can
            // actually divert after finding the first buyer empty.
            var fallbacks = rows
                .Where(r => r.TerminalId != buy.TerminalId && r.TerminalId != sell.TerminalId && r.Sell > 0)
                .OrderByDescending(r => FreshnessRank(Freshness(buy.Seen, r.Seen)))
                .ThenByDescending(r => r.Sell)
                .Take(2)
                .Select(r => new UexRouteFallback(
                    r.Terminal,
                    r.Sell,
                    KnownCapacity(r.SellScu),
                    SeenAt(r.Seen),
                    Freshness(buy.Seen, r.Seen)))
                .ToList();

            routes.Add(new UexRoute(
                commodity,
                buy.Terminal, buy.Buy,
                sell.Terminal, sell.Sell,
                margin,
                units,
                margin * units,
                buy.Buy * units,
                limiter,
                desiredUnits,
                KnownCapacity(buy.BuyScu),
                KnownCapacity(sell.SellScu),
                buyAvailability,
                sellAvailability,
                availability,
                SeenAt(buy.Seen),
                SeenAt(sell.Seen),
                freshness,
                fallbacks));
        }

        return reliableFirst
            ? [.. routes.OrderByDescending(ReliabilityRank).ThenByDescending(r => r.Profit).Take(limit)]
            : [.. routes.OrderByDescending(r => r.Profit).ThenByDescending(ReliabilityRank).Take(limit)];
    }

    /// <summary>
    /// Profitable two-leg loops: sell the first commodity, buy another at that
    /// same destination, then sell it back at the original counter. This is a
    /// return-load suggestion, not a promise both kiosk transactions survive
    /// long enough to complete it.
    /// </summary>
    /// <remarks>
    /// The outward leg is a row the route table could have shown under the
    /// same choices, and the return leg is held to the same evidence and
    /// freshness. The first version asked for outward legs with no filter at
    /// all and never looked at the return leg's reports, so a table set to
    /// Reported full load had a loop of unknown capacity proposed beneath it.
    /// Safety and pads are the caller's, through <paramref name="admits"/>,
    /// because they need the map; the return leg uses the same two terminals
    /// in the other order, so one check covers both legs.
    /// </remarks>
    public List<UexCircuit> Circuits(
        double scu,
        decimal capital,
        string? from = null,
        int limit = 12,
        bool reliableFirst = true,
        bool freshOnly = false,
        string evidence = "any",
        Func<UexRoute, bool>? admits = null)
    {
        // Same guard as Routes: an old cache with no timestamps would empty
        // the panel for the installs with the longest history.
        freshOnly &= _matrix.Values.Any(rows => rows.Any(r => r.Seen > 0));

        // The fifty outward legs tried are the first fifty the filter admits,
        // not the first fifty ranked - the return-leg search is a matrix scan
        // per leg, so the count is capped, but capping before the filter left
        // a Monitored-only panel with nothing to try.
        var outwardLegs = Routes(scu, capital, from, limit: int.MaxValue, reliableFirst, freshOnly, evidence)
            .Where(route => admits is null || admits(route))
            .Take(50);

        var circuits = new List<UexCircuit>();
        foreach (var outward in outwardLegs)
        {

            var origin = _matrix.TryGetValue(outward.Commodity, out var outboundRows)
                ? outboundRows.FirstOrDefault(r => r.Terminal.Equals(outward.BuyAt, StringComparison.OrdinalIgnoreCase))
                : null;
            var destination = _matrix.TryGetValue(outward.Commodity, out outboundRows)
                ? outboundRows.FirstOrDefault(r => r.Terminal.Equals(outward.SellAt, StringComparison.OrdinalIgnoreCase))
                : null;
            if (origin is null || destination is null) continue;

            UexCircuit? best = null;
            foreach (var (commodity, rows) in _matrix)
            {
                var buy = rows.Where(r => r.TerminalId == destination.TerminalId && r.Buy > 0)
                    .OrderBy(r => r.Buy).FirstOrDefault();
                var sell = rows.Where(r => r.TerminalId == origin.TerminalId && r.Sell > 0)
                    .OrderByDescending(r => r.Sell).FirstOrDefault();
                if (buy is null || sell is null || sell.Sell <= buy.Buy) continue;

                var desired = scu > 0 ? (decimal)scu : 1m;
                var units = desired;
                if (buy.BuyScu > 0) units = Math.Min(units, buy.BuyScu);
                if (sell.SellScu > 0) units = Math.Min(units, sell.SellScu);
                var returnCapital = capital > 0 ? capital + outward.Profit : decimal.MaxValue;
                if (buy.Buy > 0 && returnCapital != decimal.MaxValue)
                    units = Math.Min(units, Math.Floor(returnCapital / buy.Buy));
                if (units <= 0) continue;

                // The return leg's reports are judged as the outward leg's were.
                var availability = RouteAvailability(CapacityState(buy.BuyScu, desired), CapacityState(sell.SellScu, desired));
                if (!IncludesEvidence(evidence, availability)) continue;
                if (freshOnly && Freshness(buy.Seen, sell.Seen) != "fresh") continue;

                var candidate = new UexCircuit(outward, commodity, buy.Terminal, buy.Buy,
                    sell.Terminal, sell.Sell, units, (sell.Sell - buy.Buy) * units);
                if (best is null || candidate.ReturnProfit > best.ReturnProfit) best = candidate;
            }

            if (best is not null) circuits.Add(best);
        }

        return [.. circuits.OrderByDescending(c => c.Outbound.Profit + c.ReturnProfit).Take(limit)];
    }

    /// <summary>
    /// The older end of a run decides its confidence. A fresh sale quote cannot
    /// make an unobserved buy counter trustworthy, and an old cache carries no
    /// timestamp at all, so it stays unknown instead of pretending to be fresh.
    /// </summary>
    private static string Freshness(long buySeen, long sellSeen)
    {
        if (buySeen <= 0 || sellSeen <= 0)
            return "unknown";

        var seen = Math.Min(buySeen, sellSeen);
        var age = DateTimeOffset.UtcNow - DateTimeOffset.FromUnixTimeSeconds(seen);
        return age <= TimeSpan.FromHours(24) ? "fresh"
            : age <= TimeSpan.FromDays(3) ? "aging"
            : "stale";
    }

    private static int FreshnessRank(string freshness) => freshness switch
    {
        "fresh" => 3,
        "aging" => 2,
        "stale" => 1,
        _ => 0,
    };

    private static int ReliabilityRank(UexRoute route) =>
        FreshnessRank(route.Freshness) * 3 + AvailabilityRank(route.Availability);

    private static int AvailabilityRank(string availability) => availability switch
    {
        "reported-full" => 2,
        "reported-partial" => 1,
        _ => 0,
    };

    private static string CapacityState(decimal reported, decimal desired) => reported <= 0
        ? "unknown"
        : reported >= desired ? "enough" : "limited";

    private static string RouteAvailability(string buy, string sell) => buy == "unknown" || sell == "unknown"
        ? "capacity-unknown"
        : buy == "enough" && sell == "enough" ? "reported-full" : "reported-partial";

    private static bool IncludesEvidence(string evidence, string availability) => evidence.ToLowerInvariant() switch
    {
        "full" => availability == "reported-full",
        "reported" => availability != "capacity-unknown",
        _ => true,
    };

    // Zero predates the availability fields in this cache format; presenting
    // it as no stock would hide a route on every older install.
    private static decimal? KnownCapacity(decimal scu) => scu > 0 ? scu : null;

    private static DateTimeOffset? SeenAt(long unixSeconds) => unixSeconds > 0
        ? DateTimeOffset.FromUnixTimeSeconds(unixSeconds)
        : null;

    /// <summary>
    /// Every terminal row for one commodity - the map's price shading reads
    /// this to grade sellers by price or capacity. Empty when UEX is off or
    /// the commodity is unknown to it.
    /// </summary>
    public IReadOnlyList<UexMarketRow> Market(string commodity) =>
        _matrix.TryGetValue(commodity, out var rows) ? rows : [];

    /// <summary>
    /// Where a commodity changes hands, by the counters UEX has prices for.
    /// </summary>
    /// <remarks>
    /// This answers the same question as the community dataset's own lists and
    /// does not answer it the same way. The dataset describes the economy
    /// simulation - every facility configured to handle the commodity, whether
    /// or not anybody has been there. This is the counters UEX has an observed
    /// price for, so it is a floor, and it moves. Callers must say which they
    /// are showing rather than let the two look alike.
    /// </remarks>
    public (IReadOnlyList<string> Sells, IReadOnlyList<string> Buys) TradeLocations(string commodity)
    {
        if (!_matrix.TryGetValue(commodity, out var rows)) return ([], []);

        return (
            [.. rows.Where(r => r.Buy > 0).Select(r => r.Terminal).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)],
            [.. rows.Where(r => r.Sell > 0).Select(r => r.Terminal).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)]);
    }

    /// <summary>
    /// Fetches current prices, the terminal list, vehicle purchase prices and
    /// item prices. Anonymous endpoints, on the user's click only.
    /// </summary>
    /// <remarks>
    /// The fetch happens outside the lock and the commit inside it, with a
    /// generation taken at the start. Since 0.7.0 this can be running on the
    /// background refresher when the player presses Disable, and a fetch that
    /// finished afterwards used to rewrite every file it had just deleted -
    /// turning UEX back on behind them, and re-arming the automatic refresh,
    /// which only runs while UEX is enabled. A stale generation stands down.
    /// </remarks>
    public async Task<int> EnableAsync(HttpClient http, CancellationToken token = default)
    {
        int began;
        lock (_gate)
            began = _generation;

        var priceDoc = await http.GetFromJsonAsync<JsonElement>(PricesUrl, token);
        var terminalDoc = await http.GetFromJsonAsync<JsonElement>(TerminalsUrl, token);
        var vehicleDoc = await http.GetFromJsonAsync<JsonElement>(VehiclePricesUrl, token);
        var itemDoc = await http.GetFromJsonAsync<JsonElement>(ItemPricesUrl, token);

        var (prices, ids, matrix) = DigestPrices(priceDoc);
        if (prices.Count == 0)
            throw new InvalidDataException("UEX returned no commodity prices.");

        var terminals = DigestTerminals(terminalDoc);
        var vehicles = DigestVehicles(vehicleDoc);
        var (itemPrices, itemMarket) = DigestItemPrices(itemDoc);

        lock (_gate)
        {
            // Disable landed while this was in flight, so the player has since
            // said no. Writing now would answer a question nobody asked twice.
            if (began != _generation)
                return 0;

            Directory.CreateDirectory(_directory);
            File.WriteAllText(PricesPath, JsonSerializer.Serialize(prices));
            File.WriteAllText(IdsPath, JsonSerializer.Serialize(ids));
            File.WriteAllText(TerminalsPath, JsonSerializer.Serialize(terminals.Select(t => new[] { (object)t.Id, t.Name })));
            File.WriteAllText(MatrixPath, JsonSerializer.Serialize(matrix));
            File.WriteAllText(VehiclesPath, JsonSerializer.Serialize(vehicles));
            File.WriteAllText(ItemPricesPath, JsonSerializer.Serialize(itemPrices));
            File.WriteAllText(ItemMarketPath, JsonSerializer.Serialize(itemMarket));
            File.WriteAllText(MetaPath, JsonSerializer.Serialize(new Meta(DateTimeOffset.UtcNow)));

            _prices = prices;
            _commodityIds = ids;
            _terminals = terminals;
            _matrix = matrix;
            _vehicles = vehicles;
            _itemPrices = itemPrices;
            _itemMarket = itemMarket;
            FetchedAt = DateTimeOffset.UtcNow;

            // A price table that has just been replaced makes every cached
            // history a description of the previous one.
            _historyCache.Clear();

            return _prices.Count;
        }
    }

    /// <summary>
    /// Which counters to ask about, when a commodity has more than anyone wants
    /// to make requests for.
    /// </summary>
    /// <remarks>
    /// <para>
    /// UEX serves history one counter at a time, so a commodity trading at
    /// thirty-five of them would be thirty-five requests to draw one line. The
    /// sample is taken from both ends of the trade instead: the counters with
    /// the most demand, which is where a full hold goes, and the ones with the
    /// most stock, which is where it comes from. A counter that leads both lists
    /// is asked about once.
    /// </para>
    /// <para>
    /// Deliberately not "the best price". Best price is one number and often a
    /// bad plan - it can be a counter wanting nine SCU - and a trend drawn only
    /// from the top of the market describes a market nobody trades in.
    /// </para>
    /// </remarks>
    internal static IReadOnlyList<UexMarketRow> SampleTerminals(
        IEnumerable<UexMarketRow> rows, int perSide)
    {
        var all = rows.ToList();

        var demanded = all.Where(r => r.Sell > 0)
            .OrderByDescending(r => r.SellScu)
            .Take(perSide);

        var stocked = all.Where(r => r.Buy > 0)
            .OrderByDescending(r => r.BuyScu)
            .Take(perSide);

        return
        [
            .. demanded.Concat(stocked)
                .DistinctBy(r => r.TerminalId)
                .OrderByDescending(r => Math.Max(r.SellScu, r.BuyScu))
        ];
    }

    /// <summary>
    /// What a commodity has been doing at a sample of its counters.
    /// </summary>
    /// <remarks>
    /// <para>
    /// On a click, never on a timer: this is a fetch per counter, and the app
    /// does not spend somebody else's bandwidth speculatively. Kept for
    /// <see cref="HistoryFreshFor"/> afterwards, because reopening a commodity
    /// to look at the other chart should not re-fetch anything.
    /// </para>
    /// <para>
    /// A counter that fails or returns nothing is dropped rather than failing
    /// the request: a chart from six counters is worth having when the seventh
    /// times out.
    /// </para>
    /// </remarks>
    public async Task<UexHistory> HistoryAsync(
        string commodity, HttpClient http, int perSide = 4, CancellationToken token = default)
    {
        // Two readers can open the same commodity at once, and a refresh can
        // replace the tables underneath both, so the lookups are taken together
        // under the lock rather than read from a dictionary being swapped.
        int commodityId;
        List<UexMarketRow> rows;
        int began;

        lock (_gate)
        {
            began = _generation;

            // A wider sample answers a narrower question; the reverse does not.
            if (_historyCache.TryGetValue(commodity, out var cached)
                && cached.PerSide >= perSide
                && DateTimeOffset.UtcNow - cached.At < HistoryFreshFor)
                return cached.History;

            if (!_commodityIds.TryGetValue(commodity, out commodityId)
                || !_matrix.TryGetValue(commodity, out rows!))
                return new UexHistory(commodity, 0, 0, []);
        }

        var sample = SampleTerminals(rows, perSide);

        var fetched = await Task.WhenAll(sample.Select(async row =>
        {
            try
            {
                var url = $"{PriceHistoryUrl}?id_terminal={row.TerminalId}&id_commodity={commodityId}";
                var doc = await http.GetFromJsonAsync<JsonElement>(url, token);
                var points = DigestHistory(doc);

                return points.Count > 0
                    ? new UexTerminalHistory(row.TerminalId, row.Terminal, points)
                    : null;
            }
            catch (Exception e) when (e is HttpRequestException or JsonException or InvalidOperationException)
            {
                return null;
            }
        }));

        var series = fetched.Where(s => s is not null).Select(s => s!).ToList();
        var history = new UexHistory(commodity, series.Count, rows.Count, series);

        lock (_gate)
        {
            // Disable landed while this was fetching. Caching now would leave a
            // price history behind for an integration that has been turned off,
            // which is the same mistake EnableAsync guards against.
            if (began == _generation)
                _historyCache[commodity] = (DateTimeOffset.UtcNow, perSide, history);
        }

        return history;
    }

    /// <summary>Turns one counter's history response into points, oldest first.</summary>
    private static List<UexHistoryPoint> DigestHistory(JsonElement doc)
    {
        var points = new List<UexHistoryPoint>();

        if (!doc.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            return points;

        foreach (var row in data.EnumerateArray())
        {
            var added = Number(row, "date_added");
            if (added <= 0)
                continue;

            points.Add(new UexHistoryPoint(
                DateTimeOffset.FromUnixTimeSeconds((long)added),
                Number(row, "price_sell"),
                Number(row, "price_buy"),
                Number(row, "scu_sell"),
                Number(row, "scu_buy")));
        }

        // UEX returns newest first; a chart reads left to right.
        points.Sort((a, b) => a.At.CompareTo(b.At));
        return points;
    }

    /// <summary>A numeric field, however the feed chose to encode it.</summary>
    private static decimal Number(JsonElement row, string name) =>
        row.TryGetProperty(name, out var value)
            ? value.ValueKind switch
            {
                JsonValueKind.Number => value.GetDecimal(),
                JsonValueKind.String => decimal.TryParse(
                    value.GetString(), System.Globalization.NumberStyles.Any,
                    System.Globalization.CultureInfo.InvariantCulture, out var parsed) ? parsed : 0,
                _ => 0
            }
            : 0;

    /// <summary>Deletes the price cache. Credentials are removed separately.</summary>
    /// <remarks>
    /// Bumps the generation first, so a refresh already fetching stands down
    /// instead of putting everything back. See <see cref="EnableAsync"/>.
    /// </remarks>
    public void Disable()
    {
        lock (_gate)
            DisableCore();
    }

    private void DisableCore()
    {
        _generation++;
        _historyCache.Clear();

        foreach (var path in new[]
        {
            PricesPath, IdsPath, TerminalsPath, MetaPath, MatrixPath, VehiclesPath,
            ItemPricesPath, ItemMarketPath,
        })
            if (File.Exists(path))
                File.Delete(path);

        _prices = new Dictionary<string, UexPrice>(StringComparer.OrdinalIgnoreCase);
        _commodityIds = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        _terminals = [];
        _matrix = new Dictionary<string, List<UexMarketRow>>(StringComparer.OrdinalIgnoreCase);
        _vehicles = new Dictionary<string, List<UexVehiclePrice>>(StringComparer.OrdinalIgnoreCase);
        _itemPrices = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        _itemMarket = new Dictionary<string, List<UexItemRow>>(StringComparer.OrdinalIgnoreCase);
        FetchedAt = null;
    }

    /// <summary>Stores the user's UEX token and secret key, locally only.</summary>
    public void SetCredentials(string? bearerToken, string? secretKey)
    {
        if (string.IsNullOrWhiteSpace(bearerToken) || string.IsNullOrWhiteSpace(secretKey))
        {
            if (File.Exists(CredentialsPath))
                File.Delete(CredentialsPath);
            return;
        }

        Directory.CreateDirectory(_directory);
        File.WriteAllText(CredentialsPath,
            JsonSerializer.Serialize(new Credentials(bearerToken.Trim(), secretKey.Trim())));
    }

    /// <summary>
    /// Matches this install's recent sales onto UEX ids: the rows a push would
    /// send, including the ones that cannot be sent and why.
    /// </summary>
    public List<UexPushRow> Pushable(IEnumerable<(DateTimeOffset At, string Commodity, string Place, decimal UnitPrice, int Scu)> sales)
    {
        var rows = new List<UexPushRow>();

        foreach (var sale in sales)
        {
            int? commodityId = _commodityIds.TryGetValue(sale.Commodity, out var id) ? id : null;
            var terminal = MatchTerminal(sale.Place);

            rows.Add(new UexPushRow(
                sale.At, sale.Commodity, sale.Place, sale.UnitPrice, sale.Scu,
                commodityId, terminal?.Id, terminal?.Name));
        }

        return rows;
    }

    /// <summary>
    /// Reports matched rows to UEX, one submission per terminal, using the
    /// stored credentials. Returns per-terminal outcomes verbatim enough to
    /// show the user what UEX said.
    /// </summary>
    public async Task<List<string>> PushAsync(HttpClient http, IReadOnlyList<UexPushRow> rows, CancellationToken token = default)
    {
        var credentials = JsonSerializer.Deserialize<Credentials>(File.ReadAllText(CredentialsPath))
            ?? throw new InvalidOperationException("No UEX credentials stored.");

        var results = new List<string>();

        foreach (var group in rows.Where(r => r.TerminalId is not null && r.CommodityId is not null)
                                   .GroupBy(r => r.TerminalId!.Value))
        {
            // One price per commodity per terminal: the most recent sale wins.
            var prices = group
                .GroupBy(r => r.CommodityId!.Value)
                .Select(g => g.OrderByDescending(r => r.At).First())
                .Select(r => new Dictionary<string, object>
                {
                    ["id_commodity"] = r.CommodityId!.Value,
                    ["price_sell"] = Math.Round(r.UnitPrice, 2)
                })
                .ToList();

            var body = new Dictionary<string, object>
            {
                ["id_terminal"] = group.Key,
                ["type"] = "commodity",
                ["is_production"] = 1,
                ["prices"] = prices,
                ["details"] = "Reported from Game.log by Quantum Wake"
            };

            using var request = new HttpRequestMessage(HttpMethod.Post, SubmitUrl);
            request.Headers.TryAddWithoutValidation("Authorization", $"Bearer {credentials.Token}");
            request.Headers.TryAddWithoutValidation("secret_key", credentials.Secret);
            request.Content = JsonContent.Create(body);

            using var response = await http.SendAsync(request, token);
            var payload = await response.Content.ReadAsStringAsync(token);

            results.Add($"{group.First().TerminalName}: {(int)response.StatusCode} " +
                        Truncate(payload, 160));
        }

        return results;
    }

    /// <summary>
    /// Our place names against UEX terminal names. UEX names commodity
    /// terminals like "TDD - Trade and Development Division - Area 18" or
    /// "Admin - Port Tressler", so containment of our shorter name is the
    /// reliable direction; ambiguity returns nothing rather than guessing.
    /// </summary>
    private (int Id, string Name)? MatchTerminal(string place)
    {
        if (string.IsNullOrWhiteSpace(place))
            return null;

        var wanted = Compact(place);
        if (wanted.Length < 5)
            return null;

        var matches = _terminals
            .Where(t => Compact(t.Name).Contains(wanted, StringComparison.OrdinalIgnoreCase))
            .ToList();

        // UEX names some station counters without the word: the kiosk at
        // Seraphim Station is "Admin - Seraphim", so the full name matched
        // nothing and every price read there went unchecked.
        if (matches.Count == 0 && place.EndsWith(" Station", StringComparison.OrdinalIgnoreCase))
        {
            var bare = Compact(place[..^" Station".Length]);
            if (bare.Length >= 5)
                matches = [.. _terminals.Where(t => Compact(t.Name).Contains(bare, StringComparison.OrdinalIgnoreCase))];
        }

        if (matches.Count == 1)
            return matches[0];

        // A station carries several terminals - "Admin - Port Tressler" beside
        // "Platinum Bay - Port Tressler" - and commodity kiosks are the Admin
        // and TDD ones. Prefer those; still ambiguous means still skipped.
        foreach (var prefix in new[] { "Admin", "TDD" })
        {
            var preferred = matches
                .Where(t => t.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                .ToList();

            if (preferred.Count == 1)
                return preferred[0];
        }

        return null;
    }

    private static string Compact(string value) =>
        new([.. value.Where(char.IsLetterOrDigit)]);

    private static (Dictionary<string, UexPrice>, Dictionary<string, int>, Dictionary<string, List<UexMarketRow>>)
        DigestPrices(JsonElement root)
    {
        var prices = new Dictionary<string, UexPrice>(StringComparer.OrdinalIgnoreCase);
        var ids = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var matrix = new Dictionary<string, List<UexMarketRow>>(StringComparer.OrdinalIgnoreCase);

        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            return (prices, ids, matrix);

        var avgSells = new Dictionary<string, List<decimal>>(StringComparer.OrdinalIgnoreCase);

        foreach (var row in data.EnumerateArray())
        {
            var name = Str(row, "commodity_name");
            var terminal = Str(row, "terminal_name") ?? "?";
            if (name is null)
                continue;

            if (row.TryGetProperty("id_commodity", out var idEl) && idEl.ValueKind == JsonValueKind.Number)
                ids[name] = idEl.GetInt32();

            var terminalId = (int)(Num(row, "id_terminal") ?? 0);
            var sell = (decimal)(Num(row, "price_sell") ?? 0);
            var buy = (decimal)(Num(row, "price_buy") ?? 0);
            var sellAvg = (decimal)(Num(row, "price_sell_avg") ?? 0);
            var buyScu = (decimal)(Num(row, "scu_buy") ?? 0);
            var sellScu = (decimal)(Num(row, "scu_sell_stock") ?? 0);
            var seen = (long)(Num(row, "date_modified") ?? 0);

            if (!matrix.TryGetValue(name, out var list))
                matrix[name] = list = [];

            list.Add(new UexMarketRow(terminalId, terminal, buy, sell, buyScu, sellScu, seen));

            if (sellAvg > 0)
            {
                if (!avgSells.TryGetValue(name, out var avgs))
                    avgSells[name] = avgs = [];
                avgs.Add(sellAvg);
            }
        }

        foreach (var (name, list) in matrix)
        {
            var bestSell = list.Where(x => x.Sell > 0).OrderByDescending(x => x.Sell).FirstOrDefault();
            var bestBuy = list.Where(x => x.Buy > 0).OrderBy(x => x.Buy).FirstOrDefault();

            prices[name] = new UexPrice(
                bestSell?.Sell ?? 0, bestSell?.Terminal,
                bestBuy?.Buy ?? 0, bestBuy?.Terminal,
                list.Count)
            {
                AvgSell = avgSells.TryGetValue(name, out var avgs) && avgs.Count > 0
                    ? Math.Round(avgs.Max(), 0)
                    : 0,
                SeenAt = bestSell?.Seen > 0
                    ? DateTimeOffset.FromUnixTimeSeconds(bestSell.Seen)
                    : null
            };
        }

        return (prices, ids, matrix);
    }

    private static Dictionary<string, List<UexVehiclePrice>> DigestVehicles(JsonElement root)
    {
        var vehicles = new Dictionary<string, List<UexVehiclePrice>>(StringComparer.OrdinalIgnoreCase);

        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            return vehicles;

        foreach (var row in data.EnumerateArray())
        {
            var name = Str(row, "vehicle_name");
            var terminal = Str(row, "terminal_name") ?? "?";
            var price = (decimal)(Num(row, "price_buy") ?? 0);

            if (name is null || price <= 0)
                continue;

            var key = Compact(name);
            if (!vehicles.TryGetValue(key, out var shops)) vehicles[key] = shops = [];

            // UEX reports a terminal more than once when several players have;
            // one row a shop, at the lowest price seen there.
            var seen = shops.FindIndex(s => s.Terminal.Equals(terminal, StringComparison.OrdinalIgnoreCase));
            if (seen < 0) shops.Add(new UexVehiclePrice(price, terminal));
            else if (price < shops[seen].Price) shops[seen] = new UexVehiclePrice(price, terminal);
        }

        foreach (var shops in vehicles.Values)
            shops.Sort((a, b) => a.Price.CompareTo(b.Price));

        return vehicles;
    }

    /// <summary>
    /// The stored shops per vehicle. A file written before 0.11.9 holds one
    /// shop a vehicle - the cheapest - and is read as a list of one, so the
    /// price survives until the next refresh fills the rest in.
    /// </summary>
    private static Dictionary<string, List<UexVehiclePrice>> ReadVehicles(string json)
    {
        var vehicles = new Dictionary<string, List<UexVehiclePrice>>(StringComparer.OrdinalIgnoreCase);

        foreach (var entry in JsonSerializer.Deserialize<Dictionary<string, JsonElement>>(json) ?? [])
        {
            var shops = entry.Value.ValueKind == JsonValueKind.Array
                ? entry.Value.Deserialize<List<UexVehiclePrice>>()
                : entry.Value.Deserialize<UexVehiclePrice>() is { } one ? [one] : null;

            if (shops is { Count: > 0 }) vehicles[entry.Key] = shops;
        }

        return vehicles;
    }

    private static (Dictionary<string, decimal>, Dictionary<string, List<UexItemRow>>)
        DigestItemPrices(JsonElement root)
    {
        var items = new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);
        var market = new Dictionary<string, List<UexItemRow>>(StringComparer.OrdinalIgnoreCase);

        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            return (items, market);

        foreach (var row in data.EnumerateArray())
        {
            var uuid = Str(row, "item_uuid");
            var price = (decimal)(Num(row, "price_buy") ?? 0);
            var terminal = Str(row, "terminal_name");

            if (uuid is null || price <= 0)
                continue;

            if (!items.TryGetValue(uuid, out var existing) || price < existing)
                items[uuid] = price;

            if (terminal is not null)
            {
                if (!market.TryGetValue(uuid, out var rows))
                    market[uuid] = rows = [];
                rows.Add(new UexItemRow(terminal, price));
            }
        }

        return (items, market);
    }

    private static List<(int Id, string Name)> DigestTerminals(JsonElement root)
    {
        var terminals = new List<(int, string)>();

        if (!root.TryGetProperty("data", out var data) || data.ValueKind != JsonValueKind.Array)
            return terminals;

        foreach (var row in data.EnumerateArray())
        {
            if (row.TryGetProperty("id", out var id) && id.ValueKind == JsonValueKind.Number
                && Str(row, "name") is { Length: > 0 } name)
                terminals.Add((id.GetInt32(), name));
        }

        return terminals;
    }

    private void TryLoad()
    {
        try
        {
            if (!File.Exists(PricesPath))
                return;

            _prices = JsonSerializer.Deserialize<Dictionary<string, UexPrice>>(File.ReadAllText(PricesPath))
                is { } p ? new Dictionary<string, UexPrice>(p, StringComparer.OrdinalIgnoreCase)
                         : new Dictionary<string, UexPrice>(StringComparer.OrdinalIgnoreCase);

            _commodityIds = JsonSerializer.Deserialize<Dictionary<string, int>>(File.ReadAllText(IdsPath))
                is { } i ? new Dictionary<string, int>(i, StringComparer.OrdinalIgnoreCase)
                         : new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);

            _terminals = (JsonSerializer.Deserialize<List<JsonElement>>(File.ReadAllText(TerminalsPath)) ?? [])
                .Where(x => x.ValueKind == JsonValueKind.Array && x.GetArrayLength() == 2)
                .Select(x => (x[0].GetInt32(), x[1].GetString() ?? ""))
                .ToList();

            if (File.Exists(MatrixPath))
                _matrix = JsonSerializer.Deserialize<Dictionary<string, List<UexMarketRow>>>(File.ReadAllText(MatrixPath))
                    is { } m ? new Dictionary<string, List<UexMarketRow>>(m, StringComparer.OrdinalIgnoreCase)
                             : new Dictionary<string, List<UexMarketRow>>(StringComparer.OrdinalIgnoreCase);

            if (File.Exists(VehiclesPath))
                _vehicles = ReadVehicles(File.ReadAllText(VehiclesPath));

            if (File.Exists(ItemPricesPath))
                _itemPrices = JsonSerializer.Deserialize<Dictionary<string, decimal>>(File.ReadAllText(ItemPricesPath))
                    is { } ip ? new Dictionary<string, decimal>(ip, StringComparer.OrdinalIgnoreCase)
                              : new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase);

            if (File.Exists(ItemMarketPath))
                _itemMarket = JsonSerializer.Deserialize<Dictionary<string, List<UexItemRow>>>(File.ReadAllText(ItemMarketPath))
                    is { } im ? new Dictionary<string, List<UexItemRow>>(im, StringComparer.OrdinalIgnoreCase)
                              : new Dictionary<string, List<UexItemRow>>(StringComparer.OrdinalIgnoreCase);

            if (File.Exists(MetaPath))
                FetchedAt = JsonSerializer.Deserialize<Meta>(File.ReadAllText(MetaPath))?.FetchedAt;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException or FormatException or InvalidOperationException)
        {
            _prices = new Dictionary<string, UexPrice>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static string? Str(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString()
            : null;

    private static double? Num(JsonElement element, string property) =>
        element.TryGetProperty(property, out var value) && value.ValueKind == JsonValueKind.Number
            ? value.GetDouble()
            : null;

    private static string Truncate(string value, int max) =>
        value.Length <= max ? value : value[..max] + "…";

    private sealed record Credentials(string Token, string Secret);
    private sealed record Meta(DateTimeOffset FetchedAt);
}
