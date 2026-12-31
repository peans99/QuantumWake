using System.Text.Json;
using Quantumwake.Core.Telemetry;

namespace Quantumwake.Data;

/// <summary>Whether the app reads the game's telemetry stream, and from where.</summary>
/// <param name="Enabled">Off until the pilot turns it on.</param>
/// <param name="Endpoint">Null for the game's own address; set to read a mock instead.</param>
/// <param name="Asked">The pilot has answered the start question about it, either way.</param>
/// <param name="Passphrase">
/// One pasted into Settings (1.3.34), for Star Citizen 5.0. Null reads it
/// from the game's profile instead, which is the usual case. Kept in plain
/// text, as the game keeps it in its own profile on the same PC.
/// </param>
/// <param name="LineDismissed">
/// The pilot put away the line on Now that says what is missing without
/// telemetry. Kept here and not in a browser because the overlay is a browser
/// of its own: a no said on the dashboard would be asked again over the game.
/// </param>
public sealed record TelemetrySettings(bool Enabled = false, string? Endpoint = null, bool Asked = false, string? Passphrase = null, bool LineDismissed = false)
{
    public string Address => Endpoint ?? TelemetrySchema.DefaultEndpoint;

    /// <summary>
    /// Asked once, beside screen reading and voice (1.2.94): a switch only in
    /// Settings was one nobody found, and the MFD pages stayed blank for it.
    /// Never asked of a pilot who already turned it on.
    /// </summary>
    public bool NeedsAsking => !Asked && !Enabled;

    /// <summary>
    /// The settings after an answer from a page: to the switch, from the start
    /// question or from Settings, or to the line on Now that says what is
    /// missing. Any answer to the switch means the question was answered. One
    /// that moves it brings the line back: a no while it was off is not a no
    /// to hearing why nothing arrives once it is on.
    /// </summary>
    public TelemetrySettings Answered(bool? enabled, bool? lineDismissed) => this with
    {
        Enabled = enabled ?? Enabled,
        Asked = Asked || enabled is not null,
        LineDismissed = enabled is { } on && on != Enabled ? false : lineDismissed ?? LineDismissed,
    };
}

/// <summary>
/// <c>telemetry.json</c> in the app's folder: the telemetry switch.
/// </summary>
/// <remarks>
/// Its own file and its own switch, like every other feed: nothing else in the
/// app turns it on, and a file that cannot be read or saved leaves it off,
/// which is the safe way round.
/// </remarks>
public sealed class TelemetryStore
{
    private readonly string _path;
    private readonly Lock _gate = new();
    private TelemetrySettings _current = new();

    public TelemetryStore(string? directory = null, bool? available = null)
    {
        _path = Path.Combine(directory ?? Quantumwake.Core.AppPaths.Root, "telemetry.json");
        Available = available ?? TelemetryFeature.Available;
        Load();
    }

    /// <summary>
    /// Whether this build offers telemetry (1.2.112). When it does not, the
    /// switch reads off to everything in the app, so nothing connects and
    /// nothing waits on a frame, while the file keeps what the pilot chose
    /// for a build that offers it again.
    /// </summary>
    public bool Available { get; }

    /// <summary>Raised after every change, so the reader can drop a connection it should no longer hold.</summary>
    public event Action<TelemetrySettings>? Changed;

    public TelemetrySettings Current
    {
        get { lock (_gate) return Available ? _current : _current with { Enabled = false }; }
    }

    public TelemetrySettings Change(Func<TelemetrySettings, TelemetrySettings> change)
    {
        TelemetrySettings next;
        lock (_gate)
        {
            next = _current = Clean(change(_current));
            Save();
        }
        Changed?.Invoke(next);
        return next;
    }

    /// <summary>
    /// A loopback http address or nothing. The setting is written from a page,
    /// and an address off this machine would make the app a client of whatever
    /// a page named; the game only ever listens on loopback.
    /// </summary>
    public static string? CleanEndpoint(string? endpoint)
    {
        if (string.IsNullOrWhiteSpace(endpoint))
            return null;
        if (!Uri.TryCreate(endpoint.Trim(), UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttp
            || !(uri.IsLoopback) || uri.AbsolutePath != "/" || uri.Query.Length > 0)
            return null;
        var address = $"http://{uri.Authority}";
        return address == TelemetrySchema.DefaultEndpoint ? null : address;
    }

    /// <summary>A passphrase the game could take, trimmed, or null.</summary>
    public static string? CleanPassphrase(string? passphrase) =>
        passphrase?.Trim() is { } trimmed && TelemetryPassphrase.IsSendable(trimmed) ? trimmed : null;

    private static TelemetrySettings Clean(TelemetrySettings s) =>
        s with { Endpoint = CleanEndpoint(s.Endpoint), Passphrase = CleanPassphrase(s.Passphrase) };

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_current));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_path) && JsonSerializer.Deserialize<TelemetrySettings>(File.ReadAllText(_path)) is { } read)
                _current = Clean(read);
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            _current = new TelemetrySettings();
        }
    }
}
