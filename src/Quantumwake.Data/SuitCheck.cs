using Quantumwake.Core.GameData;
using Quantumwake.Core.State;
using Quantumwake.Core.Telemetry;

namespace Quantumwake.Data;

/// <summary>The temperature range the worn armour keeps you comfortable in.</summary>
/// <param name="Name">The set's family, from its core or undersuit; "No suit" when neither is worn.</param>
/// <param name="Mixed">Pieces from more than one family, whose range is a guess (see <see cref="SuitCheck"/>).</param>
/// <param name="Pieces">The worn pieces it was judged from, by name.</param>
public sealed record SuitRange(string Name, double Min, double Max, bool Mixed, IReadOnlyList<string> Pieces);

/// <summary>What the game says about the air around you, and whether the suit copes.</summary>
/// <param name="Outside">The outside temperature, °C, from telemetry.</param>
/// <param name="Verdict">"ok", "cold" or "hot"; null when no suit range or no temperature is known.</param>
/// <param name="By">How far outside the range, °C, when the verdict is cold or hot.</param>
public sealed record EnvironmentNow(
    double? Outside, bool? Breathable, double? Radiation, double? Body,
    SuitRange? Suit, string? Verdict, double? By);

/// <summary>
/// The worn suit against the air the game reports (1.2.78).
/// </summary>
/// <remarks>
/// <para>
/// The suit is what the log's attachment lines say is in the five armour
/// ports now, the most recent sighting per port, as the session's loadout
/// keeps it. Each piece's range is the install's <c>TemperatureResistance</c>
/// (docs/armoury.md, Climate). As on the Climate tab, a set is judged by the
/// narrowest of its worn pieces. How the game combines pieces of different
/// sets is not in the files, so a mixed outfit is judged the same way and
/// marked as a guess rather than left out: a pilot about to step out wants
/// a number, said with how sure it is.
/// </para>
/// <para>
/// A suit counts only with a core or an undersuit, as on the Climate tab.
/// Without one the body is unprotected, and the install's own figure for that
/// (4 to 35 °C) is the range.
/// </para>
/// <para>
/// The outside temperature is the game's, from telemetry, where it is
/// measured rather than a body's baseline: 21-22 °C was read inside a station
/// on 2026-11-29. The body temperature beside it is the game's verdict on
/// whether the suit is keeping up, so the page shows both.
/// </para>
/// </remarks>
public static class SuitCheck
{
    /// <summary>At or below this the outside temperature is the game's placeholder, not air (absolute zero is -273.15 °C).</summary>
    public const double NoReading = -273.0;

    public static readonly string[] Ports = ["Armor_Helmet", "Armor_Torso", "Armor_Arms", "Armor_Legs", "Armor_Undersuit"];

    public static SuitRange? Worn(IReadOnlyList<LoadoutItem> loadout, IReadOnlyList<ArmourPiece> armour, GameClimateData climate)
    {
        if (armour.Count == 0)
            return null;
        var byClass = armour
            .GroupBy(a => a.Class, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var worn = loadout
            .Where(l => Ports.Contains(l.Port, StringComparer.OrdinalIgnoreCase))
            .GroupBy(l => l.Port, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.MaxBy(l => l.LastSeen)!)
            .Select(l => byClass.GetValueOrDefault(l.ItemClass))
            .OfType<ArmourPiece>()
            .Where(p => !p.Slot.Equals("Backpack", StringComparison.OrdinalIgnoreCase))
            .ToList();

        var body = worn.FirstOrDefault(p => p.Slot is "Core") ?? worn.FirstOrDefault(p => p.Slot is "Undersuit");
        if (body is null)
            return new SuitRange("No suit", climate.BodyMin, climate.BodyMax, false, [.. worn.Select(p => p.Name)]);

        var min = worn.Max(p => p.TemperatureMin);
        var max = worn.Min(p => p.TemperatureMax);
        var families = worn.Select(p => p.Family).Distinct(StringComparer.OrdinalIgnoreCase).Count();
        return new SuitRange(body.Family, min, max, families > 1, [.. worn.Select(p => p.Name)]);
    }

    public static EnvironmentNow? Now(TelemetryFrame? frame, SuitRange? suit)
    {
        if (frame is null || !frame.Sections.Contains("actor"))
            return null;
        // proto3 leaves a 0 out: inside the environment message a missing
        // temperature is 0 °C, but without the message nothing is known.
        var hasEnvironment = frame.Sections.Contains("actor.environment");
        double? outside = hasEnvironment ? frame.Float("actor.environment.external_temperature") ?? 0f : null;
        // Absolute zero is the game's "no reading": on 2026-11-29, a second
        // after spawning, the stream sent -273.15 °C for 185 frames (about
        // 12 s) with no breathable flag, then 21 °C. Read as air, it said
        // "outside suit range" on every load.
        if (outside <= NoReading)
            outside = null;
        bool? breathable = hasEnvironment ? frame.Bool("actor.environment.breathable_atmosphere") : null;
        double? radiation = hasEnvironment ? frame.Float("actor.environment.ambient_radiation_rate") ?? 0f : null;
        double? bodyTemperature = frame.Float("actor.vitals.body_temperature.current");

        string? verdict = null;
        double? by = null;
        if (outside is { } t && suit is not null)
        {
            if (t < suit.Min) { verdict = "cold"; by = Math.Round(suit.Min - t, 1); }
            else if (t > suit.Max) { verdict = "hot"; by = Math.Round(t - suit.Max, 1); }
            else verdict = "ok";
        }
        return new EnvironmentNow(Round(outside), breathable, Round(radiation), Round(bodyTemperature), suit, verdict, by);
    }

    private static double? Round(double? value) => value is { } v ? Math.Round(v, 1) : null;
}
