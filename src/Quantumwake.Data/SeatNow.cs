using Quantumwake.Core.Telemetry;

namespace Quantumwake.Data;

/// <summary>A warning light that is lit: "MISL", "major", flashing or steady.</summary>
public sealed record SeatLamp(string Name, string Level, bool Flashing);

/// <summary>
/// Something in the seat worth the pilot's eye now, said short enough for the
/// overlay strip: "Hydrogen 42%", "HIT", "Hydration 22%".
/// </summary>
/// <param name="Tone">"warn" or "danger".</param>
public sealed record SeatAttention(string Kind, string Text, string Tone);

/// <summary>
/// The ship and the body the pilot is in, from the game's telemetry (1.2.95),
/// for the Now page's "In the seat" reading and the overlay strip.
/// </summary>
/// <remarks>
/// <para>
/// Only what arrived. proto3 leaves a value out at its default, so a value is
/// read as zero only inside a part the frame did send (a speed is 0 when the
/// instruments came and the speed did not), and a part that did not come is
/// null, not a zero.
/// </para>
/// <para>
/// The body's gauges are fractions of their max. Nutrition and hydration are
/// the game's <c>hunger</c> and <c>thirst</c>, which count down from 100 as
/// the pilot gets hungry or thirsty, so they are named for what 100% means.
/// On 2026-11-29 (130 minutes recorded) each sat at 100 for about an hour after
/// eating or drinking, then fell: hydration 0.7 a minute, nutrition 0.5.
/// </para>
/// <para>
/// <see cref="Attention"/> is what the strip shows, and is kept short on
/// purpose. Of the warning lights it takes HIT and MISL at any level and the
/// others at MAJOR, but never PROX or THR: on the evening of 2026-11-29 PROX
/// went MAJOR 114 times around pads and stations and THR stayed MAJOR for
/// half a minute of ordinary flight, and a strip that is always amber is a
/// strip nobody reads. The Now page lists every lit light.
/// </para>
/// </remarks>
public sealed record SeatNow
{
    /// <summary>"ship" when the frame has a vehicle, else "on-foot", "eva" or "seated".</summary>
    public required string Where { get; init; }

    public double? Speed { get; init; }
    public double? Hydrogen { get; init; }
    public double? Boost { get; init; }
    public string? Gear { get; init; }
    public bool? Landed { get; init; }
    public bool? Coupled { get; init; }
    public IReadOnlyList<SeatLamp> Warnings { get; init; } = [];
    public int? Guns { get; init; }
    public int? GunsReady { get; init; }
    public long? Decoys { get; init; }
    public long? Noise { get; init; }

    public double? Health { get; init; }
    public double? Oxygen { get; init; }
    public double? Nutrition { get; init; }
    public double? Hydration { get; init; }
    public double? HeartRate { get; init; }

    public IReadOnlyList<SeatAttention> Attention { get; init; } = [];

    private static readonly string[] Lamps = ["pwr", "wpn", "thr", "shld", "cool", "qdrv", "radr", "prox", "hit", "misl"];
    private static readonly string[] Levels = ["MAJOR_FLASHING", "MAJOR_ON", "MINOR_FLASHING", "MINOR_ON"];

    public static SeatNow? From(TelemetryFrame? frame)
    {
        if (frame is null || (!frame.Sections.Contains("actor") && !frame.Sections.Contains("vehicle.state")))
            return null;

        var inShip = frame.Text("vehicle.state.class_name") is { Length: > 0 };
        var where = inShip ? "ship" : frame.Text("actor.state.locomotion") switch
        {
            "EVA" => "eva",
            "SEATED" => "seated",
            _ => "on-foot",
        };

        var seat = new SeatNow
        {
            Where = where,
            Health = Gauge(frame, "actor.vitals.health"),
            Oxygen = Gauge(frame, "actor.vitals.oxygen"),
            Nutrition = Gauge(frame, "actor.vitals.hunger"),
            Hydration = Gauge(frame, "actor.vitals.thirst"),
            HeartRate = Round(frame.Float("actor.vitals.heart_rate"), 0),
        };

        if (inShip)
        {
            const string instruments = "vehicle.state.flight.instruments";
            var hasInstruments = frame.Sections.Contains(instruments);
            var (guns, ready) = Weapons(frame);
            seat = seat with
            {
                Speed = hasInstruments ? Round(frame.Float(instruments + ".speed") ?? 0f, 0) : null,
                // A tank the game did not send is not an empty one: it is as
                // likely a vehicle with no hydrogen (TelemetryWatch says the same).
                Hydrogen = Round(frame.Float(instruments + ".hydrogen_fuel"), 3),
                Boost = frame.Sections.Contains(instruments + ".boost")
                    ? Round(frame.Float(instruments + ".boost.reserves") ?? 0f, 3) : null,
                Gear = frame.Text("vehicle.state.flight.state.gear") is { } gear && gear != "UNSPECIFIED" ? gear : null,
                Landed = frame.Sections.Contains("vehicle.state.flight") ? frame.Bool("vehicle.state.flight.state.is_landed") : null,
                // The same reading the Stream Deck's lamp takes (StreamDeckState).
                Coupled = frame.Sections.Contains("vehicle.state.flight.settings")
                    ? frame.Bool("vehicle.state.flight.settings.ifcs_coupled.active") : null,
                Warnings = LitLamps(frame),
                Guns = guns,
                GunsReady = ready,
                Decoys = Countermeasure(frame, "DECOY"),
                Noise = Countermeasure(frame, "NOISE"),
            };
        }

        return seat with { Attention = Notice(seat) };
    }

    private static List<SeatAttention> Notice(SeatNow seat)
    {
        var list = new List<SeatAttention>();
        foreach (var lamp in seat.Warnings)
        {
            var always = lamp.Name is "HIT" or "MISL";
            var busy = lamp.Name is "PROX" or "THR";
            if (always || (!busy && lamp.Level == "major"))
                list.Add(new("lamp", lamp.Name, lamp.Level == "major" || always ? "danger" : "warn"));
        }
        // Countermeasures only while something is shooting: the rest of the
        // time 48 decoys is not news.
        if (seat.Warnings.Any(l => l.Name is "HIT" or "MISL") && (seat.Decoys is not null || seat.Noise is not null))
            list.Add(new("countermeasures", $"Decoys {seat.Decoys ?? 0} · Noise {seat.Noise ?? 0}", "warn"));

        Gauge(list, "hydrogen", "Hydrogen", seat.Hydrogen, ReadingLevels.HydrogenWatch, ReadingLevels.HydrogenLow);
        Gauge(list, "health", "Health", seat.Health, ReadingLevels.HealthWatch);
        Gauge(list, "oxygen", "Oxygen", seat.Oxygen, ReadingLevels.OxygenWatch);
        Gauge(list, "hydration", "Hydration", seat.Hydration, ReadingLevels.FoodWatch);
        Gauge(list, "nutrition", "Nutrition", seat.Nutrition, ReadingLevels.FoodWatch);
        return list;
    }

    /// <summary>
    /// Below its watch level the strip shows the value, amber. It turns red
    /// under <paramref name="red"/>, or under half of watch where none is given.
    /// </summary>
    private static void Gauge(List<SeatAttention> list, string kind, string name, double? value, double watch, double? red = null)
    {
        if (value is { } v && v < watch)
            list.Add(new(kind, $"{name} {Math.Round(v * 100)}%", v < (red ?? watch / 2) ? "danger" : "warn"));
    }

    private static List<SeatLamp> LitLamps(TelemetryFrame frame) =>
        [.. Lamps
            .Select(k => (Key: k, State: frame.Text($"vehicle.state.annunciators.{k}")))
            .Where(l => l.State is not null && Array.IndexOf(Levels, l.State) >= 0)
            .OrderBy(l => Array.IndexOf(Levels, l.State))
            .Select(l => new SeatLamp(
                l.Key.ToUpperInvariant(),
                l.State!.StartsWith("MAJOR", StringComparison.Ordinal) ? "major" : "minor",
                l.State.EndsWith("FLASHING", StringComparison.Ordinal)))];

    private static (int? Guns, int? Ready) Weapons(TelemetryFrame frame)
    {
        int guns = 0, ready = 0;
        for (var i = 0; frame.Has($"weapons.weapons[{i}]"); i++)
        {
            guns++;
            if (frame.Bool($"weapons.weapons[{i}].ready_to_fire")) ready++;
        }
        return guns == 0 ? (null, null) : (guns, ready);
    }

    /// <summary>How many of a countermeasure type the frame lists, or null when it lists none of that type.</summary>
    internal static long? Countermeasure(TelemetryFrame frame, string type)
    {
        for (var i = 0; frame.Has($"weapons.countermeasures[{i}]"); i++)
            if (frame.Text($"weapons.countermeasures[{i}].type") == type)
                return frame.Long($"weapons.countermeasures[{i}].amount") ?? 0;
        return null;
    }

    /// <summary>A gauge as a fraction of its max; a gauge with no max is not one the game sent.</summary>
    private static double? Gauge(TelemetryFrame frame, string path) =>
        frame.Float(path + ".max") is > 0f and var max ? Round((frame.Float(path + ".current") ?? 0f) / max, 3) : null;

    private static double? Round(double? value, int digits) => value is { } v ? Math.Round(v, digits) : null;
}
