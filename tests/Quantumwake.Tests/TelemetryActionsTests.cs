using System.Buffers.Binary;
using System.Net;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Logging;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;
using Quantumwake.LogSim;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// The 5.0 action calls, ListTriggerableActions and TriggerGameAction, against
/// a Kestrel h2c stand-in, so the unary framing is exercised for real.
/// </summary>
public class TelemetryActionsTests
{
    internal static async Task<(WebApplication App, string Endpoint)> Serve(Func<string, byte[], HttpContext, Task> handler)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0, o => o.Protocols = HttpProtocols.Http2));
        var app = builder.Build();
        app.MapPost($"/{TelemetrySchema.Package}.{TelemetrySchema.Service}/{{method}}", async context =>
        {
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body);
            var bytes = body.ToArray();
            var length = (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(1));
            await handler((string)context.Request.RouteValues["method"]!, bytes[5..(5 + length)], context);
        });
        await app.StartAsync();
        return (app, app.Urls.First());
    }

    internal static async Task Reply(HttpContext context, byte[] message)
    {
        context.Response.ContentType = "application/grpc";
        var prefix = new byte[5];
        BinaryPrimitives.WriteUInt32BigEndian(prefix.AsSpan(1), (uint)message.Length);
        await context.Response.Body.WriteAsync(prefix);
        await context.Response.Body.WriteAsync(message);
        context.Response.AppendTrailer("grpc-status", "0");
    }

    [Fact]
    public async Task The_list_arrives_with_categories_and_which_can_be_held()
    {
        string? method = null;
        var (app, endpoint) = await Serve(async (m, _, context) =>
        {
            method = m;
            await Reply(context, TelemetryActions.EncodeList(
            [
                new("v_deploy_landing_system", "spaceship_movement", false),
                new("v_invoke_ping", "spaceship_radar", true),
            ]));
        });
        await using var _ = app;

        using var client = new TelemetryClient(endpoint, "pass");
        var actions = await client.ListActionsAsync();

        Assert.Equal("ListTriggerableActions", method);
        Assert.Equal(2, actions.Count);
        Assert.Equal(new TriggerableAction("v_deploy_landing_system", "spaceship_movement", false), actions[0]);
        Assert.True(actions[1].Holdable);
    }

    [Fact]
    public async Task A_trigger_names_the_action_and_its_hold_and_reads_the_status()
    {
        (string Action, uint? Hold) asked = default;
        var (app, endpoint) = await Serve(async (_, request, context) =>
        {
            asked = TelemetryActions.DecodeTriggerRequest(request);
            await Reply(context, TelemetryActions.EncodeTriggerResult(TriggerStatus.Ok));
        });
        await using var _ = app;

        using var client = new TelemetryClient(endpoint, "pass");
        var result = await client.TriggerAsync("v_invoke_ping", 1500);

        Assert.Equal(("v_invoke_ping", (uint?)1500), asked);
        Assert.True(result.Ok);
    }

    /// <summary>
    /// A tap sends no hold field at all: proto3 <c>optional</c> makes a sent 0 a
    /// present value, which the game would answer HOLD_NOT_ALLOWED to on an
    /// action that cannot be held.
    /// </summary>
    [Fact]
    public async Task A_tap_sends_no_hold_and_a_long_hold_is_clamped()
    {
        Assert.Null(TelemetryActions.DecodeTriggerRequest(TelemetryActions.EncodeTrigger("v_lights", 0)).HoldMs);
        Assert.Null(TelemetryActions.DecodeTriggerRequest(TelemetryActions.EncodeTrigger("v_lights", null)).HoldMs);
        Assert.Equal(10_000u, TelemetryActions.DecodeTriggerRequest(TelemetryActions.EncodeTrigger("v_invoke_ping", 60_000)).HoldMs);
        await Task.CompletedTask;
    }

    [Fact]
    public async Task A_refusal_comes_back_as_a_status_not_an_exception()
    {
        var (app, endpoint) = await Serve((_, _, context) =>
            Reply(context, TelemetryActions.EncodeTriggerResult(TriggerStatus.MapInactive, "not in a vehicle")));
        await using var _ = app;

        using var client = new TelemetryClient(endpoint, "pass");
        var result = await client.TriggerAsync("v_deploy_landing_system");

        Assert.Equal(TriggerStatus.MapInactive, result.Status);
        Assert.Equal("not in a vehicle", result.Message);
    }

    /// <summary>
    /// RESOURCE_EXHAUSTED is the game's lock-out after wrong passphrases, not a
    /// broken service: the message says to wait, and the code is kept.
    /// </summary>
    [Fact]
    public async Task A_passphrase_lockout_says_what_it_is()
    {
        var (app, endpoint) = await Serve((_, _, context) =>
        {
            context.Response.ContentType = "application/grpc";
            context.Response.Headers["grpc-status"] = "8";
            return Task.CompletedTask;
        });
        await using var _ = app;

        using var client = new TelemetryClient(endpoint, "wrong");
        var e = await Assert.ThrowsAsync<TelemetryUnavailableException>(() => client.ListActionsAsync());

        Assert.Equal(8, e.GrpcCode);
        Assert.Contains("RESOURCE_EXHAUSTED", e.Message);
        Assert.Contains("wrong passphrases", e.Message);
    }

    [Fact]
    public async Task A_call_that_ends_without_a_reply_is_a_bad_frame()
    {
        var (app, endpoint) = await Serve((_, _, context) =>
        {
            context.Response.ContentType = "application/grpc";
            context.Response.AppendTrailer("grpc-status", "0");
            return Task.CompletedTask;
        });
        await using var _ = app;

        using var client = new TelemetryClient(endpoint, "pass");
        var e = await Assert.ThrowsAsync<TelemetryUnavailableException>(() => client.TriggerAsync("v_lights"));

        Assert.Equal(TelemetryFailure.BadFrame, e.Failure);
    }
}

/// <summary>
/// The server's side of game actions: the switch it obeys, the list it keeps,
/// and the repeat it holds back.
/// </summary>
public class TelemetryActionServiceTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("qw-actions-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private sealed class StepClock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 18, 20, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private TelemetryActionService Service(string endpoint, bool enabled, StepClock? clock = null)
    {
        var store = new TelemetryStore(_dir, available: true);
        store.Change(s => s with { Enabled = enabled, Endpoint = endpoint, Passphrase = "pass" });
        return new TelemetryActionService(store, Microsoft.Extensions.Logging.Abstractions.NullLogger<TelemetryActionService>.Instance,
            clock: clock, directory: _dir);
    }

    [Fact]
    public async Task With_telemetry_off_nothing_is_sent()
    {
        var calls = 0;
        var (app, endpoint) = await TelemetryActionsTests.Serve(async (_, _, context) =>
        {
            Interlocked.Increment(ref calls);
            await TelemetryActionsTests.Reply(context, TelemetryActions.EncodeTriggerResult(TriggerStatus.Ok));
        });
        await using var _ = app;

        var outcome = await Service(endpoint, enabled: false).TriggerAsync("v_lights");

        Assert.False(outcome.Sent);
        Assert.Contains("off in Settings", outcome.Message);
        Assert.Equal(0, calls);
    }

    [Fact]
    public async Task The_list_is_kept_and_known_after_a_restart()
    {
        var (app, endpoint) = await TelemetryActionsTests.Serve((_, _, context) =>
            TelemetryActionsTests.Reply(context, TelemetryActions.EncodeList(
            [
                new("v_lights", "lights_controller", false),
                new("v_invoke_ping", "spaceship_radar", true),
            ])));
        await using var _ = app;

        var first = await Service(endpoint, enabled: true).RefreshAsync();
        Assert.Null(first.Error);
        Assert.Equal(2, first.Actions.Count);

        var again = Service(endpoint, enabled: false);
        Assert.Equal(2, again.Known().Actions.Count);
        Assert.True(again.Find("v_invoke_ping")?.Holdable);
        Assert.Null(again.Find("v_weapon_fire"));
    }

    [Fact]
    public async Task An_unreachable_game_keeps_the_last_list_and_says_why()
    {
        var port = Free(System.Net.Sockets.TcpListener.Create(0));
        var outcome = await Service($"http://127.0.0.1:{port}", enabled: true).RefreshAsync();

        Assert.Empty(outcome.Actions);
        Assert.NotNull(outcome.Error);
    }

    private static int Free(System.Net.Sockets.TcpListener listener)
    {
        listener.Start();
        var port = ((IPEndPoint)listener.LocalEndpoint).Port;
        listener.Stop();
        return port;
    }

    /// <summary>
    /// A bounce reaches the game once. The second press inside the floor is
    /// held back here, and one after it goes through.
    /// </summary>
    [Fact]
    public async Task A_repeat_inside_the_floor_is_held_back()
    {
        var calls = 0;
        var (app, endpoint) = await TelemetryActionsTests.Serve(async (_, _, context) =>
        {
            Interlocked.Increment(ref calls);
            await TelemetryActionsTests.Reply(context, TelemetryActions.EncodeTriggerResult(TriggerStatus.Ok));
        });
        await using var _ = app;

        var clock = new StepClock();
        var service = Service(endpoint, enabled: true, clock);
        Assert.True((await service.TriggerAsync("v_lights")).Ok);
        clock.Now += TimeSpan.FromMilliseconds(50);
        var bounce = await service.TriggerAsync("v_lights");
        clock.Now += TelemetryActionService.Repeat;
        var later = await service.TriggerAsync("v_lights");

        Assert.False(bounce.Sent);
        Assert.True(later.Ok);
        Assert.Equal(2, calls);
    }

    [Fact]
    public void The_game_s_refusals_read_as_reasons()
    {
        Assert.Contains("where you are now", TelemetryActionService.Explain(new TriggerResult(TriggerStatus.MapInactive, "")));
        Assert.Contains("(seat empty)", TelemetryActionService.Explain(new TriggerResult(TriggerStatus.Filtered, "seat empty")));
        Assert.Equal("Done.", TelemetryActionService.Explain(new TriggerResult(TriggerStatus.Ok, "ignored")));
    }

    /// <summary>
    /// The bench's stand-in game answers both calls the way the game does, and
    /// says on its control page what it was asked to run (1.3.52).
    /// </summary>
    [Fact]
    public async Task The_stand_in_game_lists_runs_and_remembers()
    {
        await using var mock = new TelemetryMock(new TelemetryFlight(), TimeSpan.FromMilliseconds(20));
        await mock.StartAsync();
        // In a ship in space: since 1.3.57 the stand-in answers by where the
        // sortie is, and its first seconds are the game's menu (FILTERED).
        mock.Seek(70);
        var store = new TelemetryStore(_dir, available: true);
        store.Change(s => s with { Enabled = true, Endpoint = mock.Endpoint });
        var service = new TelemetryActionService(store, Microsoft.Extensions.Logging.Abstractions.NullLogger<TelemetryActionService>.Instance, directory: _dir);

        var list = await service.RefreshAsync();
        Assert.Contains(list.Actions, a => a.Name == "v_toggle_landing_system");

        Assert.True((await service.TriggerAsync("v_toggle_landing_system")).Ok);
        Assert.Equal(TriggerStatus.UnknownAction, (await service.TriggerAsync("v_weapon_fire")).Status);
        Assert.Equal(TriggerStatus.HoldNotAllowed, (await service.TriggerAsync("v_lights", 500)).Status);

        var state = System.Text.Json.JsonSerializer.Serialize(mock.Snapshot());
        Assert.Contains("v_toggle_landing_system", state);
        Assert.Contains("HoldNotAllowed", state);
    }
}
