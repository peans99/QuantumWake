using System.Buffers.Binary;
using System.Globalization;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Logging;
using Quantumwake.Core.Telemetry;

namespace Quantumwake.LogSim;

/// <summary>What the game would be sending at a moment: nothing (menu), or a frame.</summary>
/// <param name="InWorld">False for the main menu and loading, when the game sends nothing.</param>
/// <param name="Events">One-off events (<c>ACTOR_ENTER_SEAT</c>, ...) that belong to this moment only.</param>
public sealed record TelemetryMoment(bool InWorld, IReadOnlyDictionary<string, object> Values, IReadOnlyList<string> Sections, IReadOnlyList<string> Events);

/// <summary>A source of moments over time.</summary>
public interface ITelemetryScript
{
    string Name { get; }
    /// <summary>The state at <paramref name="seconds"/> into the script, and the events since <paramref name="previous"/>.</summary>
    TelemetryMoment At(double previous, double seconds);
}

/// <summary>
/// A stand-in for the game's telemetry service, for when Star Citizen is not
/// running: the same HTTP/2 gRPC stream on a port of its own, fed by a script
/// or a recording, with a small control page beside it.
/// </summary>
/// <remarks>
/// <para>
/// It behaves the way the game was measured to (docs/telemetry.md): nothing is
/// sent while the script is "in the menu"; frames come about 16 a second; a
/// value at its default is left out. A stand-in that sent tidier data than the
/// game would test a reader the game will never meet.
/// </para>
/// <para>
/// The control side is plain HTTP/1.1 on the next port: <c>GET /</c> is a page
/// of buttons, <c>GET /state</c> the frame now, <c>POST /set</c> holds values
/// over the script until <c>POST /clear</c>, and <c>POST /pause</c> /
/// <c>/resume</c> stop and start the script's clock.
/// </para>
/// </remarks>
public sealed class TelemetryMock : IAsyncDisposable
{
    private ITelemetryScript _script;
    private readonly TimeSpan _interval;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, object> _held = new(StringComparer.Ordinal);
    private readonly List<string> _pendingEvents = [];
    private readonly System.Diagnostics.Stopwatch _clock = new();
    private double _offset;
    private bool _paused;
    private bool? _worldHeld;
    private WebApplication? _app;

    /// <summary>
    /// The game's side of the action calls (1.3.52; played properly since
    /// 1.3.57, see <see cref="GameSdk"/>). It starts with a handful of our own
    /// presets, enough for the tests; the bench adds every action it can show
    /// the effect of. The game's real list comes from the game, and is never
    /// copied in here.
    /// </summary>
    public GameSdk Sdk { get; } = new(
    [
        new("v_toggle_landing_system", "spaceship_movement", false),
        new("v_vtol_toggle", "spaceship_movement", false),
        new("v_flightready", "spaceship_general", false),
        new("v_toggle_all_doors", "spaceship_general", false),
        new("v_power_toggle", "spaceship_power", false),
        new("v_lights", "lights_controller", false),
        new("mobiglas", "spaceship_hud", false),
        new("v_invoke_ping", "spaceship_radar", true),
    ]);

    public TelemetryMock(ITelemetryScript script, TimeSpan? interval = null)
    {
        _script = script;
        _interval = interval ?? TimeSpan.FromMilliseconds(63);
    }

    /// <summary>The gRPC address a reader connects to.</summary>
    public string Endpoint { get; private set; } = "";

    /// <summary>The control page's address.</summary>
    public string ControlUrl { get; private set; } = "";

    public int Clients { get; private set; }

    /// <summary>
    /// What drives the frames. Swappable while clients are connected, so the
    /// test bench can move from the made-up flight to a recording without the
    /// app seeing the stream drop.
    /// </summary>
    public ITelemetryScript Script
    {
        get { lock (_gate) return _script; }
        set { lock (_gate) { _script = value; _offset = 0; _clock.Restart(); if (_paused) _clock.Reset(); } }
    }

    /// <summary>Seconds into the script.</summary>
    public double Now
    {
        get { lock (_gate) return _offset + (_paused ? 0 : _clock.Elapsed.TotalSeconds); }
    }

    /// <param name="port">The gRPC port; 0 picks a free one. The control page takes one of its own.</param>
    public async Task StartAsync(int port = 0, int controlPort = 0)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k =>
        {
            k.Listen(IPAddress.Loopback, port, o => o.Protocols = HttpProtocols.Http2);
            k.Listen(IPAddress.Loopback, controlPort, o => o.Protocols = HttpProtocols.Http1);
        });
        var app = builder.Build();

        app.MapPost($"/{TelemetrySchema.Package}.{TelemetrySchema.Service}/{TelemetrySchema.StreamMethod}", Stream);
        app.MapPost($"/{TelemetrySchema.Package}.{TelemetrySchema.Service}/{TelemetryActions.ListMethod}", async context =>
        {
            await context.Request.Body.CopyToAsync(System.IO.Stream.Null);
            await Unary(context, TelemetryActions.EncodeList(Sdk.Offered()));
        });
        app.MapPost($"/{TelemetrySchema.Package}.{TelemetrySchema.Service}/{TelemetryActions.TriggerMethod}", async context =>
        {
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body);
            var bytes = body.ToArray();
            var length = bytes.Length >= 5 ? (int)BinaryPrimitives.ReadUInt32BigEndian(bytes.AsSpan(1)) : 0;
            var (action, hold) = TelemetryActions.DecodeTriggerRequest(bytes.AsMemory(5, Math.Min(length, Math.Max(0, bytes.Length - 5))));
            var answer = Sdk.Trigger(action, hold, World());
            try
            {
                if (answer.DelayMs > 0) await Task.Delay(answer.DelayMs, context.RequestAborted);
                // No answer at all: hold the call open until the app gives up on it.
                if (answer.Status is not { } status) { await Task.Delay(Timeout.Infinite, context.RequestAborted); return; }
                await Unary(context, TelemetryActions.EncodeTriggerResult(status, status == TriggerStatus.Ok ? "" : answer.Why));
            }
            catch (OperationCanceledException) { }
        });
        app.MapGet("/", () => Results.Content(ControlPage, "text/html; charset=utf-8"));
        app.MapGet("/state", () => Results.Ok(State()));
        app.MapPost("/set", async (HttpRequest request) =>
        {
            var values = await JsonSerializer.DeserializeAsync<Dictionary<string, JsonElement>>(request.Body) ?? [];
            try
            {
                Hold(values.ToDictionary(kv => kv.Key, kv => Plain(kv.Value)));
            }
            catch (ArgumentException e)
            {
                return Results.BadRequest(new { error = e.Message });
            }
            return Results.Ok(State());
        });
        app.MapPost("/clear", () => { Clear(); return Results.Ok(State()); });
        app.MapPost("/event", (string type) => { Event(type); return Results.Ok(State()); });
        app.MapPost("/world", (bool inWorld) => { lock (_gate) _worldHeld = inWorld; return Results.Ok(State()); });
        app.MapPost("/pause", () => { Pause(true); return Results.Ok(State()); });
        app.MapPost("/resume", () => { Pause(false); return Results.Ok(State()); });
        app.MapPost("/seek", (double seconds) => { Seek(seconds); return Results.Ok(State()); });

        await app.StartAsync();
        _app = app;
        _clock.Start();

        var urls = app.Urls.ToArray();
        // The order Kestrel reports is the order the listeners were added.
        Endpoint = urls[0].Replace("localhost", "127.0.0.1");
        ControlUrl = urls[1].Replace("localhost", "127.0.0.1");
    }

    /// <summary>Holds values over the script until cleared: what a test or the control page sets.</summary>
    public void Hold(IReadOnlyDictionary<string, object> values)
    {
        // Encoded once here so a bad path is refused at the door, not mid-stream.
        TelemetryEncoder.Encode(values);
        lock (_gate)
            foreach (var (k, v) in values)
                _held[k] = v;
    }

    /// <summary>Lets go of some held values, leaving the rest held.</summary>
    public void Release(IEnumerable<string> paths)
    {
        lock (_gate)
            foreach (var path in paths)
                _held.Remove(path);
    }

    /// <summary>Forces the menu (false) or the world (true) over the script; null hands it back.</summary>
    public void World(bool? inWorld)
    {
        lock (_gate) _worldHeld = inWorld;
    }

    public void Clear()
    {
        lock (_gate) { _held.Clear(); _worldHeld = null; }
    }

    public void Event(string type)
    {
        lock (_gate) _pendingEvents.Add(type);
    }

    public void Pause(bool paused)
    {
        lock (_gate)
        {
            if (paused == _paused) return;
            if (paused) { _offset += _clock.Elapsed.TotalSeconds; _clock.Reset(); }
            else _clock.Restart();
            _paused = paused;
        }
    }

    public void Seek(double seconds)
    {
        lock (_gate) { _offset = seconds; _clock.Restart(); if (_paused) _clock.Reset(); }
    }

    /// <summary>The frame a client would get now, or null in the menu.</summary>
    /// <param name="consume">False for a look that is not a send: the control page's own state (1.2.141).</param>
    public byte[]? FrameNow(ref double previous, bool consume = true)
    {
        var now = Now;
        var moment = Script.At(previous, now);
        previous = now;
        lock (_gate)
        {
            if (!(_worldHeld ?? moment.InWorld))
                return null;
            var values = new Dictionary<string, object>(moment.Values, StringComparer.Ordinal);
            foreach (var (k, v) in _held)
                values[k] = v;
            var events = moment.Events.Concat(_pendingEvents).ToList();
            // A posted event goes to the next frame a client is sent. Until
            // 1.2.141 the control page's reply took it - /event answers with
            // State(), which builds a frame - so no client ever saw one.
            if (consume) _pendingEvents.Clear();
            for (var i = 0; i < events.Count; i++)
                values[$"events.events[{i}].type"] = events[i];
            return TelemetryEncoder.Encode(values, moment.Sections);
        }
    }

    /// <summary>The frame now and what is held over it, as the control page shows it.</summary>
    public object Snapshot() => State();

    /// <summary>
    /// The values a frame sent now would carry, held ones over the script's,
    /// without taking the pending events a real frame would send (1.2.108).
    /// </summary>
    /// <summary>The frame's values while the game is in the world; null in the menu, as the game's action calls see it.</summary>
    public IReadOnlyDictionary<string, object>? World()
    {
        var previous = Now;
        return FrameNow(ref previous, consume: false) is null ? null : CurrentValues();
    }

    public IReadOnlyDictionary<string, object> CurrentValues()
    {
        var now = Now;
        var moment = Script.At(now, now);
        lock (_gate)
        {
            var values = new Dictionary<string, object>(moment.Values, StringComparer.Ordinal);
            foreach (var (k, v) in _held)
                values[k] = v;
            return values;
        }
    }

    private object State()
    {
        var previous = Now;
        var bytes = FrameNow(ref previous, consume: false);
        var frame = bytes is null ? null : TelemetryFrame.Decode(bytes);
        lock (_gate)
            return new
            {
                script = _script.Name,
                seconds = Math.Round(previous, 1),
                paused = _paused,
                clients = Clients,
                inWorld = frame is not null,
                held = _held,
                values = frame?.Values,
                // What has been triggered through the action call, newest last (1.3.52).
                triggered = Sdk.Triggered(),
            };
    }

    private static async Task Unary(HttpContext context, byte[] message)
    {
        context.Response.ContentType = "application/grpc";
        var prefix = new byte[5];
        BinaryPrimitives.WriteUInt32BigEndian(prefix.AsSpan(1), (uint)message.Length);
        await context.Response.Body.WriteAsync(prefix);
        await context.Response.Body.WriteAsync(message);
        context.Response.AppendTrailer("grpc-status", "0");
    }

    private async Task Stream(HttpContext context)
    {
        // The request is an empty message; read it so the call is complete.
        await context.Request.Body.CopyToAsync(System.IO.Stream.Null);
        context.Response.ContentType = "application/grpc";
        await context.Response.StartAsync();
        // HTTP/2 holds the headers until the first write; flushing them now is
        // what lets a client see the call taken while the menu sends nothing.
        await context.Response.Body.FlushAsync();
        lock (_gate) Clients++;

        var previous = Now;
        var prefix = new byte[5];
        try
        {
            using var tick = new PeriodicTimer(_interval);
            while (await tick.WaitForNextTickAsync(context.RequestAborted))
            {
                if (FrameNow(ref previous) is not { } frame)
                    continue;
                BinaryPrimitives.WriteUInt32BigEndian(prefix.AsSpan(1), (uint)frame.Length);
                await context.Response.Body.WriteAsync(prefix, context.RequestAborted);
                await context.Response.Body.WriteAsync(frame, context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted);
            }
        }
        catch (OperationCanceledException)
        {
        }
        finally
        {
            lock (_gate) Clients--;
        }
        if (!context.RequestAborted.IsCancellationRequested)
            context.Response.AppendTrailer("grpc-status", "0");
    }

    private static object Plain(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => e.TryGetInt64(out var l) ? l : e.GetDouble(),
        _ => e.ToString(),
    };

    public async ValueTask DisposeAsync()
    {
        if (_app is not null)
            await _app.DisposeAsync();
    }

    private const string ControlPage = """
        <!doctype html><html><head><meta charset="utf-8"><title>Telemetry mock</title>
        <style>
          body{font:14px system-ui;background:#0b1220;color:#d6e2f0;margin:24px}
          button{margin:3px;padding:6px 10px;background:#15233a;color:#d6e2f0;border:1px solid #2c4466;border-radius:4px;cursor:pointer}
          pre{background:#081019;padding:12px;max-height:60vh;overflow:auto}
          h2{font-size:14px;margin:16px 0 4px;color:#7fb6e6}
        </style></head><body>
        <h1>Telemetry mock</h1>
        <div id="head"></div>
        <h2>Script</h2>
        <button data-post="/pause">Pause</button><button data-post="/resume">Resume</button>
        <button data-post="/seek?seconds=0">Menu</button><button data-post="/seek?seconds=12">On foot</button>
        <button data-post="/seek?seconds=32">In the seat</button><button data-post="/seek?seconds=62">In space</button>
        <button data-post="/seek?seconds=75">Missile</button><button data-post="/seek?seconds=105">Landing</button>
        <button data-post="/clear">Clear held values</button>
        <h2>Hold</h2>
        <button data-set='{"vehicle.state.flight.state.gear":"DEPLOYED"}'>Gear down</button>
        <button data-set='{"vehicle.state.flight.state.gear":"RETRACTED"}'>Gear up</button>
        <button data-set='{"vehicle.state.flight.settings.ifcs_coupled.active":false}'>Decoupled</button>
        <button data-set='{"vehicle.state.flight.settings.ifcs_coupled.active":true}'>Coupled</button>
        <button data-set='{"vehicle.state.lights_enabled":true}'>Lights on</button>
        <button data-set='{"vehicle.state.lights_enabled":false}'>Lights off</button>
        <button data-set='{"vehicle.state.annunciators.misl":"MAJOR_FLASHING"}'>Missile warning</button>
        <button data-set='{"vehicle.state.annunciators.hit":"MAJOR_ON"}'>Taking hits</button>
        <button data-set='{"actor.state.operator_mode":"COMBAT"}'>Mode: combat</button>
        <button data-set='{"actor.state.operator_mode":"MINING"}'>Mode: mining</button>
        <button data-set='{"vehicle.state.flight.instruments.hydrogen_fuel":0.08}'>Hydrogen 8%</button>
        <button data-set='{"actor.vitals.oxygen.current":0.12}'>Oxygen 12%</button>
        <button data-post="/event?type=ACTOR_DOWNED">Event: downed</button>
        <button data-post="/world?inWorld=false">Back to the menu</button>
        <pre id="state"></pre>
        <script>
          const show = (s) => {
            document.getElementById('head').textContent = `${s.script} · ${s.seconds} s${s.paused ? ' (paused)' : ''} · ${s.inWorld ? 'in the world' : 'menu: sending nothing'} · ${s.clients} client(s)`;
            document.getElementById('state').textContent = JSON.stringify(s.values, null, 1);
          };
          const post = (url, body) => fetch(url, { method: 'POST', headers: { 'Content-Type': 'application/json' }, body: body || '{}' }).then(r => r.json()).then(show);
          document.querySelectorAll('[data-post]').forEach(b => b.onclick = () => post(b.dataset.post));
          document.querySelectorAll('[data-set]').forEach(b => b.onclick = () => post('/set', b.dataset.set));
          setInterval(() => fetch('/state').then(r => r.json()).then(show), 500);
        </script></body></html>
        """;
}

/// <summary>
/// A recorded stream (the CLI's <c>--telemetry --out</c> file) played back in a
/// loop at the rate it was recorded.
/// </summary>
public sealed class TelemetryReplay : ITelemetryScript
{
    private readonly List<TelemetryFrame> _frames = [];
    private readonly double _rate;

    public TelemetryReplay(string file, double framesPerSecond = 15.9)
    {
        var bytes = File.ReadAllBytes(file);
        for (var at = 0; at + 4 <= bytes.Length;)
        {
            var length = BitConverter.ToInt32(bytes, at);
            _frames.Add(TelemetryFrame.Decode(bytes.AsMemory(at + 4, length)));
            at += 4 + length;
        }
        if (_frames.Count == 0)
            throw new InvalidDataException($"{file} holds no frames.");
        _rate = framesPerSecond;
        Name = $"replay of {Path.GetFileName(file)} ({_frames.Count} frames)";
    }

    public string Name { get; }

    public TelemetryMoment At(double previous, double seconds)
    {
        var frame = _frames[(int)(seconds * _rate) % _frames.Count];
        return new TelemetryMoment(true, frame.Values, [.. frame.Sections], []);
    }
}
