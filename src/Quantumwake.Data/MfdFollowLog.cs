using System.Text;
using System.Text.Json;

namespace Quantumwake.Data;

/// <summary>One thing Follow the action did, or the pilot did to it (1.2.141).</summary>
/// <param name="Kind">switch: the frame turned the page; back: it gave the page back; cue: it lit a button instead; declined: the pilot pressed away from a page it chose.</param>
/// <param name="Reason">The setup tick behind it: fight, landing, mining, foot. Null for a Target opened by hand.</param>
/// <param name="Read">
/// For a switch to Target, what the screen reader said the target was
/// (1.4.34). On 2026-12-19 the right frame went to Target 51 times with, by
/// the pilot's account, often nothing targeted, and the record could not say
/// what had been read: only that it switched.
/// </param>
public sealed record MfdFollowEntry(DateTimeOffset At, string Frame, string Kind, string? Reason, string? Page,
    [property: System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)] string? Read = null);

/// <summary>How one reason behaved over the window.</summary>
/// <param name="QuickNo">Switches the pilot pressed away from within <see cref="MfdFollowLog.QuickNo"/>: the page was not wanted.</param>
public sealed record MfdFollowReason(string Reason, int Switches, int Backs, int Cues, int Declined, int QuickNo);

/// <summary>What a frame posts to /api/mfd/follow-log.</summary>
public sealed record MfdFollowBody(string? Frame = null, string? Kind = null, string? Reason = null, string? Page = null, string? Read = null);

public sealed record MfdFollowSummary(int Days, int Evenings, int Switches, int QuickNo, IReadOnlyList<MfdFollowReason> Reasons);

/// <summary>
/// What Follow the action did, kept so its timings can be set from flying
/// rather than guessed (1.2.141).
/// </summary>
/// <remarks>
/// <para>
/// 1.2.123 calmed the frame - only a fight turns the page, a reason has to
/// last before it does, and nothing but a fight moves it within fifteen
/// seconds of giving the page back - and none of those numbers was measured:
/// "switches per evening, before or after" was never counted. This counts it.
/// A switch the pilot presses away from within ten seconds is the figure that
/// matters: it is the frame being wrong, where a switch left alone is the
/// frame being right.
/// </para>
/// <para>
/// Lines of JSON, appended, on this machine only. Kept under
/// <see cref="MaxBytes"/> by dropping the older half when it grows past it:
/// at a few dozen lines an evening that is years, and the summary only reads
/// the last month.
/// </para>
/// </remarks>
public sealed class MfdFollowLog(string path)
{
    public const long MaxBytes = 1_000_000;
    public const int MaxRead = 160;
    public static readonly TimeSpan QuickNo = TimeSpan.FromSeconds(10);
    public static readonly string[] Kinds = ["switch", "back", "cue", "declined"];
    public static readonly string[] Reasons = ["fight", "landing", "mining", "foot"];

    private readonly Lock _gate = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    public string Path => path;

    /// <summary>Keeps an entry; false for a kind or reason this version does not know, which is not stored.</summary>
    public bool Add(MfdFollowEntry entry)
    {
        if (!Kinds.Contains(entry.Kind) || entry.Reason is not null && !Reasons.Contains(entry.Reason)) return false;
        if (entry.Frame is not ("left" or "right")) return false;
        var line = JsonSerializer.Serialize(entry with
        {
            Page = entry.Page is { Length: > 24 } p ? p[..24] : entry.Page,
            // A reading is evidence, not prose: one line of it, and none of an empty one.
            // Never cut between the two halves of one character: half a pair cannot be written as JSON, and the entry was lost.
            Read = string.IsNullOrWhiteSpace(entry.Read) ? null
                : entry.Read.Trim() is { Length: > MaxRead } r ? r[..(char.IsHighSurrogate(r[MaxRead - 1]) ? MaxRead - 1 : MaxRead)] : entry.Read.Trim(),
        }, Json) + "\n";
        lock (_gate)
        {
            try
            {
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > MaxBytes)
                {
                    var lines = File.ReadAllLines(path);
                    File.WriteAllLines(path, lines[(lines.Length / 2)..]);
                }
                File.AppendAllText(path, line, Encoding.UTF8);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return false;
            }
        }
    }

    public IReadOnlyList<MfdFollowEntry> Read()
    {
        lock (_gate)
        {
            try
            {
                if (!File.Exists(path)) return [];
                var list = new List<MfdFollowEntry>();
                foreach (var line in File.ReadLines(path))
                {
                    if (line.Length == 0) continue;
                    try { if (JsonSerializer.Deserialize<MfdFollowEntry>(line, Json) is { } e) list.Add(e); }
                    // A line cut short by a crash is one line lost, not the log.
                    catch (JsonException) { }
                }
                return list;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return [];
            }
        }
    }

    /// <summary>
    /// The last <paramref name="days"/> days, by reason. An evening is a local
    /// day with anything in it, so "per evening" divides by days flown, not by
    /// days on the calendar.
    /// </summary>
    public static MfdFollowSummary Summarise(IEnumerable<MfdFollowEntry> entries, DateTimeOffset now, int days, TimeZoneInfo? zone = null)
    {
        zone ??= TimeZoneInfo.Local;
        var since = now - TimeSpan.FromDays(days);
        var window = entries.Where(e => e.At >= since && e.At <= now).OrderBy(e => e.At).ToList();
        var quick = new HashSet<MfdFollowEntry>(ReferenceEqualityComparer.Instance);
        foreach (var no in window.Where(e => e.Kind == "declined"))
        {
            var switched = window.LastOrDefault(e => e.Kind == "switch" && e.Frame == no.Frame && e.Reason == no.Reason && e.At <= no.At);
            if (switched is not null && no.At - switched.At <= QuickNo) quick.Add(switched);
        }
        var reasons = Reasons
            .Select(r => new MfdFollowReason(r,
                window.Count(e => e.Reason == r && e.Kind == "switch"),
                window.Count(e => e.Reason == r && e.Kind == "back"),
                window.Count(e => e.Reason == r && e.Kind == "cue"),
                window.Count(e => e.Reason == r && e.Kind == "declined"),
                quick.Count(e => e.Reason == r)))
            .Where(r => r.Switches + r.Backs + r.Cues + r.Declined > 0)
            .ToList();
        var evenings = window.Select(e => TimeZoneInfo.ConvertTime(e.At, zone).Date).Distinct().Count();
        return new MfdFollowSummary(days, evenings, window.Count(e => e.Kind == "switch"), quick.Count, reasons);
    }
}
