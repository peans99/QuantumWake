namespace Quantumwake.Data;

/// <summary>One commodity's price at one station, as the pilot's own kiosk showed it.</summary>
/// <param name="Buying">True: what the kiosk charges. False: what it pays.</param>
/// <param name="Stock">What the kiosk printed beside the price, SCU, when read.</param>
/// <param name="At">The last frame that read this price.</param>
/// <param name="Frames">Frames that read this price on that visit.</param>
/// <param name="Disagreed">Frames on that visit that read a different price - a misread outvoted.</param>
/// <param name="Uex">UEX's figure for the same side, at the station's counter when it matched one, otherwise the nearest.</param>
/// <param name="Verdict">As <see cref="KioskPrices.Verdict"/>: a <c>misread</c> is never used in a route.</param>
/// <param name="Demand">
/// On the sell tab, how much UEX last heard this counter would take, SCU; null
/// when UEX has no figure for it. The kiosk cannot say: its sell tab prints the
/// shop's own inventory.
/// </param>
/// <param name="DemandAt">When UEX was told that demand.</param>
/// <param name="DemandSold">
/// The demand is the pilot's own: they sold that much here in one visit, more
/// than UEX says the counter takes (see <see cref="KioskMarket.LiftDemand"/>).
/// </param>
public sealed record KioskQuote(
    string Commodity,
    bool Buying,
    double Price,
    double? Stock,
    DateTimeOffset At,
    int Frames,
    int Disagreed,
    double? Uex,
    string Verdict,
    double? Demand = null,
    DateTimeOffset? DemandAt = null,
    bool DemandSold = false);

/// <summary>Everything one station's kiosk has been read saying, the newest visit's word per price.</summary>
/// <param name="Terminal">The UEX counter the place matched, when it matched one.</param>
public sealed record KioskStation(
    string Place,
    string? System,
    string? Terminal,
    DateTimeOffset LastAt,
    IReadOnlyList<KioskQuote> Buy,
    IReadOnlyList<KioskQuote> Sell);

/// <summary>One stop at a kiosk: the frames read there in one go.</summary>
/// <param name="Place">Where the logs put the pilot; null when no session covers the moment.</param>
/// <param name="Buy">Commodities priced on the buy tab.</param>
/// <param name="Sell">Commodities priced on the sell tab.</param>
/// <param name="Changed">Prices that differ from the station's previous visit; null on a first visit.</param>
/// <param name="Sources">The screenshots, or <c>live</c>, the frames came from.</param>
public sealed record KioskVisit(
    string? Place,
    DateTimeOffset From,
    DateTimeOffset To,
    int Buy,
    int Sell,
    int Frames,
    int? Changed,
    IReadOnlyList<string> Commodities,
    IReadOnlyList<string> Sources);

/// <summary>What <c>/api/kiosk-book</c> says.</summary>
/// <param name="Visits">Newest first.</param>
/// <param name="Unplaced">Visits no session places, so no station can be credited with them.</param>
public sealed record KioskBookReport(
    IReadOnlyList<KioskVisit> Visits,
    IReadOnlyList<KioskStation> Stations,
    int Unplaced);

/// <summary>
/// The price book read as stations and visits: where each frame was taken,
/// which price a visit settled on, and what UEX says beside it.
/// </summary>
/// <remarks>
/// <para>
/// A visit's price is the one most of its frames read, not the newest. The
/// Windows engine read Party Favors 5,100 as "100/SCU" on one frame of the
/// 2026-12-06 Everus Harbor visit and correctly on the others; taking the
/// newest frame would have let whichever came last decide.
/// </para>
/// <para>
/// A station's price is its newest visit's. Kiosks move; a visit last week is
/// what the station said then, and it carries its date so the pilot can see
/// that rather than have it hidden behind a newer, different station.
/// </para>
/// </remarks>
public static class KioskMarket
{
    /// <summary>Frames at the same place this close together are one visit.</summary>
    public static readonly TimeSpan VisitGap = TimeSpan.FromMinutes(15);

    /// <summary>
    /// Raises UEX's demand to what the pilot has sold at a counter in one visit,
    /// where that is more.
    /// </summary>
    /// <remarks>
    /// <para>
    /// UEX's demand is one report of what a counter had room for at one moment,
    /// and the pilot's own sales say it can be far off. On 2026-12-07 this
    /// install's log sold 320 SCU of Aluminum at Everus Harbor in a single
    /// kiosk request, where UEX said the counter takes 24, and 1,408 SCU of
    /// Ammonia where it said 941. The kiosk will not take more than it has room
    /// for, so a sale of that size is evidence the counter can take it again
    /// once it refills - better evidence than a stranger's report.
    /// </para>
    /// <para>
    /// Only ever raised, and only where UEX gave a figure: a counter UEX has no
    /// demand for is not capped at whatever the pilot happened to sell there.
    /// </para>
    /// </remarks>
    /// <param name="sold">The most sold at one place in one visit, by place and commodity.</param>
    public static IReadOnlyList<KioskStation> LiftDemand(
        IReadOnlyList<KioskStation> stations,
        IReadOnlyDictionary<(string Place, string Commodity), (int Units, DateTimeOffset At)> sold)
    {
        if (sold.Count == 0) return stations;
        return [.. stations.Select(station => station with
        {
            Sell = [.. station.Sell.Select(q =>
                q.Demand is { } demand
                && sold.TryGetValue((station.Place, q.Commodity), out var own)
                && own.Units > demand
                    ? q with { Demand = own.Units, DemandAt = own.At, DemandSold = true }
                    : q)],
        })];
    }

    public static KioskBookReport Read(
        IReadOnlyList<KioskPriceFrame> frames,
        Func<DateTimeOffset, (string Name, string? System)?> placeAt,
        Func<string, string?> terminalFor,
        Func<string, IReadOnlyList<UexMarketRow>> market,
        int visits = 60,
        Func<string, int?>? terminalIdFor = null)
    {
        var placed = frames
            .OrderBy(f => f.At)
            .Select(f => (Frame: f, Place: placeAt(f.At)))
            .ToList();

        // Consecutive frames at the same place, no more than VisitGap apart.
        var groups = new List<List<(KioskPriceFrame Frame, (string Name, string? System)? Place)>>();
        foreach (var item in placed)
        {
            var last = groups.Count > 0 ? groups[^1] : null;
            if (last is not null
                && string.Equals(last[^1].Place?.Name, item.Place?.Name, StringComparison.OrdinalIgnoreCase)
                && item.Frame.At - last.Max(x => x.Frame.Last) <= VisitGap)
                last.Add(item);
            else
                groups.Add([item]);
        }

        var terminals = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
        string? Terminal(string place) =>
            terminals.TryGetValue(place, out var known) ? known : terminals[place] = terminalFor(place);
        var ids = new Dictionary<string, int?>(StringComparer.OrdinalIgnoreCase);
        int? TerminalId(string place) =>
            ids.TryGetValue(place, out var known) ? known : ids[place] = terminalIdFor?.Invoke(place);

        var visitList = new List<KioskVisit>();
        var stations = new Dictionary<string, (string? System, DateTimeOffset LastAt, Dictionary<(bool, string), KioskQuote> Quotes)>(StringComparer.OrdinalIgnoreCase);
        var unplaced = 0;

        foreach (var group in groups)
        {
            var place = group[0].Place;
            var terminal = place is { Name: var at } ? Terminal(at) : null;
            var terminalId = place is { Name: var atId } ? TerminalId(atId) : null;
            var settled = Settle(group.Select(g => g.Frame), q => Checked(q, terminal, terminalId, market));
            var from = group.Min(g => g.Frame.At);
            var to = group.Max(g => g.Frame.Last);

            int? changed = null;
            if (place is { Name: var name })
            {
                if (!stations.TryGetValue(name, out var station))
                    stations[name] = station = (place.Value.System, to, new());
                else
                    changed = settled.Count(q => station.Quotes.TryGetValue((q.Buying, q.Commodity.ToLowerInvariant()), out var before)
                                                 && Math.Abs(before.Price - q.Price) >= 0.5);

                foreach (var q in settled)
                    station.Quotes[(q.Buying, q.Commodity.ToLowerInvariant())] = q;
                stations[name] = station with { LastAt = to > station.LastAt ? to : station.LastAt };
            }
            else
            {
                unplaced++;
            }

            visitList.Add(new KioskVisit(
                place?.Name, from, to,
                settled.Count(q => q.Buying), settled.Count(q => !q.Buying),
                group.Sum(g => g.Frame.Frames),
                changed,
                [.. settled.Select(q => q.Commodity).Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase)],
                [.. group.Select(g => g.Frame.Source).Distinct(StringComparer.OrdinalIgnoreCase)]));
        }

        var stationList = stations
            .Select(pair =>
            {
                var quotes = pair.Value.Quotes.Values.ToList();
                return new KioskStation(pair.Key, pair.Value.System, Terminal(pair.Key), pair.Value.LastAt,
                    [.. quotes.Where(q => q.Buying).OrderBy(q => q.Commodity, StringComparer.OrdinalIgnoreCase)],
                    [.. quotes.Where(q => !q.Buying).OrderBy(q => q.Commodity, StringComparer.OrdinalIgnoreCase)]);
            })
            .OrderByDescending(s => s.LastAt)
            .ToList();

        return new KioskBookReport(
            [.. visitList.OrderByDescending(v => v.From).Take(visits)],
            stationList,
            unplaced);
    }

    /// <summary>The price each commodity's frames agree on, per side.</summary>
    /// <remarks>
    /// A price UEX calls a misread loses to any price it does not, however the
    /// votes fall: the three Nyx Castra screenshots of 10 Sep 2026 read Scrap
    /// as 43,265 on one frame and 3,265 on another, one vote each, and the
    /// tie went to whichever was newer - the misread.
    /// </remarks>
    private static List<KioskQuote> Settle(IEnumerable<KioskPriceFrame> frames, Func<KioskQuote, KioskQuote> check)
    {
        var votes = frames
            .SelectMany(f => f.Rows.Select(r => (f.Buying, Row: r, f.Frames, f.Last)))
            .GroupBy(x => (x.Buying, Commodity: x.Row.Commodity.ToLowerInvariant()));

        var quotes = new List<KioskQuote>();
        foreach (var side in votes)
        {
            var byPrice = side
                .GroupBy(x => Math.Round(x.Row.Price, 2))
                .Select(g =>
                {
                    var newest = g.MaxBy(x => x.Last);
                    var votes = g.Sum(x => x.Frames);
                    var quote = check(new KioskQuote(newest.Row.Commodity, side.Key.Buying, g.Key, newest.Row.Stock,
                        newest.Last, votes, 0, null, "unchecked"));
                    return (Quote: quote, Votes: votes);
                })
                .OrderBy(p => p.Quote.Verdict == "misread")
                .ThenByDescending(p => p.Votes)
                .ThenByDescending(p => p.Quote.At)
                .ToList();

            quotes.Add(byPrice[0].Quote with { Disagreed = byPrice.Skip(1).Sum(p => p.Votes) });
        }
        return quotes;
    }

    /// <summary>The quote beside UEX's figure for the same side: at the station's counter, or the nearest anywhere.</summary>
    /// <remarks>
    /// The counter is found by UEX's id first. Its price table and its terminal
    /// list name the same counter differently - "Everus Harbor" in one,
    /// "Admin - Everus Harbor" in the other - so matching by name found no
    /// counter at most stations and fell back to the nearest price anywhere,
    /// which also left nothing to read the counter's demand from.
    /// </remarks>
    private static KioskQuote Checked(KioskQuote q, string? terminal, int? terminalId, Func<string, IReadOnlyList<UexMarketRow>> market)
    {
        var rows = market(q.Commodity)
            .Select(m => (Row: m, Price: (double)(q.Buying ? m.Buy : m.Sell)))
            .Where(m => m.Price > 0)
            .ToList();
        if (rows.Count == 0) return q;

        var here = terminalId is { } id ? rows.FirstOrDefault(m => m.Row.TerminalId == id) : default;
        if (here.Row is null && terminal is not null)
            here = rows.FirstOrDefault(m => string.Equals(m.Row.Terminal, terminal, StringComparison.OrdinalIgnoreCase));
        var uex = here.Row is not null ? here.Price : rows.MinBy(m => Math.Abs(Math.Log(q.Price / m.Price))).Price;
        var checkedQ = q with { Uex = uex, Verdict = KioskPrices.Verdict(q.Price, uex) };
        return !q.Buying && here.Row is { SellScu: > 0 } row
            ? checkedQ with { Demand = (double)row.SellScu, DemandAt = row.Seen > 0 ? DateTimeOffset.FromUnixTimeSeconds(row.Seen) : null }
            : checkedQ;
    }
}
