using System.Text.Json;

namespace Quantumwake.Tests;

/// <summary>
/// What Tonight so far is told from (1.4.38): the logbook with the ships'
/// names beside it, and the session's whole timeline rather than the live
/// feed's newest 40 lines.
/// </summary>
[Collection("server")]
public class TonightEndpointTests : IClassFixture<ServerUnderTest>
{
    private readonly ServerUnderTest _server;

    public TonightEndpointTests(ServerUnderTest server) => _server = server;

    [Fact]
    public async Task The_logbook_answers_with_a_name_map_for_its_ships()
    {
        var folder = Path.Combine(_server.DataDirectory, "telemetry-logbook");
        Directory.CreateDirectory(folder);
        var at = DateTimeOffset.Now.AddMinutes(-5);
        await File.WriteAllLinesAsync(Path.Combine(folder, $"logbook-{at:yyyy-MM-dd}.jsonl"),
        [
            JsonSerializer.Serialize(new { at, topic = "ship", value = "RSI_Constellation_Mk5_Centaurus" }),
            JsonSerializer.Serialize(new { at = at.AddMinutes(1), topic = "ship", value = (string?)null }),
        ]);

        var book = await _server.Get("/api/telemetry/logbook?days=1");

        Assert.Equal(2, book.GetProperty("entries").GetArrayLength());
        // No game files here, so nothing names the hull: the map is there and
        // empty, and the page falls back to the record name.
        Assert.Equal(JsonValueKind.Object, book.GetProperty("ships").ValueKind);
    }

    /// <summary>
    /// An evening is asked for from its start and comes whole (1.4.52). The
    /// Logbook page's list is the newest 1,000 lines, and read through that an
    /// evening past about five and a half hours lost its start - and with it
    /// the line that says which ship the pilot was in.
    /// </summary>
    [Fact]
    public async Task An_evening_asked_for_from_its_start_is_not_cut_at_the_lists_thousand()
    {
        var folder = Path.Combine(_server.DataDirectory, "telemetry-logbook");
        Directory.CreateDirectory(folder);
        var start = DateTimeOffset.Now.AddHours(-3);
        var day = start.AddDays(-40);
        await File.WriteAllLinesAsync(Path.Combine(folder, $"logbook-{day:yyyy-MM-dd}.jsonl"),
            Enumerable.Range(0, 1500).Select(i => JsonSerializer.Serialize(new { at = day.AddSeconds(i), topic = i == 0 ? "ship" : "lamp", value = i == 0 ? "ANVL_Hornet_F7CM_Mk2" : $"prox {i}" })));

        var listed = await _server.Get("/api/telemetry/logbook?days=90");
        var evening = await _server.Get($"/api/telemetry/logbook?days=1&since={day.AddSeconds(-1).ToUnixTimeMilliseconds()}");

        Assert.Equal(1000, listed.GetProperty("entries").GetArrayLength());
        Assert.True(listed.GetProperty("cut").GetBoolean());
        Assert.Equal(1500, evening.GetProperty("entries").GetArrayLength());
        Assert.False(evening.GetProperty("cut").GetBoolean());
        // Newest first, so the ship the flight began in is the last line.
        Assert.Equal("ship", evening.GetProperty("entries")[1499].GetProperty("topic").GetString());
        // A moment that is no time at all falls back to the days asked for.
        var nonsense = await _server.Get("/api/telemetry/logbook?days=1&since=-5");
        var today = await _server.Get("/api/telemetry/logbook?days=1");
        Assert.Equal(today.GetProperty("entries").GetArrayLength(), nonsense.GetProperty("entries").GetArrayLength());
    }

    [Fact]
    public async Task The_evening_is_the_sessions_whole_timeline()
    {
        var evening = await _server.Get("/api/now/evening");

        // No game here, so no session: an empty timeline, not an error, and
        // no start time (the server leaves a null out).
        Assert.Equal(0, evening.GetProperty("entries").GetArrayLength());
        Assert.False(evening.TryGetProperty("startedAt", out _));
    }
}
