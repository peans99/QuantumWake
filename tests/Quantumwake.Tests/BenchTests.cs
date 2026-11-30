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
}
