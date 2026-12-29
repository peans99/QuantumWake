using System.Text.Json;
using Quantumwake.Core.Controls;
using Quantumwake.Core.Logging;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>
/// Every game action Quantum Wake presses, in one list for the Controls page's
/// Keyboard &amp; mouse tab (1.2.89): what voice, the MFD pages and the
/// Stream Deck each need a key for, the key each will press, and a free one
/// for each that has none.
/// </summary>
/// <remarks>
/// <para>
/// Before this, each of the three found its missing keys on its own page:
/// voice in its settings, the MFD in its setup, the deck by marking a key it
/// could not send. Found apart, two of them could offer the same free chord,
/// and a pilot fixing one never saw the others. Here they are found in one
/// pass over all of them.
/// </para>
/// <para>
/// The key is resolved by <see cref="VoiceBinding.Plan"/>, the same rule the
/// presses themselves follow, so the page cannot say one key and press
/// another. Nothing is written here: changes go through
/// <c>/api/controls/bindings</c>, which keeps a backup and writes an import
/// file instead while the game runs.
/// </para>
/// </remarks>
public static class AppKeys
{
    /// <summary>
    /// The game actions the MFD's FLIGHT, POWER, SHIELDS, WEAPONS and QUANTUM pages press. The pages are
    /// defined in <c>web/mfd-core.js</c>, which the dashboard does not load;
    /// a test holds this list to that file.
    /// </summary>
    public static readonly IReadOnlyList<(string Id, string Page)> MfdActions =
    [
        ("spaceship_movement/v_toggle_landing_system", "FLIGHT"),
        ("spaceship_movement/v_vtol_toggle", "FLIGHT"),
        ("lights_controller/v_lights", "FLIGHT"),
        ("spaceship_movement/v_ifcs_vector_decoupling_toggle", "FLIGHT"),
        ("spaceship_movement/v_ifcs_toggle_gforce_safety", "FLIGHT"),
        ("spaceship_movement/v_ifcs_toggle_esp", "FLIGHT"),
        ("spaceship_movement/v_ifcs_speed_limiter_toggle", "FLIGHT"),
        ("spaceship_movement/v_ifcs_proximity_assist_toggle", "FLIGHT"),
        ("seat_general/v_light_amplification_toggle", "FLIGHT"),
        ("spaceship_power/v_power_toggle_thrusters", "POWER"),
        ("spaceship_power/v_power_toggle_shields", "POWER"),
        ("spaceship_power/v_power_toggle_weapons", "POWER"),
        ("spaceship_general/v_flightready", "POWER"),
        ("spaceship_defensive/v_weapon_countermeasure_decoy_launch", "POWER"),
        ("spaceship_defensive/v_weapon_countermeasure_noise_launch", "POWER"),
        ("spaceship_weapons/v_weapon_gimbals_state_toggle", "POWER"),
        ("spaceship_weapons/v_weapon_preset_next", "WEAPONS"),
        ("spaceship_weapons/v_weapon_preset_prev", "WEAPONS"),
        ("spaceship_weapons/v_weapon_staggered_fire_toggle", "WEAPONS"),
        ("spaceship_general/v_toggle_all_doors", "POWER"),
        ("spaceship_general/v_toggle_all_doorlocks", "POWER"),
        ("spaceship_defensive/v_shield_raise_level_forward", "SHIELDS"),
        ("spaceship_defensive/v_shield_raise_level_back", "SHIELDS"),
        ("spaceship_defensive/v_shield_raise_level_left", "SHIELDS"),
        ("spaceship_defensive/v_shield_raise_level_right", "SHIELDS"),
        ("spaceship_defensive/v_shield_raise_level_up", "SHIELDS"),
        ("spaceship_defensive/v_shield_raise_level_down", "SHIELDS"),
        ("spaceship_defensive/v_shield_reset_level", "SHIELDS"),
        ("spaceship_quantum/v_toggle_qdrive_engagement", "QUANTUM"),
    ];

    /// <summary>One thing in the app that presses an action: <c>voice</c>, <c>mfd</c> or <c>deck</c>, and how the page names it.</summary>
    public sealed record Use(string Kind, string Text);

    private sealed record DeckPreset(string Id, string Action, string Label);

    private static readonly Lazy<Dictionary<string, DeckPreset>> Presets = new(() =>
    {
        using var stream = typeof(AppKeys).Assembly.GetManifestResourceStream("streamdeck.presets")!;
        var list = JsonSerializer.Deserialize<List<DeckPreset>>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true }) ?? [];
        return list.GroupBy(p => p.Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
    });

    /// <summary>
    /// The Stream Deck's actions, from the choice the deck page keeps as
    /// "Last used" - the one it comes back to - with presets resolved to the
    /// action they press. Empty when the deck page has never been opened.
    /// </summary>
    public static IEnumerable<(string Id, string Label)> DeckActions(SetupStore setups)
    {
        var last = setups.Of(SetupStore.Deck).FirstOrDefault(s => s.Name == "Last used");
        if (last is null || last.Data.ValueKind != JsonValueKind.Object
            || !last.Data.TryGetProperty("actions", out var actions) || actions.ValueKind != JsonValueKind.Array)
            yield break;
        foreach (var item in actions.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.String || item.GetString() is not { Length: > 0 } id) continue;
            if (id.StartsWith("preset/", StringComparison.Ordinal))
            {
                if (Presets.Value.TryGetValue(id["preset/".Length..], out var preset))
                    yield return (preset.Action, preset.Label.Replace('\n', ' ').Replace("  ", " "));
            }
            else yield return (id, "");
        }
    }

    /// <summary>The actions and who uses each, in the order voice, MFD, deck; one entry per action.</summary>
    public static List<(string ActionMap, string Action, List<Use> Uses)> Needed(VoiceCommandSettings voice, IEnumerable<(string Id, string Label)> deck)
    {
        var rows = new List<(string ActionMap, string Action, List<Use> Uses)>();
        var index = new Dictionary<string, int>(StringComparer.Ordinal);
        void Add(string actionMap, string action, Use use)
        {
            var id = $"{actionMap}/{action}";
            if (!index.TryGetValue(id, out var at))
            {
                index[id] = at = rows.Count;
                rows.Add((actionMap, action, []));
            }
            if (!rows[at].Uses.Contains(use)) rows[at].Uses.Add(use);
        }
        static (string, string)? Split(string id) =>
            id.IndexOf('/') is var slash and > 0 && slash < id.Length - 1 ? (id[..slash], id[(slash + 1)..]) : null;

        foreach (var c in VoiceCommands.All.Where(c => !voice.IsOff(c.Id)))
        {
            Add(c.ActionMap, c.Action, new Use("voice", $"“{c.Phrase}”"));
            // Gear and shields fall back on the toggle when their own action
            // has no key, so the toggle is needed too.
            if (VoiceStateGuards.ById.TryGetValue(c.Id, out var guard))
                Add(guard.ToggleMap, guard.Toggle, new Use("voice", $"“{c.Phrase}”, as a fallback"));
        }
        foreach (var (id, page) in MfdActions)
            if (Split(id) is var (map, action)) Add(map, action, new Use("mfd", $"{page} page"));
        foreach (var (id, label) in deck)
            if (Split(id) is var (map, action)) Add(map, action, new Use("deck", label.Length > 0 ? label : "a key"));
        return rows;
    }

    /// <summary>An input as the keybinding screen writes it: "RCtrl + Numpad 1", "Mouse 4".</summary>
    public static string Shown(string raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return "";
        var input = ControlInput.Parse(raw.Trim());
        if (input.Kind == InputKind.None) return "";
        return string.Join(" + ", input.Modifiers.Select(m => m.Name.Length > 0 ? m.Name : m.Raw).Append(input.Name)
            .Where(k => k.Length > 0).Select(GameKeys.Label));
    }

    private static string DeviceOf(ControlInput input) =>
        input.Device.Length > 0 ? input.Device : input.Modifiers.FirstOrDefault()?.Device ?? "";

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/controls/app-keys", (LogLibrary lib, VoiceCommandService voice, VoiceCommandStore voiceStore, SetupStore setups) =>
        {
            var catalogue = lib.GameCommodities.Controls.Catalogue;
            var profile = voice.CurrentProfile();
            var needed = Needed(voiceStore.Current, DeckActions(setups));

            var commands = needed.Select(n =>
            {
                var action = catalogue.Find(n.ActionMap, n.Action);
                var label = action?.Label ?? n.Action;
                return (Need: n, Action: action, Command: new VoiceCommand($"game:{n.ActionMap}/{n.Action}", label, [], n.ActionMap, n.Action, label));
            }).ToList();
            // One pass, so no two actions are offered the same chord.
            var spares = voice.SpareKeysFor(commands.Where(c => c.Action is not null).Select(c => c.Command))
                .ToDictionary(k => k.Command.Id, k => k);

            object Device(IReadOnlyList<ControlBinding> mine, string device, string fallback)
            {
                var on = mine.Where(b => DeviceOf(b.Input) == device).ToList();
                var bound = on.FirstOrDefault(b => b.Input.Kind != InputKind.None);
                return new
                {
                    mine = bound?.Input.Raw,
                    shown = bound is not null ? Shown(bound.Input.Raw) : on.Count > 0 ? "" : Shown(fallback),
                    cleared = bound is null && on.Count > 0,
                    defaultShown = Shown(fallback),
                };
            }

            var rows = commands.Select(c =>
            {
                var plan = voice.PlanFor(c.Command);
                var mine = (profile?.Bindings ?? []).Where(b => b.Action == c.Need.Action && b.ActionMap == c.Need.ActionMap).ToList();
                var spare = spares.TryGetValue(c.Command.Id, out var k) ? k : null;
                return new
                {
                    id = $"{c.Need.ActionMap}/{c.Need.Action}",
                    actionMap = c.Need.ActionMap,
                    action = c.Need.Action,
                    label = c.Command.Phrase,
                    map = catalogue.ActionMaps.FirstOrDefault(m => m.Name == c.Need.ActionMap)?.Label ?? c.Need.ActionMap,
                    missing = c.Action is null,
                    uses = c.Need.Uses,
                    key = plan.Shown,
                    canPress = plan.CanPress,
                    // The plan is worded for voice; this tab speaks for the
                    // MFD and the deck as well (1.2.91).
                    why = plan.Why?.Replace("voice can only press", "the app can only press", StringComparison.Ordinal),
                    needsKey = plan.NeedsKey,
                    fromProfile = plan.FromProfile,
                    viaMouse = plan.CanPress && plan.Keys.Any(GameKeys.IsMouse),
                    keyboard = Device(mine, "kb", c.Action?.Keyboard ?? ""),
                    mouse = Device(mine, "mo", c.Action?.Mouse ?? ""),
                    spare = spare is null ? null : new { input = spare.Input, shown = spare.Shown },
                };
            }).ToList();

            return Results.Ok(new
            {
                ready = !catalogue.IsEmpty,
                profileFound = profile is not null,
                gameRunning = GameProcess.IsRunning(),
                deckChosen = setups.Of(SetupStore.Deck).Any(s => s.Name == "Last used"),
                rows,
            });
        });
    }
}
