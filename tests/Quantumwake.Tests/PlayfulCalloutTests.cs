using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// The 1.4.9 telemetry callouts: crime stat, armistice, quantum arrival,
/// quantum fuel and the tracked contract's deadline - each off until ticked,
/// each with a plain line and playful ones (CalloutLines).
/// </summary>
public sealed class PlayfulCalloutTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 19, 21, 0, 0, TimeSpan.Zero);
    private readonly string _root = Path.Combine(Path.GetTempPath(), "qw-playful-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static TelemetryFrame F(params (string Path, object Value)[] values) =>
        TelemetryFrame.Decode(TelemetryEncoder.Encode(values.Select(v => new KeyValuePair<string, object>(v.Path, v.Value))));

    /// <summary>A pilot on foot with this crime stat in this jurisdiction; 0 is left out, as protobuf does.</summary>
    private static TelemetryFrame Pilot(long crime = 0, string law = "stanton", bool armistice = false)
    {
        var values = new List<(string, object)> { ("actor.state.locomotion", "ON_FOOT"), ("actor.state.location.jurisdiction.id", law) };
        if (crime > 0) values.Add(("actor.state.crime_stat", crime));
        if (armistice) values.Add(("actor.state.location.armistice_zone", true));
        return F([.. values]);
    }

    private static string[] Said(TelemetryWatch watch, TelemetryFrame frame, double seconds, TrackedContract? contract = null) =>
        [.. watch.See(frame, T0.AddSeconds(seconds), contract).Select(c => c.Text)];

    // ---- the lines ----

    [Fact]
    public void Every_crime_level_has_lines_and_every_line_says_the_fact_first()
    {
        for (var level = 1; level <= 5; level++)
        {
            Assert.True(CalloutLines.CrimeUp.TryGetValue(level, out var lines), $"no lines for crime stat {level}");
            Assert.NotEmpty(lines!.Playful);
        }
        foreach (var lines in CalloutLines.CrimeUp.Values.Concat([CalloutLines.CrimeCleared, CalloutLines.Armistice,
                     CalloutLines.QuantumArrival, CalloutLines.QuantumFuelLow, CalloutLines.ContractEnding]))
        {
            Assert.False(string.IsNullOrWhiteSpace(lines.Plain));
            // Heard mid-flight: the plain fact opens every playful line.
            Assert.All(lines.Playful, l => Assert.StartsWith(lines.Plain, l));
        }
    }

    [Fact]
    public void The_picker_never_says_the_same_line_twice_running()
    {
        var picker = new LinePicker(new Random(7));
        string? last = null;
        var seen = new HashSet<string>();
        for (var i = 0; i < 1000; i++)
        {
            var line = picker.Pick(CalloutLines.CrimeUp[3], playful: true);
            Assert.NotEqual(last, line);
            seen.Add(line);
            last = line;
        }
        Assert.Equal(CalloutLines.CrimeUp[3].Playful.Length, seen.Count);
        Assert.Equal("Crime stat three.", picker.Pick(CalloutLines.CrimeUp[3], playful: false));
    }

    // ---- crime stat ----

    [Fact]
    public void Crime_stat_going_up_is_said_by_its_new_level_and_back_to_zero_is_a_relief()
    {
        var watch = new TelemetryWatch();

        Assert.Empty(Said(watch, Pilot(0), 0));                    // the first figure seen is where things stand
        Assert.StartsWith("Crime stat one.", Assert.Single(Said(watch, Pilot(1), 1)));
        Assert.Empty(Said(watch, Pilot(1), 2));
        Assert.StartsWith("Crime stat four.", Assert.Single(Said(watch, Pilot(4), 3)));
        Assert.StartsWith("Crime stat five.", Assert.Single(Said(watch, Pilot(9), 4)));   // above five is said as five
        Assert.Empty(Said(watch, Pilot(2), 5));                    // going down is not news until it is gone
        Assert.StartsWith("Crime stat cleared.", Assert.Single(Said(watch, Pilot(0), 6)));
    }

    [Fact]
    public void A_crime_stat_already_held_or_met_in_another_jurisdiction_is_not_new()
    {
        var watch = new TelemetryWatch();

        Assert.Empty(Said(watch, Pilot(3), 0));                     // spawned wanted
        // types.proto: the rating is the jurisdiction's. Flying from Stanton to Pyro changes it with nothing done.
        Assert.Empty(Said(watch, Pilot(0, law: "pyro"), 1));
        Assert.Empty(Said(watch, Pilot(3, law: "stanton"), 2));
        // A frame without the pilot says nothing either way.
        Assert.Empty(Said(watch, F(("vehicle.state.name", "ANVL_Hornet_F7C_Mk2_1")), 3));
        Assert.Empty(Said(watch, Pilot(3), 4));
    }

    [Fact]
    public void With_playful_lines_off_the_plain_fact_is_said()
    {
        var watch = new TelemetryWatch { Playful = false };
        Said(watch, Pilot(0), 0);

        Assert.Equal(["Crime stat two."], Said(watch, Pilot(2), 1));
        Assert.Equal(["Crime stat cleared."], Said(watch, Pilot(0), 2));
    }

    [Fact]
    public void A_4_10_stream_never_says_any_of_them()
    {
        var watch = new TelemetryWatch();
        // On foot and in a ship, as 4.10.3 sent them: no crime stat, law, armistice, quantum state or quantum fuel.
        for (var s = 0; s < 120; s++)
        {
            Assert.Empty(Said(watch, F(("actor.state.locomotion", "ON_FOOT"), ("actor.vitals.health.current", 100f)), s));
            Assert.Empty(Said(watch, F(("vehicle.state.name", "MISC_Hull_B_1"), ("actor.state.locomotion", "SEATED"),
                ("vehicle.state.flight.instruments.hydrogen_fuel", 0.9f)), s + 0.5));
        }
    }

    // ---- armistice ----

    [Fact]
    public void Entering_an_armistice_zone_is_said_once_the_pilot_has_been_outside()
    {
        var watch = new TelemetryWatch();

        Assert.Empty(Said(watch, Pilot(armistice: true), 0));       // spawned in a station: not entering it
        Assert.Empty(Said(watch, Pilot(), 30));
        Assert.StartsWith("Entering armistice zone.", Assert.Single(Said(watch, Pilot(armistice: true), 45)));
        Assert.Empty(Said(watch, Pilot(armistice: true), 46));
        // Along the edge: out and back in within ten seconds is one call, not two.
        Assert.Empty(Said(watch, Pilot(), 50));
        Assert.Empty(Said(watch, Pilot(armistice: true), 55));
    }

    // ---- quantum ----

    private static TelemetryFrame Jump(string state, float? eta = null)
    {
        var values = new List<(string, object)> { ("vehicle.state.name", "RSI_Zeus_1"), ("vehicle.state.quantum_travel.state", state) };
        if (eta is { } e) values.Add(("vehicle.state.quantum_travel.eta_seconds", e));
        return F([.. values]);
    }

    [Fact]
    public void A_jump_that_arrives_is_said_and_one_cut_short_is_not()
    {
        var watch = new TelemetryWatch();
        Said(watch, Jump("ALIGNING"), 0);
        Said(watch, Jump("TRAVELING", 40f), 1);
        Said(watch, Jump("TRAVELING", 2f), 39);

        Assert.StartsWith("Quantum arrival.", Assert.Single(Said(watch, Jump("COOLDOWN"), 41)));
        Assert.Empty(Said(watch, Jump("IDLE"), 60));

        // Dropped out with two minutes still to go.
        Said(watch, Jump("TRAVELING", 300f), 70);
        Said(watch, Jump("TRAVELING", 120f), 250);
        Assert.Empty(Said(watch, Jump("IDLE"), 251));
    }

    [Fact]
    public void Quantum_fuel_low_is_said_once_until_it_is_refilled()
    {
        var watch = new TelemetryWatch();
        TelemetryFrame Fuel(float q) => F(("vehicle.state.name", "RSI_Zeus_1"), ("vehicle.state.flight.instruments.quantum_fuel", q));

        Assert.Empty(Said(watch, Fuel(0.5f), 0));
        Assert.StartsWith("Quantum fuel low.", Assert.Single(Said(watch, Fuel(0.18f), 1)));
        Assert.Empty(Said(watch, Fuel(0.10f), 2));
        Assert.Empty(Said(watch, Fuel(0.25f), 3));       // not yet back above the re-arm line
        Assert.Empty(Said(watch, Fuel(0.9f), 4));
        Assert.Single(Said(watch, Fuel(0.15f), 5));
    }

    // ---- the tracked contract ----

    [Fact]
    public void The_tracked_contract_is_called_ten_minutes_out_by_the_games_own_clock()
    {
        var watch = new TelemetryWatch();
        // The game's clock is an hour behind this PC's in this frame: the deadline is the game's.
        var game = T0.AddHours(-1);
        TelemetryFrame At(DateTimeOffset when) => F(("actor.state.locomotion", "ON_FOOT"), ("header.game_time_unix_ms", when.ToUnixTimeMilliseconds()));
        var contract = new TrackedContract(3, "covalex_delivery", "Deliver supplies", "Covalex", null, 0, 2, game.AddMinutes(25));

        Assert.Empty(Said(watch, At(game), 0, contract));
        Assert.StartsWith("Contract ends in under ten minutes.", Assert.Single(Said(watch, At(game.AddMinutes(16)), 1, contract)));
        Assert.Empty(Said(watch, At(game.AddMinutes(17)), 2, contract));
        Assert.Empty(Said(watch, At(game.AddMinutes(26)), 3, contract));     // already over: nothing to warn of

        // Another contract, or the same one with a new deadline, is a call of its own.
        var next = contract with { Id = "covalex_pickup", EndsAt = game.AddMinutes(40) };
        Assert.Single(Said(watch, At(game.AddMinutes(32)), 4, next));
        // No deadline at all: nothing.
        Assert.Empty(Said(watch, At(game.AddMinutes(33)), 5, next with { Id = "x", EndsAt = null }));
    }

    // ---- the switches ----

    [Fact]
    public void The_new_callouts_start_off_and_are_heard_once_ticked()
    {
        var store = new LiveScreenStore(_root);
        store.Answer(true);      // a store keeps nothing until the reading question has an answer
        store.SetVoice(true);

        foreach (var kind in new[] { TelemetryWatch.CrimeKind, TelemetryWatch.ArmisticeKind, TelemetryWatch.ArrivalKind,
                     TelemetryWatch.QuantumFuelKind, TelemetryWatch.ContractEndingKind })
        {
            Assert.True(Callouts.Find(kind)?.OffAtFirst, kind);
            Assert.False(store.Current.Speaks(kind), kind);
        }
        // The ones from before stay on as they always were.
        Assert.True(store.Current.Speaks(TelemetryWatch.HullKind));

        store.SetCallout(TelemetryWatch.CrimeKind, true);
        Assert.True(store.Current.Speaks(TelemetryWatch.CrimeKind));
        Assert.True(new LiveScreenStore(_root).Current.Speaks(TelemetryWatch.CrimeKind));
        Assert.Null(store.Current.Muted);

        store.SetCallout(TelemetryWatch.CrimeKind, false);
        Assert.False(store.Current.Speaks(TelemetryWatch.CrimeKind));
        Assert.Null(store.Current.Heard);
    }

    [Fact]
    public void Playful_lines_are_on_until_switched_off_and_the_switch_is_kept()
    {
        var store = new LiveScreenStore(_root);
        store.Answer(false);
        Assert.True(store.Current.Playful);

        store.SetVoice(true, playful: false);
        Assert.False(new LiveScreenStore(_root).Current.Playful);
        store.SetVoice(true);                     // a voice post without it leaves it alone
        Assert.False(store.Current.Playful);
    }

    [Fact]
    public void A_settings_file_from_before_reads_the_new_ones_as_off_and_playful_as_on()
    {
        Directory.CreateDirectory(_root);
        File.WriteAllText(Path.Combine(_root, "live-screen.json"), """{"Asked":true,"Enabled":true,"Voice":true,"Muted":["missile"]}""");

        var current = new LiveScreenStore(_root).Current;

        Assert.False(current.Speaks("missile"));
        Assert.False(current.Speaks(TelemetryWatch.ArmisticeKind));
        Assert.True(current.Speaks(TelemetryWatch.HitKind));
        Assert.True(current.Playful);
    }
}
