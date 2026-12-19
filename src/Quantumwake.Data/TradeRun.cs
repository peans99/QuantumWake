using System.Text.Json;
using Quantumwake.Core;

namespace Quantumwake.Data;

/// <summary>A run the pilot said they are flying.</summary>
/// <param name="Stops">The stations it may use, by the price book's names.</param>
/// <param name="Legs">The hops as planned when it began - what "done" is measured against.</param>
/// <param name="Recon">Planned from the price recon, so its typed prices count too.</param>
/// <param name="MinFill">What was worth flying when it began (see <see cref="KioskRoutes.Plan"/>).</param>
/// <param name="Loop">A circuit flown round and round (1.2.149): it never ends, and each hop follows the ring.</param>
public sealed record TradeRun(
    DateTimeOffset Started,
    double Capital,
    double Hold,
    IReadOnlyList<string> Stops,
    IReadOnlyList<KioskLeg> Legs,
    bool Recon = false,
    double MinFill = 0,
    double MinProfit = 0,
    bool Loop = false);

/// <summary>One kiosk transaction the logs recorded, placed where the pilot stood.</summary>
/// <param name="Amount">aUEC paid or received for the whole transaction.</param>
public sealed record TradeRunTrade(DateTimeOffset At, string Commodity, string? Place, int Units, double Amount, bool IsSell);

/// <summary>A load bought and sold since the run began.</summary>
/// <param name="From">Where it was bought; null when it was aboard before the run began.</param>
/// <param name="Cost">What those SCU cost; null when bought before the run began.</param>
public sealed record TradeDelivery(
    string Commodity, string? From, string? To, int Units, double? Cost, double Revenue, double? Profit, DateTimeOffset At);

/// <summary>A load bought and not yet sold.</summary>
public sealed record TradeAboard(string Commodity, string? From, int Units, double Cost, DateTimeOffset At);

/// <summary>The one thing to do next.</summary>
/// <param name="Kind"><c>buy</c>, <c>sell</c> or <c>done</c>.</param>
/// <param name="Place">Where to do it.</param>
/// <param name="Kiosk">The UEX counter there - the kiosk to open, so it is read.</param>
/// <param name="Price">The price the pilot's own kiosk showed there.</param>
/// <param name="Demand">What UEX says that buyer takes, on a sale.</param>
public sealed record TradeNext(
    string Kind, string? Commodity, string? Place, string? Kiosk, int Units, double? Price, double? Demand, string? To);

/// <summary>What <c>/api/trade-run</c> says.</summary>
/// <param name="Wallet">The starting capital moved by every kiosk transaction since the run began.</param>
/// <param name="Realized">Profit on the loads both bought and sold since the run began.</param>
/// <param name="Position">Where the last transaction was, or the first stop.</param>
/// <param name="Rest">The rest of the run, planned again from where the pilot is with what they now have.</param>
/// <param name="HopsLeft">Planned hops not yet delivered; on a loop, the hops left in this lap.</param>
/// <param name="Lap">On a loop, the lap being flown, from 1.</param>
/// <param name="LapHop">On a loop, the hop of this lap being flown, from 1.</param>
/// <param name="Laps">On a loop, what each lap made, the one being flown last.</param>
public sealed record TradeRunStatus(
    DateTimeOffset Started,
    double Capital,
    double Hold,
    IReadOnlyList<string> Stops,
    IReadOnlyList<KioskLeg> Planned,
    IReadOnlyList<TradeDelivery> Delivered,
    IReadOnlyList<TradeAboard> Aboard,
    double Wallet,
    double Realized,
    string? Position,
    TradeNext Next,
    KioskRun? Rest,
    int HopsLeft,
    IReadOnlyDictionary<string, string?> Kiosks,
    bool Recon,
    bool Loop = false,
    int Lap = 0,
    int LapHop = 0,
    IReadOnlyList<double>? Laps = null);

/// <summary>
/// A run as it is being flown: what the kiosks have recorded since it began,
/// and the rest of it planned again from there.
/// </summary>
/// <remarks>
/// <para>
/// Progress is read from the pilot's own transactions, not ticked by hand.
/// Game.log writes every commodity buy and sell with its SCU and total, but
/// names the shop only by its class - <c>SCShop_Admin_lt_base_g</c> - so
/// where it happened is the logs' word on where the pilot stood, the live
/// session's for this one.
/// </para>
/// <para>
/// The plan is not followed slavishly. After each delivery the rest is
/// planned again from the station the pilot is at, with the money they now
/// have and the prices their kiosks showed most recently: a price that moved
/// while they flew, or a sale that fetched less than planned, changes what
/// comes next. The planned hops are kept to measure "done" against.
/// </para>
/// <para>
/// The log writes the request, not the settlement - no reply follows it - so
/// a sale the server refused still counts here. That is the logs' limit, and
/// the same one every receipt in the app has.
/// </para>
/// </remarks>
public static class TradeRuns
{
    public static TradeRunStatus Progress(
        TradeRun run,
        IReadOnlyList<TradeRunTrade> trades,
        IReadOnlyList<KioskStation> stations,
        Func<string, string?> kioskFor,
        DateTimeOffset now)
    {
        var aboard = new List<TradeAboard>();
        var delivered = new List<TradeDelivery>();
        var wallet = run.Capital;
        string? position = null;

        foreach (var trade in trades.Where(t => t.At >= run.Started).OrderBy(t => t.At))
        {
            position = trade.Place ?? position;
            if (!trade.IsSell)
            {
                wallet -= trade.Amount;
                aboard.Add(new TradeAboard(trade.Commodity, trade.Place, trade.Units, trade.Amount, trade.At));
                continue;
            }

            wallet += trade.Amount;

            // First in, first out: the oldest SCU of the commodity aboard is
            // what was sold. SCU sold that were never bought on this run were
            // aboard before it began; their cost is not known.
            var left = trade.Units;
            double cost = 0;
            var costed = 0;
            string? from = null;
            for (var i = 0; i < aboard.Count && left > 0;)
            {
                var load = aboard[i];
                if (!Same(load.Commodity, trade.Commodity)) { i++; continue; }
                var take = Math.Min(left, load.Units);
                var unit = load.Units > 0 ? load.Cost / load.Units : 0;
                cost += take * unit;
                costed += take;
                left -= take;
                from ??= load.From;
                if (take == load.Units) aboard.RemoveAt(i);
                else { aboard[i] = load with { Units = load.Units - take, Cost = load.Cost - take * unit }; i++; }
            }

            var known = costed == trade.Units;
            var sale = new TradeDelivery(trade.Commodity, from, trade.Place, trade.Units,
                known ? cost : null, trade.Amount, known ? trade.Amount - cost : null, trade.At);

            // A hold is sold box by box: the 2026-08-26 log has four sells of
            // 20 SCU in 25 seconds at one counter. One commodity sold at one
            // place in one go is one delivery, not four hops.
            if (delivered.Count > 0 && delivered[^1] is var last
                && Same(last.Commodity, sale.Commodity) && Same(last.To, sale.To)
                && sale.At - last.At <= KioskMarket.VisitGap)
                delivered[^1] = last with
                {
                    Units = last.Units + sale.Units,
                    Cost = last.Cost is { } a && sale.Cost is { } b ? a + b : null,
                    Revenue = last.Revenue + sale.Revenue,
                    Profit = last.Profit is { } p && sale.Profit is { } q ? p + q : null,
                    From = last.From ?? sale.From,
                    At = sale.At,
                };
            else
                delivered.Add(sale);
        }

        position ??= run.Stops.FirstOrDefault();
        var realized = delivered.Sum(d => d.Profit ?? 0);
        var hopsLeft = Math.Max(0, run.Legs.Count - delivered.Count);
        var kiosks = run.Stops.Distinct(StringComparer.OrdinalIgnoreCase).ToDictionary(s => s, kioskFor, StringComparer.OrdinalIgnoreCase);

        var picked = stations.Where(s => run.Stops.Contains(s.Place, StringComparer.OrdinalIgnoreCase)).ToList();
        TradeNext next;
        KioskRun? rest = null;

        if (aboard.Count > 0)
        {
            // Something is aboard: sell it, where the pilot's own kiosks say it
            // fetches the most - not necessarily where the plan said, if a
            // price has moved since.
            var load = aboard.GroupBy(a => a.Commodity, StringComparer.OrdinalIgnoreCase)
                .Select(g => (Commodity: g.Key, Units: g.Sum(a => a.Units), From: g.First().From))
                .MaxBy(g => g.Units);
            // Anywhere but where it was bought - including where the pilot
            // stands, which is often where the plan sells it. A loop keeps to
            // its ring instead: selling two stations on pays more once and
            // leaves the pilot off the circuit they asked to fly.
            var ringTo = run.Loop ? run.Legs.FirstOrDefault(l => Same(l.From, load.From))?.To : null;
            var buyer = picked
                .Where(s => !Same(s.Place, load.From))
                .Select(s => (s.Place, Quote: s.Sell.FirstOrDefault(q => Same(q.Commodity, load.Commodity) && q.Verdict != "misread")))
                .Where(p => p.Quote is not null)
                .OrderByDescending(p => ringTo is not null && Same(p.Place, ringTo))
                .ThenByDescending(p => p.Quote!.Price)
                .FirstOrDefault();
            var planned = run.Legs.FirstOrDefault(l => Same(l.Commodity, load.Commodity) && Same(l.From, load.From))
                          ?? run.Legs.FirstOrDefault(l => Same(l.Commodity, load.Commodity));
            // No kiosk read at the run's stations buys it and the plan never
            // carried it: where it already sold on this run took it once.
            var soldBefore = delivered.LastOrDefault(d => Same(d.Commodity, load.Commodity) && d.To is not null);
            var place = buyer.Place ?? planned?.To ?? soldBefore?.To;
            next = new TradeNext("sell", load.Commodity, place, place is null ? null : kioskFor(place), load.Units,
                buyer.Quote?.Price ?? planned?.SellPrice
                    ?? (soldBefore is { Units: > 0 } b ? b.Revenue / b.Units : null),
                buyer.Quote?.Demand ?? planned?.SellDemand, null);
        }
        else if (run.Loop)
        {
            rest = NextLap(run, position, delivered, picked, wallet);
            var first = rest.Legs[0];
            next = new TradeNext("buy", first.Commodity, first.From, kioskFor(first.From), first.Units, first.BuyPrice,
                first.SellDemand, first.To);
        }
        else if (hopsLeft == 0 && delivered.Count > 0)
        {
            next = new TradeNext("done", null, position, null, 0, null, null, null);
        }
        else
        {
            // Plan the rest from here. A pilot who is not at one of the run's
            // stations - flying to the first, or somewhere else entirely - is
            // planned from where the next planned hop begins.
            var start = picked.Any(s => Same(s.Place, position)) ? position
                : run.Legs.ElementAtOrDefault(Math.Min(delivered.Count, Math.Max(0, run.Legs.Count - 1)))?.From ?? position;
            var plan = KioskRoutes.Plan(picked, null, Math.Max(0, wallet), run.Hold, null, now, legs: 0, runs: 40,
                minFill: run.MinFill, minProfit: run.MinProfit);
            rest = plan.Runs
                .Where(r => Same(r.Stops[0], start) && r.Legs.Count <= Math.Max(1, hopsLeft))
                .MaxBy(r => r.Profit);
            var first = rest?.Legs[0];
            next = first is null
                ? new TradeNext("done", null, position, null, 0, null, null, null)
                : new TradeNext("buy", first.Commodity, first.From, kioskFor(first.From), first.Units, first.BuyPrice,
                    first.SellDemand, first.To);
        }

        if (run.Loop && run.Legs.Count > 0)
        {
            // A lap ends with a delivery to the station the loop began at, and
            // the hop is the one on the ring the next step belongs to - not a
            // count of deliveries, which an off-ring sale throws out for good.
            // Replaying his 2026-12-14..16 trades through his recon's ring,
            // three deliveries read as "lap 2, hop 1" while he stood at Port
            // Tressler with Ammonia for Everus Harbor: hop 2 of lap 2.
            var ring = run.Legs;
            var home = ring[0].From;
            var laps = new List<double> { 0 };
            foreach (var d in delivered)
            {
                laps[^1] += d.Profit ?? 0;
                if (Same(d.To, home)) laps.Add(0);
            }
            var hop = next.Kind == "sell"
                ? ring.ToList().FindIndex(l => Same(l.To, next.Place))
                : ring.ToList().FindIndex(l => Same(l.From, next.Place));
            if (hop < 0) hop = delivered.Count % ring.Count;
            return new TradeRunStatus(run.Started, run.Capital, run.Hold, run.Stops, run.Legs, delivered, aboard,
                wallet, realized, position, next, rest, ring.Count - hop, kiosks, run.Recon,
                Loop: true, Lap: laps.Count, LapHop: hop + 1, Laps: laps);
        }

        return new TradeRunStatus(run.Started, run.Capital, run.Hold, run.Stops, run.Legs, delivered, aboard,
            wallet, realized, position, next, rest, hopsLeft, kiosks, run.Recon);
    }

    /// <summary>
    /// One lap of a loop from where the pilot is, each hop carrying the best
    /// load the latest kiosk prices give for the wallet it arrives with.
    /// </summary>
    /// <remarks>
    /// The lap starts at the pilot's station when it is on the ring; otherwise
    /// where the last delivery went, and failing that where the loop began -
    /// a pilot flying to the first station has not traded yet. A hop the
    /// latest prices no longer make worth flying keeps the load and prices it
    /// was planned with rather than vanishing: the ring is what was asked for,
    /// and a hop that drops out would leave the pilot nothing to do there.
    /// What is worth flying is not asked: the hop is flown either way, so any
    /// load that pays beats flying it empty.
    /// </remarks>
    private static KioskRun NextLap(TradeRun run, string? position, List<TradeDelivery> delivered,
        List<KioskStation> picked, double wallet)
    {
        var ring = run.Legs;
        bool OnRing(string? place) => place is not null && ring.Any(l => Same(l.From, place));
        var start = OnRing(position) ? position
            : OnRing(delivered.LastOrDefault()?.To) ? delivered[^1].To
            : ring[0].From;
        var at = Math.Max(0, ring.ToList().FindIndex(l => Same(l.From, start)));

        var legs = new List<KioskLeg>();
        var purse = Math.Max(0, wallet);
        for (var k = 0; k < ring.Count; k++)
        {
            var planned = ring[(at + k) % ring.Count];
            var from = picked.FirstOrDefault(s => Same(s.Place, planned.From));
            var to = picked.FirstOrDefault(s => Same(s.Place, planned.To));
            var leg = from is not null && to is not null
                ? KioskRoutes.BestLoad(from, to, purse, run.Hold) ?? planned
                : planned;
            legs.Add(leg);
            purse += leg.Profit;
        }
        return new KioskRun([.. legs.Select(l => l.From), legs[^1].To], legs, legs.Sum(l => l.Profit), purse, true);
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}

/// <summary>The run being flown, one at a time, kept so a restart mid-run does not lose it.</summary>
public sealed class TradeRunStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _path;
    private readonly Lock _gate = new();
    private TradeRun? _run;

    public TradeRunStore(string? directory = null)
    {
        _path = Path.Combine(directory ?? AppPaths.Root, "trade-run.json");
        try
        {
            if (File.Exists(_path)) _run = JsonSerializer.Deserialize<TradeRun>(File.ReadAllText(_path), Json);
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            _run = null;
        }
    }

    /// <summary>Moves on every change, so a caller can cache what it built from the run.</summary>
    public int Version { get; private set; }

    public TradeRun? Current
    {
        get { lock (_gate) return _run; }
    }

    public TradeRun Start(TradeRun run)
    {
        lock (_gate)
        {
            _run = run;
            Version++;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
                File.WriteAllText(_path, JsonSerializer.Serialize(_run, Json));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* kept in memory */ }
            return _run;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _run = null;
            Version++;
            try { File.Delete(_path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* forgotten in memory */ }
        }
    }
}
