using System.Globalization;
using System.Text.RegularExpressions;

namespace Quantumwake.Data;

/// <summary>One commodity on a kiosk's list.</summary>
/// <param name="Read">The name as the engine returned it.</param>
/// <param name="Commodity">The catalogue's name for it, when exactly one fits.</param>
/// <param name="State">"MAX INVENTORY" and the like, as printed under the name.</param>
/// <param name="Price">The figure beside the commodity, with its suffix already applied.</param>
/// <param name="PriceUnit">
/// What the price is <i>per</i>, in the kiosk's own word - <c>SCU</c> or
/// <c>UNITS</c>. Kept and never converted. The two are not the same quantity,
/// and a hundredfold error that still looks like a plausible integer is
/// exactly how centi-SCU shipped twice.
/// </param>
public sealed record KioskRow(
    string Read,
    string? Commodity,
    string? State,
    double? Quantity,
    string? QuantityUnit,
    double? Price,
    string? PriceUnit);

/// <summary>What a commodity kiosk said.</summary>
/// <param name="Buying">
/// True on the buy side, false on the sell side, null when neither tab read.
/// The two sides mean opposite things about a price, so a reading that cannot
/// tell them apart says so rather than picking.
/// </param>
/// <param name="BalanceRead">
/// The balance as printed, verbatim. See <see cref="KioskReading.Balance"/>
/// for when there is a number beside it and when there is not.
/// </param>
/// <param name="Reader">
/// Which reader wrote this: 0 for a reading kept before 1.2.22, whose side and
/// prices were wrong on this install's own kiosk (see <see cref="ScreenFrames.KioskReader"/>).
/// The log keeps text, not boxes, so an old reading cannot be re-read from
/// the log - only from its screenshot, with Read again.
/// </param>
public sealed record KioskReading(
    bool? Buying,
    string? ShipRead,
    string? Ship,
    double? CargoUsed,
    double? CargoCapacity,
    string? BalanceRead,
    IReadOnlyList<KioskRow> Rows,
    int Reader = 0,
    TimeSpan? PendingTransfer = null)
{
    /// <summary>The balance as a number, only when the kiosk printed every digit of it.</summary>
    /// <remarks>
    /// Two kiosks have been photographed and they print the balance two ways.
    /// Somebody else's terminal abbreviated it - <c>¤1,583M AUEC</c> - which
    /// has dropped however many digits the suffix stands for, and a figure
    /// taken from that would give the wallet check a baseline wrong by
    /// whatever the rounding hid, with every later drift inheriting it. This
    /// pilot's own kiosk, on 10 Sep 2026, printed <c>¤2,092,773 AUEC</c> in
    /// full and in the regular face - the only place on any screen the figure
    /// has ever read, since the mobiGlas bar sets it in a face the engine does
    /// not. So every digit on the screen is a figure; a suffix is kept as
    /// printed and never becomes one.
    /// </remarks>
    public long? Balance => ScreenFrames.FullFigure(BalanceRead);
}

public static partial class ScreenFrames
{
    /// <summary>
    /// The kiosk reader's version. 2 from 1.2.22: the side from the shop's own
    /// headings, two-line names, padded and dotted thousands, and a figure that
    /// lost its leading digits refused.
    /// </summary>
    public const int KioskReader = 2;

    /// <summary>A commodity kiosk, or null when this is not one.</summary>
    /// <remarks>
    /// <para>
    /// Written from one frame, and that frame is not from this install - it is
    /// a photograph of somebody else's terminal - so what it defends is the
    /// shape of the screen rather than any number in this app. Marked as such
    /// in <c>docs/screen-insight.md</c>, because every other measurement in
    /// this feature came from the logs and screenshots on this machine.
    /// </para>
    /// <para>
    /// Each row is anchored on its own <c>SHOP QUANTITY</c> heading, which is
    /// the one label the kiosk repeats once per commodity. The name sits to
    /// its left on the same line, the stock directly beneath it, and the price
    /// beneath that.
    /// </para>
    /// </remarks>
    private static KioskReading? ReadKiosk(
        IReadOnlyList<ScreenTextLine> lines, IReadOnlyList<string> commodities, IReadOnlyList<string> shipNames)
    {
        // The heading's icon came back as a letter on this install's
        // 6 Dec frame - "é COMMODITIES" - and the kiosk was filed as unknown.
        if (!lines.Any(line => Is(line.Text, "COMMODITIES") || Is(LeadingMark().Replace(line.Text, ""), "COMMODITIES"))) return null;

        // "SHOP QUANTIT", not the whole word: this install's kiosk read the Y
        // as a V on two of its seven rows (SHOP OUANTITV), and those rows -
        // Scrap and the fifth ammunition size - were dropped whole.
        var anchors = lines.Where(line => Opens(line.Text, "SHOP QUANTIT")).OrderBy(line => line.Top).ToList();

        // The shop's heading, whole or as its two words on one row: the
        // engine split it into SHOP and INVENTORY on this install's frame.
        var heading = lines.FirstOrDefault(line => Is(line.Text, "SHOP INVENTORY"))
            ?? lines.FirstOrDefault(line => Is(line.Text, "SHOP")
                && lines.Any(other => Is(other.Text, "INVENTORY")
                    && Math.Abs(other.Top - line.Top) <= line.Height
                    && other.Left > line.Left && other.Left - line.Left < line.Height * 8));
        var shop = heading is not null;
        var mine = lines.Any(line => Is(line.Text, "YOUR INVENTORIES"));

        // The heading needs one corroborating word: "COMMODITIES" on its own
        // could be a sign on a wall.
        if (!shop && !mine && anchors.Count == 0 && !lines.Any(line => Opens(line.Text, "CARGO CAPACITY")))
            return null;

        // Which way the counter faces. The buy side prints the shop's stock in
        // its own panel, a SHOP QUANTITY per row; the sell side lists what is
        // in the pilot's hold and has neither. YOUR INVENTORIES is no tell on
        // its own - it heads the left panel on both sides. This install's
        // 10 Sep frame was filed as selling on that word alone, while every
        // price on it matched what UEX lists Pyro's terminals asking for the
        // same commodity, to the unit (6,868 / 7,126 / 7,384 / 7,641 aUEC for
        // ammunition sizes 1-4).
        bool? buying = shop || anchors.Count > 0 ? true : mine ? false : null;

        // The shop's other tab, LOCAL MARKET VALUE (seen 6 Dec 2026, 4.10.3):
        // what this counter pays for what it wants, which is the selling side
        // even though the shop's heading is printed over it. Both tab names
        // are on the screen whichever is open, so the side comes from the
        // rows: this tab has no SHOP QUANTITY, and prints the stock on the
        // name's own line rather than under it. A buy frame that lost every
        // SHOP QUANTITY label therefore yields no rows here rather than being
        // filed as selling. "SELLABLE CARGO", the tab's list heading, is the
        // tell when it is in view.
        if (anchors.Count == 0 && heading is not null)
        {
            var market = MarketRows(lines, heading, commodities);
            if (market.Count > 0 || lines.Any(line => Is(line.Text, "SELLABLE CARGO")))
                return Finish(false, market);
        }

        // The shop's own panel. A kiosk has two, and the pilot's inventory on
        // the left prints a ship and a cargo grid on the very rows the shop
        // prints its commodities: reading across both named a cargo grid as a
        // commodity, at a price, which is the kind of wrong answer that gets
        // believed.
        // Where the shop's panel begins. Its own heading when that read; the
        // headings of its rows, set back by the width of a commodity name,
        // when it did not. Zero when there are no rows at all, which is the
        // sell side, and the loop below then does not run.
        var panel = heading;

        var panelLeft = panel?.Left
            ?? (anchors.Count > 0 ? anchors.Min(a => a.Left) - anchors[0].Height * 25 : 0);

        // Only the buy side yields rows today. The sell side has been seen -
        // it lists the hold rather than the shop, with no "SHOP QUANTITY" to
        // anchor on - but only in a photograph of a screen too small to read,
        // so nothing is written for it. The frame is filed and kept whole,
        // which is how every reader here got written.
        var rows = new List<KioskRow>();

        foreach (var anchor in anchors)
        {
            // The name: inside the shop's panel, left of the heading, and the
            // thing most on the heading's own row. Nearest rather than
            // leftmost, because the ship rendered behind the glass leaves
            // words on these rows - a stray "Ton" seventeen pixels off took
            // the Titanium row, while the Titanium itself was five pixels off.
            var named = lines
                .Where(line => line.Left >= panelLeft - anchor.Height)
                .Where(line => line.Left < anchor.Left - anchor.Height)
                .Where(line => Math.Abs(line.Top - anchor.Top) <= anchor.Height * 1.2)
                .Select(line => (Line: line, Text: LeadingGlyph().Replace(line.Text, "").Trim()))
                .Where(found => found.Text.Length >= 3)
                .OrderBy(found => Math.Abs(found.Line.Top - anchor.Top))
                .ThenBy(found => found.Line.Left)
                .FirstOrDefault();

            if (named.Line is not { } name) continue;

            var text = named.Text;

            // A name over two lines: SHIP AMMUNITION - then SIZE 1 under it.
            // Taken alone the first line names "Ship Ammunition", which is no
            // commodity a kiosk sells - every size is its own, at its own price.
            var size = lines
                .Where(line => line.Top > name.Top + name.Height * 0.5 && line.Top < name.Top + name.Height * 2.2)
                .Where(line => Math.Abs(line.Left - name.Left) <= name.Height * 1.5)
                .Select(line => SizeRegex().Match(line.Text))
                .FirstOrDefault(m => m.Success);
            string? sized = size is null ? null
                : $"{text.TrimEnd(' ', '-', '–')} - Size {size.Groups["n"].Value}";

            // Everything printed under this row's heading, down to the next.
            var next = anchors.FirstOrDefault(a => a.Top > anchor.Top + anchor.Height);
            var bottom = next?.Top ?? double.MaxValue;

            bool Below(ScreenTextLine line) => line.Top > anchor.Top && line.Top < bottom;

            var stock = lines
                .Where(Below)
                .Where(line => Math.Abs(line.Left - anchor.Left) <= anchor.Height * 3)
                .Select(line => QuantityRegex().Match(Zeroes(line.Text)))
                .FirstOrDefault(m => m.Success);

            // A price whose figure opens on a separator has lost the digits
            // before it - ", 641/SCU" was 7,641 - and is not taken at all: a
            // figure short by a thousands group is the plausible-looking
            // wrong answer this reader exists not to give.
            var price = lines
                .Where(Below)
                .Select(line => PriceRegex().Match(Zeroes(line.Text)))
                .FirstOrDefault(m => m.Success);
            if (price is not null && price.Groups["lead"].Value.TrimEnd() is { Length: > 0 } lead && lead[^1] is ',' or '.')
                price = null;

            var state = lines
                .Where(Below)
                .Where(line => Math.Abs(line.Left - name.Left) <= name.Height * 3)
                .Select(line => line.Text)
                .FirstOrDefault(t => Fold(t).EndsWith("INVENTORY", StringComparison.Ordinal));

            rows.Add(new KioskRow(
                sized ?? text,
                sized is null ? NameCommodity(text, commodities)
                    : NameCommodity(sized, commodities)
                      ?? (NameCommodity(text.TrimEnd(' ', '-', '–'), commodities) is { } family ? $"{family} - Size {size!.Groups["n"].Value}" : null),
                state,
                stock is null ? null : Money(stock.Groups["n"].Value, ""),
                stock?.Groups["unit"].Value is { Length: > 0 } qu ? qu.ToUpperInvariant() : null,
                price is null ? null : Money(price.Groups["n"].Value, price.Groups["suffix"].Value),
                price?.Groups["unit"].Value is { Length: > 0 } pu ? Unit(pu) : null));
        }

        return Finish(buying, rows);

        KioskReading Finish(bool? side, IReadOnlyList<KioskRow> found)
        {
            // The left panel: the ship the cargo would go in, and how full it is.
            var capacity = lines.FirstOrDefault(line => Opens(line.Text, "CARGO CAPACITY"));
            Match? fill = null;

            if (capacity is not null)
            {
                fill = lines
                    .Where(line => Math.Abs(line.Top - capacity.Top) <= capacity.Height * 1.2)
                    .Select(line => FillRegex().Match(line.Text))
                    .FirstOrDefault(m => m.Success);
            }

            var inventories = lines.FirstOrDefault(line => Is(line.Text, "YOUR INVENTORIES"));

            var shipRead = inventories is null ? null : lines
                .Where(line => line.Top > inventories.Top && line.Top < inventories.Top + inventories.Height * 4)
                .Where(line => Math.Abs(line.Left - inventories.Left) <= inventories.Height * 2)
                .OrderBy(line => line.Top)
                .FirstOrDefault()?.Text;

            var (ship, _) = shipRead is null ? (null, []) : NameShip(shipRead, shipNames);

            // The figure sits under its label, not beside it, on both kiosks
            // photographed - and on this install's the close button's "x" sat
            // beside the label instead, so asking for what is beside it first
            // returned that and the balance was never looked for. The unit is
            // the tell: the balance is the highest line that carries it.
            var balance = lines
                .Where(line => Fold(line.Text).EndsWith("AUEC", StringComparison.Ordinal))
                .OrderBy(line => line.Top)
                .Select(line => line.Text)
                .FirstOrDefault()
                ?? Beside(lines, "CURRENT BALANCE");

            return new KioskReading(
                side, shipRead, ship,
                fill is null ? null : Number(fill.Groups["used"].Value),
                fill is null ? null : Number(fill.Groups["of"].Value),
                balance,
                found,
                KioskReader,
                PendingTransferLeft(lines));
        }
    }

    /// <summary>
    /// What is left on the "items pending transfer" clock a purchase leaves
    /// over the kiosk, or null when that dialog is not on the frame.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Buying with the hangar's automated loading on (the log's
    /// <c>autoLoading[1]</c>) does not put the crates aboard at once: the
    /// kiosk answers TRANSACTION COMPLETE / SUCCESS / ITEMS PENDING TRANSFER
    /// over a clock, and the ship cannot be taken out until it runs down. The
    /// log says nothing about that clock - not when it starts, not how long,
    /// not when it ends - so the screen is the only place it can be read.
    /// </para>
    /// <para>
    /// Measured on this install's frame of 15 Dec 2026, 22:11:50: 1,728 SCU of
    /// Agricultural Supplies bought at 22:11:42 by the log, the dialog read
    /// <c>00:10:51</c> under the heading - two of its line heights below it
    /// and four in from its left edge, the two being centred on each other.
    /// The Fleet Manager at 22:15:24 said 7m 18s for the same Ironclad: both
    /// put the end at 22:22:41-42.
    /// </para>
    /// </remarks>
    internal static TimeSpan? PendingTransferLeft(IReadOnlyList<ScreenTextLine> lines)
    {
        var heading = lines.FirstOrDefault(line => Opens(line.Text, "ITEMS PENDING TRANSFER"))
            ?? lines.FirstOrDefault(line => Opens(line.Text, "PENDING TRANSFER"));
        if (heading is null) return null;

        return lines
            .Where(line => line.Top > heading.Top && line.Top < heading.Top + heading.Height * 4)
            .Where(line => line.Left >= heading.Left - heading.Height * 3 && line.Left <= heading.Left + heading.Height * 15)
            .OrderBy(line => line.Top)
            .Select(line => ClockFigure(line.Text))
            .FirstOrDefault(left => left is not null);
    }

    /// <summary>"00:10:51" as a span; the letters the engine takes for digits are folded first.</summary>
    internal static TimeSpan? ClockFigure(string text)
    {
        var digits = text.Trim().Replace('O', '0').Replace('o', '0').Replace('I', '1').Replace('l', '1').Replace(" ", "");
        var m = ClockRegex().Match(digits);
        if (!m.Success) return null;

        var h = int.Parse(m.Groups["h"].Value, CultureInfo.InvariantCulture);
        var min = int.Parse(m.Groups["m"].Value, CultureInfo.InvariantCulture);
        var sec = int.Parse(m.Groups["s"].Value, CultureInfo.InvariantCulture);
        return min < 60 && sec < 60 ? new TimeSpan(h, min, sec) : null;
    }

    [GeneratedRegex(@"^(?<h>\d{1,2}):(?<m>\d{2}):(?<s>\d{2})$")]
    private static partial Regex ClockRegex();

    /// <summary>
    /// The rows of the LOCAL MARKET VALUE tab: each commodity with the shop's
    /// stock on the name's own line at the right, the state under the name,
    /// the price under the stock, then AVAILABLE CARGO SIZE and the sell
    /// buttons.
    /// </summary>
    /// <remarks>
    /// Anchored on the stock, the one figure every row prints on the name's
    /// line. A row whose top has scrolled out of the panel - "HIGH INVENTORY
    /// ¤12,000/SCU" with no name or stock above it, on 6 Dec - has nothing to
    /// anchor on and is left out rather than given the next row's name.
    /// </remarks>
    private static List<KioskRow> MarketRows(
        IReadOnlyList<ScreenTextLine> lines, ScreenTextLine heading, IReadOnlyList<string> commodities)
    {
        var panelLeft = heading.Left - heading.Height;

        var stocks = lines
            .Where(line => line.Left > panelLeft)
            .Select(line => (Line: line, Match: QuantityRegex().Match(Zeroes(line.Text))))
            .Where(found => found.Match.Success)
            .OrderBy(found => found.Line.Top)
            .ToList();

        var rows = new List<KioskRow>();

        for (var i = 0; i < stocks.Count; i++)
        {
            var (anchor, stock) = stocks[i];
            var bottom = i + 1 < stocks.Count ? stocks[i + 1].Line.Top : double.MaxValue;

            var named = lines
                .Where(line => line.Left >= panelLeft && line.Left < anchor.Left - anchor.Height)
                .Where(line => Math.Abs(line.Top - anchor.Top) <= anchor.Height * 1.2)
                .Select(line => (Line: line, Text: LeadingGlyph().Replace(line.Text, "").Trim()))
                // The state is under the name, but on the last row of 6 Dec
                // it sat nearer the stock's line than the name did, and
                // Fluorine was named "OUT OF STOCK".
                .Where(found => found.Text.Length >= 3 && !PriceRegex().IsMatch(Zeroes(found.Text)) && !IsState(found.Text))
                .OrderBy(found => Math.Abs(found.Line.Top - anchor.Top))
                .FirstOrDefault();

            // No name on the stock's line is not this tab's row: on the buy
            // tab the stock sits a line below the name, under its label.
            if (named.Line is not { } name) continue;

            bool Below(ScreenTextLine line) => line.Top > anchor.Top && line.Top < bottom;

            var price = lines
                .Where(Below)
                .Where(line => Math.Abs(line.Left - anchor.Left) <= anchor.Height * 4)
                .Select(line => PriceRegex().Match(Zeroes(line.Text)))
                .FirstOrDefault(m => m.Success);
            if (price is not null && price.Groups["lead"].Value.TrimEnd() is { Length: > 0 } lead && lead[^1] is ',' or '.')
                price = null;

            var state = lines
                .Where(line => line.Top > name.Top && line.Top < bottom)
                .Where(line => Math.Abs(line.Left - name.Left) <= name.Height * 3)
                .Select(line => line.Text)
                .FirstOrDefault(IsState);

            rows.Add(new KioskRow(
                named.Text,
                NameCommodity(named.Text, commodities),
                state,
                Money(stock.Groups["n"].Value, ""),
                stock.Groups["unit"].Value.ToUpperInvariant(),
                price is null ? null : Money(price.Groups["n"].Value, price.Groups["suffix"].Value),
                price?.Groups["unit"].Value is { Length: > 0 } pu ? Unit(pu) : null));
        }

        return rows;
    }

    /// <summary>A whole number of aUEC, or null when a suffix or anything else stands in for digits.</summary>
    internal static long? FullFigure(string? read)
    {
        if (read is null) return null;

        var match = BalanceRegex().Match(read);
        if (!match.Success) return null;

        var digits = new string([.. match.Groups["n"].Value.Where(char.IsAsciiDigit)]);
        return long.TryParse(digits, out var value) ? value : null;
    }

    // The currency glyph, which the engine renders as anything; then the
    // digits, in groups of three with a separator the engine may have padded
    // - "2,092, 773" is how this install's kiosk read; then the unit. A
    // letter between the digits and the unit is a suffix, and fails it.
    [GeneratedRegex(@"^\D{0,3}(?<n>\d{1,3}(?:[,.]\s?\d{3})+|\d{1,3})\s*AUEC\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex BalanceRegex();

    /// <summary>Fold, but without the confusions - a plain uppercase key.</summary>
    private static string Fold(string text) => ScreenInsight.Plain(text).ToUpperInvariant();

    /// <summary>The catalogue's name for a read commodity, or null.</summary>
    /// <remarks>
    /// Exact and confusable only, and a tie names nothing - the same three
    /// rules the parts use. Commodity names are short and there are hundreds
    /// of them, so a looser match here would be the most dangerous one in the
    /// feature: it decides what a price is a price <i>of</i>.
    /// </remarks>
    private static string? NameCommodity(string read, IReadOnlyList<string> commodities)
    {
        var plain = ScreenInsight.Plain(read);
        if (plain.Length < 3) return null;

        var folded = ScreenInsight.Fold(read);

        var hits = commodities
            .Where(name => string.Equals(ScreenInsight.Plain(name), plain, StringComparison.OrdinalIgnoreCase)
                || ScreenInsight.Fold(name) == folded)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return hits.Count == 1 ? hits[0] : null;
    }

    /// <summary>The unit a price is per, in the kiosk's own word.</summary>
    private static string Unit(string read)
    {
        var folded = Fold(read);
        return folded.StartsWith("UNIT", StringComparison.Ordinal) ? "UNITS" : "SCU";
    }

    /// <summary>
    /// A price, with the thousands suffix the kiosk sometimes uses applied.
    /// </summary>
    /// <remarks>
    /// The kiosk printed <c>2.19700002K/UNITS</c> on the frame measured - the
    /// game's own float noise for 2,197 - so the suffix is multiplied and the
    /// noise left where it is rather than rounded away. What the reading is
    /// good for is the order of magnitude and the unit; the last decimal of a
    /// number the game itself printed wrong is not something to defend.
    /// </remarks>
    private static double? Money(string figure, string suffix)
    {
        // Whole thousands groups and no suffix are a whole number, whichever
        // separator the engine saw: "¤3,312/SCU" on this install's kiosk read
        // as Ä3.312/SCU, and as a decimal it was a thousandth of the price.
        // A suffix keeps the point a decimal point - 2.19700002K is 2,197.
        if (suffix.Length == 0 && ThousandsRegex().IsMatch(figure))
            return double.TryParse(new string([.. figure.Where(char.IsAsciiDigit)]), NumberStyles.None, CultureInfo.InvariantCulture, out var whole)
                ? whole : null;

        if (Number(figure) is not { } value) return null;

        return suffix.ToUpperInvariant() switch
        {
            "K" => value * 1_000,
            "M" => value * 1_000_000,
            _ => value,
        };
    }

    private static double? Number(string text)
    {
        var cleaned = text.Replace(",", "").Replace(" ", "");

        return double.TryParse(cleaned, NumberStyles.Float, CultureInfo.InvariantCulture, out var value)
            ? value
            : null;
    }

    // "5,000 SCU". The unit is kept because a kiosk stocks by SCU and prices
    // by SCU or by unit, and the two are not always the same word.
    // Padded like the prices: "18, ooo SCU" is 18,000 once its o's are zeroes.
    [GeneratedRegex(@"^(?<n>[1-9]\d{0,2}(?:\s?[,.]\s?\d{3})+|\d+(?:\.\d+)?)\s*(?<unit>SCU|UNITS?)\b", RegexOptions.IgnoreCase)]
    private static partial Regex QuantityRegex();

    // "¤296/SCU" and "¤2.19700002K/UNITS". The currency glyph reads as Ä, n,
    // ¤ or nothing at all, so anything that is not a digit opens the line.
    // Groups may be padded - "Ä6 , 868/SCU", "n 7. 126/SCU" - and then the
    // whole figure is still one price.
    [GeneratedRegex(@"^(?<lead>\D{0,3})(?<n>[1-9]\d{0,2}(?:\s?[,.]\s?\d{3})+(?:\.\d+)?|\d+(?:\.\d+)?)\s*(?<suffix>[KkMm]?)\s*/\s*(?<unit>UNITS?|SCU)\b", RegexOptions.IgnoreCase)]
    private static partial Regex PriceRegex();

    // Thousands groups and nothing else: 3,312 / 3.312 / 6 , 868.
    [GeneratedRegex(@"^[1-9]\d{0,2}(?:\s?[,.]\s?\d{3})+$")]
    private static partial Regex ThousandsRegex();

    // The second line of a two-line name: "SIZE 1".
    [GeneratedRegex(@"^\s*S[I1l]ZE\s*(?<n>\d{1,2})\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex SizeRegex();

    /// <summary>A row's state as printed under its name: LOW INVENTORY, OUT OF STOCK.</summary>
    private static bool IsState(string text) => Fold(text) is var f
        && (f.EndsWith("INVENTORY", StringComparison.Ordinal) || f.StartsWith("OUTOF", StringComparison.Ordinal) || f == "INSTOCK");

    /// <summary>
    /// "18, ooo SCU" as the figure it is: an o in a thousands group is a zero.
    /// </summary>
    /// <remarks>
    /// And an I or an l is a one, in the group and in front of it: the 6 Dec
    /// kiosk read ¤4,100 as "Ä4, IOO", ¤1,100 as "Äl, IOO" and ¤1,000 as
    /// "Äl, 000", every one checked against the picture. A stock of nothing
    /// read as "o SCU" on every out-of-stock row.
    /// </remarks>
    private static string Zeroes(string text)
    {
        text = LeadingOneRegex().Replace(text, m => m.Groups["lead"].Value + "1");
        text = ZeroGroupRegex().Replace(text, m => m.Value.Replace('o', '0').Replace('O', '0').Replace('I', '1').Replace('l', '1'));
        return NoStockRegex().Replace(text, "0");
    }

    [GeneratedRegex(@"(?<=\d\s?[,.]\s?)[oO0Il1]{3}\b")]
    private static partial Regex ZeroGroupRegex();

    [GeneratedRegex(@"^(?<lead>\D{0,2}?)[Il](?=\s?[,.]\s?[\doOIl]{3}\b)")]
    private static partial Regex LeadingOneRegex();

    [GeneratedRegex(@"^[oO](?=\s*(?:SCU|UNITS?)\b)", RegexOptions.IgnoreCase)]
    private static partial Regex NoStockRegex();

    // A mark in front of a heading that is not a letter of it: "é COMMODITIES".
    [GeneratedRegex(@"^[^A-Za-z0-9]\s+")]
    private static partial Regex LeadingMark();

    // "0 / 64 SCU".
    [GeneratedRegex(@"(?<used>[\d,]+(?:\.\d+)?)\s*/\s*(?<of>[\d,]+(?:\.\d+)?)\s*SCU", RegexOptions.IgnoreCase)]
    private static partial Regex FillRegex();

    // The icon beside a commodity name, when the engine made a letter of it.
    [GeneratedRegex(@"^[A-Za-z0-9]\s+(?=[A-Za-z]{3})")]
    private static partial Regex LeadingGlyph();
}
