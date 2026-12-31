using System.Globalization;
using System.Text.Json;
using Quantumwake.Core.Telemetry;

namespace Quantumwake.Data;

/// <summary>One line of the logbook: a topic changed, an event happened, or the stream began or ended.</summary>
/// <param name="Value">The new value; null when the game stopped sending the topic.</param>
public sealed record LogbookEntry(DateTimeOffset At, string Topic, string? Value);

/// <summary>
/// The telemetry logbook (1.4.2): every change of ship, seat, activity,
/// place, law, quantum travel, tracked contract, crime stat, warning lights
/// and countermeasures, and every event, kept so an evening can be looked
/// back on - money by activity, contracts named, hours by ship and place.
/// </summary>
/// <remarks>
/// <para>
/// The stream says these things 16 times a second and forgets them; until
/// now the app kept only the balance (<see cref="TelemetryWalletStore"/>).
/// A change is a line, so an evening is a few hundred lines rather than the
/// recorder's megabytes, and it runs whenever telemetry does.
/// </para>
/// <para>
/// One JSON line per entry, a file per local day in
/// <c>telemetry-logbook/</c>, appended and flushed as it goes so a crash
/// loses nothing written. A silence longer than
/// <see cref="TelemetryWalletStore.SpanGap"/> closes the stream with a
/// <c>stream off</c> line at the last frame, and the next frame opens it
/// again and says every topic afresh, so each stretch reads on its own.
/// </para>
/// <para>
/// It holds where you were and your crime stat. It stays on this PC like the
/// rest of the app's folder.
/// </para>
/// </remarks>
public sealed class TelemetryLogbook : IDisposable
{
    public const string Stream = "stream";
    public const string Event = "event";

    /// <summary>How a death or a down in the stream compared with the log's (<see cref="NowCasualties"/>), written once both have been heard.</summary>
    public const string Casualty = "casualty";

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _folder;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, string?> _last = new(StringComparer.Ordinal);
    private readonly ContractMemory _contracts = new();
    private DateTimeOffset? _seen;
    private StreamWriter? _writer;
    private DateOnly _writerDay;

    public TelemetryLogbook(string? root = null)
    {
        _folder = Path.Combine(root ?? Quantumwake.Core.AppPaths.Root, "telemetry-logbook");
    }

    public string Folder => _folder;

    /// <summary>Takes one frame: writes what changed, and the events it carries.</summary>
    public void Take(TelemetryFrame frame, DateTimeOffset at)
    {
        lock (_gate)
        {
            if (_seen is { } seen && at - seen > TelemetryWalletStore.SpanGap)
            {
                Write(new LogbookEntry(seen, Stream, "off"));
                _last.Clear();
                _contracts.Forget();
            }
            if (_last.Count == 0) Write(new LogbookEntry(at, Stream, "on"));
            _seen = at;

            foreach (var (topic, value) in TelemetryTopics.Read(frame, _contracts.Take(frame)))
            {
                // A topic never sent since the stream opened is not news.
                if (_last.TryGetValue(topic, out var was) ? was == value : value is null)
                {
                    _last.TryAdd(topic, value);
                    continue;
                }
                _last[topic] = value;
                Write(new LogbookEntry(at, topic, value));
            }
            foreach (var type in TelemetryTopics.Events(frame))
                Write(new LogbookEntry(at, Event, type));
        }
    }

    /// <summary>Writes a line the app worked out rather than one the stream sent.</summary>
    public void Note(string topic, string value, DateTimeOffset at)
    {
        lock (_gate) Write(new LogbookEntry(at, topic, value));
    }

    /// <summary>Entries from <paramref name="from"/> on, oldest first.</summary>
    public IReadOnlyList<LogbookEntry> Read(DateTimeOffset from, DateTimeOffset? to = null)
    {
        var entries = new List<LogbookEntry>();
        if (!Directory.Exists(_folder)) return entries;
        var firstDay = DateOnly.FromDateTime(from.ToLocalTime().DateTime).AddDays(-1);
        foreach (var file in Directory.GetFiles(_folder, "logbook-*.jsonl").Order(StringComparer.Ordinal))
        {
            if (!DateOnly.TryParseExact(Path.GetFileNameWithoutExtension(file)["logbook-".Length..], "yyyy-MM-dd",
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out var day) || day < firstDay)
                continue;
            foreach (var line in ReadShared(file))
            {
                LogbookEntry? entry;
                try { entry = JsonSerializer.Deserialize<LogbookEntry>(line, Json); }
                catch (JsonException) { continue; }   // a line cut short by a crash
                if (entry is not null && entry.At >= from && (to is null || entry.At <= to)) entries.Add(entry);
            }
        }
        return entries;
    }

    /// <summary>How much there is: the first day kept and the files' total size.</summary>
    public (DateOnly? Since, long Bytes) Size()
    {
        if (!Directory.Exists(_folder)) return (null, 0);
        var files = Directory.GetFiles(_folder, "logbook-*.jsonl").Order(StringComparer.Ordinal).ToList();
        if (files.Count == 0) return (null, 0);
        DateOnly.TryParseExact(Path.GetFileNameWithoutExtension(files[0])["logbook-".Length..], "yyyy-MM-dd",
            CultureInfo.InvariantCulture, DateTimeStyles.None, out var since);
        return (since, files.Sum(f => new FileInfo(f).Length));
    }

    public void Dispose()
    {
        lock (_gate)
        {
            _writer?.Dispose();
            _writer = null;
        }
    }

    private void Write(LogbookEntry entry)
    {
        try
        {
            var day = DateOnly.FromDateTime(entry.At.ToLocalTime().DateTime);
            if (_writer is null || day != _writerDay)
            {
                _writer?.Dispose();
                Directory.CreateDirectory(_folder);
                var stream = new FileStream(Path.Combine(_folder, $"logbook-{day:yyyy-MM-dd}.jsonl"),
                    FileMode.Append, FileAccess.Write, FileShare.Read);
                _writer = new StreamWriter(stream) { AutoFlush = true };
                _writerDay = day;
            }
            _writer.WriteLine(JsonSerializer.Serialize(entry, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // A full or locked disk costs the logbook a line, never the stream.
            _writer?.Dispose();
            _writer = null;
        }
    }

    private static IEnumerable<string> ReadShared(string file)
    {
        List<string> lines = [];
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
            using var reader = new StreamReader(stream);
            while (reader.ReadLine() is { } line)
                if (line.Length > 0) lines.Add(line);
        }
        catch (IOException)
        {
        }
        return lines;
    }
}
