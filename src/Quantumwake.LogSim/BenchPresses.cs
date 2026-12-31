namespace Quantumwake.LogSim;

/// <summary>A key press the app sent the bench, standing in for the game (1.2.108).</summary>
/// <param name="Phase">"down" and "up" for a key held under a finger on the Stream Deck; null for a press made whole.</param>
public sealed record BenchPress(string? Action, IReadOnlyList<string>? Keys, string? Shown, double HoldSeconds = 0, int Taps = 1, string? Phase = null);

/// <summary>
/// What the game would do with a press the app sent the bench: the switch it
/// flips in the telemetry, held over the sortie the way the page's own
/// switches are, so the MFD's lamp, the deck key and the voice guard all see
/// the ship answer the button.
/// </summary>
/// <remarks>
/// <para>
/// Only the actions the app can see the result of in the stream are moved -
/// the same list <c>StreamDeckState</c> lights a lamp from, plus the two
/// countermeasure counts. Anything else is recorded as pressed, with no effect,
/// which is what a press of, say, Request Landing would look like in the
/// stream too.
/// </para>
/// <para>
/// Gear and VTOL go through their moving state for <see cref="Travel"/> before
/// they settle, as the real stream showed (RETRACTING for about six seconds on
/// a Hornet): that is the "moving" lamp, which a held final value would never
/// show. Out of a ship the game ignores a ship's key, so the bench does too.
/// </para>
/// </remarks>
public sealed class BenchPresses(TelemetryMock mock)
{
    public static readonly TimeSpan Travel = TimeSpan.FromSeconds(2);

    private const string Flight = "vehicle.state.flight.", Settings = Flight + "settings.";
    private const string Gear = Flight + "state.gear", Vtol = Flight + "state.vtol";
    private const string DoorsOpen = "vehicle.state.doors.open_state", DoorsLock = "vehicle.state.doors.lock_state";

    private static readonly string[] PowerSystems =
        ["powerplants", "engines", "weapons", "coolers", "life_support", "gravity_generators", "sensors", "shield_generators", "shield_emitters"];

    private static readonly Dictionary<string, string> Switches = new(StringComparer.Ordinal)
    {
        ["lights_controller/v_lights"] = "vehicle.state.lights_enabled",
        ["spaceship_weapons/v_weapon_gimbals_state_toggle"] = "weapons.settings.gimbals_locked",
        ["spaceship_weapons/v_weapon_staggered_fire_toggle"] = "weapons.settings.staggered_fire",
        ["spaceship_power/v_power_toggle_thrusters"] = "vehicle.state.power.engines",
        ["spaceship_power/v_power_toggle_shields"] = "vehicle.state.power.shield_generators",
        ["spaceship_power/v_power_toggle_weapons"] = "vehicle.state.power.weapons",
        ["seat_general/v_light_amplification_toggle"] = Settings + "flight_light_amplification",
        ["spaceship_movement/v_ifcs_toggle_gforce_safety"] = Settings + "ifcs_g_safe.enabled",
        ["spaceship_movement/v_ifcs_toggle_esp"] = Settings + "ifcs_esp.enabled",
        ["spaceship_movement/v_ifcs_speed_limiter_toggle"] = Settings + "ifcs_speed_limiter.enabled",
        ["spaceship_movement/v_ifcs_proximity_assist_toggle"] = Settings + "ifcs_proximity_assist.enabled",
        ["spaceship_movement/v_ifcs_vector_decoupling_toggle"] = Settings + "ifcs_coupled.active",
    };

    /// <summary>
    /// Every action whose effect the bench shows, as category/name: what the
    /// bench's game offers through its action calls (1.3.57), so a press that
    /// goes through the game moves the ship as a key press does.
    /// </summary>
    public static IEnumerable<string> Modelled => Handled.Concat(Switches.Keys);

    private static readonly string[] Handled =
    [
        "spaceship_movement/v_toggle_landing_system",
        "spaceship_movement/v_deploy_landing_system",
        "spaceship_movement/v_retract_landing_system",
        "spaceship_movement/v_vtol_toggle",
        "spaceship_power/v_power_toggle",
        "spaceship_defensive/v_weapon_countermeasure_decoy_launch",
        "spaceship_defensive/v_weapon_countermeasure_noise_launch",
        "spaceship_general/v_toggle_all_doors",
        "spaceship_general/v_open_all_doors",
        "spaceship_general/v_close_all_doors",
        "spaceship_general/v_toggle_all_doorlocks",
        "spaceship_general/v_lock_all_doors",
        "spaceship_general/v_unlock_all_doors",
    ];

    private readonly Lock _gate = new();
    private readonly List<Seen> _recent = [];

    /// <summary>One press as the page lists it.</summary>
    /// <param name="Held">Seconds a held key stayed down; null for a press made whole, and while the key is still down.</param>
    private sealed record Seen(DateTimeOffset At, string? Action, string? Shown, int Taps, string Effect, bool Down = false, double? Held = null);
    private readonly Dictionary<string, int> _moves = new(StringComparer.Ordinal);

    /// <summary>The newest presses first, for the page.</summary>
    public object[] Recent()
    {
        lock (_gate)
            return [.. _recent.Select(p => new { at = p.At, action = p.Action, shown = p.Shown, taps = p.Taps, down = p.Down, held = p.Held,
                effect = p.Down ? p.Effect + ", still held" : p.Held is { } s ? $"{p.Effect}, held {s:0.00} s" : p.Effect })];
    }

    /// <summary>Applies one press and says what it did.</summary>
    public string Apply(BenchPress press)
    {
        // The switch moved when the key went down; coming up only says how long it was held.
        if (press.Phase == "up")
            lock (_gate)
            {
                var at = _recent.FindIndex(p => p.Down && p.Action == press.Action && p.Shown == press.Shown);
                if (at < 0) return "let go of a key that was not down";
                _recent[at] = _recent[at] with { Down = false, Held = (DateTimeOffset.Now - _recent[at].At).TotalSeconds };
                return "let go";
            }
        var effect = Effect(press.Action ?? "", mock.CurrentValues());
        lock (_gate)
        {
            _recent.Insert(0, new Seen(DateTimeOffset.Now, press.Action, press.Shown, press.Taps, effect, press.Phase == "down"));
            if (_recent.Count > 25) _recent.RemoveAt(_recent.Count - 1);
        }
        return effect;
    }

    private string Effect(string action, IReadOnlyDictionary<string, object> now)
    {
        if (!now.ContainsKey("vehicle.state.class_name"))
            return "not in a ship: the game would ignore it";

        switch (action)
        {
            case "spaceship_movement/v_toggle_landing_system":
                return Move(Gear, Deployed(now, Gear) ? "RETRACT" : "DEPLOY", "gear");
            case "spaceship_movement/v_deploy_landing_system":
                return Move(Gear, "DEPLOY", "gear");
            case "spaceship_movement/v_retract_landing_system":
                return Move(Gear, "RETRACT", "gear");
            case "spaceship_movement/v_vtol_toggle":
                return Move(Vtol, Deployed(now, Vtol) ? "RETRACT" : "DEPLOY", "VTOL");
            case "spaceship_power/v_power_toggle":
            {
                var on = !Bool(now, "vehicle.state.power.powerplants");
                mock.Hold(PowerSystems.ToDictionary(s => "vehicle.state.power." + s, _ => (object)on));
                return on ? "ship powered on" : "ship powered off";
            }
            case "spaceship_defensive/v_weapon_countermeasure_decoy_launch":
                return Launch(now, "DECOY");
            case "spaceship_defensive/v_weapon_countermeasure_noise_launch":
                return Launch(now, "NOISE");
            case "spaceship_general/v_toggle_all_doors":
                return Put(DoorsOpen, Is(now, DoorsOpen, "OPENED") ? "CLOSED" : "OPENED", "doors");
            case "spaceship_general/v_open_all_doors":
                return Put(DoorsOpen, "OPENED", "doors");
            case "spaceship_general/v_close_all_doors":
                return Put(DoorsOpen, "CLOSED", "doors");
            case "spaceship_general/v_toggle_all_doorlocks":
                return Put(DoorsLock, Is(now, DoorsLock, "LOCKED") ? "UNLOCKED" : "LOCKED", "doors");
            case "spaceship_general/v_lock_all_doors":
                return Put(DoorsLock, "LOCKED", "doors");
            case "spaceship_general/v_unlock_all_doors":
                return Put(DoorsLock, "UNLOCKED", "doors");
        }

        if (!Switches.TryGetValue(action, out var path))
            return "pressed; the bench does not model this action";
        var value = !Bool(now, path);
        mock.Hold(new Dictionary<string, object> { [path] = value });
        return $"{path} → {(value ? "true" : "false")}";
    }

    private static bool Bool(IReadOnlyDictionary<string, object> now, string path) => now.TryGetValue(path, out var v) && v is true;

    private static bool Is(IReadOnlyDictionary<string, object> now, string path, string value) => now.TryGetValue(path, out var v) && v as string == value;

    private string Put(string path, string value, string what)
    {
        mock.Hold(new Dictionary<string, object> { [path] = value });
        return $"{what} {value.ToLowerInvariant()}";
    }

    /// <summary>Down or on its way down: a second press while it moves sends it back, as in the game.</summary>
    private static bool Deployed(IReadOnlyDictionary<string, object> now, string path) =>
        now.TryGetValue(path, out var v) && v is "DEPLOYED" or "DEPLOYING";

    private string Move(string path, string way, string what)
    {
        var moving = way + "ING";
        var settled = way + "ED";
        int mine;
        lock (_gate) mine = _moves[path] = _moves.GetValueOrDefault(path) + 1;
        mock.Hold(new Dictionary<string, object> { [path] = moving });
        _ = Task.Delay(Travel).ContinueWith(_ =>
        {
            // A later press of the same switch owns it now.
            lock (_gate)
                if (_moves[path] != mine) return;
            mock.Hold(new Dictionary<string, object> { [path] = settled });
        }, TaskScheduler.Default);
        return $"{what} {moving.ToLowerInvariant()}, {settled.ToLowerInvariant()} in {Travel.TotalSeconds:0} s";
    }

    private string Launch(IReadOnlyDictionary<string, object> now, string type)
    {
        for (var i = 0; i < 8; i++)
        {
            if (!now.TryGetValue($"weapons.countermeasures[{i}].type", out var t) || t as string != type) continue;
            var path = $"weapons.countermeasures[{i}].amount";
            var left = now.TryGetValue(path, out var a) ? Convert.ToInt32(a, System.Globalization.CultureInfo.InvariantCulture) : 0;
            if (left <= 0) return $"no {type.ToLowerInvariant()} left";
            mock.Hold(new Dictionary<string, object> { [path] = left - 1 });
            return $"{type.ToLowerInvariant()} launched, {left - 1} left";
        }
        return $"this ship carries no {type.ToLowerInvariant()}";
    }
}
