using System.Text.Json;
using Quantumwake.Core;

namespace Quantumwake.Data;

/// <summary>
/// One hangar cargo transfer: when its clock runs out, by the screens that
/// showed the clock.
/// </summary>
/// <param name="FirstReadAt">The first frame that showed this clock.</param>
/// <param name="ReadAt">The newest frame that did.</param>
/// <param name="EndsAt">When the newest frame's clock reaches zero.</param>
/// <param name="Ship">The ship being loaded, as the screen named it; null when the frame did not.</param>
/// <param name="Place">Where, when the Fleet Manager said; the kiosk prints no place.</param>
/// <param name="Source"><c>kiosk</c> or <c>fleet</c>: which screen read it last.</param>
/// <param name="Reads">How many frames read it - one is a single OCR read, and the page says so.</param>
public sealed record CargoTransfer(
    DateTimeOffset FirstReadAt,
    DateTimeOffset ReadAt,
    DateTimeOffset EndsAt,
    string? Ship,
    string? Place,
    string Source,
    int Reads = 1);

/// <summary>One clock read off one frame, before it is matched to a transfer.</summary>
public sealed record CargoTransferSighting(TimeSpan Left, string? Ship, string? Place, string Source);

/// <summary>A kiosk's "EST. (UN)LOADING TIME", read before the trade it is for was confirmed.</summary>
public sealed record CargoTransferEstimate(DateTimeOffset At, TimeSpan Length, bool? Unloading, string? Ship);

/// <summary>
/// The hangar's automated cargo transfers, timed from the screens - the log
/// does not carry the clock at all.
/// </summary>
/// <remarks>
/// <para>
/// A purchase made with automated loading leaves the crates "pending
/// transfer" for minutes - 10:51 for 1,728 SCU on 15 Dec 2026 - and the ship
/// cannot be taken out until the clock runs down. The log writes the
/// purchase (<c>SendCommodityBuyRequest ... autoLoading[1]</c>) and then
/// nothing: no length, no end. Two screens show the clock: the kiosk's
/// confirmation, once, as the purchase completes; and the Fleet Manager,
/// whenever it is opened, as a STATUS beside "Processing Automated Cargo
/// Transaction". On the evening measured they agreed to a second.
/// </para>
/// <para>
/// Each frame's clock is turned into an end time and kept as that, so a page
/// can count it down without the screen. A later frame of the same transfer
/// replaces the end with its own - it is the newer word - and fills in a ship
/// or a place the first one did not have.
/// </para>
/// <para>
/// Its own small file, so a restart in the middle of a ten-minute load still
/// knows when it ends.
/// </para>
/// </remarks>
public sealed class CargoTransferBook
{
    /// <summary>Transfers kept; the page only shows the ones still running or just done.</summary>
    public const int Keep = 50;

    /// <summary>
    /// Two clocks whose ends are this close, with no ship to tell them apart,
    /// are one transfer read twice. The kiosk prints seconds and the Fleet
    /// Manager prints seconds, and both agreed to one on the frames measured;
    /// a minute and a half leaves room for a frame that waited to be read.
    /// </summary>
    public static readonly TimeSpan Same = TimeSpan.FromSeconds(90);

    /// <summary>A transfer whose clock ran out this long ago is no longer anyone's news.</summary>
    public static readonly TimeSpan Linger = TimeSpan.FromMinutes(20);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _path;
    private readonly Lock _gate = new();
    private List<CargoTransfer> _transfers = [];

    public CargoTransferBook(string? directory = null)
    {
        _path = Path.Combine(directory ?? AppPaths.Root, "cargo-transfers.json");
        Load();
    }

    /// <summary>Moves every time a transfer is added or changed, so a reader can skip work when it has not.</summary>
    public long Version { get; private set; }

    /// <summary>Every clock a screen reading carries: the kiosk's confirmation, and each Fleet Manager row being loaded.</summary>
    public static IReadOnlyList<CargoTransferSighting> In(ScreenSighting sighting)
    {
        var found = new List<CargoTransferSighting>();

        if (sighting.Clock is { Pending: { } left } clock)
            found.Add(new CargoTransferSighting(left, clock.Ship, null, "kiosk"));

        foreach (var row in sighting.Fleet?.Ships ?? [])
        {
            if (row.Transferring && row.Left is { } rowLeft)
                found.Add(new CargoTransferSighting(rowLeft, row.Ship ?? row.Read, row.Location, "fleet"));
        }

        return found;
    }

    /// <summary>Records what one frame showed; true when anything was added or changed.</summary>
    public bool Record(DateTimeOffset at, ScreenSighting sighting)
    {
        if (sighting.Clock is { Estimate: { } length } clock)
            RecordEstimate(new CargoTransferEstimate(at, length, clock.Unloading, clock.Ship));

        var changed = false;
        foreach (var seen in In(sighting)) changed |= Record(at, seen);
        return changed;
    }

    /// <summary>Records one clock read at <paramref name="at"/>; true when anything was added or changed.</summary>
    public bool Record(DateTimeOffset at, CargoTransferSighting seen)
    {
        var ends = at + seen.Left;

        lock (_gate)
        {
            // The same ship's transfer still running is this one, whatever its
            // clock says now: it is the newer word. Without a ship on either
            // side, only a clock ending within a breath of it is the same.
            var index = _transfers.FindIndex(t => t.EndsAt >= at - Same
                && (SameShip(t.Ship, seen.Ship) ?? (t.EndsAt - ends).Duration() <= Same));

            if (index < 0)
            {
                _transfers.Insert(0, new CargoTransfer(at, at, ends, seen.Ship, seen.Place, seen.Source));
                if (_transfers.Count > Keep) _transfers.RemoveRange(Keep, _transfers.Count - Keep);
                Changed(save: true);
                return true;
            }

            var before = _transfers[index];
            if (at < before.ReadAt) return false;

            var after = before with
            {
                ReadAt = at,
                EndsAt = ends,
                Ship = before.Ship is { } ship && seen.Ship is { } named && Named(named) && !Named(ship) ? named : before.Ship ?? seen.Ship,
                Place = seen.Place ?? before.Place,
                Source = seen.Source,
                Reads = before.Reads + 1,
            };
            _transfers[index] = after;

            // Saved when something a page shows moved, not on every frame of a
            // clock the live reader sees every two seconds.
            var shown = (after.EndsAt - before.EndsAt).Duration() > TimeSpan.FromSeconds(5)
                || after.Ship != before.Ship || after.Place != before.Place;
            Changed(save: shown);
            return shown;
        }
    }

    /// <summary>
    /// The kiosk's estimates, newest last. Kept in memory only: an estimate
    /// is worth something for the minute between reading it and confirming
    /// the trade, and the transfer it starts is what is saved.
    /// </summary>
    private readonly List<CargoTransferEstimate> _estimates = [];

    /// <summary>How long before a trade its kiosk's estimate may have been read.</summary>
    /// <remarks>34 s on 15 Dec 2026, reading the estimate to the log's sale; five minutes is a pilot who stood and thought.</remarks>
    public static readonly TimeSpan EstimateLead = TimeSpan.FromMinutes(5);

    public void RecordEstimate(CargoTransferEstimate estimate)
    {
        lock (_gate)
        {
            // A kiosk read every two seconds says the same thing forty times:
            // only the newest of a run is kept.
            if (_estimates.Count > 0 && _estimates[^1] is var last
                && last.Length == estimate.Length && last.Unloading == estimate.Unloading
                && estimate.At - last.At < TimeSpan.FromSeconds(30))
                _estimates[^1] = estimate;
            else
                _estimates.Add(estimate);

            if (_estimates.Count > 20) _estimates.RemoveAt(0);
        }
    }

    /// <summary>
    /// The estimate read for a trade made at <paramref name="tradeAt"/>: the
    /// newest one in the <see cref="EstimateLead"/> before it (or a few
    /// seconds after, for a frame read late), on the same side when it says.
    /// </summary>
    public CargoTransferEstimate? EstimateFor(DateTimeOffset tradeAt, bool sell)
    {
        lock (_gate)
            return _estimates
                .Where(e => e.At <= tradeAt + TimeSpan.FromSeconds(5) && e.At >= tradeAt - EstimateLead)
                .Where(e => e.Unloading is null || e.Unloading == sell)
                .MaxBy(e => e.At);
    }

    /// <summary>
    /// Starts the clock a trade's estimate promised, from the moment the log
    /// wrote the trade. Does nothing when a screen has already timed it.
    /// </summary>
    public bool Start(DateTimeOffset tradeAt, bool sell)
    {
        if (EstimateFor(tradeAt, sell) is not { } estimate) return false;

        lock (_gate)
        {
            var ends = tradeAt + estimate.Length;
            if (_transfers.Any(t => (t.EndsAt - ends).Duration() <= Same)) return false;
        }

        return Record(tradeAt, new CargoTransferSighting(estimate.Length, estimate.Ship, null, "estimate"));
    }

    /// <summary>Every transfer kept, newest first.</summary>
    public IReadOnlyList<CargoTransfer> All()
    {
        lock (_gate) return [.. _transfers];
    }

    /// <summary>The transfers still running at <paramref name="now"/>, or done within <see cref="Linger"/>, soonest end first.</summary>
    public IReadOnlyList<CargoTransfer> Current(DateTimeOffset now)
    {
        lock (_gate)
            return [.. _transfers.Where(t => t.EndsAt > now - Linger).OrderBy(t => t.EndsAt)];
    }

    public void Clear()
    {
        lock (_gate)
        {
            _transfers.Clear();
            Changed(save: true);
        }
    }

    /// <summary>
    /// True or false when both sides name a ship; null when either does not,
    /// and the clocks have to decide.
    /// </summary>
    private static bool? SameShip(string? a, string? b)
    {
        if (a is null || b is null) return null;
        return ScreenInsight.Fold(a) == ScreenInsight.Fold(b)
            || ScreenInsight.Fold(a).Contains(ScreenInsight.Fold(b), StringComparison.Ordinal)
            || ScreenInsight.Fold(b).Contains(ScreenInsight.Fold(a), StringComparison.Ordinal);
    }

    /// <summary>A name in the fleet's own spelling rather than the screen's capitals.</summary>
    private static bool Named(string ship) => ship.Any(char.IsLower);

    private void Changed(bool save)
    {
        Version++;
        if (save) Save();
    }

    private void Load()
    {
        try
        {
            if (!File.Exists(_path)) return;
            _transfers = JsonSerializer.Deserialize<List<CargoTransfer>>(File.ReadAllText(_path), Json) ?? [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            _transfers = [];
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            var temp = _path + ".tmp";
            File.WriteAllText(temp, JsonSerializer.Serialize(_transfers, Json));
            File.Move(temp, _path, overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The clock is still in memory; the page counts down from that.
        }
    }
}
