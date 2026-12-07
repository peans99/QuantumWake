using Quantumwake.Core.State;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>
/// The price book, the recon and the run being flown, put together the same
/// way for the API and for the live state - so the MFD's next step and the
/// Routes page's never disagree.
/// </summary>
internal static class TradeRunPicture
{
    /// <summary>The price book as visits and stations, each frame placed by the logs and the live session.</summary>
    internal static KioskBookReport Book(ScreenReadingStore readings, LogLibrary lib, UexData uex, SessionSummary? live, int visits = 60)
    {
        var beliefs = new LibraryBeliefs(lib, acrossWipes: true, live);
        var book = KioskMarket.Read(readings.Prices.Frames(),
            at => beliefs.WhereAt(at) is { } where ? (where.Name, where.System) : null,
            uex.TerminalFor, uex.Market, visits, uex.TerminalIdFor);
        return book with { Stations = KioskMarket.LiftDemand(book.Stations, Sold(lib, live)) };
    }

    /// <summary>How far back the pilot's own sales count as a counter's demand.</summary>
    internal static readonly TimeSpan SoldWindow = TimeSpan.FromDays(60);

    /// <summary>
    /// The most of each commodity the pilot has sold at each place in one visit,
    /// over <see cref="SoldWindow"/> - a hold sold box by box counted once.
    /// </summary>
    internal static Dictionary<(string Place, string Commodity), (int Units, DateTimeOffset At)> Sold(LogLibrary lib, SessionSummary? live)
    {
        var most = new Dictionary<(string, string), (int Units, DateTimeOffset At)>(PlaceCommodity.Instance);
        (string Place, string Commodity, int Units, DateTimeOffset At)? visit = null;

        void Close()
        {
            if (visit is not { } v) return;
            var key = (v.Place, v.Commodity);
            if (!most.TryGetValue(key, out var best) || v.Units > best.Units) most[key] = (v.Units, v.At);
        }

        foreach (var sale in Trades(lib, live, DateTimeOffset.Now - SoldWindow).Where(t => t.IsSell && t.Place is not null))
        {
            if (visit is { } v && PlaceCommodity.Same(v.Place, sale.Place) && PlaceCommodity.Same(v.Commodity, sale.Commodity)
                && sale.At - v.At <= KioskMarket.VisitGap)
            {
                visit = v with { Units = v.Units + sale.Units, At = sale.At };
                continue;
            }
            Close();
            visit = (sale.Place!, sale.Commodity, sale.Units, sale.At);
        }
        Close();
        return most;
    }

    /// <summary>UEX's price table with each counter's demand raised to the pilot's own sales there.</summary>
    internal static IReadOnlyList<KeyValuePair<string, List<UexMarketRow>>> LiftedTable(LogLibrary lib, UexData uex, SessionSummary? live)
    {
        var table = uex.MarketTable();
        var sold = Sold(lib, live)
            .Select(s => (Id: uex.TerminalIdFor(s.Key.Place), s.Key.Commodity, s.Value.Units))
            .Where(s => s.Id is not null)
            .GroupBy(s => (s.Id!.Value, s.Commodity.ToLowerInvariant()))
            .ToDictionary(g => g.Key, g => g.Max(s => s.Units));
        if (sold.Count == 0) return table;
        return [.. table.Select(pair => new KeyValuePair<string, List<UexMarketRow>>(pair.Key, [.. pair.Value.Select(row =>
            row.Sell > 0 && row.SellScu > 0 && sold.TryGetValue((row.TerminalId, pair.Key.ToLowerInvariant()), out var units) && units > row.SellScu
                ? row with { SellScu = units }
                : row)]))];
    }

    private sealed class PlaceCommodity : IEqualityComparer<(string, string)>
    {
        public static readonly PlaceCommodity Instance = new();
        public static bool Same(string? a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);
        public bool Equals((string, string) x, (string, string) y) => Same(x.Item1, y.Item1) && Same(x.Item2, y.Item2);
        public int GetHashCode((string, string) k) =>
            HashCode.Combine(StringComparer.OrdinalIgnoreCase.GetHashCode(k.Item1), StringComparer.OrdinalIgnoreCase.GetHashCode(k.Item2));
    }

    /// <summary>What UEX says a counter takes of a commodity, for sell prices that came without it.</summary>
    internal static Func<int, string, (double Scu, DateTimeOffset? At)?> Demand(UexData uex) => (id, commodity) =>
        uex.Market(commodity).FirstOrDefault(r => r.TerminalId == id && r.SellScu > 0) is { } row
            ? ((double)row.SellScu, row.Seen > 0 ? DateTimeOffset.FromUnixTimeSeconds(row.Seen) : null)
            : null;

    /// <summary>The kiosk to open at a place: UEX's commodity counter there, Admin or TDD.</summary>
    internal static Func<string, string?> Kiosk(UexData uex) => place => uex.TerminalFor(place);

    /// <summary>
    /// Every commodity transaction since a moment: the stored sessions', and
    /// the live one's, which the store holds only as of its last scan.
    /// </summary>
    internal static List<TradeRunTrade> Trades(LogLibrary lib, SessionSummary? live, DateTimeOffset since)
    {
        var beliefs = new LibraryBeliefs(lib, acrossWipes: true, live);
        var stored = lib.EverySession()
            .Where(s => s.EndedAt >= since)
            .Where(s => live is null || !(s.Id == live.Id && s.StartedAt == live.StartedAt))
            .SelectMany(s => s.Trades);
        var all = live is null ? stored : stored.Concat(live.Trades);

        return [.. all
            .Where(t => t.At >= since)
            .DistinctBy(t => (t.At, t.Amount, t.Quantity, t.IsSell))
            .OrderBy(t => t.At)
            .Select(t => new TradeRunTrade(t.At,
                lib.CommodityName(t.ResourceId) ?? t.ResourceId ?? "unknown",
                beliefs.WhereAt(t.At)?.Name, t.Quantity, (double)t.Amount, t.IsSell))];
    }

    /// <summary>The run being flown, as it stands; null when none is.</summary>
    internal static TradeRunStatus? Status(TradeRunStore runs, ReconStore recon, ScreenReadingStore readings,
        LogLibrary lib, UexData uex, SessionSummary? live, KioskBookReport? book = null)
    {
        if (runs.Current is not { } run) return null;
        book ??= Book(readings, lib, uex, live);
        IReadOnlyList<KioskStation> stations = run.Recon && recon.Current is { } task
            ? KioskMarket.LiftDemand(KioskRecon.Stations(task, book.Stations, uex.TerminalIdFor, Demand(uex)), Sold(lib, live))
            : book.Stations;
        return TradeRuns.Progress(run, Trades(lib, live, run.Started), stations, Kiosk(uex), DateTimeOffset.Now);
    }
}
