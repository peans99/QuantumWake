using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace Quantumwake.Data;

/// <summary>A tablet or phone allowed to press keys from another machine (1.3.77).</summary>
/// <param name="Id">Short handle the Settings list forgets it by.</param>
/// <param name="Name">What the device called itself when it paired, for the pilot to recognise.</param>
/// <param name="TokenHash">
/// SHA-256 of the device's secret, hex. Only the hash is kept: the file sits
/// in a folder backups copy about, and a copy of it must not be a key.
/// </param>
/// <param name="PairedAt">When the code was typed in.</param>
/// <param name="LastPress">When it last pressed something, so an old one is easy to spot.</param>
public sealed record PairedTablet(string Id, string Name, string TokenHash, DateTimeOffset PairedAt, DateTimeOffset? LastPress = null);

/// <summary>What is kept: whether to listen on the network, and who may press.</summary>
/// <param name="Network">
/// Whether the app listens on every interface from its next start, as
/// <c>start.ps1 -Lan</c> does. The desktop app had no way to say so before;
/// a tablet with nothing to connect to has nothing to pair.
/// </param>
public sealed record TabletSettings(bool Network = false, IReadOnlyList<PairedTablet>? Tablets = null);

/// <summary>A code shown on this machine, waiting for a device to type it.</summary>
public sealed record PairingCode(string Code, DateTimeOffset ExpiresAt);

/// <summary>
/// Pairing a tablet so the Actions page can press from it.
/// </summary>
/// <remarks>
/// <para>
/// Off this machine the server is read-only (<c>LanGuard</c>), because there
/// is no login and anyone on the same wifi would otherwise be able to change
/// things. Pressing keys is the one write a tablet exists for, so it is
/// opened to devices that have proved they were in front of this PC: a code
/// shown here, typed there, traded for a secret the device keeps.
/// </para>
/// <para>
/// The code is six digits, lives five minutes, works once, and is burnt by
/// five wrong guesses - one in two hundred thousand for someone guessing,
/// and they must be on the network while the pilot has the code showing.
/// </para>
/// </remarks>
public sealed class TabletPairingStore
{
    public static readonly TimeSpan CodeLife = TimeSpan.FromMinutes(5);
    public const int WrongGuesses = 5;

    private readonly string _path;
    private readonly Lock _gate = new();
    private readonly Func<DateTimeOffset> _now;
    private TabletSettings _current = new();
    private PairingCode? _code;
    private int _misses;

    public TabletPairingStore(string? directory = null, Func<DateTimeOffset>? now = null)
    {
        _path = Path.Combine(directory ?? Core.AppPaths.Root, "tablets.json");
        _now = now ?? (() => DateTimeOffset.UtcNow);
        Load();
    }

    public TabletSettings Current
    {
        get { lock (_gate) return _current; }
    }

    public IReadOnlyList<PairedTablet> Tablets => Current.Tablets ?? [];

    /// <summary>The code showing now, if one is and it has not run out.</summary>
    public PairingCode? Code
    {
        get
        {
            lock (_gate)
            {
                if (_code is not null && _code.ExpiresAt <= _now()) _code = null;
                return _code;
            }
        }
    }

    /// <summary>A fresh code, replacing any shown before.</summary>
    public PairingCode NewCode()
    {
        lock (_gate)
        {
            _misses = 0;
            _code = new PairingCode(RandomNumberGenerator.GetInt32(0, 1_000_000).ToString("D6"), _now() + CodeLife);
            return _code;
        }
    }

    /// <summary>Takes the code away, as when the pilot closes it.</summary>
    public void CancelCode()
    {
        lock (_gate) _code = null;
    }

    /// <summary>
    /// Trades the code for a device secret, or null for a wrong, late or
    /// spent code. The secret is returned once and never again.
    /// </summary>
    public (PairedTablet Tablet, string Token)? Pair(string? code, string? name)
    {
        lock (_gate)
        {
            if (_code is null || _code.ExpiresAt <= _now())
            {
                _code = null;
                return null;
            }
            var typed = Encoding.ASCII.GetBytes((code ?? "").Trim());
            if (!CryptographicOperations.FixedTimeEquals(typed, Encoding.ASCII.GetBytes(_code.Code)))
            {
                if (++_misses >= WrongGuesses) _code = null;
                return null;
            }
            _code = null;
            var token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
            var tablet = new PairedTablet(
                Convert.ToHexString(RandomNumberGenerator.GetBytes(4)).ToLowerInvariant(),
                Tidy(name),
                Hash(token),
                _now());
            _current = _current with { Tablets = [.. Tablets, tablet] };
            Save();
            return (tablet, token);
        }
    }

    /// <summary>Whether this secret is a paired device's, without noting anything.</summary>
    public bool Knows(string? token)
    {
        lock (_gate) return Holder(token) is not null;
    }

    /// <summary>The paired device holding this secret, noting the press; null for anyone else.</summary>
    public PairedTablet? Press(string? token)
    {
        lock (_gate)
        {
            var found = Holder(token);
            if (found is null) return null;
            var noted = found with { LastPress = _now() };
            _current = _current with { Tablets = [.. Tablets.Select(t => t.Id == found.Id ? noted : t)] };
            // Written at most once a minute per device: a tablet pressing
            // shields in a fight is not worth a file write a tap.
            if (found.LastPress is not { } last || _now() - last > TimeSpan.FromMinutes(1)) Save();
            return noted;
        }
    }

    /// <summary>Forgets a device: its secret stops working at once.</summary>
    public bool Forget(string id)
    {
        lock (_gate)
        {
            if (!Tablets.Any(t => t.Id == id)) return false;
            _current = _current with { Tablets = [.. Tablets.Where(t => t.Id != id)] };
            Save();
            return true;
        }
    }

    /// <summary>Whether to listen on the network from the next start.</summary>
    public TabletSettings SetNetwork(bool on)
    {
        lock (_gate)
        {
            _current = _current with { Network = on };
            Save();
            return _current;
        }
    }

    private PairedTablet? Holder(string? token)
    {
        if (string.IsNullOrWhiteSpace(token)) return null;
        var hash = Encoding.ASCII.GetBytes(Hash(token.Trim()));
        return Tablets.FirstOrDefault(t => CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(t.TokenHash), hash));
    }

    private static string Hash(string token) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token))).ToLowerInvariant();

    /// <summary>The device's own name, kept short and printable: it is shown back to the pilot.</summary>
    private static string Tidy(string? name)
    {
        var kept = new string((name ?? "").Where(c => !char.IsControl(c)).Take(48).ToArray()).Trim();
        return kept.Length > 0 ? kept : "A device";
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_current));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Unsaved means unpaired next start, which is the safe way round.
        }
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_path) && JsonSerializer.Deserialize<TabletSettings>(File.ReadAllText(_path)) is { } read)
                _current = read;
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            _current = new TabletSettings();
        }
    }
}
