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
    ];
}
