namespace Quantumwake.Data;

/// <summary>One price to look at on one kiosk tab.</summary>
/// <param name="Buying">True: the buy tab (what the kiosk charges). False: the sell tab.</param>
/// <param name="Uex">What UEX last reported for it there - the number the visit is checking.</param>
/// <param name="Why">The load that put it on the list, in words.</param>
public sealed record ReconCheck(string Commodity, bool Buying, double? Uex, string? Why);

/// <summary>A station worth standing at, and what to look at on its kiosk.</summary>
/// <param name="TerminalId">UEX's id for the counter - what a kiosk visit is matched to.</param>
/// <param name="Terminal">UEX's name for the counter.</param>
/// <param name="Place">Where the counter is, as the map names it.</param>
/// <param name="Kiosk">The kiosk's name in game, "Admin - Seraphim": the terminal to open so it is read.</param>
public sealed record ReconStop(
    int TerminalId,
    string Terminal,
    string Place,
    string? System,
    IReadOnlyList<ReconCheck> Checks,
    string? Kiosk = null);

/// <summary>What <c>/api/recon/suggest</c> says.</summary>
/// <param name="Stops">In the order the best expected run visits them.</param>
/// <param name="Expected">That run, priced from UEX: what the recon is checking is real.</param>
/// <param name="Loads">Profitable loads UEX has between the stops.</param>
/// <param name="SystemDropped">True when no station in the asked system matched and the whole table was used.</param>
public sealed record ReconSuggestion(
    IReadOnlyList<ReconStop> Stops,
    KioskRun? Expected,
    int Loads,
    string? System,
    bool SystemDropped,
    double Capital,
    double Hold,
    int Picked = 0);

/// <summary>A price the pilot set by hand: typed off the kiosk, or "not on this kiosk".</summary>
public sealed record ReconMark(int TerminalId, string Commodity, bool Buying, double? Price, bool Missing, DateTimeOffset At);

/// <summary>A recon the pilot started: the stops, and what they marked by hand.</summary>
public sealed record ReconTask(
    DateTimeOffset Created,
    double Capital,
    double Hold,
    string? Ship,
    string? System,
    IReadOnlyList<ReconStop> Stops,
    IReadOnlyList<ReconMark> Marks);

/// <summary>One check as it stands.</summary>
/// <param name="State"><c>read</c> off a kiosk, <c>typed</c> by hand, <c>missing</c> from the kiosk, or <c>todo</c>.</param>
public sealed record ReconCheckState(
    string Commodity,
    bool Buying,
    double? Uex,
    string? Why,
    string State,
    double? Price,
    DateTimeOffset? At);

/// <summary>One stop as it stands.</summary>
/// <param name="KioskPlace">The place the price book credits this counter's kiosk visits to.</param>
/// <param name="LastRead">The newest kiosk visit there, however old.</param>
/// <param name="Extra">Prices read there since the recon began that were not on the list - they price the run too.</param>
public sealed record ReconStopState(
    int TerminalId,
    string Terminal,
    string Place,
    string? System,
    string? KioskPlace,
    DateTimeOffset? LastRead,
    int Done,
    int Extra,
    IReadOnlyList<ReconCheckState> Checks,
    string? Kiosk = null);

/// <summary>What <c>/api/recon</c> says.</summary>
/// <param name="Next">The first stop with a check still open.</param>
public sealed record ReconStatus(
    DateTimeOffset Created,
    double Capital,
    double Hold,
    string? Ship,
    string? System,
    IReadOnlyList<ReconStopState> Stops,
    int Done,
    int Total,
    int StopsDone,
    string? Next);

/// <summary>
/// Price recon: which stations to stand at before committing to a run, what
/// to look at on each kiosk, and the run that comes out of what was seen.
/// </summary>
/// <remarks>
/// <para>
/// UEX's table is crowd-reported and often days old; a kiosk is first-hand and
/// now. The suggestion uses UEX for the one thing it is good at - knowing
/// where the money has been - and the run at the end uses only what the
/// pilot's own kiosks showed, through <see cref="KioskRoutes"/>.
/// </para>
/// <para>
/// Stations are chosen as a set, not as the ends of the best single haul. A
/// set is worth the sum, over its stations, of the best load from that station
/// to another in the set: a stop with nothing to carry onward is a leg flown
/// empty. The set grows one station at a time by whichever adds most, so the
/// suggestion is a circuit where every stop has a reason to be in it.
/// </para>
/// <para>
/// Travel is not weighed. The table has no distances between counters, and a
/// guess would rank a quiet run by Lagrange stations under one that crosses
/// the system twice. The system filter is the one control on distance there
/// is, and the page says so.
/// </para>
/// </remarks>
public static class KioskRecon
{
    /// <summary>Checks listed per stop. More is a shopping list nobody reads at a kiosk.</summary>
    public const int ChecksPerStop = 6;

    /// <summary>A kiosk read this long before the recon began still ticks its checks.</summary>
    public static readonly TimeSpan Grace = TimeSpan.FromHours(1);

    private sealed record Load(int From, int To, string Commodity, double Buy, double Sell, double Profit);

    public static ReconSuggestion Suggest(
        IEnumerable<KeyValuePair<string, List<UexMarketRow>>> matrix,
        Func<string, (string Place, string? System)?> placeOf,
        double capital,
        double hold,
        string? system,
        int? fromTerminal,
        int stops,
        DateTimeOffset now,
        double minFill = 0,
        double minProfit = 0,
        Func<int, string?>? kioskName = null,
        IReadOnlyCollection<string>? only = null)
    {
        stops = Math.Clamp(stops, 2, 6);
        var table = matrix.ToList();

        // The stations the pilot ticked on "Your kiosk prices" (1.2.146): the
        // suggestion picks among those and no others, whatever the system
        // says - the ticks already say where the pilot means to fly.
        var picked = only is { Count: > 0 }
            ? new HashSet<string>(only.Where(p => !string.IsNullOrWhiteSpace(p)), StringComparer.OrdinalIgnoreCase)
            : null;
        if (picked is { Count: > 0 }) system = null;

        var names = new Dictionary<int, string>();
        var where = new Dictionary<int, (string Place, string? System)?>();
        (string Place, string? System)? Where(UexMarketRow row)
        {
            names.TryAdd(row.TerminalId, row.Terminal);
            if (!where.TryGetValue(row.TerminalId, out var known))
                where[row.TerminalId] = known = placeOf(row.Terminal);
            return known;
        }

        List<Load> LoadsIn(string? only)
        {
            bool Admit(UexMarketRow row) =>
                (only is null || string.Equals(Where(row)?.System, only, StringComparison.OrdinalIgnoreCase))
                && (picked is null || picked.Contains(Where(row)?.Place ?? row.Terminal) || picked.Contains(row.Terminal));

            var loads = new List<Load>();
            foreach (var (commodity, rows) in table)
            {
                var buys = rows.Where(r => r.Buy > 0 && Admit(r)).ToList();
                var sells = rows.Where(r => r.Sell > 0 && Admit(r)).ToList();
                foreach (var b in buys)
                foreach (var s in sells)
                {
                    if (s.TerminalId == b.TerminalId || s.Sell <= b.Buy) continue;
                    var (units, market) = Units((double)b.Buy, (double)b.BuyScu, (double)s.SellScu, capital, hold);
                    if (units <= 0) continue;
                    // Not worth flying by the pilot's own measure: such a load
                    // must not pull a station into the set or a check onto it.
                    var profit = units * (double)(s.Sell - b.Buy);
                    if (profit < minProfit) continue;
                    if (market && hold > 0 && units < Math.Clamp(minFill, 0, 1) * hold) continue;
                    Where(b); Where(s);
                    loads.Add(new Load(b.TerminalId, s.TerminalId, commodity, (double)b.Buy, (double)s.Sell, profit));
                }
            }
            return loads;
        }

        var dropped = false;
        var all = LoadsIn(system is { Length: > 0 } ? system : null);
        if (all.Count == 0 && system is { Length: > 0 })
        {
            all = LoadsIn(null);
            dropped = true;
        }
        if (all.Count == 0)
            return new ReconSuggestion([], null, 0, system, dropped, capital, hold, picked?.Count ?? 0);

        // The best load each way between two counters.
        var best = new Dictionary<(int, int), Load>();
        foreach (var load in all)
            if (!best.TryGetValue((load.From, load.To), out var held) || load.Profit > held.Profit)
                best[(load.From, load.To)] = load;

        double Worth(IReadOnlyCollection<int> set) => set.Sum(a =>
            set.Where(b => b != a).Select(b => best.TryGetValue((a, b), out var l) ? l.Profit : 0).DefaultIfEmpty(0).Max());

        // Seed with the best haul, or the best haul from where the pilot is.
        var top = all.Where(l => fromTerminal is null || l.From == fromTerminal || l.To == fromTerminal)
            .MaxBy(l => l.Profit) ?? all.MaxBy(l => l.Profit)!;
        var set = new List<int> { top.From, top.To };

        // Candidates are counters that appear in the better loads; the rest
        // cannot add more than they do.
        var candidates = all.OrderByDescending(l => l.Profit).Take(3000)
            .SelectMany(l => new[] { l.From, l.To }).Distinct().ToList();

        while (set.Count < stops)
        {
            var current = Worth(set);
            int? pick = null;
            var gain = 0.0;
            foreach (var c in candidates)
            {
                if (set.Contains(c)) continue;
                var g = Worth([.. set, c]) - current;
                if (g > gain) { gain = g; pick = c; }
            }
            if (pick is not { } chosen) break;
            set.Add(chosen);
        }

        string Display(int id) => where.GetValueOrDefault(id)?.Place ?? names[id];
        var label = set.ToDictionary(id => id, Display);
        // Two counters at one place (an Admin and a TDD in the same city) keep
        // their own names so the route between them reads as two stops.
        foreach (var clash in label.GroupBy(p => p.Value, StringComparer.OrdinalIgnoreCase).Where(g => g.Count() > 1).ToList())
            foreach (var (id, _) in clash)
                label[id] = names[id];

        // The run UEX expects through the set, by the same planner the end of
        // the recon uses - so the two numbers can be put side by side.
        var expected = Expected(table, set, label, capital, hold, now, minFill, minProfit);
        var fromName = fromTerminal is { } f && label.TryGetValue(f, out var fn) ? fn : null;
        var run = expected.Runs
            .Where(r => fromName is null || string.Equals(r.Stops[0], fromName, StringComparison.OrdinalIgnoreCase))
            .FirstOrDefault() ?? expected.Runs.FirstOrDefault();

        // Visiting order: the expected run's, then whatever it left out.
        var order = new List<int>();
        if (run is not null)
            foreach (var stop in run.Stops)
                if (label.FirstOrDefault(p => string.Equals(p.Value, stop, StringComparison.OrdinalIgnoreCase)) is { Value: not null } hit
                    && !order.Contains(hit.Key))
                    order.Add(hit.Key);
        if (fromTerminal is { } start && set.Contains(start) && !order.Contains(start))
            order.Insert(0, start);
        order.AddRange(set.Where(id => !order.Contains(id)));

        // What to look at: both ends of the best loads inside the set, until
        // every stop has its share. A buy price is only worth reading where
        // a stop in the set pays more for it, and the reverse.
        var checks = set.ToDictionary(id => id, _ => new List<ReconCheck>());
        var inside = all.Where(l => set.Contains(l.From) && set.Contains(l.To))
            .OrderByDescending(l => l.Profit).ToList();
        foreach (var load in inside)
        {
            var buyList = checks[load.From];
            var sellList = checks[load.To];
            var hasBuy = buyList.Any(c => c.Buying && Same(c.Commodity, load.Commodity));
            var hasSell = sellList.Any(c => !c.Buying && Same(c.Commodity, load.Commodity));
            if (hasBuy && hasSell) continue;
            if ((!hasBuy && buyList.Count >= ChecksPerStop) || (!hasSell && sellList.Count >= ChecksPerStop)) continue;
            if (!hasBuy)
                buyList.Add(new ReconCheck(load.Commodity, true, load.Buy,
                    $"sells at {label[load.To]} for {load.Sell:N0}"));
            if (!hasSell)
                sellList.Add(new ReconCheck(load.Commodity, false, load.Sell,
                    $"bought at {label[load.From]} for {load.Buy:N0}"));
        }

        var stopList = order.Select(id => new ReconStop(id, names[id], label[id], where.GetValueOrDefault(id)?.System,
            [.. checks[id].OrderBy(c => c.Buying ? 0 : 1)], kioskName?.Invoke(id))).ToList();

        return new ReconSuggestion(stopList, run, inside.Count, system, dropped, capital, hold, picked?.Count ?? 0);
    }

    /// <summary>Where each check stands: read off a kiosk, set by hand, or still to look at.</summary>
    public static ReconStatus Status(ReconTask task, IReadOnlyList<KioskStation> stations, Func<string, int?> terminalIdFor,
        Func<int, string?>? kioskNameFor = null)
    {
        var byId = Kiosks(task, stations, terminalIdFor);
        var since = task.Created - Grace;

        var stops = new List<ReconStopState>();
        foreach (var stop in task.Stops)
        {
            var kiosk = byId.GetValueOrDefault(stop.TerminalId);
            var states = stop.Checks.Select(check =>
            {
                var mark = task.Marks.LastOrDefault(m => m.TerminalId == stop.TerminalId
                    && m.Buying == check.Buying && Same(m.Commodity, check.Commodity));
                var quote = kiosk is null ? null
                    : (check.Buying ? kiosk.Buy : kiosk.Sell).FirstOrDefault(q => Same(q.Commodity, check.Commodity));

                // A kiosk read after the hand mark wins: the kiosk was looked at again.
                if (quote is not null && quote.At >= since && quote.Verdict != "misread"
                    && (mark is null || quote.At > mark.At))
                    return new ReconCheckState(check.Commodity, check.Buying, check.Uex, check.Why, "read", quote.Price, quote.At);
                if (mark is { Missing: true })
                    return new ReconCheckState(check.Commodity, check.Buying, check.Uex, check.Why, "missing", null, mark.At);
                if (mark is { Price: { } typed })
                    return new ReconCheckState(check.Commodity, check.Buying, check.Uex, check.Why, "typed", typed, mark.At);
                return new ReconCheckState(check.Commodity, check.Buying, check.Uex, check.Why, "todo", null, null);
            }).ToList();

            var extra = kiosk is null ? 0
                : kiosk.Buy.Select(q => (true, q)).Concat(kiosk.Sell.Select(q => (false, q)))
                    .Count(p => p.q.At >= since
                                && !stop.Checks.Any(c => c.Buying == p.Item1 && Same(c.Commodity, p.q.Commodity)));

            stops.Add(new ReconStopState(stop.TerminalId, stop.Terminal, stop.Place, stop.System,
                kiosk?.Place, kiosk?.LastAt, states.Count(s => s.State != "todo"), extra, states,
                stop.Kiosk ?? kioskNameFor?.Invoke(stop.TerminalId)));
        }

        return new ReconStatus(task.Created, task.Capital, task.Hold, task.Ship, task.System, stops,
            stops.Sum(s => s.Done), stops.Sum(s => s.Checks.Count),
            stops.Count(s => s.Done == s.Checks.Count),
            stops.FirstOrDefault(s => s.Done < s.Checks.Count)?.Place);
    }

    /// <summary>
    /// The stops as stations the run planner can use: every price their kiosks
    /// showed, with what the pilot typed laid over it and anything marked
    /// missing taken out.
    /// </summary>
    /// <param name="demandAt">UEX's demand at a counter for a commodity, for the sell prices that came without one.</param>
    public static IReadOnlyList<KioskStation> Stations(ReconTask task, IReadOnlyList<KioskStation> stations, Func<string, int?> terminalIdFor,
        Func<int, string, (double Scu, DateTimeOffset? At)?>? demandAt = null)
    {
        var byId = Kiosks(task, stations, terminalIdFor);
        var list = new List<KioskStation>();
        foreach (var stop in task.Stops)
        {
            var kiosk = byId.GetValueOrDefault(stop.TerminalId);
            var buy = kiosk?.Buy.ToList() ?? [];
            var sell = kiosk?.Sell.ToList() ?? [];

            foreach (var mark in task.Marks.Where(m => m.TerminalId == stop.TerminalId))
            {
                var side = mark.Buying ? buy : sell;
                var read = side.FindIndex(q => Same(q.Commodity, mark.Commodity));
                if (read >= 0 && side[read].At > mark.At) continue;   // read again since
                if (read >= 0) side.RemoveAt(read);
                if (mark.Price is { } price && !mark.Missing)
                    side.Add(new KioskQuote(mark.Commodity, mark.Buying, price, null, mark.At, 1, 0,
                        stop.Checks.FirstOrDefault(c => c.Buying == mark.Buying && Same(c.Commodity, mark.Commodity))?.Uex,
                        "typed"));
            }

            if (buy.Count == 0 && sell.Count == 0) continue;
            if (demandAt is not null)
                sell = [.. sell.Select(q => q.Demand is null && demandAt(stop.TerminalId, q.Commodity) is { } d
                    ? q with { Demand = d.Scu, DemandAt = d.At } : q)];
            list.Add(new KioskStation(stop.Place, stop.System, stop.Terminal,
                new[] { kiosk?.LastAt ?? DateTimeOffset.MinValue }.Concat(task.Marks.Where(m => m.TerminalId == stop.TerminalId).Select(m => m.At)).Max(),
                buy, sell));
        }
        return list;
    }

    /// <summary>
    /// The price book's station for each stop: by name first, then by UEX
    /// counter. Name first because the two lists name places the same way -
    /// both come from the game's own location names - while UEX's counter
    /// names do not: "Admin - Seraphim" is the kiosk at Seraphim Station.
    /// </summary>
    private static Dictionary<int, KioskStation> Kiosks(ReconTask task, IReadOnlyList<KioskStation> stations, Func<string, int?> terminalIdFor)
    {
        var byId = new Dictionary<int, KioskStation>();
        foreach (var stop in task.Stops)
        {
            var hit = stations.Where(s => Same(s.Place, stop.Place)).MaxBy(s => s.LastAt)
                      ?? stations.Where(s => terminalIdFor(s.Place) == stop.TerminalId).MaxBy(s => s.LastAt);
            if (hit is not null) byId[stop.TerminalId] = hit;
        }
        return byId;
    }

    private static KioskRoutePlan Expected(
        List<KeyValuePair<string, List<UexMarketRow>>> table, List<int> set, Dictionary<int, string> label,
        double capital, double hold, DateTimeOffset now, double minFill, double minProfit)
    {
        var stations = set.Select(id =>
        {
            KioskQuote Quote(string commodity, UexMarketRow row, bool buying)
            {
                var price = (double)(buying ? row.Buy : row.Sell);
                var stock = buying && row.BuyScu > 0 ? (double?)row.BuyScu : null;
                var demand = !buying && row.SellScu > 0 ? (double?)row.SellScu : null;
                var at = row.Seen > 0 ? DateTimeOffset.FromUnixTimeSeconds(row.Seen) : now;
                return new KioskQuote(commodity, buying, price, stock, at, 1, 0, price, "uex",
                    demand, demand is null ? null : at);
            }

            var buy = new List<KioskQuote>();
            var sell = new List<KioskQuote>();
            foreach (var (commodity, rows) in table)
            foreach (var row in rows.Where(r => r.TerminalId == id))
            {
                if (row.Buy > 0) buy.Add(Quote(commodity, row, true));
                if (row.Sell > 0) sell.Add(Quote(commodity, row, false));
            }
            return new KioskStation(label[id], null, null, now, buy, sell);
        }).ToList();

        return KioskRoutes.Plan(stations, null, capital > 0 ? capital : 1e9, hold, null, now, legs: 0, runs: 12,
            minFill: minFill, minProfit: minProfit);
    }

    /// <summary>
    /// SCU of one load: the hold, the wallet, the shop's stock and the buyer's
    /// demand, whichever is least - and whether the market was what stopped it.
    /// </summary>
    private static (double Units, bool Market) Units(double buy, double stock, double demand, double capital, double hold)
    {
        var mine = double.PositiveInfinity;
        if (hold > 0) mine = Math.Floor(hold);
        if (capital > 0) mine = Math.Min(mine, Math.Floor(capital / buy));
        var market = double.PositiveInfinity;
        if (stock > 0) market = Math.Min(market, Math.Floor(stock));
        if (demand > 0) market = Math.Min(market, Math.Floor(demand));
        var units = Math.Min(mine, market);
        return (double.IsPositiveInfinity(units) ? 1 : units, market < mine);
    }

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
}
