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
