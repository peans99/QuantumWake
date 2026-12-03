using System.Text.Json;

namespace Quantumwake.Data;

/// <summary>
/// The Cougar bindings handed from Star Citizen to Quantum Wake (1.2.104),
/// kept per game channel so the pilot can give them back.
/// </summary>
/// <remarks>
/// <para>
/// Taking the Cougars removes the game's bindings from the profile, and after
/// that the profile no longer says what they were. The keybinding backups do,
/// but restoring one would also undo everything bound since; this list puts
/// back the Cougar bindings and nothing else.
/// </para>
/// <para>
/// Who runs the buttons is never read from here: it is read from the live
/// profile, which is the truth the game acts on. This only says what can be
/// given back.
/// </para>
/// </remarks>
public sealed class CougarHandoverStore(string path)
{
    private readonly Lock _gate = new();
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    public string Path => path;

    public IReadOnlyList<CougarHandedOver> Load()
    {
        lock (_gate) return Read();
    }

    private List<CougarHandedOver> Read()
    {
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<List<CougarHandedOver>>(File.ReadAllText(path), Json) ?? []
                : [];
        }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Adds to what is kept: a second hand-over after the pilot bound more in game keeps the first one's too.</summary>
    public void Add(IEnumerable<CougarHandedOver> handedOver)
    {
        lock (_gate)
        {
            var all = Read().Concat(handedOver).DistinctBy(b => (b.Cougar, b.Button, b.ActionMap, b.Action)).ToList();
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(all, Json));
        }
    }

    public void Clear()
    {
        lock (_gate)
        {
            if (File.Exists(path)) File.Delete(path);
        }
    }
}
