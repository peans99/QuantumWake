using System.Text.Json;
using Quantumwake.Core;

namespace Quantumwake.Data;

/// <summary>
/// The price recon in progress: one at a time, kept on disk so a recon begun
/// before a restart (or a crash to desktop) is still there to finish.
/// </summary>
/// <remarks>
/// Only what the pilot decided is stored - the stops and their hand marks.
/// Whether a check was read off a kiosk is the price book's answer, asked
/// each time (<see cref="KioskRecon.Status"/>), so a kiosk read while the
/// dashboard was shut still ticks it.
/// </remarks>
public sealed class ReconStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    private readonly string _path;
    private readonly Lock _gate = new();
    private ReconTask? _task;

    public ReconStore(string? directory = null)
    {
        _path = Path.Combine(directory ?? AppPaths.Root, "recon-task.json");
        Load();
    }

    /// <summary>Moves on every change, so a caller can cache what it built from the task.</summary>
    public int Version { get; private set; }

    public ReconTask? Current
    {
        get { lock (_gate) return _task; }
    }

    public ReconTask Start(ReconTask task)
    {
        lock (_gate)
        {
            _task = task with { Marks = [] };
            Version++;
            Save();
            return _task;
        }
    }

    /// <summary>
    /// A price set by hand, "not on this kiosk", or (both null and false) the
    /// mark taken back. False when there is no recon or no such stop.
    /// </summary>
    public bool Mark(int terminalId, string commodity, bool buying, double? price, bool missing, DateTimeOffset at)
    {
        lock (_gate)
        {
            if (_task is null || _task.Stops.All(s => s.TerminalId != terminalId)) return false;
            var marks = _task.Marks
                .Where(m => !(m.TerminalId == terminalId && m.Buying == buying
                              && string.Equals(m.Commodity, commodity, StringComparison.OrdinalIgnoreCase)))
                .ToList();
            if (missing || price is > 0)
                marks.Add(new ReconMark(terminalId, commodity, buying, missing ? null : price, missing, at));
            _task = _task with { Marks = marks };
            Version++;
            Save();
            return true;
        }
    }

    /// <summary>Takes a stop off the list, for a station the pilot will not fly to after all.</summary>
    public bool Drop(int terminalId)
    {
        lock (_gate)
        {
            if (_task is null || _task.Stops.All(s => s.TerminalId != terminalId)) return false;
            _task = _task with
            {
                Stops = [.. _task.Stops.Where(s => s.TerminalId != terminalId)],
                Marks = [.. _task.Marks.Where(m => m.TerminalId != terminalId)],
            };
            Version++;
            Save();
            return true;
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            _task = null;
            Version++;
            try { File.Delete(_path); }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* forgotten in memory */ }
        }
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_path))
                _task = JsonSerializer.Deserialize<ReconTask>(File.ReadAllText(_path), Json);
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            _task = null;
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_task, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Kept in memory; the next change tries again.
        }
    }
}
