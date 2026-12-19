using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;

namespace Quantumwake.Core.Telemetry;

/// <summary>Where the passphrase sent to the game came from.</summary>
public enum TelemetryPassphraseSource
{
    /// <summary>None found: the call goes without one, which LIVE 4.10 accepts.</summary>
    None,
    /// <summary>Typed or pasted into Quantum Wake's Settings.</summary>
    Typed,
    /// <summary>The game's own profile, where it saves the one it made.</summary>
    Profile,
    /// <summary>A <c>server.game.telemetry.passphrase</c> line in the install's user.cfg.</summary>
    UserCfg,
}

/// <summary>
/// The passphrase Star Citizen 5.0 asks telemetry clients for.
/// </summary>
/// <remarks>
/// <para>
/// From PTU 5.0.203.55743 (P4 13359551, 2026-12-04) the game's cvar
/// <c>server.game.telemetry.passphrase</c> reads: "Passphrase that telemetry
/// clients send as 'authorization: Bearer &lt;passphrase&gt;'. Up to 128
/// characters. When empty while Game Telemetry is on, the game generates one
/// and saves it in the profile." The options page offers it to copy with a
/// Regenerate button. The exe's own test asserts it neither starts nor ends
/// with '-', and a call without it is refused UNAUTHENTICATED.
/// </para>
/// <para>
/// The profile is <c>user\client\0\Profiles\default\attributes.xml</c>, the
/// file that already holds <c>GameTelemetryEnabled</c>. The attribute's name,
/// <c>GameTelemetryPassphrase</c>, is the one the build's
/// <c>Data\Libs\Config\defaultProfile.xml</c> maps to the cvar. So it can be
/// read rather than copied by hand. A pasted one wins, for an install where
/// the profile is somewhere else. user.cfg comes last: a line there is
/// the pilot's own, and nothing checked yet says which of the two the game
/// keeps when both are set.
/// </para>
/// <para>
/// Read again for every connection rather than once, since Regenerate changes
/// it under a running app.
/// </para>
/// </remarks>
public static partial class TelemetryPassphrase
{
    public const string Attribute = "GameTelemetryPassphrase";
    public const string Setting = "server.game.telemetry.passphrase";
    public const int MaxLength = 128;

    [GeneratedRegex(@"^[ \t]*server\.game\.telemetry\.passphrase[ \t]*=[ \t]*(.*?)[ \t]*\r?$", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex UserCfgLine();

    public static string ProfilePath(string installRoot) =>
        Path.Combine(installRoot, "user", "client", "0", "Profiles", "default", "attributes.xml");

    /// <summary>
    /// Whether the game would take it, and it can go in a header: 1 to 128
    /// printable characters, no '-' at either end, no space at either end.
    /// </summary>
    public static bool IsSendable(string? passphrase) =>
        passphrase is { Length: > 0 and <= MaxLength }
        && passphrase[0] != '-' && passphrase[^1] != '-'
        && passphrase[0] != ' ' && passphrase[^1] != ' '
        && passphrase.All(c => c >= ' ' && c <= '~');

    /// <summary>The value of the profile's <c>GameTelemetryPassphrase</c> attribute, or null.</summary>
    public static string? FromAttributes(string? xml)
    {
        if (string.IsNullOrWhiteSpace(xml)) return null;
        try
        {
            using var reader = XmlReader.Create(new StringReader(xml), new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit });
            var value = XDocument.Load(reader).Descendants("Attr")
                .LastOrDefault(a => string.Equals((string?)a.Attribute("name"), Attribute, StringComparison.OrdinalIgnoreCase))
                ?.Attribute("value")?.Value;
            return IsSendable(value) ? value : null;
        }
        catch (XmlException)
        {
            return null;
        }
    }

    /// <summary>The last <c>server.game.telemetry.passphrase</c> line's value in a user.cfg, or null.</summary>
    public static string? FromUserCfg(string? text)
    {
        var last = UserCfgLine().Matches(text ?? "").LastOrDefault()?.Groups[1].Value.Trim('"');
        return IsSendable(last) ? last : null;
    }

    /// <summary>The passphrase to send and where it came from: typed, then the profile, then user.cfg.</summary>
    public static (string? Passphrase, TelemetryPassphraseSource Source) Find(string? installRoot, string? typed)
    {
        if (IsSendable(typed)) return (typed, TelemetryPassphraseSource.Typed);
        if (installRoot is null) return (null, TelemetryPassphraseSource.None);
        if (FromAttributes(TryRead(ProfilePath(installRoot))) is { } profile) return (profile, TelemetryPassphraseSource.Profile);
        if (FromUserCfg(TryRead(TelemetryUserCfg.PathIn(installRoot))) is { } cfg) return (cfg, TelemetryPassphraseSource.UserCfg);
        return (null, TelemetryPassphraseSource.None);
    }

    private static string? TryRead(string path)
    {
        try { return File.Exists(path) ? File.ReadAllText(path) : null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
    }
}
