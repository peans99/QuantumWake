using System.Buffers.Binary;
using System.Text;

namespace Quantumwake.Core.Telemetry;

/// <summary>
/// The file the app keeps a telemetry stream in (1.3.81), and the CLI's
/// older one, read alike.
/// </summary>
/// <remarks>
/// <para>
/// The CLI's <c>--telemetry --out</c> keeps raw messages, each behind a
/// four-byte little-endian length, and nothing else: times in
/// docs/telemetry.md had to be worked out as frames ÷ 15.9. A recording made
/// over an evening of play is read for <i>when</i> things happened against
/// Game.log, so this one puts the time on every frame: a magic line, then
/// per frame the Unix milliseconds (eight bytes), the length (four) and the
/// message, all little-endian.
/// </para>
/// <para>
/// The message is kept as the game sent it, not decoded, so a field the
/// decoder does not know yet is still in the file for the next one.
/// </para>
/// </remarks>
public static class TelemetryRecording
{
    /// <summary>The first bytes of a timed recording. The CLI's raw files start with a length instead.</summary>
    public static readonly byte[] Magic = Encoding.ASCII.GetBytes("QWTEL1\n");

    public const string Extension = ".qwtel";

    /// <summary>One frame: when it arrived if the file says, and the message.</summary>
    public readonly record struct Entry(DateTimeOffset? At, ReadOnlyMemory<byte> Message);

    /// <summary>Every frame in a file of either kind. A record cut short by a crash ends the list.</summary>
    public static IReadOnlyList<Entry> Read(byte[] bytes)
    {
        var entries = new List<Entry>();
        var timed = bytes.AsSpan().StartsWith(Magic);
        var at = timed ? Magic.Length : 0;
        var head = timed ? 12 : 4;
        while (at + head <= bytes.Length)
        {
            DateTimeOffset? when = null;
            if (timed)
            {
                when = DateTimeOffset.FromUnixTimeMilliseconds(BinaryPrimitives.ReadInt64LittleEndian(bytes.AsSpan(at)));
                at += 8;
            }
            var length = BinaryPrimitives.ReadInt32LittleEndian(bytes.AsSpan(at));
            at += 4;
            if (length < 0 || at + length > bytes.Length) break;
            entries.Add(new Entry(when, bytes.AsMemory(at, length)));
            at += length;
        }
        return entries;
    }

    /// <summary>One frame as it is written after the magic.</summary>
    public static byte[] Record(DateTimeOffset at, ReadOnlySpan<byte> message)
    {
        var record = new byte[12 + message.Length];
        BinaryPrimitives.WriteInt64LittleEndian(record, at.ToUnixTimeMilliseconds());
        BinaryPrimitives.WriteInt32LittleEndian(record.AsSpan(8), message.Length);
        message.CopyTo(record.AsSpan(12));
        return record;
    }
}

/// <summary>
/// Which frames are worth keeping. The game sends 15 to 17 a second, about
/// 450 bytes each in a ship: 24 MB an hour kept whole. Nearly all of that is
/// floats drifting - speed, hunger, heart rate - and what a review needs is
/// every time something <i>happened</i>: a state, a name, a lamp, an event.
/// </summary>
/// <remarks>
/// Kept: the first frame, any frame with an event, any frame whose set of
/// sections or any value that is not a float differs from the last frame
/// kept, and otherwise one a second so the floats are still there to read.
/// </remarks>
public sealed class TelemetryThinning
{
    public static readonly TimeSpan Pulse = TimeSpan.FromSeconds(1);

    private Dictionary<string, object>? _discrete;
    private HashSet<string>? _sections;
    private DateTimeOffset _keptAt;

    public bool Keep(TelemetryFrame frame, DateTimeOffset at)
    {
        var discrete = frame.Values.Where(v => v.Value is not float and not double).ToDictionary(v => v.Key, v => v.Value, StringComparer.Ordinal);
        var keep = _discrete is null
            || frame.Sections.Any(s => s.StartsWith("events.events", StringComparison.Ordinal))
            || at - _keptAt >= Pulse
            || !_sections!.SetEquals(frame.Sections)
            || discrete.Count != _discrete.Count
            || discrete.Any(v => !_discrete.TryGetValue(v.Key, out var was) || !Equals(was, v.Value));
        if (keep)
        {
            _discrete = discrete;
            _sections = [.. frame.Sections];
            _keptAt = at;
        }
        return keep;
    }
}
