using System.Reflection;

namespace Quantumwake.Core.Telemetry;

/// <summary>
/// Whether this build offers game telemetry at all (1.2.112).
/// </summary>
/// <remarks>
/// <para>
/// CIG switched the local telemetry service off on the 5.0 PTU (build
/// 13273298, 25 Nov 2026) and has not said whether it comes back. A release
/// that offered it would ship a switch, a start question and MFD instruments
/// that go dead the day 5.0 reaches LIVE. So a build can leave it out:
/// <c>QuantumwakeTelemetry</c> in <c>Directory.Build.props</c> is stamped
/// into the app's own assembly, and "off" there means nothing about telemetry
/// is shown and nothing connects. The pilot's own choice in
/// <c>telemetry.json</c> is kept untouched for the build that offers it again.
/// </para>
/// <para>
/// Read from the entry assembly, the app that was started, rather than from
/// this library: a test host carries no stamp, so the tests exercise
/// telemetry whatever the property says. <c>QUANTUMWAKE_TELEMETRY=on|off</c>
/// overrides the stamp, which is how the bench gets its mock feed through a
/// build that ships without.
/// </para>
/// </remarks>
public static class TelemetryFeature
{
    public const string MetadataKey = "QuantumwakeTelemetry";
    public const string EnvironmentVariable = "QUANTUMWAKE_TELEMETRY";

    public static bool Available { get; } = Decide(
        Environment.GetEnvironmentVariable(EnvironmentVariable),
        Assembly.GetEntryAssembly()?.GetCustomAttributes<AssemblyMetadataAttribute>()
            .FirstOrDefault(a => a.Key == MetadataKey)?.Value);

    /// <summary>
    /// The override first, then the build's stamp; only a plain "off" leaves
    /// it out, so an unstamped or mistyped build behaves as it always did.
    /// </summary>
    public static bool Decide(string? environment, string? stamped)
    {
        if (Word(environment) is { } chosen) return chosen;
        return Word(stamped) ?? true;
    }

    private static bool? Word(string? value) => value?.Trim().ToLowerInvariant() switch
    {
        "on" or "true" or "1" => true,
        "off" or "false" or "0" => false,
        _ => null,
    };
}
