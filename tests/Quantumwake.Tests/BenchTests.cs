using System.Globalization;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Quantumwake.LogSim;

namespace Quantumwake.Tests;

/// <summary>
/// The test bench (LogSim <c>--bench</c>) with no app and no game files: what
/// it writes into its folder, and that its page's endpoints reach the log and
/// the telemetry it stands in for.
/// </summary>
public sealed class BenchTests : IAsyncLifetime
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "qw-bench-test-" + Guid.NewGuid().ToString("N"));
    private Bench _bench = null!;
    private readonly HttpClient _http = new();

    private BenchOptions Options => new()
    {
        Root = _root, NoApp = true, GameFiles = "none", Backups = 1, Story = "cargo-run",
        AppPort = 0, BenchPort = 0, TelemetryPort = 0,
    };

    public async Task InitializeAsync()
    {
        _bench = new Bench(Options);
        await _bench.StartAsync();
        _http.BaseAddress = new Uri(_bench.PageUrl);
    }

    public async Task DisposeAsync()
    {
        _http.Dispose();
        await _bench.DisposeAsync();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private static readonly Regex Stamp = new(@"^<([^>]+)>", RegexOptions.Compiled);

    private List<DateTimeOffset> Stamps() =>
        [.. File.ReadAllLines(_bench.GameLog)
            .Select(l => Stamp.Match(l))
            .Where(m => m.Success)
            .Select(m => DateTimeOffset.Parse(m.Groups[1].Value, CultureInfo.InvariantCulture))];

    [Fact]
    public void A_new_bench_is_ready_for_the_app_without_a_wizard_or_a_settings_visit()
    {
        Assert.True(File.Exists(Path.Combine(_root, "data", "setup-done")));
        using var telemetry = JsonDocument.Parse(File.ReadAllText(Path.Combine(_root, "data", "telemetry.json")));
        Assert.True(telemetry.RootElement.GetProperty("Enabled").GetBoolean());
        // The port the mock actually took, not the 0 it was asked for.
        Assert.Equal(_bench.TelemetryEndpoint, telemetry.RootElement.GetProperty("Endpoint").GetString());
        Assert.DoesNotContain(":0", _bench.TelemetryEndpoint);
        Assert.Single(Directory.GetFiles(Path.Combine(_bench.Install, "logbackups")));
    }

    [Fact]
    public async Task My_mfd_copies_the_pilots_screens_in_on_every_start_and_keeps_the_benchs_telemetry()
    {
        var mine = Path.Combine(_root + "-mine");
        Directory.CreateDirectory(Path.Combine(mine, "controls"));
        File.WriteAllText(Path.Combine(mine, "mfd.json"), "{\"enabled\":true,\"panels\":[{\"id\":\"left\",\"cougar\":1}]}");
        File.WriteAllText(Path.Combine(mine, "controls", "cougars-handed-over.json"), "{}");
        File.WriteAllText(Path.Combine(mine, "telemetry.json"), "{\"Enabled\":true,\"Address\":\"http://127.0.0.1:2942\"}");
        File.WriteAllText(Path.Combine(mine, "sessions-ABC.db"), "not a database");
        var root = _root + "-mfd";
        try
        {
            await using (var bench = new Bench(new BenchOptions
            {
                Root = root, NoApp = true, GameFiles = "none", Backups = 0, Story = "none",
                AppPort = 0, BenchPort = 0, TelemetryPort = 0, MyMfdFrom = mine,
            }))
            {
                await bench.StartAsync();
                Assert.Contains("\"cougar\":1", File.ReadAllText(Path.Combine(root, "data", "mfd.json")));
                Assert.True(File.Exists(Path.Combine(root, "data", "controls", "cougars-handed-over.json")));
                Assert.Contains(bench.TelemetryEndpoint, File.ReadAllText(Path.Combine(root, "data", "telemetry.json")));
                Assert.False(File.Exists(Path.Combine(root, "data", "sessions-ABC.db")));
            }

            // Moved in the real app: the next start brings the new place.
            File.WriteAllText(Path.Combine(mine, "mfd.json"), "{\"enabled\":true,\"panels\":[{\"id\":\"left\",\"cougar\":2}]}");
            await using (var again = new Bench(new BenchOptions
            {
                Root = root, NoApp = true, GameFiles = "none", Backups = 0, Story = "none",
                AppPort = 0, BenchPort = 0, TelemetryPort = 0, MyMfdFrom = mine,
            }))
            {
                await again.StartAsync();
                Assert.Contains("\"cougar\":2", File.ReadAllText(Path.Combine(root, "data", "mfd.json")));
            }
        }
        finally
        {
            try { Directory.Delete(mine, recursive: true); } catch (IOException) { }
            try { Directory.Delete(root, recursive: true); } catch (IOException) { }
        }
    }

    [Fact]
    public void The_first_session_ends_now_rather_than_running_into_the_future()
    {
        var stamps = Stamps();
        Assert.NotEmpty(stamps);
        Assert.True(stamps[^1] <= DateTimeOffset.UtcNow.AddSeconds(1), $"last line {stamps[^1]:O} is in the future");
        Assert.True(stamps[^1] > DateTimeOffset.UtcNow.AddMinutes(-2), $"last line {stamps[^1]:O} is not recent");
    }

    [Fact]
    public async Task A_story_played_twice_gets_fresh_notification_numbers()
    {
        static IEnumerable<string> Ids(string log) =>
            Regex.Matches(log, @"Added notification "".*?"" \[(\d+)\]", RegexOptions.Singleline).Select(m => m.Groups[1].Value);

        var before = Ids(File.ReadAllText(_bench.GameLog)).ToHashSet();
        (await _http.PostAsync("log/scenario?name=contract-complete", null)).EnsureSuccessStatusCode();
        var once = Ids(File.ReadAllText(_bench.GameLog)).Except(before).ToHashSet();
        (await _http.PostAsync("log/scenario?name=contract-complete", null)).EnsureSuccessStatusCode();
        var twice = Ids(File.ReadAllText(_bench.GameLog)).Except(before).Except(once).ToList();

        Assert.NotEmpty(once);
        Assert.Equal(once.Count, twice.Count);
        Assert.True(Stamps()[^1] <= DateTimeOffset.UtcNow.AddSeconds(1));
    }

    [Fact]
    public async Task A_jump_moves_the_pilot_and_the_next_jump_leaves_from_there()
    {
        (await _http.PostAsync("log/jump?id=Stanton3_Area18", null)).EnsureSuccessStatusCode();
        Assert.Equal("Area18", _bench.Here);
        (await _http.PostAsync("log/jump?id=Stanton1_Lorville", null)).EnsureSuccessStatusCode();

        var log = File.ReadAllText(_bench.GameLog);
        Assert.Contains("Location[Stanton1_Lorville]", log);
        Assert.Equal("Lorville", _bench.Here);
    }

    [Fact]
    public async Task A_new_session_rotates_the_log_the_way_the_game_does()
    {
        var backups = Path.Combine(_bench.Install, "logbackups");
        var count = Directory.GetFiles(backups).Length;

        (await _http.PostAsync("log/session", null)).EnsureSuccessStatusCode();

        Assert.Equal(count + 1, Directory.GetFiles(backups).Length);
        Assert.DoesNotContain("cargo", File.ReadAllText(_bench.GameLog), StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task A_held_switch_reaches_the_frame_and_null_hands_it_back()
    {
        const string gear = "vehicle.state.flight.state.gear";
        (await _http.PostAsync("tm/seek?seconds=36", null)).EnsureSuccessStatusCode();
        (await _http.PostAsync("tm/pause", null)).EnsureSuccessStatusCode();

        var held = await (await _http.PostAsJsonAsync("tm/set", new Dictionary<string, object> { [gear] = "RETRACTED" }))
            .Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal("RETRACTED", held.GetProperty("values").GetProperty(gear).GetString());

        var released = await (await _http.PostAsJsonAsync("tm/set", new Dictionary<string, object?> { [gear] = null }))
            .Content.ReadFromJsonAsync<JsonElement>();
        // Second 36 of the sortie is on the pad, gear down.
        Assert.Equal("DEPLOYED", released.GetProperty("values").GetProperty(gear).GetString());
        Assert.False(released.GetProperty("held").TryGetProperty(gear, out _));
    }

    [Fact]
    public async Task A_bad_path_is_refused_with_its_name()
    {
        var answer = await _http.PostAsJsonAsync("tm/set", new Dictionary<string, object> { ["vehicle.state.spede"] = 3 });
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Contains("spede", await answer.Content.ReadAsStringAsync());
    }

    [Fact]
    public async Task Fresh_will_not_delete_a_folder_the_bench_did_not_make()
    {
        var stranger = Path.Combine(Path.GetTempPath(), "qw-not-a-bench-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(stranger);
        File.WriteAllText(Path.Combine(stranger, "keep.txt"), "mine");
        try
        {
            await using var bench = new Bench(Options with { Root = stranger, Fresh = true });
            await Assert.ThrowsAsync<InvalidOperationException>(bench.StartAsync);
            Assert.True(File.Exists(Path.Combine(stranger, "keep.txt")));
        }
        finally
        {
            Directory.Delete(stranger, recursive: true);
        }
    }

    // ---------------- scenario runs ----------------

    private async Task<JsonElement> Run()
    {
        var status = await _http.GetFromJsonAsync<JsonElement>("status");
        return status.GetProperty("run");
    }

    private async Task<JsonElement> UntilFinished()
    {
        var deadline = DateTime.UtcNow.AddSeconds(20);
        while (DateTime.UtcNow < deadline)
        {
            var run = await Run();
            if (run.TryGetProperty("finished", out var done) && done.GetBoolean())
                return run;
            await Task.Delay(100);
        }
        throw new TimeoutException("The run did not finish.");
    }

    private async Task<JsonElement> Telemetry() =>
        (await _http.GetFromJsonAsync<JsonElement>("status")).GetProperty("telemetry").GetProperty("frame");

    [Fact]
    public async Task A_run_writes_its_steps_in_order_as_it_plays_and_ends()
    {
        var lines = File.ReadAllLines(_bench.GameLog).Length;
        (await _http.PostAsync("run/start?name=cargo-haul&speed=100", null)).EnsureSuccessStatusCode();
        var run = await UntilFinished();

        Assert.Equal("cargo-haul", run.GetProperty("name").GetString());
        Assert.Equal(run.GetProperty("steps").GetInt32(), run.GetProperty("step").GetInt32());
        Assert.True(run.GetProperty("problem").ValueKind == JsonValueKind.Null);

        var written = string.Join('\n', File.ReadAllLines(_bench.GameLog).Skip(lines));
        int At(string text)
        {
            var i = written.IndexOf(text, StringComparison.Ordinal);
            Assert.True(i >= 0, $"{text} was not written");
            return i;
        }
        var order = new[]
        {
            At("Location[Stanton4_NewBabbage]"),
            At("SendCommodityBuyRequest"),
            At("selected point RR_MIC_LEO"),
            At("Location[RR_MIC_LEO]"),
            At("SendCommoditySellRequest"),
        };
        Assert.Equal(order.Order(), order);
        Assert.Equal("Port Tressler", _bench.Here);
        Assert.True(Stamps()[^1] <= DateTimeOffset.UtcNow.AddSeconds(1));

        // The wallet followed the receipts: 1,250,000 - 9,600 + 12,480.
        var frame = await Telemetry();
        Assert.Equal(1_252_880, frame.GetProperty("values").GetProperty("actor.state.uec_balance").GetInt64());
    }

    [Fact]
    public async Task Stopping_a_run_lets_go_of_what_it_held_and_nothing_else()
    {
        const string balance = "actor.state.uec_balance", gear = "vehicle.state.flight.state.gear";
        (await _http.PostAsync("run/start?name=cargo-haul&speed=100", null)).EnsureSuccessStatusCode();
        await UntilFinished();
        // Held by the page after the run started, so not the run's to release.
        (await _http.PostAsJsonAsync("tm/set", new Dictionary<string, object> { [gear] = "RETRACTED" })).EnsureSuccessStatusCode();
        var during = await Telemetry();
        Assert.True(during.GetProperty("held").TryGetProperty(balance, out _));
        Assert.True(during.GetProperty("paused").GetBoolean());

        (await _http.PostAsync("run/stop", null)).EnsureSuccessStatusCode();

        var after = await Telemetry();
        Assert.False(after.GetProperty("held").TryGetProperty(balance, out _));
        Assert.True(after.GetProperty("held").TryGetProperty(gear, out _));
        Assert.False(after.GetProperty("paused").GetBoolean());
        Assert.False((await Run()).GetProperty("running").GetBoolean());
    }

    [Fact]
    public async Task Starting_a_run_stops_the_one_playing()
    {
        (await _http.PostAsync("run/start?name=combat-sortie&speed=1", null)).EnsureSuccessStatusCode();
        await Task.Delay(300);
        (await _http.PostAsync("run/start?name=shot-down&speed=100", null)).EnsureSuccessStatusCode();
        var run = await UntilFinished();
        await Task.Delay(300);

        Assert.Equal("shot-down", run.GetProperty("name").GetString());
        var log = File.ReadAllText(_bench.GameLog);
        // The sortie's contract comes six run-seconds in; at 1x it never got there.
        Assert.DoesNotContain("Covalex_Stanton_VeryHard", log);
        Assert.Contains("Medical Bed", log);
        Assert.Equal("shot-down", (await Run()).GetProperty("name").GetString());
    }

    [Fact]
    public async Task The_busy_evening_plays_every_step_without_a_refused_value()
    {
        // Each hold is checked against the schema as it is made, so one bad
        // path stops the run with a problem rather than going unnoticed.
        (await _http.PostAsync("run/start?name=busy-evening&speed=100", null)).EnsureSuccessStatusCode();
        var run = await UntilFinished();

        Assert.True(run.GetProperty("problem").ValueKind == JsonValueKind.Null, run.GetProperty("problem").ToString());
        Assert.Equal(run.GetProperty("steps").GetInt32(), run.GetProperty("step").GetInt32());
        var log = File.ReadAllText(_bench.GameLog);
        Assert.Contains("Location[RR_MIC_LEO]", log);
        Assert.Contains("Medical Bed", log);
        Assert.Equal("New Babbage", _bench.Here);
    }

    [Theory]
    [InlineData("systems-drill", "Location[Stanton4_NewBabbage]", "New Babbage")]
    [InlineData("bounty-hunt", "Contract Complete: Verified Bounty: Hank Marlow", "New Babbage")]
    [InlineData("survival-trek", "Hunger & Thirst", "Shubin SM0-22")]
    [InlineData("trade-loop", "Location[RR_CRU_LEO]", "New Babbage")]
    [InlineData("two-deaths", "CSCActorCorpseUtils", "New Babbage")]
    public async Task The_1_2_120_loops_play_every_step_without_a_refused_value(string name, string logged, string endsAt)
    {
        (await _http.PostAsync($"run/start?name={name}&speed=100", null)).EnsureSuccessStatusCode();
        var run = await UntilFinished();

        Assert.True(run.GetProperty("problem").ValueKind == JsonValueKind.Null, run.GetProperty("problem").ToString());
        Assert.Equal(run.GetProperty("steps").GetInt32(), run.GetProperty("step").GetInt32());
        Assert.Contains(logged, File.ReadAllText(_bench.GameLog));
        Assert.Equal(endsAt, _bench.Here);
    }

    [Fact]
    public async Task A_looping_run_starts_again_with_a_new_contract_and_nothing_held_from_the_last_lap()
    {
        const string health = "actor.vitals.health.current";
        (await _http.PostAsync("run/start?name=busy-evening&speed=100&loop=true", null)).EnsureSuccessStatusCode();

        // Into the second lap past its contract (step 1), then held there.
        var deadline = DateTime.UtcNow.AddSeconds(20);
        JsonElement run;
        do
        {
            await Task.Delay(50);
            run = await Run();
        }
        while (!(run.GetProperty("lap").GetInt32() >= 2 && run.GetProperty("step").GetInt32() >= 2) && DateTime.UtcNow < deadline);
        (await _http.PostAsync("run/pause", null)).EnsureSuccessStatusCode();
        run = await Run();

        Assert.True(run.GetProperty("loop").GetBoolean());
        Assert.False(run.GetProperty("finished").GetBoolean());
        Assert.True(run.GetProperty("lap").GetInt32() >= 2);
        var accepted = Regex.Matches(File.ReadAllText(_bench.GameLog), @"Contract Accepted: Bulk Covalex.*?MissionId: \[([0-9a-f-]+)\]")
            .Select(m => m.Groups[1].Value).ToList();
        Assert.True(accepted.Count >= 2, $"{accepted.Count} contracts accepted");
        Assert.Equal(accepted.Count, accepted.Distinct().Count());
        // The last lap died at 0 health; until this lap's hull breach (step
        // 25) nothing of that may still be held.
        if (run.GetProperty("step").GetInt32() < 25)
            Assert.False((await Telemetry()).GetProperty("held").TryGetProperty(health, out _));
    }

    [Fact]
    public async Task Looping_can_be_turned_off_mid_run_so_the_lap_is_the_last()
    {
        (await _http.PostAsync("run/start?name=cargo-haul&speed=50&loop=true", null)).EnsureSuccessStatusCode();
        (await _http.PostAsync("run/loop?on=false", null)).EnsureSuccessStatusCode();
        var run = await UntilFinished();

        Assert.False(run.GetProperty("loop").GetBoolean());
        Assert.Equal(1, run.GetProperty("lap").GetInt32());
    }

    // ---------------- presses from the app (1.2.108) ----------------

    private async Task SortieAt(double seconds)
    {
        (await _http.PostAsync("tm/pause", null)).EnsureSuccessStatusCode();
        (await _http.PostAsync($"tm/seek?seconds={seconds.ToString(CultureInfo.InvariantCulture)}", null)).EnsureSuccessStatusCode();
    }

    private async Task<JsonElement> Value(string path) => (await Telemetry()).GetProperty("values").GetProperty(path);

    /// <summary>A false is the default the frame leaves out, as the game does.</summary>
    private async Task<bool> On(string path) =>
        (await Telemetry()).GetProperty("values").TryGetProperty(path, out var v) && v.ValueKind == JsonValueKind.True;

    private Quantumwake.Data.KeyPress Press(string action) =>
        new Quantumwake.Server.BenchGameKeyboard(new Uri(_bench.PageUrl))
            .Press(new Quantumwake.Data.KeyPlan(["n"], 0.05, 1, "N", true) { Action = action });

    [Fact]
    public async Task A_press_from_the_app_moves_the_gear_through_its_travel_and_settles()
    {
        const string gear = "vehicle.state.flight.state.gear";
        await SortieAt(Quantumwake.LogSim.TelemetryFlight.PowerOn + 2);   // seated, powered, on the pad
        Assert.Equal("DEPLOYED", (await Value(gear)).GetString());

        var pressed = await Task.Run(() => Press("spaceship_movement/v_toggle_landing_system"));

        Assert.True(pressed.Sent, pressed.Why);
        Assert.Equal("RETRACTING", (await Value(gear)).GetString());
        await Task.Delay(Quantumwake.LogSim.BenchPresses.Travel + TimeSpan.FromMilliseconds(600));
        Assert.Equal("RETRACTED", (await Value(gear)).GetString());

        var status = await _http.GetFromJsonAsync<JsonElement>("status");
        var newest = status.GetProperty("presses")[0];
        Assert.Equal("spaceship_movement/v_toggle_landing_system", newest.GetProperty("action").GetString());
        Assert.Contains("retracting", newest.GetProperty("effect").GetString());
    }

    [Fact]
    public async Task Switches_and_countermeasures_answer_a_press_and_other_actions_are_only_listed()
    {
        await SortieAt(Quantumwake.LogSim.TelemetryFlight.PowerOn + 2);
        var lights = await On("vehicle.state.lights_enabled");

        Assert.True((await Task.Run(() => Press("lights_controller/v_lights"))).Sent);
        Assert.Equal(!lights, await On("vehicle.state.lights_enabled"));

        Assert.True((await Task.Run(() => Press("spaceship_defensive/v_weapon_countermeasure_decoy_launch"))).Sent);
        Assert.Equal(47, (await Value("weapons.countermeasures[0].amount")).GetInt32());

        Assert.True((await Task.Run(() => Press("spaceship_power/v_power_toggle"))).Sent);
        Assert.False(await On("vehicle.state.power.shield_generators"));

        Assert.True((await Task.Run(() => Press("spaceship_movement/v_request_landing"))).Sent);
        var presses = (await _http.GetFromJsonAsync<JsonElement>("status")).GetProperty("presses");
        Assert.Contains("does not model", presses[0].GetProperty("effect").GetString());
    }

    [Fact]
    public async Task Door_presses_open_close_and_lock_the_ship()
    {
        await SortieAt(Quantumwake.LogSim.TelemetryFlight.PowerOn + 2);
        Assert.Equal("CLOSED", (await Value("vehicle.state.doors.open_state")).GetString());

        Assert.True((await Task.Run(() => Press("spaceship_general/v_toggle_all_doors"))).Sent);
        Assert.Equal("OPENED", (await Value("vehicle.state.doors.open_state")).GetString());

        Assert.True((await Task.Run(() => Press("spaceship_general/v_lock_all_doors"))).Sent);
        Assert.Equal("LOCKED", (await Value("vehicle.state.doors.lock_state")).GetString());
    }

    [Fact]
    public async Task On_foot_a_ships_key_moves_nothing()
    {
        await SortieAt(Quantumwake.LogSim.TelemetryFlight.Spawn + 2);

        Assert.True((await Task.Run(() => Press("spaceship_movement/v_toggle_landing_system"))).Sent);

        var status = await _http.GetFromJsonAsync<JsonElement>("status");
        Assert.Contains("not in a ship", status.GetProperty("presses")[0].GetProperty("effect").GetString());
        Assert.False(status.GetProperty("telemetry").GetProperty("frame").GetProperty("held").TryGetProperty("vehicle.state.flight.state.gear", out _));
    }

    [Fact]
    public void A_bench_that_does_not_answer_is_said_as_such()
    {
        var pressed = new Quantumwake.Server.BenchGameKeyboard(new Uri("http://127.0.0.1:9/"))
            .Press(new Quantumwake.Data.KeyPlan(["n"], 0.05, 1, "N", true) { Action = "lights_controller/v_lights" });

        Assert.False(pressed.Sent);
        Assert.Equal("the test bench did not answer", pressed.Why);
    }

    [Fact]
    public async Task An_unknown_run_is_refused_with_its_name()
    {
        var answer = await _http.PostAsync("run/start?name=moon-landing", null);
        Assert.Equal(System.Net.HttpStatusCode.BadRequest, answer.StatusCode);
        Assert.Contains("moon-landing", await answer.Content.ReadAsStringAsync());
    }
}
