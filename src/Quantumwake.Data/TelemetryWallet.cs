using System.Text.Json;

namespace Quantumwake.Data;

/// <summary>A balance the game reported, kept when it changed.</summary>
public sealed record BalancePoint(DateTimeOffset At, long Balance);

/// <summary>
/// A change in the game's balance the ledger has no line for: from the
/// previous figure at <paramref name="From"/> to the one at <paramref name="To"/>,
/// <paramref name="Amount"/> moved that the log did not record.
/// </summary>
public sealed record UnloggedMove(DateTimeOffset From, DateTimeOffset To, long Amount);

/// <summary>
/// <c>telemetry-wallet.json</c>: the aUEC balance the game's telemetry
/// reported, one point per change (1.2.75).
/// </summary>
/// <remarks>
/// <para>
/// The game sends the balance in every frame, 15-17 times a second; only a
/// change is kept, so a long session costs a few lines. When it was last seen
/// at all is kept too, because "10,477,490 as of a second ago" and "as of last
/// Tuesday" are different claims, and the page says which.
/// </para>
/// <para>
/// A 0 balance never arrives: proto3 leaves a zero out, and a missing value is
/// as likely "not sent". So a wallet that truly hits zero is not recorded.
/// </para>
/// </remarks>
public sealed class TelemetryWalletStore
{
    /// <summary>How many changes are kept. A busy trading session moves the balance a few hundred times.</summary>
    public const int Kept = 5000;

    /// <summary>How often a balance that has not changed re-saves when it was last seen.</summary>
    private static readonly TimeSpan SeenSaveEvery = TimeSpan.FromMinutes(1);

    private sealed record Saved(List<BalancePoint> Points, DateTimeOffset? SeenAt);

    private readonly string _path;
    private readonly Lock _gate = new();
    private List<BalancePoint> _points = [];
    private DateTimeOffset? _seenAt;
    private DateTimeOffset _savedAt;

    public TelemetryWalletStore(string? directory = null)
    {
        _path = Path.Combine(directory ?? Quantumwake.Core.AppPaths.Root, "telemetry-wallet.json");
        Load();
    }

    public IReadOnlyList<BalancePoint> Points
    {
        get { lock (_gate) return [.. _points]; }
    }

    /// <summary>The newest balance, and when the game last confirmed it.</summary>
    public (BalancePoint Point, DateTimeOffset SeenAt)? Last
    {
        get
        {
            lock (_gate)
                return _points.Count == 0 ? null : (_points[^1], _seenAt ?? _points[^1].At);
        }
    }

    /// <summary>Takes one reading; returns true when it was a change and was kept.</summary>
    public bool Note(DateTimeOffset at, long balance)
    {
        lock (_gate)
        {
            _seenAt = at;
            if (_points.Count > 0 && _points[^1].Balance == balance)
            {
                if (at - _savedAt >= SeenSaveEvery) Save(at);
                return false;
            }
            _points.Add(new BalancePoint(at, balance));
            if (_points.Count > Kept) _points.RemoveRange(0, _points.Count - Kept);
            Save(at);
            return true;
        }
    }

    private void Save(DateTimeOffset at)
    {
        _savedAt = at;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(new Saved(_points, _seenAt)));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_path) && JsonSerializer.Deserialize<Saved>(File.ReadAllText(_path)) is { } saved)
            {
                _points = [.. saved.Points.OrderBy(p => p.At)];
                _seenAt = saved.SeenAt;
            }
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            _points = [];
        }
    }
}

/// <summary>
/// Sets the game's balance changes against the ledger, to find money that
/// moved without a line in the log (1.2.75).
/// </summary>
/// <remarks>
/// <para>
/// The ledger is built from the log, and the log misses things: insurance,
/// hangar fees, fines, trades the parser does not know. Until now the only way
/// to see that was a mobiGlas screenshot, set against the ledger's running
/// sum since the last one. The telemetry balance does the same, continuously
/// and to the aUEC.
/// </para>
/// <para>
/// Each change is matched to ledger lines of the same amount close by, one,
/// two or three of them, so a payout and a purchase a second apart are not
/// mixed up. What no lines account for is the unlogged part. Log time and
/// telemetry time are both this PC's clock, but a log line can land a little
/// before or after the balance moves, hence the window either side.
/// </para>
/// </remarks>
public static class WalletMoves
{
    /// <summary>How far a ledger line may be from the change it explains.</summary>
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(20);

    private const int MaxCandidates = 12;

    public static IReadOnlyList<UnloggedMove> Unlogged(IReadOnlyList<BalancePoint> points, IReadOnlyList<LedgerEntry> ledger)
    {
        var moves = new List<UnloggedMove>();
        var used = new HashSet<LedgerEntry>(ReferenceEqualityComparer.Instance);
        var lines = ledger.OrderBy(e => e.At).ToList();

        for (var i = 1; i < points.Count; i++)
        {
            var from = points[i - 1];
            var to = points[i];
            var delta = to.Balance - from.Balance;

            var near = lines
                .Where(e => !used.Contains(e) && e.At > from.At - Window && e.At <= to.At + Window)
                .OrderBy(e => Math.Abs((e.At - to.At).Ticks))
                .Take(MaxCandidates)
                .ToList();
            if (Subset(near, delta) is { } match)
            {
                used.UnionWith(match);
                continue;
            }

            // No combination explains it: the lines inside the interval are
            // its own, and whatever they leave is what the log missed.
            var inside = lines.Where(e => !used.Contains(e) && e.At > from.At && e.At <= to.At).ToList();
            used.UnionWith(inside);
            var residual = delta - (long)Math.Round(inside.Sum(e => e.Amount));
            if (residual != 0)
                moves.Add(new UnloggedMove(from.At, to.At, residual));
        }
        return moves;
    }

    /// <summary>One, two or three of the lines whose amounts add up to the change, nearest first.</summary>
    private static List<LedgerEntry>? Subset(List<LedgerEntry> near, long delta)
    {
        static bool Same(decimal sum, long delta) => Math.Abs(sum - delta) < 1m;

        foreach (var a in near)
            if (Same(a.Amount, delta)) return [a];
        for (var i = 0; i < near.Count; i++)
            for (var j = i + 1; j < near.Count; j++)
                if (Same(near[i].Amount + near[j].Amount, delta)) return [near[i], near[j]];
        for (var i = 0; i < near.Count; i++)
            for (var j = i + 1; j < near.Count; j++)
                for (var k = j + 1; k < near.Count; k++)
                    if (Same(near[i].Amount + near[j].Amount + near[k].Amount, delta)) return [near[i], near[j], near[k]];
        return null;
    }
}
