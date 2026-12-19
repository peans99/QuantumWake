using System.Text;
using System.Text.RegularExpressions;

namespace Quantumwake.Core.Telemetry;

/// <summary>
/// The lines in the game's <c>user.cfg</c> that make it serve telemetry.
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
/// <c>server.game.telemetry.enabled</c> is the 5.0 exe's own switch (the 5.0
/// PTU logged it as true, 2026-11-26). LIVE does not know it and passes over it
/// without a word: this install's user.cfg has carried both lines since
/// 2026-11-29, and LIVE's log on 2026-12-04 shows only the gRPC one, with the
/// service registered. So both go in (1.2.116), and the file that works today
/// still works when 5.0 brings the service back.
/// </para>
/// </remarks>
public static partial class TelemetryUserCfg
{
    public const string Setting = "grpc.client.server.enabled";
    public const string Setting50 = "server.game.telemetry.enabled";
    public const string Line = Setting + " = 1";
    public const string Line50 = Setting50 + " = 1";
    public static readonly string[] Lines = [Line, Line50];

    /// <summary>
    /// 5.0's <em>Game Telemetry Actions</em>: lets an application have the game
    /// run an action (S1, docs/plan-streamdeck.md). Off by default in the game
    /// and its own choice here, never added by <see cref="SwitchOn"/>: reading
    /// the game and pressing things in it are two different permissions.
    /// </summary>
    public const string ActionsSetting = "server.game.telemetry.trigger.actions.enabled";
    public const string ActionsLine = ActionsSetting + " = 1";
    public const string BackupSuffix = ".before-quantumwake";

    [GeneratedRegex(@"^\s*(grpc\.client\.server\.enabled|server\.game\.telemetry\.enabled|server\.game\.telemetry\.trigger\.actions\.enabled)\s*=\s*(\S+)", RegexOptions.IgnoreCase | RegexOptions.Multiline)]
    private static partial Regex SettingLine();

    public static string PathIn(string installRoot) => Path.Combine(installRoot, "user.cfg");

    /// <summary>
    /// The lines the file does not switch on yet. The last line for a setting
    /// wins, as it would in the game, which reads them in order.
    /// </summary>
    public static string[] Missing(string? text)
    {
        var last = Settings(text);
        return Lines.Where(line => !last.GetValueOrDefault(line.Split(' ')[0])).ToArray();
    }

    private static Dictionary<string, bool> Settings(string? text)
    {
        var last = new Dictionary<string, bool>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in SettingLine().Matches(text ?? ""))
        {
            var value = match.Groups[2].Value.Trim('"', '\'');
            last[match.Groups[1].Value] = value is "1" || value.Equals("true", StringComparison.OrdinalIgnoreCase);
        }
        return last;
    }

    /// <summary>True when the file turns on Game Telemetry Actions. The game's Options can too, without the file.</summary>
    public static bool ActionsOn(string? text) => Settings(text).GetValueOrDefault(ActionsSetting);

    /// <summary>True when the file switches both on.</summary>
    public static bool IsOn(string? text) => Missing(text).Length == 0;

    /// <summary>
    /// True when the game would serve the stream today: LIVE needs only the
    /// gRPC line, so a file with just that one is working, not broken.
    /// </summary>
    public static bool ServesToday(string? text) => !Missing(text).Contains(Line);

    /// <summary>True when the file has a line for any of the settings, whatever its value.</summary>
    public static bool Mentions(string? text) => SettingLine().IsMatch(text ?? "");

    private static void Backup(string path)
    {
        if (File.Exists(path) && !File.Exists(path + BackupSuffix))
            File.Copy(path, path + BackupSuffix);
    }

    /// <summary>
    /// Adds the missing lines, keeping the file as it was beside it the first
    /// time. Returns false, changing nothing, when both are already on.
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
        var missing = Missing(text);
        if (missing.Length == 0)
            return false;

        Append(path, text, missing);
        return true;
    }

    /// <summary>
    /// Adds the Game Telemetry Actions line, and the telemetry lines it needs
    /// if they are missing too. Returns false, changing nothing, when all are on.
    /// </summary>
    public static bool SwitchActionsOn(string installRoot)
    {
        var path = PathIn(installRoot);
        var text = File.Exists(path) ? File.ReadAllText(path) : "";
        var missing = Missing(text).Concat(ActionsOn(text) ? [] : [ActionsLine]).ToArray();
        if (missing.Length == 0)
            return false;
        Append(path, text, missing);
        return true;
    }

    private static void Append(string path, string text, IEnumerable<string> lines)
    {
        Backup(path);
        var newline = text.Contains("\r\n") || !text.Contains('\n') ? "\r\n" : "\n";
        var add = new StringBuilder();
        if (text.Length > 0 && !text.EndsWith('\n'))
            add.Append(newline);
        foreach (var line in lines)
            add.Append(line).Append(newline);
        File.AppendAllText(path, add.ToString());
    }

    /// <summary>
    /// Takes every line for any of the settings out, actions included, so the game stops serving the
    /// stream from its next start. Every other line stays as it was. Returns
    /// false, changing nothing, when there is none.
    /// </summary>
    /// <remarks>
    /// All of them, the pilot's own included: the button says "stop the game
    /// serving it", and a hand-written line left behind would keep it serving.
    /// </remarks>
    public static bool SwitchOff(string installRoot)
    {
        var path = PathIn(installRoot);
        if (!File.Exists(path))
            return false;
        var text = File.ReadAllText(path);
        var kept = Regex.Split(text, @"(?<=\n)").Where(line => line.Length > 0 && !SettingLine().IsMatch(line));
        var result = string.Concat(kept);
        if (result == text)
            return false;
        Backup(path);
        File.WriteAllText(path, result);
        return true;
    }
}
