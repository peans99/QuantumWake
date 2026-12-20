using System.Text.Json;
using Quantumwake.Core;
using Quantumwake.Core.Telemetry;

namespace Quantumwake.Server;

/// <summary>A recording on disk, for the Settings list.</summary>
public sealed record TelemetryRecordingFile(string Name, long Bytes, DateTimeOffset Modified);

/// <summary>Where the recorder stands, for the Settings card.</summary>
public sealed record TelemetryRecorderState(
    bool On, string? File, DateTimeOffset? Since, long Frames, long Bytes, string Folder,
    string? Stopped, IReadOnlyList<TelemetryRecordingFile> Files);

/// <summary>
/// Keeps the game's telemetry stream in a file while the pilot has it
/// switched on (1.3.81), so an evening of play can be read afterwards.
/// </summary>
/// <remarks>
/// <para>
/// Asked for on 2026-12-19, after the feature review
/// (docs/telemetry-review.md) found that no 5.0 frame had ever been looked
/// at: the app kept the balance and nothing else, and the CLI recorder
/// needs a console open beside the game. Location, quantum travel, the
/// tracked contract and the death events all wait on a recorded evening
/// before anything is built on them.
/// </para>
/// <para>
/// Its own switch, kept in <c>telemetry-recording.json</c> rather than in the
/// telemetry settings: a change there drops and remakes the connection, and
/// starting a recording must not cost the frames it is started for.
/// </para>
/// <para>
/// One file a recording, opened at the first frame and named for its time,
/// thinned by <see cref="TelemetryThinning"/>. It stops by itself at
/// <see cref="MaxBytes"/>, which thinned is days of play, so a switch left
/// on cannot fill the disk.
/// </para>
/// </remarks>
public sealed class TelemetryRecorder : IDisposable
{
    public const long MaxBytes = 512L * 1024 * 1024;

    /// <summary>
    /// The longest a kept frame waits in memory before it is on disk (1.4.27).
    /// </summary>
    /// <remarks>
    /// The stream's 64 KiB buffer used to reach the disk only when it filled.
    /// The evening of 2026-12-19 ended with the file at exactly 1,523 × 64 KiB
    /// and its last record cut in half: the app closed without the recorder
    /// being disposed, and the buffer's tail - about seven seconds of play -
    /// went with it. A frame carrying an event, a death above all, is written
    /// at once.
    /// </remarks>
    public static readonly TimeSpan FlushEvery = TimeSpan.FromSeconds(1);

    private readonly string _folder;
    private readonly string _settingsPath;
    private readonly Lock _gate = new();
    private bool _on;
    private FileStream? _file;
    private string? _name;
    private DateTimeOffset? _since;
    private long _frames;
    private DateTimeOffset _flushedAt;
    private string? _stopped;
    private TelemetryThinning _thinning = new();

    public TelemetryRecorder(string? directory = null)
    {
        var root = directory ?? AppPaths.Root;
        _folder = Path.Combine(root, "telemetry-recordings");
        _settingsPath = Path.Combine(root, "telemetry-recording.json");
        try
        {
            _on = File.Exists(_settingsPath) && JsonSerializer.Deserialize<Saved>(File.ReadAllText(_settingsPath))?.On == true;
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            _on = false;
        }
    }

    private sealed record Saved(bool On);

    public string Folder => _folder;

    /// <summary>Turns recording on or off. Off closes the file at once, so it can be sent.</summary>
    public TelemetryRecorderState Switch(bool on)
    {
        lock (_gate)
        {
            _on = on;
            _stopped = null;
            if (!on) Close();
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(_settingsPath)!);
                File.WriteAllText(_settingsPath, JsonSerializer.Serialize(new Saved(on)));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Unsaved means off at the next start, which is the safe way round.
            }
        }
        return State();
    }

    /// <summary>A frame as it arrived; written when recording and worth keeping.</summary>
    public void Offer(ReadOnlyMemory<byte> message, TelemetryFrame frame, DateTimeOffset at)
    {
        lock (_gate)
        {
            if (!_on || !_thinning.Keep(frame, at)) return;
            try
            {
                if (_file is null) Open(at);
                _file!.Write(TelemetryRecording.Record(at, message.Span));
                _frames++;
                if (at - _flushedAt >= FlushEvery || frame.Sections.Any(s => s.StartsWith("events.events", StringComparison.Ordinal)))
                {
                    _file.Flush();
                    _flushedAt = at;
                }
                if (_file.Length >= MaxBytes)
                {
                    _on = false;
                    _stopped = $"Stopped at {MaxBytes / (1024 * 1024)} MB so a switch left on cannot fill the disk. Turn it on again for a new file.";
                    Close();
                }
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException or ObjectDisposedException)
            {
                _on = false;
                // Said in our own words: the system's message carries the whole path, and this is read from tablets too.
                _stopped = e is UnauthorizedAccessException ? "Stopped: Windows refused access to the recordings folder."
                    : (e.HResult & 0xFFFF) is 0x70 or 0x27 ? "Stopped: the disk is full."
                    : "Stopped: the file could not be written.";
                Close();
            }
        }
    }

    public TelemetryRecorderState State()
    {
        lock (_gate)
        {
            return new TelemetryRecorderState(_on, _name, _since, _frames, _file?.Length ?? 0, _folder, _stopped, Files());
        }
    }

    /// <summary>Deletes one recording by name; the one being written is refused.</summary>
    public bool Delete(string name)
    {
        // A name, never a path: nothing outside the folder can be reached.
        if (name != Path.GetFileName(name) || !name.EndsWith(TelemetryRecording.Extension, StringComparison.OrdinalIgnoreCase)) return false;
        lock (_gate)
        {
            if (name == _name) return false;
            var path = Path.Combine(_folder, name);
            if (!File.Exists(path)) return false;
            try
            {
                File.Delete(path);
                return true;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Being replayed by the CLI, which the recorder shares its files for.
                return false;
            }
        }
    }

    private IReadOnlyList<TelemetryRecordingFile> Files()
    {
        if (!Directory.Exists(_folder)) return [];
        return [.. new DirectoryInfo(_folder).GetFiles("*" + TelemetryRecording.Extension)
            .OrderByDescending(f => f.LastWriteTimeUtc)
            .Take(20)
            .Select(f => new TelemetryRecordingFile(f.Name, f.Length, new DateTimeOffset(f.LastWriteTimeUtc, TimeSpan.Zero)))];
    }

    private void Open(DateTimeOffset at)
    {
        Directory.CreateDirectory(_folder);
        _name = $"telemetry-{at.ToLocalTime():yyyyMMdd-HHmmss}{TelemetryRecording.Extension}";
        // Shared for reading: the CLI can replay a recording while it grows.
        _file = new FileStream(Path.Combine(_folder, _name), FileMode.CreateNew, FileAccess.Write, FileShare.Read, 1 << 16, FileOptions.WriteThrough);
        _file.Write(TelemetryRecording.Magic);
        _file.Flush();
        _flushedAt = at;
        _since = at;
        _frames = 0;
    }

    private void Close()
    {
        // Forgotten before it is disposed: disposing flushes what is still
        // buffered, and on a full disk that throws a second time, from inside
        // the catch that was closing the file because the first write failed.
        // Left pointing at a disposed stream, the state endpoint answered 500
        // and the next recording threw on every frame (1.4.52).
        var file = _file;
        _file = null;
        try
        {
            file?.Dispose();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
        _name = null;
        _since = null;
        _thinning = new TelemetryThinning();
    }

    public void Dispose()
    {
        lock (_gate) Close();
    }
}
