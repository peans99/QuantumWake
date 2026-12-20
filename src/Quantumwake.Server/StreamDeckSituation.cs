using Quantumwake.Core.Telemetry;

namespace Quantumwake.Server;

/// <summary>
/// Keys that follow the pilot (1.3.71): a row on the deck's first page whose
/// keys change with what the pilot is doing - flying, fighting, mining,
/// salvaging, scanning, driving or on foot.
/// </summary>
/// <remarks>
/// <para>
/// StarDeck switches whole pages, but only to profiles shipped inside its own
/// plugin: the Stream Deck SDK lets a plugin switch to nothing else
/// (<c>switchToProfile</c>, "cannot access user-defined profiles"). Ours is
/// generated per pilot, so to the Stream Deck it is a user profile. A row of
/// keys that redraw instead works with the profile as it is built, and needs
/// no reinstall when the pilot changes what each situation shows.
/// </para>
/// <para>
/// Telemetry only ever changes what a key shows and what its next press
/// will be. The press is the pilot's (Developer Terms, section 4), as with
/// every other live key.
/// </para>
/// </remarks>
public static class StreamDeckSituation
{
    /// <summary>
    /// A situation, and where its keys come from until the pilot chooses: the
    /// preset folders for that job, in their own order, then any commands
    /// named outright. On foot has no preset folder, so it names the game's
    /// own player actions.
    /// </summary>
    public sealed record Situation(string Id, string Title, string Tag, string[] Folders, string[] Commands);

    /// <summary>
    /// Where the pilot is when nothing says otherwise: no telemetry, the game
    /// not running, or a seat the stream does not describe. The keys are
    /// never blank for want of a reading.
    /// </summary>
    public const string Fallback = "flight";

    public static readonly Situation[] All =
    [
        new("flight", "Flying", "FLY", ["Flight"], ["preset/Doors/toggle"]),
        new("combat", "Guns, missiles or turret", "WPN", ["Combat"], []),
        new("mining", "Mining", "MINE", ["Mining"], []),
        new("salvage", "Salvage", "SALV", ["Salvage"], []),
        new("scan", "Scanning", "SCAN", ["Scan"], []),
        new("ground", "Driving", "DRIVE", ["Ground Vehicle"], []),
        new("foot", "On foot", "FOOT", [],
        [
            "player/mobiglas", "player/v_starmap", "player/toggle_flashlight", "player/toggleEquipHelmet", "player/visor_wipe",
            "player/thirdperson", "player/select_primary_pit", "player/select_secondary_pit", "player/select_sidearm_pit",
            "player/select_gadget_pit", "player/holster", "player/weapon_change_firemode", "player/downedRevivalRequest",
        ]),
    ];

    /// <summary>A situation's keys before the pilot chooses, usable or not, for the page to show.</summary>
    public static string[] Defaults(Situation situation, IReadOnlyList<DeckCommand> commands) =>
        commands.Where(c => c.Preset && c.Live is null && situation.Folders.Contains(c.Group)).Select(c => c.Id)
            .Concat(situation.Commands.Where(id => commands.Any(c => c.Id == id))).Distinct().ToArray();

    public static bool Known(string id) => All.Any(s => s.Id == id);

    /// <summary>
    /// The situation the frame describes, or null when it describes none.
    /// Read in order: on foot before anything about a ship, since the stream
    /// can keep the last ship's state after the pilot has left the seat; then
    /// the operator mode, which is the seat's job; then the vehicle's kind.
    /// </summary>
    public static string? Of(TelemetryFrame? frame)
    {
        if (frame is null) return null;
        var locomotion = frame.Text("actor.state.locomotion");
        if (locomotion is "ON_FOOT" or "EVA") return "foot";
        switch (frame.Text("actor.state.operator_mode"))
        {
            case "MINING": return "mining";
            case "SALVAGE": return "salvage";
            case "SCANNING": return "scan";
            case "COMBAT" or "MISSILE" or "TURRET": return "combat";
        }
        if (frame.Text("actor.state.crew_role") == "GUNNER") return "combat";
        if (frame.Text("vehicle.state.type") is "GROUND" or "GRAVLEV" or "BOAT") return "ground";
        return locomotion == "SEATED" || frame.Text("vehicle.state.type") == "SPACESHIP" ? "flight" : null;
    }

    /// <summary>
    /// The Follow Me keys a profile is built with: per situation, the command
    /// in each slot, null for a slot left empty. Unknown situations are
    /// dropped and one the pilot did not send gets its defaults. In a pilot's
    /// own choice, an id that is not a usable command leaves its slot empty
    /// rather than shifting the rest along: a key that moved would press the
    /// wrong thing from habit.
    /// </summary>
    public static Dictionary<string, DeckCommand?[]> Row(IReadOnlyDictionary<string, string?[]>? chosen, IReadOnlyList<DeckCommand> commands, int slots)
    {
        var usable = commands.Where(c => c.Problem is null && c.Live is null)
            .GroupBy(c => c.Id).ToDictionary(g => g.Key, g => g.First(), StringComparer.Ordinal);
        var row = new Dictionary<string, DeckCommand?[]>(StringComparer.Ordinal);
        foreach (var situation in All)
        {
            // Defaults close up over a key with no binding; a pilot's own
            // choice keeps its places.
            var ids = chosen is not null && chosen.TryGetValue(situation.Id, out var mine) ? mine
                : Defaults(situation, commands).Where(usable.ContainsKey).ToArray();
            row[situation.Id] = Enumerable.Range(0, slots)
                .Select(i => i < ids.Length && ids[i] is { } id && usable.TryGetValue(id, out var c) ? c : null).ToArray();
        }
        return row;
    }
}
