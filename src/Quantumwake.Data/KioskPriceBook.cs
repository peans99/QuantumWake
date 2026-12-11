using System.Text.Json;
using Quantumwake.Core;

namespace Quantumwake.Data;

/// <summary>One priced line off a kiosk frame.</summary>
/// <param name="Commodity">The commodity as the reader resolved it.</param>
/// <param name="Price">aUEC per SCU.</param>
/// <param name="Stock">What the kiosk printed beside it, SCU, when read.</param>
public sealed record KioskPriceRow(string Commodity, double Price, double? Stock);

/// <summary>
/// One kiosk frame's prices, or a run of frames that read exactly the same.
/// </summary>
/// <param name="At">The first frame that read these rows.</param>
/// <param name="Last">The last frame that read them unchanged.</param>
/// <param name="Source">The screenshot's name, or <c>live</c> for the live reader.</param>
/// <param name="Buying">True on the buy tab (what the kiosk charges), false on the sell tab (what it pays).</param>
/// <param name="Frames">How many frames read these rows - the weight a misread on one frame is outvoted by.</param>
public sealed record KioskPriceFrame(
    DateTimeOffset At,
    DateTimeOffset Last,
    string Source,
    bool Buying,
    IReadOnlyList<KioskPriceRow> Rows,
    int Frames = 1);

/// <summary>
/// Every price a kiosk has shown, frame by frame, kept apart from the screen
/// log so a list of stations can be priced from it.
/// </summary>
/// <remarks>
/// <para>
/// Its own file because the screen log cannot do this job. The live reader
/// keeps one reading per screen, and only replaces it when a later frame scores
/// better: scrolling a kiosk's list down shows the next six commodities, and
/// that frame does not score better than the one it follows, so everything
/// below the fold was read and then thrown away. Here every frame that read a
/// price counts. The screen log is also capped at 300 readings - a few
/// evenings - and a station visited last week is exactly the one a route
/// needs.
/// </para>
/// <para>
/// No place is stored. Where the pilot stood is the logs' answer, asked when
/// the book is read (see <see cref="KioskMarket"/>), so a log backed up later
/// or a location the parser learns to read places old frames without
/// rewriting the file.
/// </para>
/// <para>
/// Identical frames fold into one, with a count. The live reader sees a kiosk
/// every second or two, so a two-minute visit is eighty frames that mostly
/// read the same; what is kept is each distinct set of rows and how many
/// frames agreed with it.
/// </para>
/// </remarks>
public sealed class KioskPriceBook
{
    /// <summary>Frames kept. Each is a few hundred bytes; this is a few hundred station visits.</summary>
    public const int Keep = 4000;

    /// <summary>The source of a frame read off the live screen rather than a file.</summary>
    public const string Live = "live";

    /// <summary>Identical frames further apart than this are two sightings, not one.</summary>
    private static readonly TimeSpan Fold = TimeSpan.FromMinutes(10);

    /// <summary>A frame that only extended the last one is written at most this often.</summary>
    private static readonly TimeSpan SaveEvery = TimeSpan.FromSeconds(30);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _path;
    private readonly Lock _gate = new();
    private List<KioskPriceFrame> _frames = [];
    private DateTimeOffset _savedAt = DateTimeOffset.MinValue;
    private bool _dirty;

    public KioskPriceBook(string? directory = null)
    {
        _path = Path.Combine(directory ?? AppPaths.Root, "kiosk-price-book.json");
        Load();
    }

    /// <summary>Whether the book had a file on disk when it was opened - false means it should be seeded.</summary>
    public bool Existed { get; private set; }

    /// <summary>Changes on every frame that adds or extends something, so a reader can tell it moved.</summary>
    public long Version { get; private set; }

    /// <summary>Newest first.</summary>
    public IReadOnlyList<KioskPriceFrame> Frames()
    {
        lock (_gate) return [.. _frames];
    }

    /// <summary>
    /// The priced rows of a kiosk reading, as the book keeps them; empty when
    /// there is nothing a route could use.
    /// </summary>
    /// <remarks>
    /// Only per-SCU prices, only from the current reader, only with a side.
    /// A price per UNITS is a different quantity (centi-SCU shipped wrong twice
    /// that way), a reading from an older reader is the one that took 3,312
    /// for 3.312, and a price without a side could be either what the kiosk
    /// charges or what it pays - the one thing a route cannot get wrong.
    /// </remarks>
    public static IReadOnlyList<KioskPriceRow> Priced(KioskReading kiosk)
    {
        if (kiosk.Reader < ScreenFrames.KioskReader || kiosk.Buying is null) return [];

        return [.. kiosk.Rows
            .Where(r => r.Commodity is { Length: > 0 } && r.Price is > 0 && r.PriceUnit == "SCU")
            .GroupBy(r => r.Commodity!, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.First())
            .Select(r => new KioskPriceRow(r.Commodity!, r.Price!.Value, r.QuantityUnit == "SCU" ? r.Quantity : null))
            .OrderBy(r => r.Commodity, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>Takes in one frame.</summary>
    /// <returns>True when it added rows the book did not have at that moment; false when it only confirmed them.</returns>
    public bool Record(string source, DateTimeOffset at, KioskReading kiosk)
    {
        var rows = Priced(kiosk);
        if (rows.Count == 0) return false;
        var buying = kiosk.Buying!.Value;

        lock (_gate)
        {
            var added = true;

            // A screenshot read again replaces what it said before: the reader
            // was fixed, or the pilot pressed Read again for a reason.
            if (!string.Equals(source, Live, StringComparison.OrdinalIgnoreCase))
            {
                var before = _frames.RemoveAll(f => string.Equals(f.Source, source, StringComparison.OrdinalIgnoreCase));
                if (before > 0) added = false;
            }

            var same = _frames.FindIndex(f =>
                f.Buying == buying
                && at >= f.At - Fold && at <= f.Last + Fold
                && SameRows(f.Rows, rows));

            if (same >= 0)
            {
                var f = _frames[same];
                _frames[same] = f with
                {
                    At = at < f.At ? at : f.At,
                    Last = at > f.Last ? at : f.Last,
                    Frames = f.Frames + 1,
                };
                Version++;
                _dirty = true;
                if (DateTimeOffset.UtcNow - _savedAt >= SaveEvery) Save();
                return false;
            }

            _frames.Add(new KioskPriceFrame(at, at, source, buying, rows));
            _frames.Sort((a, b) => b.At.CompareTo(a.At));
            if (_frames.Count > Keep) _frames.RemoveRange(Keep, _frames.Count - Keep);
            Version++;
            Save();
            return added;
        }
    }

    /// <summary>Drops a screenshot's frames, when the pilot says its reading is not to be believed.</summary>
    public int Forget(string source)
    {
        lock (_gate)
        {
            var gone = _frames.RemoveAll(f => string.Equals(f.Source, source, StringComparison.OrdinalIgnoreCase));
            if (gone > 0) { Version++; Save(); }
            return gone;
        }
    }

    /// <summary>Drops every frame taken between two moments - one visit the pilot does not trust.</summary>
    public int Forget(DateTimeOffset from, DateTimeOffset to)
    {
        lock (_gate)
        {
            var gone = _frames.RemoveAll(f => f.At >= from && f.At <= to);
            if (gone > 0) { Version++; Save(); }
            return gone;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _frames.Clear();
            Version++;
            Save();
        }
    }

    /// <summary>Writes whatever was only extended in memory since the last save.</summary>
    public void Flush()
    {
        lock (_gate)
            if (_dirty) Save();
    }

    private static bool SameRows(IReadOnlyList<KioskPriceRow> a, IReadOnlyList<KioskPriceRow> b) =>
        a.Count == b.Count && a.Zip(b).All(p =>
            string.Equals(p.First.Commodity, p.Second.Commodity, StringComparison.OrdinalIgnoreCase)
            && Math.Abs(p.First.Price - p.Second.Price) < 0.005
            && p.First.Stock == p.Second.Stock);

    private void Load()
    {
        try
        {
            Existed = File.Exists(_path);
            if (!Existed) return;
            _frames = JsonSerializer.Deserialize<List<KioskPriceFrame>>(File.ReadAllText(_path), Json) ?? [];
            _frames.Sort((a, b) => b.At.CompareTo(a.At));
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            // Rebuilt by the next kiosk; refusing to start would lose more.
            _frames = [];
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_frames, Json));
            _savedAt = DateTimeOffset.UtcNow;
            _dirty = false;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Kept in memory; the next frame tries again.
        }
    }
}
