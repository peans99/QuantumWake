using Quantumwake.Core.Telemetry;

namespace Quantumwake.Data;

/// <summary>Where the game's state stands against what a command asks for.</summary>
public enum GuardState
{
    /// <summary>No fresh telemetry, not in a ship, or a value this guard does not know: act as without telemetry.</summary>
    Unknown,
    /// <summary>Already as asked: pressing would do nothing, or with a toggle, the opposite.</summary>
    Already,
    /// <summary>The other way: a toggle press gets it there.</summary>
    Opposite,
}

/// <summary>A command whose result the telemetry stream can see.</summary>
/// <param name="What">What is checked, for the page: "the gear".</param>
/// <param name="Path">The telemetry value that shows it.</param>
/// <param name="Already">Values that mean it is already as asked, moving there included.</param>
/// <param name="Opposite">Values that mean it is the other way.</param>
/// <param name="ToggleMap">The action map of the toggle that flips it either way.</param>
/// <param name="Toggle">The toggle action, used when the command's own action has no key.</param>
/// <param name="AlreadyLine">The Log page's line when nothing is pressed.</param>
/// <param name="OppositeLine">How the Log page explains pressing the toggle.</param>
public sealed record StateGuard(
    string What,
    string Path,
    IReadOnlySet<string> Already,
    IReadOnlySet<string> Opposite,
    string ToggleMap,
    string Toggle,
    string AlreadyLine,
    string OppositeLine);

public sealed record GuardCheck(GuardState State, StateGuard? Guard, string? Value);

/// <summary>What to do with a heard command once the game's state is known.</summary>
/// <param name="Plan">The keys to press, or null when nothing should be.</param>
/// <param name="Via">Added to the Log page's "Pressed ..." line when the toggle stood in.</param>
public sealed record GuardedPlan(GuardCheck Check, KeyPlan? Plan, string Via);

/// <summary>
/// Commands that check the game's own state first, when the telemetry stream
/// is on and fresh (docs/telemetry.md).
/// </summary>
/// <remarks>
/// <para>
/// Gear down and gear up press the game's explicit deploy and retract actions,
/// which have no key by default, so on most installs they could not be said
/// at all without a spare key. The toggle is on N by default, but a toggle said
/// as "gear down" raises gear that is already down. Telemetry ends that choice:
/// it says where the gear is, so the toggle can be pressed only when it moves
/// the gear the way asked, and nothing is pressed when the gear is already there.
/// </para>
/// <para>
/// Only the gear for now, because it is the only switch seen moving in a real
/// stream: <c>vehicle.state.flight.state.gear</c> went DEPLOYED, RETRACTING,
/// RETRACTED on take-off in a Hull B (2026-11-29). Shields and lights have
/// values in the stream too, but none was seen changing, so nothing is
/// claimed about which way their values run.
/// </para>
/// <para>
/// Moving counts as arriving: "gear down" while the gear is DEPLOYING presses
/// nothing, because a toggle then would send it back up.
/// </para>
/// </remarks>
public static class VoiceStateGuards
{
    public const string GearPath = "vehicle.state.flight.state.gear";

    private static readonly HashSet<string> GearDown = ["DEPLOYED", "DEPLOYING"];
    private static readonly HashSet<string> GearUp = ["RETRACTED", "RETRACTING"];

    public static readonly IReadOnlyDictionary<string, StateGuard> ById = new Dictionary<string, StateGuard>
    {
        ["geardown"] = new("the gear", GearPath, GearDown, GearUp, "spaceship_movement", "v_toggle_landing_system",
            "The gear is already down", "the gear was up"),
        ["gearup"] = new("the gear", GearPath, GearUp, GearDown, "spaceship_movement", "v_toggle_landing_system",
            "The gear is already up", "the gear was down"),
    };

    /// <param name="frame">The newest frame if it is still current, else null.</param>
    public static GuardCheck Check(VoiceCommand command, TelemetryFrame? frame)
    {
        if (!ById.TryGetValue(command.Id, out var guard))
            return new GuardCheck(GuardState.Unknown, null, null);
        var value = frame?.Text(guard.Path);
        var state = value is null ? GuardState.Unknown
            : guard.Already.Contains(value) ? GuardState.Already
            : guard.Opposite.Contains(value) ? GuardState.Opposite
            : GuardState.Unknown;
        return new GuardCheck(state, guard, value);
    }

    /// <summary>
    /// The press for a heard command: nothing when the game is already as
    /// asked; the command's own key when it has one; the toggle's when it has
    /// none and the game is the other way; otherwise the command's own plan,
    /// which says why it cannot press. Without fresh telemetry this is the
    /// command's own plan, exactly as before there was any.
    /// </summary>
    public static GuardedPlan Choose(VoiceCommand command, TelemetryFrame? frame, Func<VoiceCommand, KeyPlan> planFor)
    {
        var check = Check(command, frame);
        if (check.State == GuardState.Already)
            return new GuardedPlan(check, null, "");
        var own = planFor(command);
        if (!own.CanPress && check.State == GuardState.Opposite && planFor(ViaToggle(command, check.Guard!)) is { CanPress: true } toggle)
            return new GuardedPlan(check, toggle, $", the toggle, because telemetry showed {check.Guard!.OppositeLine}");
        return new GuardedPlan(check, own, "");
    }

    /// <summary>The same command, pressing its guard's toggle instead of its own action.</summary>
    public static VoiceCommand ViaToggle(VoiceCommand command, StateGuard guard) =>
        command with { ActionMap = guard.ToggleMap, Action = guard.Toggle };
}
