namespace Quantumwake.Data;

/// <summary>One hop: buy a commodity at one station, sell it at the next.</summary>
/// <param name="Units">SCU bought, after the hold, the wallet and the shop's stock.</param>
/// <param name="LimitedBy"><c>hold</c>, <c>capital</c> or <c>stock</c> - whichever bit first.</param>
/// <param name="Oldest">The older of the two prices behind this hop.</param>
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
    DateTimeOffset Oldest);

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
public sealed record KioskRoutePlan(
    IReadOnlyList<KioskRun> Runs,
    IReadOnlyList<KioskLeg> Legs,
    IReadOnlyList<string> Stations,
    IReadOnlyList<string> Missing,
    int Misread,
    int Stale,
    double Capital,
    double Hold);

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
/// beside the price is the shop's own inventory, so selling is not capped and
/// a full hold sold into a counter near its limit will fetch less than shown.
/// The page says so.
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
        int runs = 8)
    {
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
                if (leg.Units <= 0) continue;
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
                if (leg.Units > 0) allLegs.Add(leg);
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
            [.. allLegs.OrderByDescending(l => l.Profit).ThenByDescending(l => l.Margin).Take(legs)],
            names,
            missing,
            misread,
            stale,
            capital,
            hold);
    }

    /// <summary>The load a wallet and a hold allow, and which of them stopped it.</summary>
    public static KioskLeg Size(string from, string to, KioskQuote buy, KioskQuote sell, double wallet, double hold)
    {
        var byWallet = buy.Price > 0 ? Math.Floor(wallet / buy.Price) : 0;
        var byHold = hold > 0 ? Math.Floor(hold) : double.PositiveInfinity;
        var byStock = buy.Stock is { } stock ? Math.Floor(stock) : double.PositiveInfinity;

        var units = Math.Max(0, Math.Min(byWallet, Math.Min(byHold, byStock)));
        var limitedBy = units == byStock && byStock < byHold && byStock <= byWallet ? "stock"
            : units == byWallet && byWallet < byHold ? "capital"
            : "hold";

        var margin = sell.Price - buy.Price;
        var oldest = buy.At < sell.At ? buy.At : sell.At;
        return new KioskLeg(from, to, buy.Commodity, buy.Price, sell.Price, margin,
            (int)Math.Min(units, int.MaxValue), units * buy.Price, units * margin, limitedBy, buy.Stock,
            buy.At, sell.At, oldest);
    }

    private static bool SameShape(KioskRun kept, KioskRun candidate) =>
        candidate.Legs.Count > kept.Legs.Count
        && candidate.Legs.Take(kept.Legs.Count).SequenceEqual(kept.Legs)
        && candidate.Profit - kept.Profit < kept.Profit * 0.05;
}
