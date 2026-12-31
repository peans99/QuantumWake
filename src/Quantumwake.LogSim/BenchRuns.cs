using System.Diagnostics;

namespace Quantumwake.LogSim;

/// <summary>One moment of a run: when it falls (run seconds at 1x), what it is called, and what it does.</summary>
internal sealed record RunStep(double At, string Title, Action<RunScope> Do);

/// <summary>A scenario played live: steps on a clock, writing Game.log and steering the telemetry together.</summary>
internal sealed record RunDefinition(string Name, string Title, string Description, IReadOnlyList<RunStep> Steps)
{
    /// <summary>Seconds at 1x from start to the last step.</summary>
    public double Length => Steps[^1].At;
}

/// <summary>What a step may touch: the log through the bench, the telemetry through the mock.</summary>
/// <remarks>
/// Every value a step holds is remembered here, so stopping the run lets go of
/// exactly those and nothing the page held on its own.
/// </remarks>
internal sealed class RunScope(Bench bench, TelemetryMock mock, BenchRuns.Active active)
{
    private readonly List<string> _did = [];

    internal IReadOnlyList<string> Did => _did;

    /// <summary>Shared between a run's steps: the ship numbered at take-off is the one that arrives.</summary>
    public Dictionary<string, string> Bag => active.Bag;

    public Bench Bench => bench;

    /// <summary>Writes the step's lines so the last lands now, with the bench's carried numbering.</summary>
    public void Log(Action<ScenarioRunner.ScenarioContext> lines, string what)
    {
        var n = bench.Inject(lines);
        _did.Add($"{what} (+{n} log lines)");
    }

    public void Hold(string what, params (string Path, object Value)[] values)
    {
        mock.Hold(values.ToDictionary(v => v.Path, v => v.Value));
        lock (active.Held)
            foreach (var (path, _) in values)
                active.Held.Add(path);
        _did.Add(what);
    }

    public void Release(params string[] paths)
    {
        mock.Release(paths);
        lock (active.Held)
            foreach (var path in paths)
                active.Held.Remove(path);
    }

    /// <summary>Notes something the step did that wrote nothing and held nothing, such as letting go.</summary>
    public void Note(string what) => _did.Add(what);

    public void Event(string type)
    {
        mock.Event(type);
        _did.Add($"telemetry event {type}");
    }

    /// <summary>
    /// Plays the made-up sortie from one of its seconds to another at the
    /// run's speed, then holds there: the ship's flight between two log lines.
    /// </summary>
    public void Fly(double from, double to, string what)
    {
        active.Segment = new BenchRuns.Segment(active.CurrentStepAt, from, to);
        _did.Add(what);
    }

    /// <summary>Where the page says the log has the pilot: the run's own name for it, Port Tressler rather than microTech LEO.</summary>
    public void Arrived(string name) => bench.Arrived(name);
}

/// <summary>
/// The test bench's live scenarios (1.2.89): a story played on a clock, its
/// Game.log lines written as they happen and the telemetry flown alongside, so
/// the app reacts the way it would to an evening in the game.
/// </summary>
/// <remarks>
/// <para>
/// The Stories list writes a whole scenario at once, which tests what the app
/// makes of a finished log but not what it does while one grows: the Now page
/// following a jump, a callout on a missile, the wallet moving on a sale. A run
/// writes each step at its moment, stamped now, through the same
/// <see cref="Bench.Inject"/> as the stories, so notification and ship numbers
/// carry on from whatever was played before.
/// </para>
/// <para>
/// The telemetry is the 130-second sortie, paused and moved by the run rather
/// than left on its own clock: a run at 10x flies the take-off ten times as
/// fast, and a jump of thirty run-seconds holds the ship in space instead of
/// letting the loop land it. Starting a run clears what the page held, so the
/// app sees the run's flight; stopping it lets go of what the run held and
/// hands the sortie back to its loop. A run that finishes stays where it ended
/// until stopped, as a game left running would.
/// </para>
/// </remarks>
internal sealed class BenchRuns(Bench bench, TelemetryMock mock) : IAsyncDisposable
{
    internal sealed record Segment(double StartedAt, double From, double To);

    internal sealed class Active(RunDefinition run, double speed, bool repeat)
    {
        public RunDefinition Run { get; } = run;
        public double Speed { get; set; } = speed;
        /// <summary>Starts again from the first step when the last is done, until stopped (1.2.107).</summary>
        public bool Repeat { get; set; } = repeat;
        public int Lap { get; set; } = 1;
        public double Seconds { get; set; }
        public bool Paused { get; set; }
        public bool Finished { get; set; }
        public string? Problem { get; set; }
        public int Next { get; set; }
        public double CurrentStepAt { get; set; }
        public Segment? Segment { get; set; }
        public HashSet<string> Held { get; } = new(StringComparer.Ordinal);
        public Dictionary<string, string> Bag { get; } = new(StringComparer.Ordinal);
        public List<object> Done { get; } = [];
        public CancellationTokenSource Stop { get; } = new();
        public Task? Loop { get; set; }
    }

    public const double MinSpeed = 0.25, MaxSpeed = 100;

    private readonly Lock _gate = new();
    private Active? _active;

    public static IReadOnlyList<RunDefinition> All { get; } = BenchRunCatalogue.Build();

    public static RunDefinition? Find(string name) =>
        All.FirstOrDefault(r => r.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public void Start(RunDefinition run, double speed, bool repeat = false)
    {
        Stop();
        var active = new Active(run, Math.Clamp(speed, MinSpeed, MaxSpeed), repeat);
        // A clean slate: what the page held would fight the run's flight.
        mock.Clear();
        mock.Pause(true);
        lock (_gate) _active = active;
        active.Loop = Task.Run(() => Loop(active, active.Stop.Token));
    }

    public void Pause(bool paused)
    {
        lock (_gate)
            if (_active is { Finished: false } a)
                a.Paused = paused;
    }

    /// <summary>Turns looping on or off for the run playing; a finished run is not woken by it.</summary>
    public void Repeat(bool repeat)
    {
        lock (_gate)
            if (_active is { Finished: false } a)
                a.Repeat = repeat;
    }

    public void Speed(double speed)
    {
        lock (_gate)
            if (_active is { } a)
                a.Speed = Math.Clamp(speed, MinSpeed, MaxSpeed);
    }

    /// <summary>Ends the run, lets go of every value it held, and hands the sortie back to its own clock.</summary>
    public void Stop()
    {
        Active? a;
        lock (_gate) { a = _active; _active = null; }
        if (a is null) return;
        a.Stop.Cancel();
        try { a.Loop?.Wait(TimeSpan.FromSeconds(5)); } catch (AggregateException) { }
        string[] held;
        lock (a.Held) held = [.. a.Held];
        mock.Release(held);
        mock.Pause(false);
    }

    private async Task Loop(Active a, CancellationToken stop)
    {
        var last = Stopwatch.GetTimestamp();
        try
        {
            while (!stop.IsCancellationRequested)
            {
                var now = Stopwatch.GetTimestamp();
                double seconds;
                lock (_gate)
                {
                    if (!a.Paused)
                        a.Seconds = Math.Min(a.Run.Length, a.Seconds + Stopwatch.GetElapsedTime(last, now).TotalSeconds * a.Speed);
                    seconds = a.Seconds;
                }
                last = now;

                while (a.Next < a.Run.Steps.Count && a.Run.Steps[a.Next].At <= seconds && !stop.IsCancellationRequested)
                {
                    var step = a.Run.Steps[a.Next];
                    a.CurrentStepAt = step.At;
                    var scope = new RunScope(bench, mock, a);
                    step.Do(scope);
                    lock (_gate)
                    {
                        a.Done.Add(new { at = step.At, step = step.Title, did = scope.Did });
                        a.Next++;
                    }
                }

                if (a.Segment is { } s)
                    mock.Seek(Math.Min(s.To, s.From + Math.Max(0, seconds - s.StartedAt)));

                if (a.Next >= a.Run.Steps.Count)
                {
                    bool again;
                    lock (_gate) again = a.Repeat;
                    if (!again)
                    {
                        lock (_gate) a.Finished = true;
                        return;
                    }
                    NextLap(a);
                }
                await Task.Delay(40, stop);
            }
        }
        catch (OperationCanceledException) { }
        catch (Exception e) when (e is IOException or ArgumentException or InvalidOperationException)
        {
            lock (_gate) { a.Problem = e.Message; a.Finished = true; }
        }
    }

    /// <summary>
    /// Puts a looping run back at its first step. What the lap held is let go,
    /// so a value held near the end (a dead pilot's health) does not sit over
    /// the next lap's flight, and the bag is emptied so each lap's contract
    /// has an id of its own rather than completing the last lap's again.
    /// </summary>
    private void NextLap(Active a)
    {
        string[] held;
        lock (a.Held) { held = [.. a.Held]; a.Held.Clear(); }
        mock.Release(held);
        lock (_gate)
        {
            a.Bag.Clear();
            a.Done.Clear();
            a.Segment = null;
            a.Seconds = 0;
            a.Next = 0;
            a.CurrentStepAt = 0;
            a.Lap++;
        }
    }

    public object State()
    {
        lock (_gate)
        {
            if (_active is not { } a) return new { running = false };
            return new
            {
                running = !a.Finished,
                name = a.Run.Name,
                title = a.Run.Title,
                speed = a.Speed,
                loop = a.Repeat,
                lap = a.Lap,
                paused = a.Paused,
                finished = a.Finished,
                problem = a.Problem,
                seconds = Math.Round(a.Seconds, 1),
                length = a.Run.Length,
                step = a.Next,
                steps = a.Run.Steps.Count,
                next = a.Next < a.Run.Steps.Count ? a.Run.Steps[a.Next].Title : null,
                held = a.Held.Count,
                done = a.Done.ToArray(),
            };
        }
    }

    public async ValueTask DisposeAsync()
    {
        Active? a;
        lock (_gate) { a = _active; _active = null; }
        if (a is null) return;
        a.Stop.Cancel();
        if (a.Loop is { } loop)
            try { await loop; } catch (OperationCanceledException) { }
    }
}

/// <summary>The runs on offer. Log shapes are the scenarios' own; the flight is <see cref="TelemetryFlight"/>'s.</summary>
internal static class BenchRunCatalogue
{
    private const string Balance = "actor.state.uec_balance";
    private const string Health = "actor.vitals.health.current";
    private const string Quantainium = "bde5a2c8-2ef4-46ac-9403-2fcb79e4016c";
    private const string Thirst = "actor.vitals.thirst.current", Hunger = "actor.vitals.hunger.current";
    private const string Oxygen = "actor.vitals.oxygen.current", BodyTemperature = "actor.vitals.body_temperature.current";
    private const string Outside = "actor.environment.external_temperature", Breathable = "actor.environment.breathable_atmosphere";
    private const string NightVision = "vehicle.state.flight.settings.flight_light_amplification", Lights = "vehicle.state.lights_enabled";
    private const string Gimbals = "weapons.settings.gimbals_locked", ShieldPower = "vehicle.state.power.shield_generators";
    private const string Hydrogen = "vehicle.state.flight.instruments.hydrogen_fuel", Boost = "vehicle.state.flight.instruments.boost.reserves";
    private const string HeartRate = "actor.vitals.heart_rate", Locomotion = "actor.state.locomotion";
    private const string DoorsOpen = "vehicle.state.doors.open_state", DoorsLock = "vehicle.state.doors.lock_state";
    private const string Coupled = "vehicle.state.flight.settings.ifcs_coupled.active";
    private const string Power = "vehicle.state.power.", Lamp = "vehicle.state.annunciators.";
    private const string Laranite = "7f4599b0-a2b2-4178-8c7e-13292054ab20", Agricium = "dc6fbcbb-5990-4ed5-82ee-93152dab7845",
        ProcessedFood = "accacd33-3a1a-4ec7-8b4a-14b9f028047c";

    /// <summary>
    /// A real Bounty Hunters Guild contract, as it was logged on this machine
    /// on 2026-06-02 (Game Build 11875683): generator, contract, definition id
    /// and the accept, objective and complete notifications, word for word.
    /// </summary>
    private const string BountyTitle = "Verified Bounty: Hank Marlow | Low-Risk Target (Single Seater Craft, Average Support) : ";

    /// <summary>The four guns the sortie fits, powered and ready or not, for the drill's weapons step.</summary>
    private static (string Path, object Value)[] Guns(bool on) =>
        [.. Enumerable.Range(0, 4).SelectMany(i => new (string, object)[]
        {
            ($"weapons.weapons[{i}].is_powered", on), ($"weapons.weapons[{i}].ready_to_fire", on),
        })];

    private static string[] GunPaths() =>
        [.. Enumerable.Range(0, 4).SelectMany(i => new[] { $"weapons.weapons[{i}].is_powered", $"weapons.weapons[{i}].ready_to_fire" })];

    /// <summary>Seated, powered and off the pad, out to space: the first leg of every flight here.</summary>
    private static RunStep LiftOff(double at) => new(at, "Seated, power on, lift off", r =>
        r.Fly(TelemetryFlight.Seat - 0.1, TelemetryFlight.Space + 6, "telemetry: seat, power, lift-off, gear up, out to space"));

    /// <summary>Approach, gear down, touchdown and out of the seat, on arriving somewhere with a pad.</summary>
    private static void Land(RunScope r) =>
        r.Fly(TelemetryFlight.Approach - 0.1, TelemetryFlight.LeaveSeat + 1, "telemetry: approach, gear down, touchdown, out of the seat");

    private static RunStep Trade(double at, string title, string commodity, decimal price, int scu, bool sell, long balance) => new(at, title, r =>
    {
        r.Log(c => c.Log.CommodityTrade(c.Now, c.Geid, price, scu, commodity, sell, sell ? "ResourceContainer" : "Location"),
            $"{(sell ? "sold" : "bought")} {scu} SCU for {price:N0}");
        r.Hold($"telemetry: balance {balance:N0}", (Balance, balance));
    });

    /// <summary>
    /// The ship the telemetry flies, by the same name and number, so the
    /// log's quantum lines and the stream agree on what the pilot is in.
    /// </summary>
    private const string Ship = "ANVL_Hornet_F7C_Mk2_9000000001", ShipEntity = "9000000001";

    /// <summary>A contract id of the run's own, so a run played twice, or after the stories, is a new contract.</summary>
    private static string Mission(RunScope r)
    {
        if (!r.Bag.TryGetValue("mission", out var id))
            r.Bag["mission"] = id = Guid.NewGuid().ToString();
        return id;
    }

    /// <summary>What a death leaves in the log now that no line names one: the kit on the body, all in one moment.</summary>
    private static void Corpse(ScenarioRunner.ScenarioContext c)
    {
        c.Log.CorpseItem(c.Now, "behr_rifle_ballistic_01", "Body_ItemPort");
        c.Log.CorpseItem(c.Now, "medpen_hemozal", "Armor_ItemPort");
    }

    private static RunStep JumpOut(double at, string fromName, string toId, string toName) => new(at, $"Quantum jump to {toName}", r =>
        r.Log(c =>
        {
            c.Log.QuantumTarget(c.Now, Ship, ShipEntity, toId);
            c.Log.RouteWithOrigin(c.Now.AddMilliseconds(500), Ship, ShipEntity, fromName, toId);
        }, $"route plotted {fromName} → {toName}"));

    private static RunStep Arrive(double at, string id, string name, Action<RunScope>? also = null) => new(at, $"Arrive at {name}", r =>
    {
        r.Log(c =>
        {
            c.Log.VehicleRelease(c.Now, c.Geid, Ship, ShipEntity);
            c.Location(id);
        }, $"arrived at {name}");
        r.Arrived(name);
        also?.Invoke(r);
    });

    public static IReadOnlyList<RunDefinition> Build() =>
    [
        new("combat-sortie", "Combat sortie",
            "Take a Covalex recovery at New Babbage, lift off, jump to microTech L1, fight off a pirate (missile lock, hits, a kill), jump home, land and get paid.",
            [
                new(0, "On foot at New Babbage", r =>
                {
                    r.Log(c => c.Location("Stanton4_NewBabbage"), "location New Babbage");
                    r.Arrived("New Babbage");
                    r.Fly(TelemetryFlight.Spawn - 0.1, TelemetryFlight.Seat - 0.5, "telemetry: spawned, walking to the ship");
                }),
                new(6, "Contract accepted", r => r.Log(c =>
                {
                    var mission = Mission(r);
                    c.Log.ContractMarker(c.Now, mission, "Covalex_RecoverCargo", "Covalex_Stanton_VeryHard_RecoverCargo",
                        "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", "99999999-8888-7777-6666-555555555555");
                    c.Log.Notification(c.Now.AddSeconds(1), "Contract Accepted: Bulk Covalex Shipment Needs Recovering:", c.NextNotificationId(), mission);
                    c.Log.MissionObjective(c.Now.AddSeconds(1), mission, "pickup_crate_0", "MISSION_OBJECTIVE_STATE_INPROGRESS");
                }, "Covalex recovery accepted")),
                new(22, "Seated, power on, lift off", r =>
                    r.Fly(TelemetryFlight.Seat - 0.1, TelemetryFlight.Space + 6, "telemetry: seat, power, lift-off, gear up, out to space")),
                JumpOut(60, "New Babbage", "RR_MIC_L1", "microTech L1"),
                Arrive(90, "RR_MIC_L1", "microTech L1"),
                new(94, "Missile lock, taking hits", r =>
                    r.Fly(TelemetryFlight.Missile - 0.1, TelemetryFlight.Recoupled, "telemetry: missile lock (MISL), hits (HIT, SHLD), decoupled")),
                new(104, "Pirate destroyed", r => r.Log(c =>
                {
                    c.Log.ActorDeath(c.Now, "AI_CRIM_Gunner_Medium_02", c.Handle,
                        "klwe_laser_repeater_s3", "Combat", "Stanton_MicroTech_L1", "41101", "41102");
                    c.Log.VehicleDestruction(c.Now.AddMilliseconds(150), "DRAK_Cutlass_Black", "AI_CRIM_Gunner_Medium_02",
                        c.Handle, 0, 2, "Combat", "7100101");
                }, "kill and destroyed Cutlass")),
                new(116, "Cargo recovered", r => r.Log(c =>
                    c.Log.MissionObjective(c.Now, Mission(r), "pickup_crate_0", "MISSION_OBJECTIVE_STATE_COMPLETED"),
                    "pickup step complete")),
                JumpOut(122, "microTech L1", "Stanton4_NewBabbage", "New Babbage"),
                Arrive(152, "Stanton4_NewBabbage", "New Babbage", r =>
                    r.Fly(TelemetryFlight.Approach - 0.1, TelemetryFlight.Paid + 1, "telemetry: approach, gear down, touchdown, out of the seat, +45,000 balance")),
                new(176, "Contract complete, paid", r => r.Log(c =>
                {
                    var mission = Mission(r);
                    c.Log.MissionObjective(c.Now, mission, "deliver_crate_0", "MISSION_OBJECTIVE_STATE_COMPLETED");
                    c.Log.MissionEnded(c.Now.AddMilliseconds(20), mission, "MISSION_STATE_COMPLETED", "Complete", handle: c.Handle, geid: c.Geid);
                    c.Log.Notification(c.Now.AddMilliseconds(24), "Contract Complete: Bulk Covalex Shipment Needs Recovering: ", c.NextNotificationId(), mission);
                }, "contract complete")),
                new(184, "Done", _ => { }),
            ]),

        new("cargo-haul", "Cargo haul",
            "Buy 16 SCU of Quantainium at New Babbage, fly it to Port Tressler and sell it; the wallet in telemetry follows each receipt.",
            [
                new(0, "On foot at New Babbage", r =>
                {
                    r.Log(c => c.Location("Stanton4_NewBabbage"), "location New Babbage");
                    r.Arrived("New Babbage");
                    r.Hold("telemetry: balance 1,250,000", (Balance, TelemetryFlight.Balance));
                    r.Fly(TelemetryFlight.Spawn - 0.1, TelemetryFlight.Seat - 0.5, "telemetry: spawned, walking to the ship");
                }),
                new(10, "Bought 16 SCU Quantainium", r =>
                {
                    r.Log(c => c.Log.CommodityTrade(c.Now, c.Geid, 9_600m, 16, Quantainium, false, "Location"), "bought 16 SCU for 9,600");
                    r.Hold("telemetry: balance −9,600", (Balance, TelemetryFlight.Balance - 9_600));
                }),
                new(22, "Seated, power on, lift off", r =>
                    r.Fly(TelemetryFlight.Seat - 0.1, TelemetryFlight.Space + 6, "telemetry: seat, power, lift-off, gear up, out to space")),
                JumpOut(60, "New Babbage", "RR_MIC_LEO", "Port Tressler"),
                Arrive(90, "RR_MIC_LEO", "Port Tressler", r =>
                    r.Fly(TelemetryFlight.Approach - 0.1, TelemetryFlight.LeaveSeat + 1, "telemetry: approach, gear down, docked, out of the seat")),
                new(118, "Sold 16 SCU Quantainium", r =>
                {
                    r.Log(c => c.Log.CommodityTrade(c.Now, c.Geid, 12_480m, 16, Quantainium, true, "ResourceContainer"), "sold 16 SCU for 12,480");
                    r.Hold("telemetry: balance +12,480", (Balance, TelemetryFlight.Balance - 9_600 + 12_480));
                }),
                new(126, "Done", _ => { }),
            ]),

        new("shot-down", "Shot down",
            "Lift off from New Babbage, take a missile and hits, lose the ship and go down, die, and wake in a medical bed at New Babbage.",
            [
                new(0, "On foot at New Babbage", r =>
                {
                    r.Log(c => c.Location("Stanton4_NewBabbage"), "location New Babbage");
                    r.Arrived("New Babbage");
                    r.Fly(TelemetryFlight.Spawn - 0.1, TelemetryFlight.Seat - 0.5, "telemetry: spawned, walking to the ship");
                }),
                new(22, "Seated, power on, lift off", r =>
                    r.Fly(TelemetryFlight.Seat - 0.1, TelemetryFlight.Space + 6, "telemetry: seat, power, lift-off, gear up, out to space")),
                new(62, "Missile lock, taking hits", r =>
                    r.Fly(TelemetryFlight.Missile - 0.1, TelemetryFlight.Decoupled, "telemetry: missile lock (MISL), hits (HIT, SHLD)")),
                new(72, "Hull breached, pilot hurt", r =>
                    r.Hold("telemetry: health 35, HIT and PWR lit",
                        (Health, 35f), ("vehicle.state.annunciators.hit", "MAJOR_FLASHING"), ("vehicle.state.annunciators.pwr", "MAJOR_ON"))),
                new(76, "Ship destroyed, downed", r =>
                {
                    r.Log(c => c.Log.VehicleDestruction(c.Now, Ship, c.Handle,
                        "AI_CRIM_Gunner_Medium_02", 0, 2, "Combat", ShipEntity), "own Hornet destroyed");
                    r.Hold("telemetry: health 5", (Health, 5f));
                    r.Event("ACTOR_DOWNED");
                    r.Log(c => c.Log.Incapacitated(c.Now, c.NextNotificationId()), "incapacitated");
                }),
                new(84, "Dead", r =>
                {
                    r.Log(c => c.Log.ActorDeath(c.Now, c.Handle, "AI_CRIM_Gunner_Medium_02",
                        "klwe_laser_repeater_s3", "Combat", "Stanton4", "41201", "41202"), "player death");
                    r.Hold("telemetry: health 0", (Health, 0f));
                    r.Event("ACTOR_DEAD");
                }),
                new(100, "Respawned in a medical bed", r =>
                {
                    r.Release(Health, "vehicle.state.annunciators.hit", "vehicle.state.annunciators.pwr");
                    r.Event("ACTOR_RESPAWN");
                    r.Fly(TelemetryFlight.Spawn + 2, TelemetryFlight.Spawn + 10, "telemetry: on foot again, health back");
                    r.Log(c =>
                    {
                        c.Location("Stanton4_NewBabbage");
                        c.Notify("Medical Bed: The bed has restored your health and reset your BDL.");
                    }, "woke at New Babbage, medical bed");
                    r.Arrived("New Babbage");
                }),
                new(112, "Done", _ => { }),
            ]),

        new("two-deaths", "Two deaths, as the game sent them",
            "The two real deaths of 2026-12-29, in the frames and log lines they came in: leaving the seat, dead and downed in one frame, the corpse in the log 30 s later, awake with no respawn event; then a second death with no downed event.",
            [
                new(0, "On foot at New Babbage", r =>
                {
                    r.Log(c => c.Location("Stanton4_NewBabbage"), "location New Babbage");
                    r.Arrived("New Babbage");
                    r.Fly(TelemetryFlight.Spawn - 0.1, TelemetryFlight.Seat - 0.5, "telemetry: spawned, on foot");
                }),
                new(10, "Dead and downed in one frame", r =>
                {
                    r.Hold("telemetry: health 0", (Health, 0f));
                    r.Event("ACTOR_LEAVE_SEAT");
                    r.Event("ACTOR_DEAD");
                    r.Event("ACTOR_DOWNED");
                    r.Log(c => c.Log.Incapacitated(c.Now, c.NextNotificationId()), "incapacitated");
                }),
                new(40, "The log's corpse, 30 s on", r => r.Log(Corpse, "corpse items recovered")),
                new(52, "Awake, and no event says so", r =>
                {
                    r.Release(Health);
                    r.Log(c => c.Location("Stanton4_NewBabbage"), "woke at New Babbage");
                }),
                new(110, "Dead again, with no downed event", r =>
                {
                    r.Hold("telemetry: health 0", (Health, 0f));
                    r.Event("ACTOR_LEAVE_SEAT");
                    r.Event("ACTOR_DEAD");
                }),
                new(140, "The log's corpse, 30 s on", r => r.Log(Corpse, "corpse items recovered")),
                new(167, "Awake again", r =>
                {
                    r.Release(Health);
                    r.Log(c => c.Location("Stanton4_NewBabbage"), "woke at New Babbage");
                }),
                new(170, "Done", _ => { }),
            ]),

        new("busy-evening", "Busy evening",
            "Everything at once, made to be looped: a contract, a purchase, thirst and hunger, lift-off, a systems check in space (night vision, lights, gimbals, shields), a jump, a missile lock and a two-kill fight with an overheating cooler, hydrogen running low, a jump and a landing at Port Tressler, a sale and the pay, a walk outside without a helmet, then lift-off again, an ambush, death and a medical bed back at New Babbage, where the next lap starts.",
            [
                new(0, "On foot at New Babbage", r =>
                {
                    r.Log(c => c.Location("Stanton4_NewBabbage"), "location New Babbage");
                    r.Arrived("New Babbage");
                    r.Hold("telemetry: balance 1,250,000", (Balance, TelemetryFlight.Balance));
                    r.Fly(TelemetryFlight.Spawn - 0.1, TelemetryFlight.Seat - 0.5, "telemetry: spawned, walking to the ship");
                }),
                new(5, "Contract accepted", r => r.Log(c =>
                {
                    var mission = Mission(r);
                    c.Log.ContractMarker(c.Now, mission, "Covalex_RecoverCargo", "Covalex_Stanton_VeryHard_RecoverCargo",
                        "aaaaaaaa-bbbb-cccc-dddd-eeeeeeeeeeee", "99999999-8888-7777-6666-555555555555");
                    c.Log.Notification(c.Now.AddSeconds(1), "Contract Accepted: Bulk Covalex Shipment Needs Recovering:", c.NextNotificationId(), mission);
                    c.Log.MissionObjective(c.Now.AddSeconds(1), mission, "pickup_crate_0", "MISSION_OBJECTIVE_STATE_INPROGRESS");
                }, "Covalex recovery accepted")),
                new(10, "Bought 16 SCU Quantainium", r =>
                {
                    r.Log(c => c.Log.CommodityTrade(c.Now, c.Geid, 9_600m, 16, Quantainium, false, "Location"), "bought 16 SCU for 9,600");
                    r.Hold("telemetry: balance −9,600", (Balance, TelemetryFlight.Balance - 9_600));
                }),
                new(13, "Thirsty and hungry", r =>
                    r.Hold("telemetry: hydration 18, nutrition 20 (hydration and glucose callouts)", (Thirst, 18f), (Hunger, 20f))),
                new(19, "Ate and drank", r =>
                {
                    r.Release(Thirst, Hunger);
                    r.Note("telemetry: hydration and nutrition back to the script");
                }),
                new(22, "Seated, power on, lift off", r =>
                    r.Fly(TelemetryFlight.Seat - 0.1, TelemetryFlight.Space + 6, "telemetry: seat, power, lift-off, gear up, out to space")),
                new(62, "Systems check: night vision, lights off, gimbals locked", r =>
                    r.Hold("telemetry: night vision on, lights off, gimbals locked",
                        (NightVision, true), (Lights, false), (Gimbals, true))),
                new(68, "Shields down", r =>
                    r.Hold("telemetry: shield generators off, SHLD lit",
                        (ShieldPower, false), ("vehicle.state.annunciators.shld", "MAJOR_ON"))),
                new(74, "Systems back to normal", r =>
                {
                    r.Release(NightVision, Lights, Gimbals, ShieldPower, "vehicle.state.annunciators.shld");
                    r.Note("telemetry: night vision, lights, gimbals and shields back to the script");
                }),
                JumpOut(78, "New Babbage", "RR_MIC_L1", "microTech L1"),
                Arrive(104, "RR_MIC_L1", "microTech L1"),
                new(108, "Missile lock, taking hits", r =>
                    r.Fly(TelemetryFlight.Missile - 0.1, TelemetryFlight.Recoupled, "telemetry: missile lock (MISL), hits (HIT, SHLD), decoupled")),
                new(116, "Cooler overheating", r =>
                    r.Hold("telemetry: COOL and WPN lit",
                        ("vehicle.state.annunciators.cool", "MAJOR_FLASHING"), ("vehicle.state.annunciators.wpn", "MINOR_ON"))),
                new(121, "First pirate destroyed", r => r.Log(c =>
                {
                    c.Log.ActorDeath(c.Now, "AI_CRIM_Gunner_Medium_02", c.Handle,
                        "klwe_laser_repeater_s3", "Combat", "Stanton_MicroTech_L1", "41101", "41102");
                    c.Log.VehicleDestruction(c.Now.AddMilliseconds(150), "DRAK_Cutlass_Black", "AI_CRIM_Gunner_Medium_02",
                        c.Handle, 0, 2, "Combat", "7100101");
                }, "kill and destroyed Cutlass")),
                new(126, "Second pirate destroyed", r => r.Log(c =>
                {
                    c.Log.ActorDeath(c.Now, "AI_CRIM_Pilot_Light_01", c.Handle,
                        "klwe_laser_repeater_s3", "Combat", "Stanton_MicroTech_L1", "41103", "41104");
                    c.Log.VehicleDestruction(c.Now.AddMilliseconds(150), "DRAK_Cutlass_Black", "AI_CRIM_Pilot_Light_01",
                        c.Handle, 0, 2, "Combat", "7100102");
                }, "second kill and destroyed Cutlass")),
                new(130, "Cooler recovered, hydrogen low", r =>
                {
                    r.Release("vehicle.state.annunciators.cool", "vehicle.state.annunciators.wpn");
                    r.Hold("telemetry: hydrogen 15%, boost 20% (hydrogen callout)", (Hydrogen, 0.15f), (Boost, 0.2f));
                }),
                new(136, "Cargo recovered", r => r.Log(c =>
                    c.Log.MissionObjective(c.Now, Mission(r), "pickup_crate_0", "MISSION_OBJECTIVE_STATE_COMPLETED"),
                    "pickup step complete")),
                JumpOut(140, "microTech L1", "RR_MIC_LEO", "Port Tressler"),
                Arrive(166, "RR_MIC_LEO", "Port Tressler", r =>
                    r.Fly(TelemetryFlight.Approach - 0.1, TelemetryFlight.LeaveSeat + 1, "telemetry: approach, gear down, touchdown, out of the seat")),
                new(188, "Refuelled, sold 16 SCU Quantainium", r =>
                {
                    r.Release(Hydrogen, Boost);
                    r.Log(c => c.Log.CommodityTrade(c.Now, c.Geid, 12_480m, 16, Quantainium, true, "ResourceContainer"), "sold 16 SCU for 12,480");
                    r.Hold("telemetry: balance +12,480", (Balance, TelemetryFlight.Balance - 9_600 + 12_480));
                }),
                new(194, "Contract complete, paid", r =>
                {
                    r.Log(c =>
                    {
                        var mission = Mission(r);
                        c.Log.MissionObjective(c.Now, mission, "deliver_crate_0", "MISSION_OBJECTIVE_STATE_COMPLETED");
                        c.Log.MissionEnded(c.Now.AddMilliseconds(20), mission, "MISSION_STATE_COMPLETED", "Complete", handle: c.Handle, geid: c.Geid);
                        c.Log.Notification(c.Now.AddMilliseconds(24), "Contract Complete: Bulk Covalex Shipment Needs Recovering: ", c.NextNotificationId(), mission);
                    }, "contract complete");
                    r.Hold("telemetry: balance +45,000", (Balance, TelemetryFlight.Balance - 9_600 + 12_480 + TelemetryFlight.Payout));
                }),
                new(200, "Outside without a helmet", r =>
                    r.Hold("telemetry: oxygen 15%, −40 °C outside, no air (oxygen callout)",
                        (Oxygen, 0.15f), (Outside, -40f), (BodyTemperature, 34.2f), (Breathable, false))),
                new(210, "Helmet on, back inside", r =>
                {
                    r.Release(Oxygen, Outside, BodyTemperature, Breathable);
                    r.Note("telemetry: oxygen and temperatures back to the script");
                }),
                new(214, "Seated again, lift off", r =>
                    r.Fly(TelemetryFlight.Seat - 0.1, TelemetryFlight.Space + 6, "telemetry: seat, power, lift-off, gear up, out to space")),
                new(252, "Ambushed", r =>
                    r.Fly(TelemetryFlight.Missile - 0.1, TelemetryFlight.Decoupled, "telemetry: missile lock (MISL), hits (HIT, SHLD)")),
                new(262, "Hull breached, pilot hurt", r =>
                    r.Hold("telemetry: health 35, HIT and PWR lit",
                        (Health, 35f), ("vehicle.state.annunciators.hit", "MAJOR_FLASHING"), ("vehicle.state.annunciators.pwr", "MAJOR_ON"))),
                new(266, "Ship destroyed, downed", r =>
                {
                    r.Log(c => c.Log.VehicleDestruction(c.Now, Ship, c.Handle,
                        "AI_CRIM_Gunner_Medium_02", 0, 2, "Combat", ShipEntity), "own Hornet destroyed");
                    r.Hold("telemetry: health 5", (Health, 5f));
                    r.Event("ACTOR_DOWNED");
                    r.Log(c => c.Log.Incapacitated(c.Now, c.NextNotificationId()), "incapacitated");
                }),
                new(274, "Dead", r =>
                {
                    r.Log(c => c.Log.ActorDeath(c.Now, c.Handle, "AI_CRIM_Gunner_Medium_02",
                        "klwe_laser_repeater_s3", "Combat", "Stanton4", "41201", "41202"), "player death");
                    r.Hold("telemetry: health 0", (Health, 0f));
                    r.Event("ACTOR_DEAD");
                }),
                new(288, "Respawned in a medical bed", r =>
                {
                    r.Release(Health, "vehicle.state.annunciators.hit", "vehicle.state.annunciators.pwr");
                    r.Event("ACTOR_RESPAWN");
                    r.Fly(TelemetryFlight.Spawn + 2, TelemetryFlight.Spawn + 10, "telemetry: on foot again, health back");
                    r.Log(c =>
                    {
                        c.Location("Stanton4_NewBabbage");
                        c.Notify("Medical Bed: The bed has restored your health and reset your BDL.");
                    }, "woke at New Babbage, medical bed");
                    r.Arrived("New Babbage");
                }),
                new(298, "Done", _ => { }),
            ]),

        new("systems-drill", "Systems drill",
            "Seated and powered on the pad at New Babbage, every switch the deck and the MFD show is worked in turn: doors open, shut and locked, lights off with night vision on, gimbals locked and decoupled, weapons, shields, coolers and engines powered down one by one with their lamps, radar and quantum warnings, countermeasures spent, then everything back. Nothing moves, so it is the run for watching lamps; loop it.",
            [
                new(0, "In the seat at New Babbage, powered", r =>
                {
                    r.Log(c => c.Location("Stanton4_NewBabbage"), "location New Babbage");
                    r.Arrived("New Babbage");
                    r.Fly(TelemetryFlight.Seat - 0.1, TelemetryFlight.PowerOn + 3, "telemetry: seated, power on, on the pad");
                }),
                new(6, "Doors open", r => r.Hold("telemetry: doors OPENED", (DoorsOpen, "OPENED"))),
                new(12, "Doors shut and locked", r => r.Hold("telemetry: doors CLOSED, LOCKED", (DoorsOpen, "CLOSED"), (DoorsLock, "LOCKED"))),
                new(18, "Doors unlocked", r =>
                {
                    r.Release(DoorsOpen, DoorsLock);
                    r.Note("telemetry: doors back to the script (closed, unlocked)");
                }),
                new(22, "Lights off, night vision on", r => r.Hold("telemetry: lights off, night vision on", (Lights, false), (NightVision, true))),
                new(28, "Gimbals locked, decoupled", r => r.Hold("telemetry: gimbals locked, decoupled", (Gimbals, true), (Coupled, false))),
                new(34, "Weapons powered down", r =>
                    r.Hold("telemetry: weapons off, no gun ready, WPN lit",
                        [(Power + "weapons", false), (Lamp + "wpn", "MAJOR_ON"), .. Guns(false)])),
                new(40, "Shields down", r =>
                    r.Hold("telemetry: shield generators and emitters off, SHLD lit",
                        (ShieldPower, false), (Power + "shield_emitters", false), (Lamp + "shld", "MAJOR_ON"))),
                new(46, "Coolers off, overheating", r =>
                    r.Hold("telemetry: coolers off, COOL flashing", (Power + "coolers", false), (Lamp + "cool", "MAJOR_FLASHING"))),
                new(52, "Engines off", r =>
                    r.Hold("telemetry: engines off, THR lit", (Power + "engines", false), (Lamp + "thr", "MAJOR_ON"))),
                new(58, "Radar and quantum faults", r =>
                    r.Hold("telemetry: RADR and QDRV lit", (Lamp + "radr", "MINOR_ON"), (Lamp + "qdrv", "MINOR_FLASHING"))),
                new(64, "Countermeasures spent", r =>
                    r.Hold("telemetry: decoys 4, noise 0",
                        ("weapons.countermeasures[0].amount", 4), ("weapons.countermeasures[1].amount", 0))),
                new(70, "Everything back on", r =>
                {
                    r.Release([Lights, NightVision, Gimbals, Coupled, Power + "weapons", Lamp + "wpn", .. GunPaths(),
                        ShieldPower, Power + "shield_emitters", Lamp + "shld", Power + "coolers", Lamp + "cool",
                        Power + "engines", Lamp + "thr", Lamp + "radr", Lamp + "qdrv",
                        "weapons.countermeasures[0].amount", "weapons.countermeasures[1].amount"]);
                    r.Note("telemetry: every switch back to the script");
                }),
                new(78, "Done", _ => { }),
            ]),

        new("bounty-hunt", "Bounty hunt",
            "A Bounty Hunters Guild contract, with the guild's own words from a real log: accepted at New Babbage, lift off, jump to microTech L1, the objectives as they come in, the heart rate up for the fight, missile lock and hits, the target and its Gladius destroyed, Contract Complete and the pay, then home and down on the pad.",
            [
                new(0, "On foot at New Babbage", r =>
                {
                    r.Log(c => c.Location("Stanton4_NewBabbage"), "location New Babbage");
                    r.Arrived("New Babbage");
                    r.Hold("telemetry: balance 1,250,000", (Balance, TelemetryFlight.Balance));
                    r.Fly(TelemetryFlight.Spawn - 0.1, TelemetryFlight.Seat - 0.5, "telemetry: spawned, walking to the ship");
                }),
                new(5, "Bounty accepted", r => r.Log(c =>
                {
                    var mission = Mission(r);
                    c.Log.ContractMarker(c.Now, mission, "BountyHuntersGuild_KIllShip", "BountyHuntersGuild_Bounty_Stanton_Easy_2",
                        "05be27bb-bd76-494a-a5e5-aad944960abc");
                    c.Log.Notification(c.Now.AddMilliseconds(5), "Contract Accepted:  " + BountyTitle, c.NextNotificationId(), mission);
                    c.Log.Notification(c.Now.AddMilliseconds(6), "New Objective: Go to the microTech wreck site to find the Target.: ", c.NextNotificationId(), mission);
                    c.Log.MissionObjective(c.Now.AddMilliseconds(6), mission, "find_target_0", "MISSION_OBJECTIVE_STATE_INPROGRESS");
                }, "Hank Marlow bounty accepted")),
                LiftOff(20),
                JumpOut(58, "New Babbage", "RR_MIC_L1", "microTech L1"),
                Arrive(84, "RR_MIC_L1", "microTech L1"),
                new(88, "Target in sight", r =>
                {
                    r.Log(c =>
                    {
                        var mission = Mission(r);
                        c.Log.MissionObjective(c.Now, mission, "find_target_0", "MISSION_OBJECTIVE_STATE_COMPLETED");
                        c.Log.Notification(c.Now.AddMilliseconds(5), "New Objective: Prepare to Engage Targets: ", c.NextNotificationId(), mission);
                        c.Log.Notification(c.Now.AddMilliseconds(6), "New Objective: Neutralize Target: ", c.NextNotificationId(), mission);
                    }, "objectives: engage, neutralize");
                    r.Hold("telemetry: heart rate 124", (HeartRate, 124f));
                }),
                new(92, "Missile lock, taking hits", r =>
                    r.Fly(TelemetryFlight.Missile - 0.1, TelemetryFlight.Recoupled, "telemetry: missile lock (MISL), hits (HIT, SHLD), decoupled")),
                new(103, "Target destroyed", r => r.Log(c =>
                {
                    c.Log.ActorDeath(c.Now, "AI_CRIM_Pilot_Light_01", c.Handle,
                        "klwe_laser_repeater_s3", "Combat", "Stanton_MicroTech_L1", "41301", "41302");
                    c.Log.VehicleDestruction(c.Now.AddMilliseconds(150), "AEGS_Gladius", "AI_CRIM_Pilot_Light_01",
                        c.Handle, 0, 2, "Combat", "7100201");
                }, "bounty target and Gladius destroyed")),
                new(107, "Contract complete, paid", r =>
                {
                    r.Log(c =>
                    {
                        var mission = Mission(r);
                        c.Log.MissionObjective(c.Now, mission, "neutralize_target_0", "MISSION_OBJECTIVE_STATE_COMPLETED");
                        c.Log.MissionEnded(c.Now.AddMilliseconds(20), mission, "MISSION_STATE_COMPLETED", "Complete", handle: c.Handle, geid: c.Geid);
                        c.Log.Notification(c.Now.AddMilliseconds(24), "Contract Complete: " + BountyTitle, c.NextNotificationId(), mission);
                    }, "contract complete");
                    r.Release(HeartRate);
                    // The guild's pay is not in the log; this is a bench number.
                    r.Hold("telemetry: balance +22,500", (Balance, TelemetryFlight.Balance + 22_500));
                }),
                JumpOut(112, "microTech L1", "Stanton4_NewBabbage", "New Babbage"),
                Arrive(138, "Stanton4_NewBabbage", "New Babbage", Land),
                new(160, "Done", _ => { }),
            ]),

        new("survival-trek", "Survival trek",
            "On foot at Shubin SM0-22 and out onto the surface with no air at −45 °C: oxygen runs down to 18% (callout), the heart rate climbs past 140 with the game's stamina warning, the body cools to 34.6 °C, then back inside to breathe, thirst and hunger with the game's eat-and-drink hint (callouts), food and water, and a rest. For the You card and the body callouts; loop it.",
            [
                new(0, "At Shubin SM0-22, suited up", r =>
                {
                    r.Log(c => c.Location("Stanton4_Shubin_SM0_22"), "location Shubin SM0-22");
                    r.Arrived("Shubin SM0-22");
                    r.Fly(TelemetryFlight.Spawn - 0.1, TelemetryFlight.Spawn + 4, "telemetry: spawned, on foot");
                }),
                new(6, "Out on the surface", r =>
                    r.Hold("telemetry: no air, −45 °C outside, oxygen 90%",
                        (Breathable, false), (Outside, -45f), (Oxygen, 0.9f), (HeartRate, 88f))),
                new(14, "Walking: oxygen 70%, heart rate up", r =>
                    r.Hold("telemetry: oxygen 70%, heart rate 112, body 36.1 °C", (Oxygen, 0.7f), (HeartRate, 112f), (BodyTemperature, 36.1f))),
                new(22, "Climbing: heart rate very high", r =>
                {
                    r.Hold("telemetry: oxygen 48%, heart rate 148, body 35.6 °C", (Oxygen, 0.48f), (HeartRate, 148f), (BodyTemperature, 35.6f));
                    r.Log(c => c.Notify("Stamina: Your Heart Rate is very high. Rest to allow it time to return to normal rates."), "stamina warning");
                }),
                new(30, "The cold soaks in", r =>
                    r.Hold("telemetry: oxygen 32%, heart rate 132, body 35.0 °C", (Oxygen, 0.32f), (HeartRate, 132f), (BodyTemperature, 35.0f))),
                new(38, "Oxygen low", r =>
                    r.Hold("telemetry: oxygen 18% (oxygen callout), body 34.6 °C", (Oxygen, 0.18f), (BodyTemperature, 34.6f))),
                new(46, "Back inside, breathing", r =>
                {
                    r.Release(Breathable, Outside, BodyTemperature);
                    r.Hold("telemetry: air again, oxygen refilling to 60%, heart rate 104", (Oxygen, 0.6f), (HeartRate, 104f));
                }),
                new(54, "Thirsty and hungry", r =>
                {
                    r.Hold("telemetry: hydration 22, nutrition 26 (hydration and glucose callouts)", (Thirst, 22f), (Hunger, 26f));
                    r.Log(c => c.Notify("Hunger & Thirst: Eat and drink regularly to avoid negative effects as your Nutrition and Hydration levels decrease."),
                        "hunger and thirst hint");
                }),
                new(62, "Ate and drank, rested", r =>
                {
                    r.Release(Thirst, Hunger, Oxygen, HeartRate);
                    r.Note("telemetry: food, water, oxygen and heart rate back to the script");
                }),
                new(70, "Done", _ => { }),
            ]),

        new("trade-loop", "Trade loop",
            "Three legs of buying and selling: 32 SCU of Laranite from Port Tressler to Crusader LEO, 64 SCU of Agricium from there to Area18, 128 SCU of Processed Food back to New Babbage, each with a lift-off, a jump and a landing, hydrogen falling leg by leg (callout on the last) and the wallet held at every receipt. Prices are bench numbers, not market ones.",
            [
                new(0, "On foot at Port Tressler", r =>
                {
                    r.Log(c => c.Location("RR_MIC_LEO"), "location Port Tressler");
                    r.Arrived("Port Tressler");
                    r.Hold("telemetry: balance 1,250,000", (Balance, TelemetryFlight.Balance));
                    r.Fly(TelemetryFlight.Spawn - 0.1, TelemetryFlight.Seat - 0.5, "telemetry: spawned, walking to the ship");
                }),
                Trade(8, "Bought 32 SCU Laranite", Laranite, 14_464m, 32, false, TelemetryFlight.Balance - 14_464),
                LiftOff(14),
                JumpOut(52, "Port Tressler", "RR_CRU_LEO", "Crusader LEO"),
                Arrive(76, "RR_CRU_LEO", "Crusader LEO", Land),
                Trade(98, "Sold 32 SCU Laranite", Laranite, 18_560m, 32, true, TelemetryFlight.Balance + 4_096),
                Trade(104, "Bought 64 SCU Agricium", Agricium, 17_152m, 64, false, TelemetryFlight.Balance + 4_096 - 17_152),
                new(110, "Refuel skipped: hydrogen 55%", r => r.Hold("telemetry: hydrogen 55%", (Hydrogen, 0.55f))),
                LiftOff(112),
                JumpOut(150, "Crusader LEO", "Stanton3_Area18", "Area18"),
                Arrive(174, "Stanton3_Area18", "Area18", Land),
                Trade(196, "Sold 64 SCU Agricium", Agricium, 21_120m, 64, true, TelemetryFlight.Balance + 4_096 + 3_968),
                Trade(202, "Bought 128 SCU Processed Food", ProcessedFood, 11_264m, 128, false, TelemetryFlight.Balance + 4_096 + 3_968 - 11_264),
                new(208, "Hydrogen 30%", r => r.Hold("telemetry: hydrogen 30%", (Hydrogen, 0.3f))),
                LiftOff(210),
                new(236, "Hydrogen low", r => r.Hold("telemetry: hydrogen 14% (hydrogen callout)", (Hydrogen, 0.14f))),
                JumpOut(248, "Area18", "Stanton4_NewBabbage", "New Babbage"),
                Arrive(272, "Stanton4_NewBabbage", "New Babbage", Land),
                new(294, "Sold 128 SCU Processed Food, refuelled", r =>
                {
                    r.Release(Hydrogen);
                    r.Log(c => c.Log.CommodityTrade(c.Now, c.Geid, 14_080m, 128, ProcessedFood, true, "ResourceContainer"), "sold 128 SCU for 14,080");
                    r.Hold("telemetry: balance 1,260,880 (+10,880 over the loop)", (Balance, TelemetryFlight.Balance + 4_096 + 3_968 + 2_816));
                }),
                new(300, "Done", _ => { }),
            ]),
    ];
}
