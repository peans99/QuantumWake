using Quantumwake.Core.Telemetry;

namespace Quantumwake.Data;

/// <summary>
/// Callouts from the game's telemetry stream (1.2.74): warnings the game
/// itself reports, so they need no screen reading.
/// </summary>
/// <remarks>
/// <para>
/// Each callout is said once when its condition starts, and again only after
/// the condition has gone away and come back. A missile warning that flashes
/// for ten seconds is one "Missile inbound", and hydrogen hovering at 20% is
/// one "Hydrogen low", not one a frame. The re-arm points sit apart from the
/// trigger points so a value wobbling across a line does not repeat it.
/// </para>
/// <para>
/// What is known about the values (docs/telemetry.md): the annunciators run
/// NOMINAL / OFF / MINOR / MAJOR, on or flashing, and on a quiet Hull B
/// take-off HIT and MISL never left NOMINAL. Which level the game shows for a
/// real lock or a real hit has not been seen yet, so any lit level counts.
/// Hydrogen is a fraction (1 down to 0.999 was measured), oxygen runs 0 to 1
/// out of a max of 1.
/// </para>
/// <para>
/// A stale or missing frame says nothing, and changes nothing but the missile
/// light, which counts as dark without one; a different ship
/// starts its own hydrogen count, so a fresh ship at 15% still gets its call.
/// </para>
/// </remarks>
/// <param name="missiles">What the screen reader has shown of a missile, so one it called is not called again; see <see cref="MissileWarnings"/>.</param>
public sealed class TelemetryWatch(MissileWarnings? missiles = null)
{
    public const string HitKind = "hit";
    public const string FuelKind = "fuel";
    public const string OxygenKind = "oxygen";
    public const string MissileKind = "missile";
    public const string SuitKind = "suit";
    public const string HydrationKind = "hydration";
    public const string NutritionKind = "nutrition";

    public const string MissileText = "Missile inbound";
    public const string HitText = "Taking hits";
    public const string FuelText = "Hydrogen low";
    public const string HullKind = "hull";
    public const string HullText = "Hull critical";
    public const string CountermeasureKind = "countermeasures";
    public const string DecoyText = "Decoys low";
    public const string NoiseText = "Noise low";

    // 1.4.9: off until ticked, worded in CalloutLines.
    public const string CrimeKind = "crime";
    public const string ArmisticeKind = "armistice";
    public const string ArrivalKind = "quantum-arrival";
    public const string QuantumFuelKind = "quantum-fuel";
    public const string ContractEndingKind = "contract-ending";
    public const string TerrainKind = "terrain";
    public const string TerrainText = "Pull up";

    /// <summary>
    /// Every kind this watch says, so the voice-pack test cannot miss one:
    /// a hand-kept list in the test left "Hull critical" unrecorded from
    /// 1.3.44 to 1.3.66, said all that time in the Windows voice.
    /// </summary>
    public static readonly string[] Kinds =
        [MissileKind, HitKind, FuelKind, HullKind, CountermeasureKind, OxygenKind, SuitKind, HydrationKind, NutritionKind,
         CrimeKind, ArmisticeKind, ArrivalKind, QuantumFuelKind, ContractEndingKind, TerrainKind];

    /// <summary>
    /// Too cold or too hot for the worn suit (1.2.96), said in turn like the
    /// food lines, each opening with which way it is out so the warning comes
    /// before the joke.
    /// </summary>
    public static readonly string[] ColdLines =
    [
        "Too cold for this suit. Your toes have filed for divorce.",
        "Too cold for this suit. Popsicle mode engaged.",
        "Too cold for this suit. Find a heater or a better outfit.",
    ];

    public static readonly string[] HotLines =
    [
        "Too hot for this suit. You are slowly becoming soup.",
        "Too hot for this suit. Medium rare and rising.",
        "Too hot for this suit. Maybe lose a layer, pilot.",
    ];

    /// <summary>
    /// Hydration, nutrition and oxygen low (1.2.95), said in turn so the third
    /// call of an evening is not the first one again. Witty on request: they
    /// are rare (hydration and nutrition come about an hour and a half apart
    /// at the rates measured), so a joke has time to stop being old. Oxygen,
    /// which can kill in a minute, still opens with "Oxygen low" so the
    /// warning is in the first two words. Each line is a recorded clip.
    /// </summary>
    public static readonly string[] OxygenLines =
    [
        "Oxygen low. Did you forget your helmet again?",
        "Oxygen low. Helmets are not just for looks, pilot.",
        "Oxygen low. Breathing is still highly recommended.",
    ];

    public static readonly string[] HydrationLines =
    [
        "Hydration low. Even your sweat is thirsty.",
        "Hydration low. Water is cheap, medical bills are not.",
        "Thirsty work, pilot. Grab a drink.",
    ];

    public static readonly string[] NutritionLines =
    [
        "Glucose low. Eat something before you start chewing the controls.",
        "Your stomach just filed a complaint. Time to eat.",
        "Glucose low. Snack break, pilot.",
    ];

    /// <summary>How long the air must be back within the suit's range before leaving it again is said again.</summary>
    public static readonly TimeSpan SuitRearm = TimeSpan.FromSeconds(20);

    /// <summary>Hydrogen is low below <see cref="ReadingLevels.HydrogenLow"/>; the callout re-arms above this.</summary>
    public const double FuelRearm = 0.30;

    /// <summary>
    /// Below this, the hull is critical; it re-arms above <see cref="HullRearm"/> (1.3.44).
    /// </summary>
    /// <remarks>
    /// 5.0's <c>vehicle.state.health</c> is one float with no max beside it,
    /// and no 5.0 frame has been seen. Read as a fraction while it stays in
    /// 0..1, the way hydrogen and oxygen came; a figure above 1 is a hit-point
    /// count with nothing to measure it against, and that ship gets no call
    /// rather than a guessed one. A quarter is oxygen's line, chosen, not
    /// measured: nobody has yet watched a 5.0 hull fall in a frame.
    /// </remarks>
    public const double HullLow = ReadingLevels.HullLow, HullRearm = 0.40;

    /// <summary>Oxygen is low below <see cref="ReadingLevels.OxygenLow"/> of its max; the callout re-arms above this.</summary>
    public const double OxygenRearm = 0.50;

    /// <summary>Hydration and nutrition are low below <see cref="ReadingLevels.FoodLow"/>; each re-arms above this.</summary>
    public const double FoodRearm = 0.50;

    /// <summary>Quantum fuel is low (1.4.9) below <see cref="ReadingLevels.QuantumFuelLow"/>; the callout re-arms above this.</summary>
    public const double QuantumFuelRearm = 0.30;

    /// <summary>How long before a tracked contract times out it is called (1.4.9).</summary>
    public static readonly TimeSpan ContractWarning = TimeSpan.FromMinutes(10);

    /// <summary>How long the pilot must have been outside an armistice zone before entering one is said again (1.4.9).</summary>
    public static readonly TimeSpan ArmisticeRearm = TimeSpan.FromSeconds(10);

    /// <summary>
    /// A jump that left TRAVELING with this little ETA last seen arrived
    /// (1.4.9). One that dropped out with more was cut short - the SDK says the
    /// ETA "clears early if the travel ends early" - and is not an arrival.
    /// </summary>
    public const float ArrivalEtaSeconds = 15f;

    /// <summary>
    /// "Pull up" (1.4.30): the ship is sinking too fast to stop before the
    /// ground. Asked for by Nicolas on 2026-12-20 as "rate of descent and
    /// speed and altitude converge on a planetary crash".
    /// </summary>
    /// <remarks>
    /// <para>
    /// The obvious test, seconds to impact, cannot be used: every one of the
    /// ten landings in the 2026-12-19 recording passes under five seconds at
    /// walking pace. What separates a crash from an approach is how hard the
    /// ship would have to brake: sink² ÷ (2 × radar altitude), the steady
    /// deceleration that stops it exactly at the ground. The firmest real
    /// approach that evening, 67 m/s down at 495 m with the gear coming out,
    /// needed 0.47 g; the warning is at <see cref="TerrainG"/>, 1.6 times
    /// that, and only at <see cref="TerrainSink"/> m/s or faster: under 275 m
    /// no landing that evening sank faster than 28.1 m/s. Replayed at this service's
    /// 150 ms, the whole evening says nothing. It comes about 6.8 s before
    /// the ground at 100 m/s (680 m), 3.4 s at 50 m/s.
    /// </para>
    /// <para>
    /// Both figures are the game's and in metres: over 18.9 s the radar
    /// altitude fell 1,402 m, 74.2 m/s, against a mean vertical speed of
    /// −74.1. Radar altitude jumps - it read 21.7 m for one 50 ms frame on
    /// leaving quantum at 04:04:59 UTC, between FLT_MAX and 5.9e10 - so the
    /// condition has to hold for <see cref="TerrainHold"/> before it is said.
    /// </para>
    /// <para>
    /// Held means the height was seen to fall, not that the watch kept looking
    /// (1.4.52). This watch looks every 150 ms at whatever frame is newest, and
    /// a frame stays the newest for two seconds after the stream stalls, as it
    /// does while the game streams a planet in on leaving quantum: counted in
    /// looks, that one 21.7 m frame seen three times was a dive. So the hold
    /// runs from the first reading inside to a later one that is lower, and
    /// lower by at least half of what <see cref="TerrainSink"/> would have
    /// covered in that time. That also keeps it quiet where the ground falls
    /// away as fast as the ship does - down a slope at a steady height - which
    /// the vertical speed alone would call a dive. A reading higher than the
    /// last starts the hold again: over a cliff edge the ground is a new one.
    /// </para>
    /// <para>
    /// What it cannot see: the stream has no pitch and no terrain ahead, so
    /// flying level into a mountainside is not warned of, and the radar
    /// altitude is to whatever is under the ship, a tower included. What a
    /// hull can actually brake at is not sent either; three-quarters of a g
    /// is chosen from one pilot's evening, not from any ship's thrust.
    /// </para>
    /// </remarks>
    public const float TerrainSink = 30f, TerrainG = 0.75f;

    /// <summary>Past this the radar altitude is not a height above ground (1.4.20's ceiling).</summary>
    public const float TerrainCeiling = 250_000f;
    public static readonly TimeSpan TerrainHold = TimeSpan.FromMilliseconds(300);
    public static readonly TimeSpan TerrainRearm = TimeSpan.FromSeconds(5);

    /// <summary>Whether a frame's sink and height are inside the warning: public so the page and the tests share one rule.</summary>
    public static bool TerrainCloses(float? radarAltitude, float? verticalSpeed, bool landed) =>
        !landed && radarAltitude is > 0f and < TerrainCeiling && verticalSpeed is { } sink && sink <= -TerrainSink
        && sink * sink / (2f * radarAltitude.Value) >= TerrainG * 9.81f;

    /// <summary>How long a warning light must stay dark before it may be said again.</summary>
    public static readonly TimeSpan MissileRearm = TimeSpan.FromSeconds(5);
    public static readonly TimeSpan HitRearm = TimeSpan.FromSeconds(15);

    private readonly Lamp _missile = new(MissileKind, MissileText, MissileRearm);
    private readonly Lamp _hit = new(HitKind, HitText, HitRearm);
    private readonly Lamp _terrain = new(TerrainKind, TerrainText, TerrainRearm);
    private (DateTimeOffset Since, float First, float Last)? _terrainFrom;
    private bool _terrainProven;
    private readonly Stock _decoys = new("DECOY", DecoyText), _noise = new("NOISE", NoiseText);
    private bool _fuelSaid, _oxygenSaid, _suitSaid, _hullSaid, _hullPoints;
    private int _oxygenNext, _coldNext, _hotNext;
    private readonly Need _hydration = new(HydrationKind, HydrationLines, "actor.vitals.thirst");
    private readonly Need _nutrition = new(NutritionKind, NutritionLines, "actor.vitals.hunger");
    private DateTimeOffset? _suitOkSince;
    private string? _ship;

    // 1.4.9
    private readonly LinePicker _crimePick = new(), _clearPick = new(), _armisticePick = new(),
        _arrivalPick = new(), _quantumFuelPick = new(), _contractPick = new();
    private (long Level, string? Law)? _crime;
    private bool _inArmistice;
    private DateTimeOffset? _outsideSince;
    private bool _quantumFuelSaid, _travelling;
    private float? _lastEta;
    private (string? Contract, DateTimeOffset Ends)? _contractSaid;

    /// <summary>
    /// The 1.4.9 callouts' playful lines, or their plain ones: Settings →
    /// Callouts → Playful lines, set by the service before each look.
    /// </summary>
    public bool Playful { get; set; } = true;

    /// <param name="contract">The tracked contract as <see cref="ContractMemory"/> keeps it across frames; this watch samples frames and would miss its details.</param>
    public IReadOnlyList<CombatCallout> See(TelemetryFrame? frame, DateTimeOffset at, TrackedContract? contract = null)
    {
        if (frame is null)
        {
            // Dark, or a light still lit as the stream stopped would stay said
            // and the first missile after it would go uncalled.
            _missile.See(false, at, []);
            // A dive that began before the stream went quiet is not the one after it.
            _terrainFrom = null;
            _terrainProven = false;
            return [];
        }

        var said = new List<CombatCallout>();
        var ship = frame.Text("vehicle.state.name");
        if (ship != _ship)
        {
            _ship = ship;
            _fuelSaid = false;
            _hullSaid = false;
            _hullPoints = false;
            _decoys.Reset();
            _noise.Reset();
            _quantumFuelSaid = false;
            _travelling = false;
            _lastEta = null;
            _terrainFrom = null;
            _terrainProven = false;
        }

        var missile = ship is not null && Lit(frame.Text(MissileLight));
        var called = missile && missiles?.OnStream(at) == true;
        _missile.See(missile, at, said, called);

        if (ship is not null)
        {
            _hit.See(Lit(frame.Text("vehicle.state.annunciators.hit")), at, said);

            // Held before it counts: one reading inside is as likely a radar blip as a dive,
            // and the same reading looked at again is still one reading.
            var radar = frame.Float("vehicle.state.flight.instruments.radar_altitude");
            var closing = TerrainCloses(radar,
                frame.Float("vehicle.state.flight.instruments.vertical_speed_indicator"), frame.Bool("vehicle.state.flight.state.is_landed"));
            if (!closing)
            {
                _terrainFrom = null;
                _terrainProven = false;
            }
            else if (_terrainFrom is not { } from || radar!.Value > from.Last)
            {
                _terrainFrom = (at, radar!.Value, radar.Value);
            }
            else if (radar.Value < from.Last)
            {
                _terrainFrom = (from.Since, from.First, radar.Value);
                var held = at - from.Since;
                _terrainProven |= held >= TerrainHold
                    && from.First - radar.Value >= TerrainSink / 2f * (float)held.TotalSeconds;
            }
            _terrain.See(_terrainProven, at, said);

            // Only from a value that arrived. A missing one could be an empty
            // tank the game left out as 0, but it is as likely a vehicle with
            // no hydrogen at all, and a false "Hydrogen low" in every ground
            // vehicle would teach the pilot to ignore the real one. An empty
            // tank was said at 20% on its way down.
            if (frame.Float("vehicle.state.health") is { } hull)
            {
                if (hull > 1.0001f) _hullPoints = true;
                if (!_hullPoints && !_hullSaid && hull < HullLow)
                {
                    _hullSaid = true;
                    said.Add(new CombatCallout(at, HullKind, HullText));
                }
                else if (_hullSaid && hull > HullRearm)
                {
                    _hullSaid = false;
                }
            }

            _decoys.See(frame, at, said);
            _noise.See(frame, at, said);

            if (frame.Float("vehicle.state.flight.instruments.hydrogen_fuel") is { } hydrogen)
            {
                if (!_fuelSaid && hydrogen < ReadingLevels.HydrogenLow)
                {
                    _fuelSaid = true;
                    said.Add(new CombatCallout(at, FuelKind, FuelText));
                }
                else if (_fuelSaid && hydrogen > FuelRearm)
                {
                    _fuelSaid = false;
                }
            }

            // Quantum fuel (1.4.9), as hydrogen: only from a value that came.
            // 4.10.3 never sent it (docs/telemetry.md), so there this is silent.
            if (frame.Float("vehicle.state.flight.instruments.quantum_fuel") is { } quantum)
            {
                if (!_quantumFuelSaid && quantum < ReadingLevels.QuantumFuelLow)
                {
                    _quantumFuelSaid = true;
                    said.Add(new CombatCallout(at, QuantumFuelKind, _quantumFuelPick.Pick(CalloutLines.QuantumFuelLow, Playful)));
                }
                else if (_quantumFuelSaid && quantum > QuantumFuelRearm)
                {
                    _quantumFuelSaid = false;
                }
            }

            Arrival(frame, at, said);
        }

        Crime(frame, at, said);
        Armistice(frame, at, said);
        ContractEnding(frame, at, contract, said);

        if (frame.Float("actor.vitals.oxygen.max") is > 0f and var max)
        {
            var oxygen = (frame.Float("actor.vitals.oxygen.current") ?? 0f) / max;
            if (!_oxygenSaid && oxygen < ReadingLevels.OxygenLow)
            {
                _oxygenSaid = true;
                said.Add(new CombatCallout(at, OxygenKind, OxygenLines[_oxygenNext]));
                _oxygenNext = (_oxygenNext + 1) % OxygenLines.Length;
            }
            else if (_oxygenSaid && oxygen > OxygenRearm)
            {
                _oxygenSaid = false;
            }
        }

        _hydration.See(frame, at, said);
        _nutrition.See(frame, at, said);
        return said;
    }

    /// <summary>
    /// Crime stat up, or back to none (1.4.9). types.proto: the rating "in
    /// the jurisdiction the player is in", so crossing into another
    /// jurisdiction changes the figure with nothing done; that is taken in
    /// silently, as is the first figure seen. Zero is never sent, so a frame
    /// with the pilot in it and no figure is zero - a frame without the pilot
    /// says nothing.
    /// </summary>
    private void Crime(TelemetryFrame frame, DateTimeOffset at, List<CombatCallout> said)
    {
        if (!frame.Sections.Contains("actor.state")) return;
        var level = frame.Long("actor.state.crime_stat") ?? 0;
        var law = frame.Text("actor.state.location.jurisdiction.id") ?? frame.Text("actor.state.location.jurisdiction.display_name");
        if (_crime is { } was && was.Law == law)
        {
            if (level > was.Level)
                said.Add(new CombatCallout(at, CrimeKind, _crimePick.Pick(CalloutLines.CrimeUp[(int)Math.Clamp(level, 1, 5)], Playful)));
            else if (level == 0 && was.Level > 0)
                said.Add(new CombatCallout(at, CrimeKind, _clearPick.Pick(CalloutLines.CrimeCleared, Playful)));
        }
        _crime = (level, law);
    }

    /// <summary>
    /// Into an armistice zone (1.4.9), once the pilot has been outside one for
    /// <see cref="ArmisticeRearm"/>: spawning in a station is not entering it,
    /// and a zone's edge flown along is one call. Protobuf never sends the
    /// false, so outside is a frame with the pilot in it and no flag.
    /// </summary>
    private void Armistice(TelemetryFrame frame, DateTimeOffset at, List<CombatCallout> said)
    {
        if (!frame.Sections.Contains("actor.state")) return;
        if (frame.Bool("actor.state.location.armistice_zone"))
        {
            if (!_inArmistice && _outsideSince is { } since && at - since >= ArmisticeRearm)
                said.Add(new CombatCallout(at, ArmisticeKind, _armisticePick.Pick(CalloutLines.Armistice, Playful)));
            _inArmistice = true;
            _outsideSince = null;
            return;
        }
        _inArmistice = false;
        _outsideSince ??= at;
    }

    /// <summary>
    /// A quantum jump that arrived (1.4.9): TRAVELING given up with the ETA
    /// last seen at <see cref="ArrivalEtaSeconds"/> or under. Said on the
    /// state after, which the SDK calls COOLDOWN or IDLE.
    /// </summary>
    private void Arrival(TelemetryFrame frame, DateTimeOffset at, List<CombatCallout> said)
    {
        var state = frame.Text("vehicle.state.quantum_travel.state");
        if (state == "TRAVELING")
        {
            _travelling = true;
            if (frame.Float("vehicle.state.quantum_travel.eta_seconds") is { } eta) _lastEta = eta;
            return;
        }
        // The drive's block missing is no news: it may be a frame without the vehicle's state.
        if (state is null || !_travelling) return;
        if (_lastEta is <= ArrivalEtaSeconds)
            said.Add(new CombatCallout(at, ArrivalKind, _arrivalPick.Pick(CalloutLines.QuantumArrival, Playful)));
        _travelling = false;
        _lastEta = null;
    }

    /// <summary>
    /// The tracked contract inside <see cref="ContractWarning"/> of timing
    /// out (1.4.9), once per contract and deadline. Measured against the
    /// frame's game clock, which the deadline is set on, when the frame has
    /// one; this PC's clock otherwise.
    /// </summary>
    private void ContractEnding(TelemetryFrame frame, DateTimeOffset at, TrackedContract? contract, List<CombatCallout> said)
    {
        if (contract?.EndsAt is not { } ends) return;
        var now = frame.Long("header.game_time_unix_ms") is { } ms and > 0 ? DateTimeOffset.FromUnixTimeMilliseconds(ms) : at;
        var left = ends - now;
        var key = (contract.Id ?? contract.Title, ends);
        if (left <= TimeSpan.Zero || left > ContractWarning || _contractSaid == key) return;
        _contractSaid = key;
        said.Add(new CombatCallout(at, ContractEndingKind, _contractPick.Pick(CalloutLines.ContractEnding, Playful)));
    }

    /// <summary>
    /// The suit check from the live snapshot (1.2.78): "cold" or "hot" is said
    /// once, and again only after the air has been back within range for
    /// <see cref="SuitRearm"/>, so stepping in and out of a doorway is one call.
    /// No verdict (no suit known, no reading) changes nothing.
    /// </summary>
    public IReadOnlyList<CombatCallout> SeeSuit(string? verdict, DateTimeOffset at)
    {
        if (verdict is "cold" or "hot")
        {
            _suitOkSince = null;
            if (_suitSaid) return [];
            _suitSaid = true;
            var line = verdict == "cold" ? ColdLines[_coldNext++ % ColdLines.Length] : HotLines[_hotNext++ % HotLines.Length];
            return [new CombatCallout(at, SuitKind, line)];
        }
        if (verdict == "ok")
        {
            _suitOkSince ??= at;
            if (_suitSaid && at - _suitOkSince >= SuitRearm) _suitSaid = false;
        }
        return [];
    }

    private const string MissileLight = "vehicle.state.annunciators.misl";

    /// <summary>
    /// Whether this frame can be relied on for an incoming missile, so the
    /// screen need not be read for one: a ship, and its MISL light working.
    /// </summary>
    /// <remarks>
    /// A light that is OFF, missing or at a level this build does not know is
    /// not one that would warn. The cooling light read OFF for the whole of the
    /// 2026-12-19 evening, so OFF is not only a ship without power.
    /// </remarks>
    public static bool CarriesMissile(TelemetryFrame? frame) =>
        frame?.Text("vehicle.state.name") is not null
        && frame.Text(MissileLight) is { } light && (light == "NOMINAL" || Lit(light));

    /// <summary>Any lit level, steady or flashing, minor or major.</summary>
    public static bool Lit(string? state) => state is not null && state.StartsWith("MINOR", StringComparison.Ordinal)
        || state is not null && state.StartsWith("MAJOR", StringComparison.Ordinal);

    /// <summary>
    /// Hydration or nutrition: the game counts each down from 100 (its
    /// <c>thirst</c> and <c>hunger</c> are how full, not how thirsty), so low
    /// is a small fraction of max. Eating or drinking puts it back to 100,
    /// which re-arms it, and the next call is the next line.
    /// </summary>
    private sealed class Need(string kind, string[] lines, string path)
    {
        private bool _said;
        private int _next;

        public void See(TelemetryFrame frame, DateTimeOffset at, List<CombatCallout> said)
        {
            if (frame.Float(path + ".max") is not (> 0f and var max))
                return;
            var left = (frame.Float(path + ".current") ?? 0f) / max;
            if (!_said && left < ReadingLevels.FoodLow)
            {
                _said = true;
                said.Add(new CombatCallout(at, kind, lines[_next]));
                _next = (_next + 1) % lines.Length;
            }
            else if (_said && left > FoodRearm)
            {
                _said = false;
            }
        }
    }

    /// <summary>
    /// Decoys or noise left: said once when the count falls to
    /// <see cref="ReadingLevels.CountermeasuresLow"/>, and again only after it has been
    /// above it, which in practice is a resupply.
    /// </summary>
    /// <remarks>
    /// Armed only once this ship has been seen carrying more than the line. A
    /// ship whose whole load is two noise charges would otherwise be told it
    /// was low on every spawn, and a call that is always there is one the
    /// pilot learns to ignore. A type the frame does not list says nothing; an
    /// entry with its amount left out is proto3's zero, and counts as none.
    /// </remarks>
    private sealed class Stock(string type, string text)
    {
        private bool _armed, _said;

        public void Reset() => _armed = _said = false;

        public void See(TelemetryFrame frame, DateTimeOffset at, List<CombatCallout> said)
        {
            if (SeatNow.Countermeasure(frame, type) is not { } left)
                return;
            if (left > ReadingLevels.CountermeasuresLow)
            {
                _armed = true;
                _said = false;
            }
            else if (_armed && !_said)
            {
                _said = true;
                said.Add(new CombatCallout(at, CountermeasureKind, text));
            }
        }
    }

    /// <summary>A warning light: said when it comes on, re-armed once it has been dark for a while.</summary>
    private sealed class Lamp(string kind, string text, TimeSpan rearm)
    {
        private bool _said;
        private DateTimeOffset? _darkSince;

        /// <param name="called">Someone else has said it: taken as said, in silence.</param>
        public void See(bool lit, DateTimeOffset at, List<CombatCallout> said, bool called = false)
        {
            if (lit)
            {
                _darkSince = null;
                if (_said) return;
                _said = true;
                if (!called) said.Add(new CombatCallout(at, kind, text));
                return;
            }

            _darkSince ??= at;
            if (_said && at - _darkSince >= rearm)
                _said = false;
        }
    }
}
