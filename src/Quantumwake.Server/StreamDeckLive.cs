using System.Globalization;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>One lamp of the annunciator key: its legend and "ok", "minor", "major", "off" or null when not sent.</summary>
/// <param name="Flash">True while the game flashes it (MINOR_FLASHING, MAJOR_FLASHING): the key blinks it too (1.3.58). Null otherwise.</param>
public sealed record LiveLamp(string Name, string? State, bool? Flash = null);

/// <summary>One bar of the ship status key; a colour of its own for the power screen's columns.</summary>
public sealed record LiveBar(string Name, double? Ratio, string? Level, string? Color = null);

/// <summary>
/// What a live key shows (S3, 1.3.55), worked out here so the plugin, the
/// deck page's preview and the tests all draw the same thing.
/// </summary>
/// <param name="Title">The key's own name, small along the top.</param>
/// <param name="Text">The main reading: "245 m/s", "TRAVELLING", "CS 2". Null when the frame does not carry it.</param>
/// <param name="Sub">A second line: a destination, a jurisdiction, a handle.</param>
/// <param name="Ratio">0..1 for a bar or ring; null when the reading has no scale.</param>
/// <param name="Level">"low" or "critical" when the reading wants attention.</param>
/// <param name="Number">The raw figure, for the plugin's graph style to keep a history of.</param>
/// <param name="Of">For pips: the column's room, drawn as that many boxes with <paramref name="Number"/> lit.</param>
/// <param name="Color">Its own colour, for a key that should match the deck's: the pip columns of the Power folder.</param>
/// <param name="Status">Its own live / stale / offline, for a key read from somewhere other than telemetry (the power screen, 1.3.56); null follows the stream's.</param>
public sealed record LiveFace(string Title, string? Text = null, string? Sub = null, double? Ratio = null, string? Level = null,
    double? Number = null, IReadOnlyList<LiveLamp>? Lamps = null, IReadOnlyList<LiveBar>? Bars = null, int? Of = null, string? Color = null, string? Status = null);

/// <summary>
/// A live key the deck can carry.
/// </summary>
/// <param name="Kind">gauge (number, bar, ring, graph or tape), status (bars), annunciator (lamps), text, or pips (read off the power screen).</param>
/// <param name="Style">The style it is built with; a gauge's can be changed in the key's settings.</param>
/// <param name="Action">The action its press sends, when one belongs with it: a shields gauge is the shield power key.</param>
public sealed record LiveItem(string Id, string Title, string Kind, string Style, string? Action, string Icon, string Description);

/// <summary>
/// The live keys (S3, docs/plan-streamdeck.md): every one read from the
/// game's telemetry and nothing else, with the MFD's own rules for what a
/// value means.
/// </summary>
/// <remarks>
/// <para>
/// A face is null when the frame does not carry what the key shows, and the
/// key says "—" rather than a zero. proto3 leaves zeros and falses out, so a
/// figure missing from a message that did arrive is a zero and is shown as
/// one; a message missing is unknown.
/// </para>
/// <para>
/// Health and shield level have no max beside them in 5.0. As on the MFD, a
/// value within 0..1 is a fraction and anything larger is shown as sent,
/// with no bar and no warning.
/// </para>
/// </remarks>
public sealed class StreamDeckLive
{
    private const string Instruments = "vehicle.state.flight.instruments";
    private const string Vitals = "actor.vitals";
    private const string Contract = "actor.state.tracked_contract";

    private sealed record Entry(LiveItem Item, Func<Reading, LiveFace?> Read);

    /// <summary>A frame with the clock the reading is taken at, and the remembered mission details.</summary>
    private sealed record Reading(TelemetryFrame Frame, DateTimeOffset Now, Mission? Mission);

    private sealed record Mission(long Revision, string? Title, string? Giver, string? Objective, long Done, long Total, long? EndsAtMs);

    private readonly Lock _gate = new();
    private Mission? _mission;

    /// <summary>
    /// The folder each live key goes in, under Live on the deck (1.3.65). One
    /// folder of 33 readings ran to three pages of More on a 15-key deck,
    /// "a mess of button" (Nicolas, 2026-12-18); sorted by what they are
    /// about, each fits a page. Every key is listed, a test holds it to that.
    /// </summary>
    public static readonly IReadOnlyDictionary<string, string> Folders = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["speed"] = "Live Flight", ["altitude"] = "Live Flight", ["radar-altitude"] = "Live Flight", ["vertical-speed"] = "Live Flight",
        ["heading"] = "Live Flight", ["g-force"] = "Live Flight", ["modes"] = "Live Flight", ["quantum"] = "Live Flight",
        ["hydrogen"] = "Live Fuel & Hull", ["quantum-fuel"] = "Live Fuel & Hull", ["boost"] = "Live Fuel & Hull",
        ["hull"] = "Live Fuel & Hull", ["status"] = "Live Fuel & Hull", ["annunciator"] = "Live Fuel & Hull",
        ["power"] = "Live Power", ["pips-weapons"] = "Live Power", ["pips-thrusters"] = "Live Power", ["pips-shields"] = "Live Power",
        ["shields"] = "Live Combat", ["decoys"] = "Live Combat", ["noise"] = "Live Combat",
        ["pilot"] = "Live Pilot", ["health"] = "Live Pilot", ["oxygen"] = "Live Pilot",
        ["food"] = "Live Pilot", ["water"] = "Live Pilot", ["heart"] = "Live Pilot",
        ["mission"] = "Live Session", ["location"] = "Live Session", ["balance"] = "Live Session",
        ["game"] = "Live Session", ["fps"] = "Live Session", ["ping"] = "Live Session",
    };

    /// <summary>The folders in the order Live shows them: flying first, the session last.</summary>
    public static readonly string[] FolderOrder = ["Live Flight", "Live Fuel & Hull", "Live Power", "Live Combat", "Live Pilot", "Live Session"];

    /// <summary>The folder a live key goes in; Live itself for one added without a place.</summary>
    public static string FolderOf(string id) => Folders.TryGetValue(id, out var folder) ? folder : StreamDeckProfiles.LiveGroup;

    // Computed, not stored: a static initialiser above Table would read it as null.
    public static IEnumerable<LiveItem> Items => Table.Select(e => e.Item).Concat(StreamDeckPips.Items);

    public static bool Knows(string id) => Items.Any(i => i.Id == id);

    /// <summary>Every live key's face for a frame; a key whose reading is not in the frame is left out.</summary>
    public Dictionary<string, LiveFace> Faces(TelemetryFrame? frame, DateTimeOffset now)
    {
        var faces = new Dictionary<string, LiveFace>(StringComparer.Ordinal);
        if (frame is null) return faces;
        var reading = new Reading(frame, now, Remember(frame));
        foreach (var entry in Table)
            if (entry.Read(reading) is { } face)
                faces[entry.Item.Id] = face;
        return faces;
    }

    /// <summary>
    /// Every live key's face on a made-up ship, for the deck page's preview: a
    /// frame encoded and decoded like a real one and read through the same
    /// faces, so the preview is the key. Not a reading of anything.
    /// </summary>
    public static Dictionary<string, LiveFace> Samples()
    {
        var values = new Dictionary<string, object>
        {
            [Instruments + ".speed"] = 212f, [Instruments + ".altitude"] = 3400f, [Instruments + ".radar_altitude"] = 180f,
            [Instruments + ".vertical_speed_indicator"] = -6.5f, [Instruments + ".heading"] = 274f, [Instruments + ".g_meter.current"] = 2.4f,
            [Instruments + ".hydrogen_fuel"] = .62f, [Instruments + ".quantum_fuel"] = .18f, [Instruments + ".boost.reserves"] = .85f,
            ["vehicle.state.shields.level"] = .74f, ["vehicle.state.health"] = .91f,
            ["vehicle.state.annunciators.pwr"] = "NOMINAL", ["vehicle.state.annunciators.wpn"] = "NOMINAL", ["vehicle.state.annunciators.thr"] = "NOMINAL",
            ["vehicle.state.annunciators.shld"] = "MINOR_ON", ["vehicle.state.annunciators.cool"] = "NOMINAL", ["vehicle.state.annunciators.qdrv"] = "NOMINAL",
            ["vehicle.state.annunciators.radr"] = "NOMINAL", ["vehicle.state.annunciators.prox"] = "OFF", ["vehicle.state.annunciators.hit"] = "NOMINAL",
            ["vehicle.state.annunciators.misl"] = "NOMINAL",
            ["vehicle.state.master_mode.mode"] = "SCM", ["actor.state.operator_mode"] = "FLIGHT",
            ["vehicle.state.quantum_travel.state"] = "IDLE", ["vehicle.state.quantum_travel.destination.display_name"] = "ARC-L1",
            ["weapons.countermeasures[0].type"] = "DECOY", ["weapons.countermeasures[0].amount"] = 24,
            ["weapons.countermeasures[1].type"] = "NOISE", ["weapons.countermeasures[1].amount"] = 2,
            ["actor.state.tracked_contract.revision"] = 3, ["actor.state.tracked_contract.details.title"] = "Cargo run",
            ["actor.state.tracked_contract.details.objectives_completed"] = 1, ["actor.state.tracked_contract.details.objectives_total"] = 3,
            ["actor.state.location.hierarchy[0].display_name"] = "Stanton", ["actor.state.location.hierarchy[1].display_name"] = "Area18",
            ["actor.state.location.jurisdiction.display_name"] = "ArcCorp", ["actor.state.crime_stat"] = 0, ["actor.state.player_name"] = "Pilot",
            ["actor.state.uec_balance"] = 1250000L,
            ["actor.vitals.health.current"] = 100f, ["actor.vitals.health.max"] = 100f, ["actor.vitals.oxygen.current"] = 80f, ["actor.vitals.oxygen.max"] = 100f,
            ["actor.vitals.hunger.current"] = 45f, ["actor.vitals.hunger.max"] = 100f, ["actor.vitals.thirst.current"] = 22f, ["actor.vitals.thirst.max"] = 100f,
            ["actor.vitals.heart_rate"] = 78f,
            ["game.state"] = "IN_GAME", ["game.debug.fps"] = 64f, ["game.debug.network.ping_ms"] = 38f,
        };
        var sections = new[] { Instruments + ".boost", "vehicle.state.annunciators", "vehicle.state.quantum_travel", "actor.state",
            Contract, Contract + ".details", "weapons.countermeasures[0]", "weapons.countermeasures[1]" };
        var frame = TelemetryFrame.Decode(TelemetryEncoder.Encode(values, sections));
        var faces = new StreamDeckLive().Faces(frame, DateTimeOffset.UnixEpoch);
        foreach (var (id, face) in StreamDeckPips.Samples(DateTimeOffset.UnixEpoch))
            faces[id] = face with { Status = null };
        return faces;
    }

    /// <summary>
    /// The tracked contract's details, kept per revision: the plan reads the
    /// revision as the game's way of saying the details changed, so a frame
    /// with the same revision and no details keeps the last ones. Not yet
    /// seen in a real 5.0 stream either way.
    /// </summary>
    private Mission? Remember(TelemetryFrame f)
    {
        lock (_gate)
        {
            if (!f.Sections.Contains("actor.state")) return _mission;
            if (!f.Sections.Contains(Contract)) return _mission = null;
            var revision = f.Long(Contract + ".revision") ?? 0;
            if (f.Sections.Contains(Contract + ".details"))
            {
                var d = Contract + ".details";
                return _mission = new Mission(revision, f.Text(d + ".title"), f.Text(d + ".giver_name"), f.Text(d + ".current_objective.text"),
                    f.Long(d + ".objectives_completed") ?? 0, f.Long(d + ".objectives_total") ?? 0, f.Long(d + ".ends_at_unix_ms"));
            }
            return _mission?.Revision == revision ? _mission : _mission = null;
        }
    }

    private static double? Number(TelemetryFrame f, string path) => f.Values.TryGetValue(path, out var v) ? v switch
    {
        float x => x,
        double x => x,
        long x => x,
        int x => x,
        _ => null,
    } : null;

    /// <summary>A value in a message that arrived: proto3 leaves a zero out, so missing there is 0.</summary>
    private static double? Sent(TelemetryFrame f, string section, string path) =>
        Number(f, path) ?? (f.Sections.Contains(section) ? 0 : null);

    private static string Whole(double value) => Math.Round(value).ToString("0", CultureInfo.InvariantCulture);

    private static string Percent(double ratio) => Whole(Math.Clamp(ratio, 0, 1) * 100) + "%";

    /// <summary>Under its level "low", amber on the key; under half of it "critical", red (<see cref="ReadingLevels"/>).</summary>
    private static string? Below(double ratio, double watch) => ratio < watch / 2 ? "critical" : ratio < watch ? "low" : null;

    /// <summary>A share 0..1 as a gauge; larger is shown as sent, unscaled and unwarned.</summary>
    private static LiveFace Share(string title, double value, double watch) => value <= 1.0001
        ? new LiveFace(title, Percent(value), Ratio: Math.Clamp(value, 0, 1), Level: Below(value, watch), Number: Math.Round(value * 100, 1))
        : new LiveFace(title, Whole(value), Number: value);

    /// <summary>The first of these full scales the value sits under, as the MFD's speed dial picks its scale.</summary>
    private static double Scale(double value, params double[] scales) =>
        scales.FirstOrDefault(s => Math.Abs(value) < s * .92, scales[^1]);

    /// <summary>
    /// A radar altitude at or above this is "no ground", not a height. The
    /// first real 5.0 evening (2026-12-20) sent float.MaxValue in 12,943
    /// frames and about 5.946e10 m in 4,779: the key read "59.46 Gm" there.
    /// Its real heights reached 22.6 km (one frame of 127 km), so the
    /// ceiling is the MFD's own, 250 km (web/mfd-core.js RADAR_CEILING).
    /// </summary>
    internal const double RadarCeilingMetres = 250_000;

    // Capped, so no figure the game sends can run off a key.
    private static string Distance(double metres) => metres >= 999.5e9 ? ">999 Gm" : metres >= 1e9 ? (metres / 1e9).ToString("0.00", CultureInfo.InvariantCulture) + " Gm"
        : metres >= 1e6 ? (metres / 1e6).ToString("0.0", CultureInfo.InvariantCulture) + " Mm"
        : metres >= 10_000 ? Whole(metres / 1000) + " km"
        : metres >= 1000 ? (metres / 1000).ToString("0.0", CultureInfo.InvariantCulture) + " km" : Whole(metres) + " m";

    private static string Clock(double seconds)
    {
        var s = Math.Max(0, (long)Math.Round(seconds));
        return s >= 3600 ? $"{s / 3600}h {s % 3600 / 60:00}m" : $"{s / 60}:{s % 60:00}";
    }

    private static LiveFace? Gauge(Reading r, string title, string path, Func<double, LiveFace> face) =>
        Number(r.Frame, path) is { } value ? face(value) : null;

    private static LiveFace? Vital(Reading r, string title, string name, double watch)
    {
        var path = $"{Vitals}.{name}";
        if (Number(r.Frame, path + ".current") is not { } current) return null;
        return Number(r.Frame, path + ".max") is { } max and > 0
            ? Share(title, current / max, watch)
            : new LiveFace(title, Whole(current), Number: current);
    }

    private static LiveFace? Count(Reading r, string title, string type)
    {
        for (var i = 0; r.Frame.Sections.Contains($"weapons.countermeasures[{i}]"); i++)
            if (r.Frame.Text($"weapons.countermeasures[{i}].type") == type)
            {
                var n = r.Frame.Long($"weapons.countermeasures[{i}].amount") ?? 0;
                return new LiveFace(title, n.ToString(CultureInfo.InvariantCulture), Level: n <= ReadingLevels.CountermeasuresLow ? "low" : null, Number: n);
            }
        return null;
    }

    private static string? Lamp(string? state) => state switch
    {
        "NOMINAL" => "ok",
        "OFF" => "off",
        "MINOR_ON" or "MINOR_FLASHING" => "minor",
        "MAJOR_ON" or "MAJOR_FLASHING" => "major",
        _ => null,
    };

    private static readonly string[] LampOrder = ["pwr", "wpn", "thr", "shld", "cool", "qdrv", "radr", "prox", "hit", "misl"];

    private static LiveBar? Bar(TelemetryFrame f, string name, string path, double low)
    {
        if (Number(f, path) is not { } v) return null;
        return v <= 1.0001 ? new LiveBar(name, Math.Clamp(v, 0, 1), Below(v, low)) : new LiveBar(name, null, null);
    }

    private static string Words(string value) => value.Replace('_', ' ');

    private static readonly Entry[] Table =
    [
        // Flight instruments.
        new(new("speed", "Speed", "gauge", "bar", null, "flight", "Speed in m/s; the bar's full scale is the first of 50 to 2,500 m/s it sits under."),
            r => Gauge(r, "Speed", Instruments + ".speed", v => new LiveFace("SPEED", Whole(v) + " m/s", Ratio: Math.Abs(v) / Scale(v, 50, 100, 250, 500, 1000, 1500, 2500), Number: v))),
        new(new("altitude", "Altitude", "gauge", "number", null, "flight", "Altitude above the planet, sent only near one."),
            r => Gauge(r, "Altitude", Instruments + ".altitude", v => new LiveFace("ALTITUDE", Distance(v), Number: v))),
        new(new("radar-altitude", "Radar altitude", "gauge", "bar", "spaceship_movement/v_toggle_landing_system", "gear",
                "Height above the ground, the bar to 1 km; NO GROUND out of range. Pressed, the landing gear."),
            r => Gauge(r, "Radar altitude", Instruments + ".radar_altitude", v => v >= RadarCeilingMetres
                ? new LiveFace("RADAR ALT", "NO GROUND")
                : new LiveFace("RADAR ALT", Distance(v), Ratio: Math.Clamp(v / 1000, 0, 1), Number: v))),
        new(new("vertical-speed", "Vertical speed", "gauge", "number", null, "flight", "Climb or sink in m/s."),
            r => Gauge(r, "Vertical speed", Instruments + ".vertical_speed_indicator", v => new LiveFace("VERT SPEED",
                (v > 0 ? "+" : "") + v.ToString("0.0", CultureInfo.InvariantCulture) + " m/s", Number: v))),
        new(new("heading", "Heading", "gauge", "tape", null, "navigation", "Compass heading in degrees, on a tape that slides as you turn."),
            r => Gauge(r, "Heading", Instruments + ".heading", v => new LiveFace("HEADING", Whole((v % 360 + 360) % 360).PadLeft(3, '0') + "°",
                Ratio: (v % 360 + 360) % 360 / 360, Number: v))),
        new(new("g-force", "G force", "gauge", "ring", null, "flight", "G now, the ring to 10 G; red past 7."),
            r => Gauge(r, "G force", Instruments + ".g_meter.current", v => new LiveFace("G FORCE", v.ToString("0.0", CultureInfo.InvariantCulture) + " G",
                Ratio: Math.Clamp(Math.Abs(v) / 10, 0, 1), Level: Math.Abs(v) > 7 ? "critical" : null, Number: v))),
        // The ship.
        new(new("hydrogen", "Hydrogen fuel", "gauge", "bar", null, "engine", "Hydrogen left; amber under 20%, red under 10%."),
            r => Gauge(r, "Hydrogen", Instruments + ".hydrogen_fuel", v => Share("HYDROGEN", v, ReadingLevels.HydrogenLow))),
        new(new("quantum-fuel", "Quantum fuel", "gauge", "bar", null, "quantum", "Quantum fuel left; amber under 20%, red under 10%."),
            r => Gauge(r, "Quantum fuel", Instruments + ".quantum_fuel", v => Share("QT FUEL", v, ReadingLevels.QuantumFuelLow))),
        new(new("boost", "Boost reserve", "gauge", "ring", null, "engine", "Boost reserve; amber under 20%, red under 10%."),
            r => r.Frame.Sections.Contains(Instruments + ".boost") ? Share("BOOST", Sent(r.Frame, Instruments + ".boost", Instruments + ".boost.reserves")!.Value, ReadingLevels.BoostLow) : null),
        new(new("shields", "Shields", "gauge", "ring", "spaceship_power/v_power_toggle_shields", "shield",
                "Shield level; amber under half, red under a quarter. Pressed, shield power."),
            r => Gauge(r, "Shields", "vehicle.state.shields.level", v => Share("SHIELDS", v, ReadingLevels.ShieldWatch))),
        new(new("hull", "Hull", "gauge", "ring", null, "warning", "Hull health; amber under half, red under a quarter, as the Hull critical callout."),
            r => Gauge(r, "Hull", "vehicle.state.health", v => Share("HULL", v, ReadingLevels.HullWatch))),
        new(new("decoys", "Decoys", "gauge", "number", "spaceship_defensive/v_weapon_countermeasure_decoy_launch", "countermeasures",
                "Decoys left, amber at 3 or fewer. Pressed, launches one."),
            r => Count(r, "DECOYS", "DECOY")),
        new(new("noise", "Noise", "gauge", "number", "spaceship_defensive/v_weapon_countermeasure_noise_launch", "countermeasures",
                "Noise left, amber at 3 or fewer. Pressed, launches one."),
            r => Count(r, "NOISE", "NOISE")),
        new(new("status", "Ship status", "status", "bars", null, "shield", "Shields, hull, hydrogen and quantum fuel as four bars."),
            r =>
            {
                var f = r.Frame;
                var bars = new[]
                {
                    Bar(f, "SHD", "vehicle.state.shields.level", ReadingLevels.ShieldWatch), Bar(f, "HULL", "vehicle.state.health", ReadingLevels.HullWatch),
                    Bar(f, "H2", Instruments + ".hydrogen_fuel", ReadingLevels.HydrogenLow), Bar(f, "QT", Instruments + ".quantum_fuel", ReadingLevels.QuantumFuelLow),
                }.OfType<LiveBar>().ToList();
                return bars.Count == 0 ? null : new LiveFace("STATUS", Bars: bars,
                    Level: bars.Any(b => b.Level == "critical") ? "critical" : bars.Any(b => b.Level == "low") ? "low" : null);
            }),
        new(new("annunciator", "Warning lights", "annunciator", "lamps", null, "warning",
                "The ten warning lights in the game's order: green nominal, amber minor, red major, dark when not sent."),
            r =>
            {
                if (!r.Frame.Sections.Contains("vehicle.state.annunciators")) return null;
                var lamps = LampOrder.Select(n =>
                {
                    var state = r.Frame.Text($"vehicle.state.annunciators.{n}");
                    return new LiveLamp(n.ToUpperInvariant(), Lamp(state), state?.EndsWith("_FLASHING", StringComparison.Ordinal) == true ? true : null);
                }).ToList();
                return new LiveFace("WARNINGS", Lamps: lamps,
                    Level: lamps.Any(l => l.State == "major") ? "critical" : lamps.Any(l => l.State == "minor") ? "low" : null);
            }),
        new(new("modes", "Modes", "text", "text", "spaceship_movement/v_master_mode_cycle_long", "flight",
                "Master mode and operator mode. Pressed, NAV / SCM."),
            r =>
            {
                var master = r.Frame.Text("vehicle.state.master_mode.mode") switch { "NAVIGATION" => "NAV", "SCM" => "SCM", "STEALTH" => "STEALTH", _ => null };
                var op = r.Frame.Text("actor.state.operator_mode") is { } o and not ("UNSPECIFIED" or "INACTIVE") ? Words(o) : null;
                return master is null && op is null ? null : new LiveFace("MODE", master ?? op, master is null ? null : op);
            }),
        new(new("quantum", "Quantum drive", "text", "text", "spaceship_quantum/v_toggle_qdrive_engagement", "quantum",
                "Quantum drive state, destination and ETA. Pressed, the quantum jump."),
            r =>
            {
                const string q = "vehicle.state.quantum_travel";
                if (!r.Frame.Sections.Contains(q)) return null;
                var state = r.Frame.Text(q + ".state") ?? "OFF";
                var word = state switch { "TRAVELING" => "TRAVELLING", _ => state };
                var destination = r.Frame.Text(q + ".destination.display_name");
                var eta = Number(r.Frame, q + ".eta_seconds") is { } s and > 0 ? Clock(s) : null;
                var ratio = state == "ALIGNING" ? Number(r.Frame, q + ".spool_ratio") : null;
                // Travelling, the ETA is the reading and the state is the title's.
                return new LiveFace(state == "TRAVELING" ? "QT TRAVELLING" : "QUANTUM", state == "TRAVELING" && eta is not null ? eta : word,
                    destination, Ratio: ratio);
            }),
        // The pilot and where they are.
        new(new("mission", "Mission", "text", "text", null, "navigation", "The tracked contract: title, objectives done and time left."),
            r =>
            {
                if (r.Mission is not { } m) return null;
                var left = m.EndsAtMs is { } end and > 0 ? (end - r.Now.ToUnixTimeMilliseconds()) / 1000.0 : (double?)null;
                var line = m.Total > 0 ? $"{m.Done}/{m.Total}" : null;
                if (left is { } l) line = (line is null ? "" : line + " · ") + (l > 0 ? Clock(l) : "ENDED");
                return new LiveFace("MISSION", m.Title ?? m.Objective ?? "TRACKED", line,
                    Ratio: m.Total > 0 ? (double)m.Done / m.Total : null, Level: left is > 0 and < 300 ? "low" : null);
            }),
        new(new("location", "Location", "text", "text", null, "navigation", "Where you are, innermost place first, with the jurisdiction."),
            r =>
            {
                var places = new List<string>();
                for (var i = 0; r.Frame.Text($"actor.state.location.hierarchy[{i}].display_name") is { } name; i++) places.Add(name);
                if (places.Count == 0) return null;
                // The app's own reading of the names, so the key says "Open
                // space" where Now does, with the system beneath it.
                var (kind, chain) = NowWhere.Read(places);
                var law = r.Frame.Text("actor.state.location.jurisdiction.display_name");
                var armistice = r.Frame.Bool("actor.state.location.armistice_zone");
                return new LiveFace("LOCATION", chain[^1], armistice ? "ARMISTICE" + (law is null ? "" : " · " + law)
                    : kind != NowWhere.InSpace ? law : law is null ? chain[0] : $"{chain[0]} · {law}");
            }),
        new(new("pilot", "Pilot", "text", "text", null, "seat", "CrimeStat, amber above 0, and your handle."),
            r =>
            {
                if (!r.Frame.Sections.Contains("actor.state")) return null;
                var cs = r.Frame.Long("actor.state.crime_stat") ?? 0;
                return new LiveFace("PILOT", cs > 0 ? $"CS {cs}" : "CLEAN", r.Frame.Text("actor.state.player_name"), Level: cs > 0 ? "low" : null, Number: cs);
            }),
        new(new("health", "Health", "gauge", "ring", null, "seat", "Your health; amber under 75%, red under 37%."),
            r => Vital(r, "HEALTH", "health", ReadingLevels.HealthWatch)),
        new(new("oxygen", "Oxygen", "gauge", "ring", null, "seat", "Suit oxygen; amber under 50%, red under 25%."),
            r => Vital(r, "OXYGEN", "oxygen", ReadingLevels.OxygenWatch)),
        new(new("food", "Food", "gauge", "bar", null, "seat", "The game's hunger, counting down; amber under 30%, red under 15%."),
            r => Vital(r, "FOOD", "hunger", ReadingLevels.FoodWatch)),
        new(new("water", "Water", "gauge", "bar", null, "seat", "The game's thirst, counting down; amber under 30%, red under 15%."),
            r => Vital(r, "WATER", "thirst", ReadingLevels.FoodWatch)),
        new(new("heart", "Heart rate", "gauge", "graph", null, "seat", "Heart rate in beats a minute."),
            r => Gauge(r, "Heart", Vitals + ".heart_rate", v => new LiveFace("HEART", Whole(v) + " bpm", Number: v))),
        new(new("balance", "aUEC", "gauge", "number", null, "inventory", "Money on hand, as the game reports it."),
            r => Gauge(r, "aUEC", "actor.state.uec_balance", v => new LiveFace("aUEC",
                v >= 1e6 ? (v / 1e6).ToString("0.00", CultureInfo.InvariantCulture) + "M" : v >= 1e4 ? (v / 1e3).ToString("0.0", CultureInfo.InvariantCulture) + "k" : Whole(v), Number: v))),
        // The game itself.
        new(new("game", "Game", "text", "text", null, "command", "In game, loading or at the menu, with frames a second when the game sends them."),
            r =>
            {
                var state = r.Frame.Text("game.state") switch { "IN_GAME" => "IN GAME", "LOADING" => "LOADING", "FRONT_END" => "MENU", _ => null };
                var fps = Number(r.Frame, "game.debug.fps");
                if (state is null && fps is null) return null;
                return new LiveFace("GAME", state ?? "LIVE", fps is { } x ? Whole(x) + " fps" : r.Frame.Bool("game.menu_open") ? "MENU OPEN" : null, Number: fps);
            }),
        new(new("fps", "Frame rate", "gauge", "graph", null, "command", "Frames a second; only while Game Telemetry Debug Info is on in the game."),
            r => Gauge(r, "FPS", "game.debug.fps", v => new LiveFace("FPS", Whole(v), Level: v < 20 ? "critical" : v < 30 ? "low" : null, Number: v))),
        new(new("ping", "Ping", "gauge", "graph", null, "radio", "Round trip to the server in ms; only with Game Telemetry Debug Info on."),
            r => Gauge(r, "Ping", "game.debug.network.ping_ms", v => new LiveFace("PING", Whole(v) + " ms", Level: v > 250 ? "critical" : v > 120 ? "low" : null, Number: v))),
    ];
}
