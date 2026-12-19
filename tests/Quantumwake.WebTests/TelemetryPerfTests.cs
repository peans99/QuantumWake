namespace Quantumwake.WebTests;

/// <summary>
/// The Telemetry page's Performance card (1.4.7): the game's own debug
/// figures when it sends them, and how to turn them on when it does not.
/// </summary>
public sealed class TelemetryPerfTests
{
    [Fact]
    public void Nothing_sent_is_no_figures_not_zeros()
    {
        var page = new Page();

        Assert.Equal("null", page.Text("JSON.stringify(telemetryPerfRows({ 'actor.vitals.health.current': 100 }))"));
        Assert.Contains("server.game.telemetry.debug.displayinfo = 1", page.Text("TELEMETRY_PERF_OFF()"));
    }

    [Fact]
    public void Every_part_the_game_sends_is_a_line()
    {
        var page = new Page();

        var rows = page.Text("""
            telemetryPerfRows({
              'game.debug.fps': 63.7, 'game.debug.frame_time_ms': 15.71, 'game.debug.main_thread_ms': 9.2, 'game.debug.render_thread_ms': 7.04,
              'game.debug.gpu_ms': 12.3, 'game.debug.vram.used_mb': 6120, 'game.debug.vram.budget_mb': 8000,
              'game.debug.network.ping_ms': 38.4, 'game.debug.network.packet_loss_percent': 0.5,
              'game.debug.server.fps': 29.96, 'game.debug.server.hitch_count': 3, 'game.debug.shard_name': 'US-East 012',
            }).map((r) => r.join(': ')).join(' / ')
            """);

        Assert.Equal("Frame rate: 64 fps · 15.7 ms / Main thread: 9.2 ms / Render thread: 7.0 ms / GPU: 12.3 ms / "
            + "Video memory: 6,120 of 8,000 MB / Ping: 38 ms / Packet loss: 0.5% / Server: 30.0 fps · 3 hitches / Shard: US-East 012", rows);
    }

    [Fact]
    public void A_part_left_out_is_a_line_left_out()
    {
        var page = new Page();

        // In the menus: no server and no network, so no ping, loss or server lines; no GPU time from this renderer.
        var rows = page.Text("telemetryPerfRows({ 'game.debug.fps': 120, 'game.debug.frame_time_ms': 8.3 }).map((r) => r[0]).join('|')");

        Assert.Equal("Frame rate", rows);
    }

    [Fact]
    public void A_connection_with_no_loss_reads_zero_because_protobuf_leaves_zeros_out()
    {
        var page = new Page();

        Assert.Contains("Packet loss: 0.0%",
            page.Text("telemetryPerfRows({ 'game.debug.fps': 60, 'game.debug.network.ping_ms': 40 }).map((r) => r.join(': ')).join(' / ')"));
    }
}
