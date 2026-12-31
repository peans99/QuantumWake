using Quantumwake.Core.Controls;
using Quantumwake.Core.Telemetry;

namespace Quantumwake.Server;

/// <summary>
/// Which deck keys the game's telemetry can light, and how they stand now
/// (1.2.73).
/// </summary>
/// <remarks>
/// <para>
/// A key is lit "on" when the thing it switches is on, "off" when it is off,
/// and "moving" while gear or VTOL is on its way. A key whose state is not in
/// the frame (no ship, telemetry off, a value not sent) gets no entry, and the
/// plugin draws it exactly as before: no light is better than a wrong one.
/// </para>
/// <para>
/// What has been seen in a real stream (docs/telemetry.md): the gear and the
/// VTOL moving on a Hull B take-off, and every other value here sitting still
/// at "on". The meanings below are the stream's own field names, so a light
/// that turns out the wrong way round shows a wrong colour, never a wrong
/// press - the key presses its key exactly as it did without a light.
/// </para>
/// <para>
/// proto3 leaves a false out, so a value missing from a message that did
/// arrive is "off"; a value missing because its message is missing is unknown.
/// That is why each entry of <see cref="ActionStates"/> names the section that has to be there.
/// </para>
/// </remarks>
public static class StreamDeckState
{
    private const string Power = "vehicle.state.power";

    /// <summary>
    /// The shared table by action id, under the id a key may still carry from
    /// before the game moved its action as well: decks built then are still on desks.
    /// </summary>
    private static readonly IReadOnlyDictionary<string, ActionState> Lights = ActionStates.All.Where(a => a.Lamp)
        .SelectMany(a => (CommandCatalogue.Find(a.Action)?.OldIds ?? []).Prepend(a.Action).Select(id => (id, a)))
        .ToDictionary(p => p.id, p => p.a, StringComparer.Ordinal);

    /// <summary>A figure a key shows (1.2.82), and whether it is low.</summary>
    public sealed record KeyValue(string Text, bool Warn);

    /// <summary>
    /// Figures for keys whose action has one in the stream: how many decoys
    /// and noise are left on their launch keys, and the boost reserve on the
    /// boost key. Only from a message that arrived: a count missing from the
    /// countermeasure list it belongs to is a 0 the game left out, but no
    /// weapons message says nothing.
    /// </summary>
    public static Dictionary<string, KeyValue> Values(TelemetryFrame? frame)
    {
        var values = new Dictionary<string, KeyValue>(StringComparer.Ordinal);
        if (frame is null) return values;
        for (var i = 0; frame.Sections.Contains($"weapons.countermeasures[{i}]"); i++)
        {
            var count = frame.Long($"weapons.countermeasures[{i}].amount") ?? 0;
            var action = frame.Text($"weapons.countermeasures[{i}].type") switch
            {
                "DECOY" => "spaceship_defensive/v_weapon_countermeasure_decoy_launch",
                "NOISE" => "spaceship_defensive/v_weapon_countermeasure_noise_launch",
                _ => null,
            };
            if (action is not null)
                values[action] = new KeyValue(count.ToString(System.Globalization.CultureInfo.InvariantCulture), count <= Quantumwake.Data.ReadingLevels.CountermeasuresLow);
        }
        if (frame.Sections.Contains("vehicle.state.flight.instruments.boost"))
        {
            var reserve = frame.Float("vehicle.state.flight.instruments.boost.reserves") ?? 0f;
            values["vehicle_driver/v_boost"] = new KeyValue($"{Math.Round(reserve * 100)}%", reserve < Quantumwake.Data.ReadingLevels.BoostLow);
        }
        // A pip or a shield face put into a system that has no power does
        // nothing the pilot can see, so those keys say OFF (1.2.115). The game
        // sends no pip counts and no face strengths, on LIVE or in the 5.0 PTU
        // table, so OFF is the one thing these keys can honestly carry.
        if (frame.Sections.Contains(Power))
            foreach (var (system, actions) in Unpowered)
                if (!frame.Bool($"{Power}.{system}"))
                    foreach (var action in actions)
                        values[action] = new KeyValue("OFF", true);
        return values;
    }

    private const string Pip = "spaceship_power/v_engineering_assignment_";
    private const string Face = "spaceship_defensive/v_shield_";

    /// <summary>Power-state field to the keys that only act while it is on.</summary>
    private static readonly (string System, string[] Actions)[] Unpowered =
    [
        ("weapons", [Pip + "weapons_increase", Pip + "weapons_decrease", Pip + "weapons_max"]),
        ("engines", [Pip + "engine_increase", Pip + "engine_decrease", Pip + "engine_max"]),
        ("shield_generators", [Pip + "shields_increase", Pip + "shields_decrease", Pip + "shields_max",
            Face + "raise_level_forward", Face + "raise_level_back", Face + "raise_level_left",
            Face + "raise_level_right", Face + "raise_level_up", Face + "raise_level_down", Face + "reset_level"]),
    ];

    /// <summary>The actions a key can be lit for or show a figure on.</summary>
    public static IEnumerable<string> Actions => Lights.Keys;

    public static bool CanLight(string action) => Lights.ContainsKey(action) || ValueActions.Contains(action)
        || Unpowered.Any(u => u.Actions.Contains(action));

    private static readonly HashSet<string> ValueActions =
    [
        "spaceship_defensive/v_weapon_countermeasure_decoy_launch",
        "spaceship_defensive/v_weapon_countermeasure_noise_launch",
        "vehicle_driver/v_boost",
    ];

    /// <summary>Action id to "on", "off" or "moving", for the keys the frame can speak for.</summary>
    public static Dictionary<string, string> Read(TelemetryFrame? frame)
    {
        var lit = new Dictionary<string, string>(StringComparer.Ordinal);
        if (frame is null)
            return lit;
        foreach (var (action, light) in Lights)
            if (light.Read(frame) is { } state)
                lit[action] = state;
        return lit;
    }
}
