using System.Text;
using System.Text.RegularExpressions;

namespace Quantumwake.Core.Telemetry;

/// <summary>
/// The one line in the game's <c>user.cfg</c> that makes it serve telemetry.
/// </summary>
/// <remarks>
/// <para>
/// On LIVE 4.10.3 the stream is hosted by the game's local gRPC host, which is
/// off unless <c>grpc.client.server.enabled</c> is set. Measured 2026-11-29: with
/// the line, the log reads <c>[User CFG ] grpc.client.server.enabled=true</c>
/// and the service registers on 127.0.0.1:2942; without it nothing listens, and
/// setting it from the console mid-session opened nothing either. The game
/// reads the file once, at start-up.
/// </para>
/// <para>
/// The <c>server.game.telemetry.enabled</c> line community guides give exists
/// only in the 5.0 exe, so it is not what this looks for.
/// </para>
/// </remarks>
public static partial class TelemetryUserCfg
{
    public const string Setting = "grpc.client.server.enabled";
    public const string Line = Setting + " = 1";
    public const string BackupSuffix = ".before-quantumwake";

    [GeneratedRegex(@"^\s*grpc\.client\.server\.enabled\s*=\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex SettingLine();

    public static string PathIn(string installRoot) => Path.Combine(installRoot, "user.cfg");

    /// <summary>
    /// True when the file switches it on, false when it is missing or set off.
    /// The last line wins, as it would in the game, which reads them in order.
    /// </summary>
    public static bool IsOn(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return false;
        var matches = SettingLine().Matches(text);
        if (matches.Count == 0)
            return false;
        var value = matches[^1].Groups[1].Value.Trim('"', '\'');
        return value is "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// Adds the line, keeping the file as it was beside it the first time.
    /// Returns false, changing nothing, when the file already switches it on.
    /// </summary>
    /// <remarks>
    /// Appended rather than rewritten: whatever else the pilot keeps there
    /// stays byte for byte, and a line that set it off earlier is overruled by
    /// the later one instead of being edited. The line ending follows the
    /// file's own, CRLF when the file has none yet, as the game writes it.
    /// </remarks>
    public static bool SwitchOn(string installRoot)
    {
        var path = PathIn(installRoot);
        var text = File.Exists(path) ? File.ReadAllText(path) : "";
        if (IsOn(text))
            return false;

        if (File.Exists(path) && !File.Exists(path + BackupSuffix))
            File.Copy(path, path + BackupSuffix);

        var newline = text.Contains("\r\n") || !text.Contains('\n') ? "\r\n" : "\n";
        var add = new StringBuilder();
        if (text.Length > 0 && !text.EndsWith('\n'))
            add.Append(newline);
        add.Append(Line).Append(newline);
        File.AppendAllText(path, add.ToString());
        return true;
    }
}
