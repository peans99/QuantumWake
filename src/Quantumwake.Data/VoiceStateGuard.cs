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
/// <param name="State">The command's own action in the shared table: the value that shows it, and which way it asks.</param>
/// <param name="AlreadyLine">The Log page's line when nothing is pressed.</param>
/// <param name="OppositeLine">How the Log page explains pressing the toggle.</param>
public sealed record StateGuard(string What, ActionState State, string AlreadyLine, string OppositeLine)
{
    private readonly string[] _toggle = ActionStates.Toggle(State).Action.Split('/');

    /// <summary>The action map of the toggle that flips it either way.</summary>
    public string ToggleMap => _toggle[0];

    /// <summary>The toggle action, used when the command's own action has no key.</summary>
    public string Toggle => _toggle[1];
}

public sealed record GuardCheck(GuardState State, StateGuard? Guard);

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
/// The gear is the switch seen moving in a real stream:
/// <c>vehicle.state.flight.state.gear</c> went DEPLOYED, RETRACTING,
/// RETRACTED on take-off in a Hull B (2026-11-29). The shields below are taken
/// at the field's name, for the reason given there.
/// </para>
/// <para>
/// Moving counts as arriving: "gear down" while the gear is DEPLOYING presses
/// nothing, because a toggle then would send it back up.
/// </para>
/// <para>
/// Shields on and off (1.2.79) follow the same rule from
/// <c>vehicle.state.power.shield_generators</c>, which has not been seen
/// changing. Why it is safe to add before it has: their own actions have no
/// keyboard key by default (Set Shields On and Off; checked with --keys), so
/// without a guard they press nothing at all. A pilot who gave them keys keeps
/// those keys, which only ever set the state asked for. So if the field meant
/// something else and stayed true, "shields on" would answer "already on" and
/// press nothing, as it would have anyway, and "shields off" still waits for
/// "confirm" before pressing the toggle.
/// </para>
/// </remarks>
public static class VoiceStateGuards
{
    public const string GearPath = ActionStates.Gear;
    public const string ShieldPath = ActionStates.Shields;

    public static readonly IReadOnlyDictionary<string, StateGuard> ById = new Dictionary<string, StateGuard>
    {
        ["geardown"] = Guard("spaceship_movement/v_deploy_landing_system", "The gear is already down", "the gear was up"),
        ["gearup"] = Guard("spaceship_movement/v_retract_landing_system", "The gear is already up", "the gear was down"),
        // 1.2.79, not yet seen changing: shield_generators read true in a Hull
        // B with its shields up, and is taken at its name. If it turns out to
        // mean something else, the cost is bounded - see the remarks above.
        ["shieldson"] = Guard("spaceship_power/v_power_set_shields_on", "The shields are already on", "the shields were off"),
        ["shieldsoff"] = Guard("spaceship_power/v_power_set_shields_off", "The shields are already off", "the shields were on"),
    };

    private static StateGuard Guard(string action, string already, string opposite)
    {
        var state = ActionStates.Find(action)!;
        return new StateGuard("the " + state.What, state, already, opposite);
    }

    /// <param name="frame">The newest frame if it is still current, else null.</param>
    public static GuardCheck Check(VoiceCommand command, TelemetryFrame? frame)
    {
        if (!ById.TryGetValue(command.Id, out var guard))
            return new GuardCheck(GuardState.Unknown, null);
        // Moving counts as arriving, which is what Heading says.
        var state = guard.State.Heading(frame) is not { } on ? GuardState.Unknown
            : on == guard.State.Asks ? GuardState.Already : GuardState.Opposite;
        return new GuardCheck(state, guard);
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
