namespace Quantumwake.Data;

/// <summary>One hop: buy a commodity at one station, sell it at the next.</summary>
/// <param name="Units">SCU bought, after the hold, the wallet, the shop's stock and the buyer's demand.</param>
/// <param name="LimitedBy"><c>hold</c>, <c>capital</c>, <c>stock</c> or <c>demand</c> - whichever bit first.</param>
/// <param name="Oldest">The older of the two prices behind this hop.</param>
/// <param name="SellDemand">What UEX says the buyer takes, SCU; null when it has no figure.</param>
/// <param name="Thin">Below what the pilot called worth flying: left out of every run, kept in the list of loads.</param>
/// <param name="DemandSold">The demand is what the pilot sold there in one visit, not UEX's figure.</param>
public sealed record KioskLeg(
    string From,
    string To,
    string Commodity,
    double BuyPrice,
    double SellPrice,
    double Margin,
    int Units,
    double Outlay,
    double Profit,
    string LimitedBy,
    double? BuyStock,
    DateTimeOffset BuyAt,
    DateTimeOffset SellAt,
    DateTimeOffset Oldest,
    double? SellDemand = null,
    DateTimeOffset? DemandAt = null,
    bool Thin = false,
    bool DemandSold = false);

/// <summary>A run through several of the chosen stations, one load per hop.</summary>
/// <param name="Stops">The stations in order; a loop ends where it started.</param>
/// <param name="Legs">One per hop; each sized with what the previous hops earned.</param>
/// <param name="Loop">Whether it ends where it started.</param>
public sealed record KioskRun(
    IReadOnlyList<string> Stops,
    IReadOnlyList<KioskLeg> Legs,
    double Profit,
    double EndCapital,
    bool Loop);

/// <summary>What <c>/api/kiosk-book/routes</c> says.</summary>
/// <param name="Stations">The chosen stations that have any usable price.</param>
/// <param name="Missing">Chosen stations no kiosk reading covers.</param>
/// <param name="Misread">Prices left out because UEX puts them beyond a factor of two.</param>
/// <param name="Stale">Prices left out for being older than asked.</param>
/// <param name="Thin">Profitable loads left out as not worth flying.</param>
public sealed record KioskRoutePlan(
    IReadOnlyList<KioskRun> Runs,
    IReadOnlyList<KioskLeg> Legs,
    IReadOnlyList<string> Stations,
    IReadOnlyList<string> Missing,
    int Misread,
    int Stale,
    double Capital,
    double Hold,
    int Thin = 0,
    double MinFill = 0,
    double MinProfit = 0);

/// <summary>
/// Trade routes through a list of stations, priced only from what the pilot's
/// own kiosks showed.
/// </summary>
/// <remarks>
/// <para>
/// UEX's planner already ranks the whole verse; this answers a narrower
/// question with first-hand numbers: of these stations, which I have stood
/// at, what is the best thing to carry between them, and how far does a
/// given wallet go. The wallet matters as much as the hold - a 96 SCU hold
/// and 200,000 aUEC buys 96 SCU of Agricium at no station, and the run that
/// fills the hold with something cheaper can be worth more.
/// </para>
/// <para>
/// A multi-stop run grows its capital as it goes: each hop is sized with what
/// the hops before it earned. One load per hop, the whole of it sold at the
/// next stop, and a hop with nothing worth carrying is not taken - flying
/// empty to reposition is a choice the pilot can make by picking the stations.
/// </para>
/// <para>
/// What the sell tab cannot say is how much the counter will take. Its figure
/// beside the price is the shop's own inventory, so the sale is capped at the
/// demand UEX last heard for that counter, the one number here that is not
/// the pilot's own; with no figure the sale is not capped, and the page says
/// which. UEX reports demand on 1,588 of its 1,884 sell rows (2026-12-07),
/// and 878 of those take less than a 96 SCU hold: sold without it, a full C2
/// was a promise larger than the buyer at more than half of them.
/// </para>
/// <para>
/// A load the market keeps small can still rank: 18 SCU of something dear
/// outearns 96 of something cheap. The pilot sets what is worth flying - a
/// share of the hold the shop or the buyer must allow, and a least profit per
/// hop - and a load below it is left out of every run. A load the wallet keeps
/// small is not thin: that is the pilot's capital, which the slider moves.
/// </para>
/// </remarks>
public static class KioskRoutes
{
    /// <summary>Most hops a run is searched to. Five stops is an evening; more is a list, not a route.</summary>
    public const int MaxHops = 4;

    public static KioskRoutePlan Plan(
        IReadOnlyList<KioskStation> stations,
        IReadOnlyCollection<string>? chosen,
        double capital,
        double hold,
        TimeSpan? maxAge,
        DateTimeOffset now,
        int legs = 30,
        int runs = 8,
        double minFill = 0,
        double minProfit = 0)
    {
        minFill = Math.Clamp(minFill, 0, 1);
        bool IsThin(KioskLeg leg) => leg.Profit < minProfit
            || (hold > 0 && minFill > 0 && leg.LimitedBy is "stock" or "demand" && leg.Units < minFill * hold);

        var picked = chosen is { Count: > 0 }
            ? stations.Where(s => chosen.Contains(s.Place, StringComparer.OrdinalIgnoreCase)).ToList()
            : [.. stations];
        var missing = chosen is { Count: > 0 }
            ? chosen.Where(c => !stations.Any(s => string.Equals(s.Place, c, StringComparison.OrdinalIgnoreCase))).ToList()
            : [];

        var misread = 0;
        var stale = 0;
        bool Usable(KioskQuote q)
        {
            if (q.Verdict == "misread") { misread++; return false; }
            if (maxAge is { } age && now - q.At > age) { stale++; return false; }
            return true;
        }

        var buy = picked.ToDictionary(s => s.Place, s => s.Buy.Where(Usable).ToList(), StringComparer.OrdinalIgnoreCase);
        var sell = picked.ToDictionary(s => s.Place, s => s.Sell.Where(Usable).ToList(), StringComparer.OrdinalIgnoreCase);

        // Best load from one station to another with a given wallet.
        KioskLeg? Best(string from, string to, double wallet)
        {
            KioskLeg? best = null;
            foreach (var b in buy[from])
            {
                var s = sell[to].FirstOrDefault(q => string.Equals(q.Commodity, b.Commodity, StringComparison.OrdinalIgnoreCase));
                if (s is null || s.Price <= b.Price) continue;
                var leg = Size(from, to, b, s, wallet, hold);
                if (leg.Units <= 0 || IsThin(leg)) continue;
                if (best is null || leg.Profit > best.Profit) best = leg;
            }
            return best;
        }

        var names = picked.Select(s => s.Place).ToList();

        // Every profitable pairing, not only each pair's best: a pilot short
        // of capital wants to see the cheaper load the best one displaced.
        var allLegs = new List<KioskLeg>();
        foreach (var from in names)
        foreach (var to in names)
        {
            if (string.Equals(from, to, StringComparison.OrdinalIgnoreCase)) continue;
            foreach (var b in buy[from])
            {
                var s = sell[to].FirstOrDefault(q => string.Equals(q.Commodity, b.Commodity, StringComparison.OrdinalIgnoreCase));
                if (s is null || s.Price <= b.Price) continue;
                var leg = Size(from, to, b, s, capital, hold);
                if (leg.Units > 0) allLegs.Add(IsThin(leg) ? leg with { Thin = true } : leg);
            }
        }

        // Runs: every simple path through the chosen stations up to MaxHops,
        // each hop taking the best load for the wallet it arrives with, and
        // optionally closing back to its start.
        var found = new List<KioskRun>();
        var path = new List<string>();
        var taken = new List<KioskLeg>();
        var hops = Math.Min(MaxHops, Math.Max(1, names.Count));

        void Walk(string at, double wallet)
        {
            if (taken.Count > 0)
                found.Add(new KioskRun([.. path], [.. taken], taken.Sum(l => l.Profit), wallet, false));

            if (taken.Count >= hops) return;
            foreach (var next in names)
            {
                var closes = string.Equals(next, path[0], StringComparison.OrdinalIgnoreCase);
                if (path.Contains(next, StringComparer.OrdinalIgnoreCase) && !(closes && path.Count >= 2)) continue;
                if (Best(at, next, wallet) is not { } leg) continue;

                path.Add(next);
                taken.Add(leg);
                if (closes)
                    found.Add(new KioskRun([.. path], [.. taken], taken.Sum(l => l.Profit), wallet + leg.Profit, true));
                else
                    Walk(next, wallet + leg.Profit);
                path.RemoveAt(path.Count - 1);
                taken.RemoveAt(taken.Count - 1);
            }
        }

        foreach (var start in names)
        {
            path.Add(start);
            Walk(start, capital);
            path.Clear();
        }

        // The best few, with a run that is only a longer copy of a better one
        // kept out: A→B→C beating A→B by a hundred aUEC is not news.
        var chosenRuns = new List<KioskRun>();
        foreach (var run in found.OrderByDescending(r => r.Profit).ThenBy(r => r.Legs.Count))
        {
            if (chosenRuns.Count >= runs) break;
            if (chosenRuns.Any(c => SameShape(c, run))) continue;
            chosenRuns.Add(run);
        }

        return new KioskRoutePlan(
            chosenRuns,
            [.. allLegs.OrderBy(l => l.Thin).ThenByDescending(l => l.Profit).ThenByDescending(l => l.Margin).Take(legs)],
            names,
            missing,
            misread,
            stale,
            capital,
            hold,
            allLegs.Count(l => l.Thin),
            minFill,
            minProfit);
    }

    /// <summary>The load a wallet, a hold, the shop and the buyer allow, and which of them stopped it.</summary>
    public static KioskLeg Size(string from, string to, KioskQuote buy, KioskQuote sell, double wallet, double hold)
    {
        var byWallet = buy.Price > 0 ? Math.Floor(wallet / buy.Price) : 0;
        var byHold = hold > 0 ? Math.Floor(hold) : double.PositiveInfinity;
        var byStock = buy.Stock is { } stock ? Math.Floor(stock) : double.PositiveInfinity;
        var byDemand = sell.Demand is > 0 ? Math.Floor(sell.Demand.Value) : double.PositiveInfinity;

        var units = Math.Max(0, Math.Min(Math.Min(byWallet, byHold), Math.Min(byStock, byDemand)));
        // On a tie the hold is named first - a full hold is the good news - then
        // the market, then the wallet: the slider can fix the wallet.
        var limitedBy = units == byHold ? "hold"
            : units == byDemand ? "demand"
            : units == byStock ? "stock"
            : "capital";

        var margin = sell.Price - buy.Price;
        var oldest = buy.At < sell.At ? buy.At : sell.At;
        return new KioskLeg(from, to, buy.Commodity, buy.Price, sell.Price, margin,
            (int)Math.Min(units, int.MaxValue), units * buy.Price, units * margin, limitedBy, buy.Stock,
            buy.At, sell.At, oldest, sell.Demand, sell.DemandAt, DemandSold: sell.DemandSold);
    }

    private static bool SameShape(KioskRun kept, KioskRun candidate) =>
        candidate.Legs.Count > kept.Legs.Count
        && candidate.Legs.Take(kept.Legs.Count).SequenceEqual(kept.Legs)
        && candidate.Profit - kept.Profit < kept.Profit * 0.05;
}
