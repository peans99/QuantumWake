using System.Text.Json;

namespace Quantumwake.Data;

/// <summary>A key the app took off an action because the game runs it (1.4.3), kept so it can be given back.</summary>
/// <param name="Input">The binding as the profile wrote it, <c>kb1_rctrl+np_0</c>.</param>
/// <param name="ActivationMode">The mode the binding carried, put back with it.</param>
public sealed record KeyTakenOff(string ActionMap, string Action, string Input, string? ActivationMode, DateTimeOffset At);

/// <summary>
/// The keys handed back to the game (1.4.3), in <c>controls/game-runs-keys.json</c>.
/// A key taken off is the fallback gone: should Game Telemetry Actions be
/// switched off again, those buttons have nothing to press. Kept like the
/// Cougar hand-over (CougarHandoverStore), so the page can put them back.
/// </summary>
public sealed class GameRunsKeysStore(string path)
{
    private readonly Lock _gate = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public IReadOnlyList<KeyTakenOff> Load()
    {
        lock (_gate) return Read();
    }

    /// <summary>Adds to what is kept; one taken off twice keeps its first time.</summary>
    public void Add(IEnumerable<KeyTakenOff> taken)
    {
        lock (_gate)
            Write(Read().Concat(taken).DistinctBy(Key).ToList());
    }

    /// <summary>Forgets the ones the profile has back.</summary>
    public void Forget(IEnumerable<KeyTakenOff> back)
    {
        lock (_gate)
        {
            var gone = back.Select(Key).ToHashSet();
            Write(Read().Where(k => !gone.Contains(Key(k))).ToList());
        }
    }

    private static (string, string, string) Key(KeyTakenOff k) => (k.ActionMap, k.Action, k.Input.ToLowerInvariant());

    private List<KeyTakenOff> Read()
    {
        try
        {
            return File.Exists(path) ? JsonSerializer.Deserialize<List<KeyTakenOff>>(File.ReadAllText(path), Json) ?? [] : [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    private void Write(List<KeyTakenOff> all)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            if (all.Count == 0) File.Delete(path);
            else File.WriteAllText(path, JsonSerializer.Serialize(all, Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}
