using Quantumwake.Core.Telemetry;

namespace Quantumwake.LogSim;

/// <summary>
/// How the bench plays the game's action calls (1.3.57). Everything here can be
/// changed from the bench page while the app is connected.
/// </summary>
/// <param name="ActionsOn">The game's Game Telemetry Actions option (Options → Comms, FOIP, VR &amp; Head Tracking).</param>
/// <param name="OffAnswer">What a trigger gets while it is off. Not yet seen from the game (docs/telemetry.md), so the bench lets it be any answer; FAILED is the one that sends the app to the key.</param>
/// <param name="Force">Every trigger gets this answer, whatever the situation: a status name, or <see cref="GameSdk.NoAnswer"/>. Null plays the game.</param>
/// <param name="DelayMs">How long the game takes to answer.</param>
/// <param name="DebounceMs">A second trigger of the same action this soon is RATE_LIMITED. The game's own <c>trigger.debounce.ms</c> default is not known.</param>
public sealed record SdkSetup(bool ActionsOn = true, string OffAnswer = nameof(TriggerStatus.Failed), string? Force = null,
    int DelayMs = 0, int DebounceMs = 150);

/// <summary>What the bench's game does with one trigger: the answer (null for none at all) and how long it waits first.</summary>
public sealed record SdkAnswer(TriggerStatus? Status, int DelayMs, string Why);

/// <summary>
/// The game's side of <c>ListTriggerableActions</c> and <c>TriggerGameAction</c>
/// as the bench plays it (1.3.57), so the app's route through the game
/// (GameRoute, 1.3.54) can be driven through every answer without Star Citizen.
/// </summary>
/// <remarks>
/// <para>
/// An answer comes from the situation the bench is in, in this order: a
/// forced answer; the actions option off; an action not offered; a hold on
/// one that cannot be held; the game not taking input (the menu, a load, the
/// pilot downed: FILTERED); a ship's action out of a ship (MAP_INACTIVE); the
/// same action again inside the debounce or while its hold runs
/// (RATE_LIMITED); else OK. The order is the bench's reading of api.proto's
/// descriptions, not something seen from the game.
/// </para>
/// <para>
/// An OK runs <see cref="Effect"/>, which on the bench is the same effect a key
/// press has (BenchPresses): before 1.3.57 a trigger answered OK and moved
/// nothing, so on the bench every press that went through the game left the
/// gear where it was.
/// </para>
/// <para>
/// The action names are our own presets', never the game's list: that comes
/// from the game (docs/plan-streamdeck.md, clean room).
/// </para>
/// </remarks>
public sealed class GameSdk(IEnumerable<TriggerableAction> actions, TimeProvider? clock = null)
{
    /// <summary>The forced answer that never comes: the app's one-second wait runs out.</summary>
    public const string NoAnswer = "NoAnswer";

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private readonly List<TriggerableAction> _known = [.. actions];
    private readonly HashSet<string> _withdrawn = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _last = new(StringComparer.Ordinal);
    private readonly Dictionary<string, DateTimeOffset> _heldUntil = new(StringComparer.Ordinal);
    private readonly List<object> _log = [];
    private SdkSetup _setup = new();

    /// <summary>What an OK does to the ship: the action as category/name and its hold, back with what happened.</summary>
    public Func<string, uint?, string>? Effect { get; set; }

    public SdkSetup Setup
    {
        get { lock (_gate) return _setup; }
        set { lock (_gate) _setup = value; }
    }

    /// <summary>Adds actions the game knows, once each; offered unless withdrawn.</summary>
    public void Know(IEnumerable<TriggerableAction> more)
    {
        lock (_gate)
            foreach (var action in more)
                if (!_known.Any(k => k.Name == action.Name && k.Category == action.Category))
                    _known.Add(action);
    }

    /// <summary>Takes an action off the list (or puts it back), to see the app read UNKNOWN_ACTION and the list again.</summary>
    public bool Withdraw(string full, bool withdrawn)
    {
        lock (_gate)
        {
            if (!_known.Any(k => Full(k) == full)) return false;
            if (withdrawn) _withdrawn.Add(full); else _withdrawn.Remove(full);
            return true;
        }
    }

    /// <summary>The list <c>ListTriggerableActions</c> answers with.</summary>
    public IReadOnlyList<TriggerableAction> Offered()
    {
        lock (_gate) return [.. _known.Where(k => !_withdrawn.Contains(Full(k)))];
    }

    /// <param name="world">The frame's values while the game is in the world; null in the menu or a load.</param>
    public SdkAnswer Trigger(string action, uint? holdMs, IReadOnlyDictionary<string, object>? world)
    {
        SdkAnswer answer;
        TriggerableAction? known;
        var now = _clock.GetUtcNow();
        lock (_gate)
        {
            var setup = _setup;
            // By name alone, as the call carries it; the first of a name, as the app's own lookup.
            known = _known.FirstOrDefault(k => k.Name == action && !_withdrawn.Contains(Full(k)));
            answer = Decide(setup, known, holdMs, world, now);
            if (answer.Status == TriggerStatus.Ok && known is not null)
            {
                _last[Full(known)] = now;
                if (holdMs is > 0) _heldUntil[Full(known)] = now.AddMilliseconds(holdMs.Value);
            }
        }

        // Outside the lock: the effect holds values on the mock.
        var effect = answer.Status == TriggerStatus.Ok && known is not null
            ? Effect?.Invoke(Full(known), holdMs) ?? "ran"
            : answer.Why;
        lock (_gate)
        {
            _log.Insert(0, new { at = now, action, holdMs, status = answer.Status?.ToString() ?? "no answer", delayMs = answer.DelayMs, effect });
            if (_log.Count > 40) _log.RemoveAt(_log.Count - 1);
        }
        return answer;
    }

    private SdkAnswer Decide(SdkSetup setup, TriggerableAction? known, uint? holdMs, IReadOnlyDictionary<string, object>? world, DateTimeOffset now)
    {
        SdkAnswer Say(TriggerStatus? status, string why) => new(status, setup.DelayMs, why);

        if (setup.Force is { } force)
            return force == NoAnswer ? Say(null, "forced: no answer")
                : Enum.TryParse<TriggerStatus>(force, out var forced) ? Say(forced, "forced") : Say(TriggerStatus.Failed, $"forced answer {force} is not a status");
        if (!setup.ActionsOn)
            return Say(Enum.TryParse<TriggerStatus>(setup.OffAnswer, out var off) ? off : TriggerStatus.Failed, "Game Telemetry Actions is off");
        if (known is null)
            return Say(TriggerStatus.UnknownAction, "not on the list");
        if (holdMs is > 0 && !known.Holdable)
            return Say(TriggerStatus.HoldNotAllowed, "not holdable");
        if (world is null)
            return Say(TriggerStatus.Filtered, "the game is in its menu or loading");
        if (world.TryGetValue("game.menu_open", out var menu) && menu is true)
            return Say(TriggerStatus.Filtered, "a menu is open");
        if (Downed(world))
            return Say(TriggerStatus.Filtered, "the pilot is down");
        if (ShipOnly(known.Category) && !world.ContainsKey("vehicle.state.class_name"))
            return Say(TriggerStatus.MapInactive, "a ship's action, not in a ship");
        var full = Full(known);
        if (_heldUntil.TryGetValue(full, out var until) && until > now)
            return Say(TriggerStatus.RateLimited, "its hold is still running");
        if (_last.TryGetValue(full, out var last) && (now - last).TotalMilliseconds < setup.DebounceMs)
            return Say(TriggerStatus.RateLimited, $"again within {setup.DebounceMs} ms");
        return Say(TriggerStatus.Ok, "ran");
    }

    /// <summary>For the bench page: how it is set, the list with what is withdrawn, and the newest triggers first.</summary>
    public object Snapshot()
    {
        lock (_gate)
            return new
            {
                setup = _setup,
                actions = _known.Select(k => new { action = Full(k), k.Name, k.Category, k.Holdable, offered = !_withdrawn.Contains(Full(k)) }).ToArray(),
                log = _log.ToArray(),
            };
    }

    /// <summary>The triggers, oldest first, as the mock's /state has carried them since 1.3.52.</summary>
    public object[] Triggered()
    {
        lock (_gate) return [.. Enumerable.Reverse(_log)];
    }

    internal static string Full(TriggerableAction a) => a.Category + "/" + a.Name;

    // The maps a ship's controls live in; anything else (mobiGlas, the HUD,
    // on foot) the game takes anywhere.
    private static bool ShipOnly(string category) =>
        category.StartsWith("spaceship_", StringComparison.Ordinal) && category != "spaceship_hud"
        || category is "lights_controller" or "seat_general" || category.StartsWith("vehicle_", StringComparison.Ordinal);

    // Health at nothing, only with the max beside it (proto3 leaves a zero out).
    private static bool Downed(IReadOnlyDictionary<string, object> world) =>
        world.ContainsKey("actor.vitals.health.max")
        && (!world.TryGetValue("actor.vitals.health.current", out var h) || Convert.ToDouble(h, System.Globalization.CultureInfo.InvariantCulture) <= 0);
}
