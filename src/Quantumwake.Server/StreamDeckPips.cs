using System.Globalization;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>
/// Power pips on the deck (1.3.56): the counts read off the game's own POWER
/// MANAGEMENT screen through the pilot's mark, the same reading the MFD's
/// POWER page shows. The game's telemetry sends no pip counts, on LIVE or in
/// 5.0, so this is the one place the deck shows something it did not get from
/// the stream: Nicolas asked for it, as for the MFD (1.3.53).
/// </summary>
/// <remarks>
/// Nothing here looks at the screen. The one reader is
/// <see cref="LiveScreenService"/>, which reads at most every 0.9 s while the
/// game is in front; the deck only shows its last answer, so turning keys on
/// adds no second capture loop. A reading carries its own age, so these keys
/// go stale and offline on the screen's clock, not on telemetry's, and work
/// with telemetry off.
/// </remarks>
public static class StreamDeckPips
{
    public static readonly TimeSpan StaleAfter = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan ForgetAfter = TimeSpan.FromMinutes(1);

    private const string Pip = "spaceship_power/v_engineering_assignment_";

    private sealed record System(string Id, string Column, string Title, string Face, string Stem, string Icon, string Color);

    // The power screen names columns by place (PowerPips); the key binds its
    // own increase, so a pip key is also the key that adds one. Colours are
    // the Power folder's pip columns (appearance.json, held by a test), so a
    // pip key matches the + and − keys of its system.
    private static readonly System[] Systems =
    [
        new("pips-weapons", "WPN", "Weapon pips", "WPN PIPS", "weapons", "combat", "#ffa08b"),
        new("pips-thrusters", "THR", "Thruster pips", "THR PIPS", "engine", "engine", "#f4cd65"),
        new("pips-shields", "SHD", "Shield pips", "SHD PIPS", "shields", "shield", "#7fe3d8"),
    ];

    public static IEnumerable<LiveItem> Items =>
    [
        .. Systems.Select(s => new LiveItem(s.Id, s.Title, "pips", "pips", Pip + s.Stem + "_increase", s.Icon,
            $"Pips lit on {s.Title[..s.Title.IndexOf(' ')].ToLowerInvariant()}s out of the column's room, read off the ship's power screen; pressing it adds one. Needs the screen marked in Log → Read from the game.")),
        new LiveItem("power", "Power", "status", "columns", null, "power",
            "Every column of the ship's power screen, side by side as the game draws them, with OUTPUT. Needs the screen marked in Log → Read from the game."),
    ];

    /// <summary>live under five seconds, stale to a minute, then offline - from the screen reading's own age.</summary>
    public static string Status(LivePower power, DateTimeOffset now) =>
        power.Reading is null || power.ReadAt is not { } at ? "offline"
        : now - at <= StaleAfter ? "live"
        : now - at <= ForgetAfter ? "stale" : "offline";

    /// <summary>The pip keys' faces. Always present, each with its own status: an offline one says why.</summary>
    public static Dictionary<string, LiveFace> Faces(LivePower power, DateTimeOffset now)
    {
        var faces = new Dictionary<string, LiveFace>(StringComparer.Ordinal);
        var status = Status(power, now);
        if (status == "offline")
        {
            // The one thing an offline pip key can usefully say is what to do.
            var why = !power.Marked ? "MARK SCREEN" : "NOT READ";
            foreach (var s in Systems) faces[s.Id] = new LiveFace(s.Face, Sub: why, Color: s.Color, Status: status);
            faces["power"] = new LiveFace("POWER", Sub: why, Status: status);
            return faces;
        }

        var reading = power.Reading!;
        foreach (var s in Systems)
        {
            var column = reading.Columns.FirstOrDefault(c => c.Name == s.Column);
            faces[s.Id] = column is null
                ? new LiveFace(s.Face, Color: s.Color, Status: status)
                : new LiveFace(s.Face, Figure(column), Ratio: column.Total is > 0 and var t ? Math.Clamp(column.Lit / (double)t, 0, 1) : null,
                    Number: column.Lit, Of: column.Total, Color: s.Color, Status: status);
        }
        var output = reading.Output is { } o ? reading.OutputOf is { } of ? $"{o}/{of}" : Count(o) : null;
        faces["power"] = new LiveFace(output is null ? "POWER" : "POWER " + output, output,
            Bars: [.. reading.Columns.Take(4).Select(c => new LiveBar(c.Name, c.Total is > 0 and var t ? Math.Clamp(c.Lit / (double)t, 0, 1) : null, null,
                Systems.FirstOrDefault(s => s.Column == c.Name)?.Color))],
            Status: status);
        return faces;
    }

    /// <summary>
    /// The count on the pip keys already on the deck - increase, decrease and
    /// max of each system - while the reading is live. A value already there
    /// wins: telemetry's OFF on a system with no power says more than a count.
    /// </summary>
    public static void AddValues(Dictionary<string, StreamDeckState.KeyValue> values, LivePower power, DateTimeOffset now)
    {
        if (Status(power, now) != "live") return;
        foreach (var s in Systems)
            if (power.Reading!.Columns.FirstOrDefault(c => c.Name == s.Column) is { } column)
                foreach (var verb in (string[])["increase", "decrease", "max"])
                    values.TryAdd(Pip + s.Stem + "_" + verb, new StreamDeckState.KeyValue(Figure(column), false));
    }

    /// <summary>A made-up reading for the deck page's preview, read through the same faces.</summary>
    public static Dictionary<string, LiveFace> Samples(DateTimeOffset now) => Faces(new LivePower(Marked: true,
        Reading: new PowerReading([new("WPN", 3, 6), new("THR", 4, 5), new("SHD", 2, 6), new("OTHER", 1, 2)], 7, 9), ReadAt: now), now);

    private static string Figure(PowerColumn column) =>
        column.Total is { } total ? $"{column.Lit}/{total}" : Count(column.Lit);

    private static string Count(int n) => n.ToString(CultureInfo.InvariantCulture);
}
