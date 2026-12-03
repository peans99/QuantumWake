using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.Logging;
using Quantumwake.Core.Telemetry;

namespace Quantumwake.Tests;

/// <summary>Writes protobuf the way the game does, for building frames and descriptors by hand.</summary>
internal sealed class ProtoWriter
{
    private readonly MemoryStream _out = new();

    public byte[] ToArray() => _out.ToArray();

    public ProtoWriter Varint(int number, ulong value) { Tag(number, 0); Raw(value); return this; }
    public ProtoWriter Bool(int number, bool value) => Varint(number, value ? 1UL : 0UL);
    public ProtoWriter Int(int number, long value) => Varint(number, (ulong)value);

    public ProtoWriter Float(int number, float value)
    {
        Tag(number, 5);
        Span<byte> b = stackalloc byte[4];
        BinaryPrimitives.WriteSingleLittleEndian(b, value);
        _out.Write(b);
        return this;
    }

    public ProtoWriter Bytes(int number, byte[] value) { Tag(number, 2); Raw((ulong)value.Length); _out.Write(value); return this; }
    public ProtoWriter Text(int number, string value) => Bytes(number, Encoding.UTF8.GetBytes(value));
    public ProtoWriter Message(int number, Action<ProtoWriter> body)
    {
        var inner = new ProtoWriter();
        body(inner);
        return Bytes(number, inner.ToArray());
    }

    private void Tag(int number, int wire) => Raw((ulong)(number << 3 | wire));

    private void Raw(ulong value)
    {
        while (value >= 0x80) { _out.WriteByte((byte)(value | 0x80)); value >>= 7; }
        _out.WriteByte((byte)value);
    }
}

public class TelemetryFrameTests
{
    /// <summary>A pilot in a Cutlass at 212 m/s with gear down, two guns and 1.25 M aUEC.</summary>
    internal static byte[] Flying() => new ProtoWriter()
        .Message(3, vehicle => vehicle.Message(2, state => state
            .Text(1, "Drake Cutlass Black")
            .Text(2, "DRAK_Cutlass_Black")
            .Varint(4, 1)
            .Message(7, a => a.Varint(9, 6))
            .Message(8, flight => flight
                .Message(1, s => s.Varint(2, 3))
                .Message(3, i => i.Float(1, 212.5f).Float(3, 0.75f).Message(4, g => g.Float(1, 1.5f).Float(2, 9f))))))
        .Message(4, weapons => weapons
            .Text(3, "Guns")
            .Message(4, w => w.Text(1, "CF-337 Panther").Bool(2, true).Bool(3, true))
            .Message(4, w => w.Text(1, "CF-337 Panther").Bool(2, true))
            .Message(5, c => c.Varint(1, 1).Varint(2, 24)))
        .Message(6, actor => actor
            .Message(1, v => v.Message(1, h => h.Float(1, 80f).Float(2, 100f)).Int(10, -1))
            .Message(2, s => s.Varint(1, 3).Varint(2, 1).Int(4, 1_250_000)))
        .ToArray();

    [Fact]
    public void A_frame_flattens_to_the_paths_the_proto_names()
    {
        var frame = TelemetryFrame.Decode(Flying());

        Assert.Empty(frame.Unknown);
        Assert.Equal("Drake Cutlass Black", frame.Text("vehicle.state.name"));
        Assert.Equal("SPACESHIP", frame.Text("vehicle.state.type"));
        Assert.Equal("MAJOR_ON", frame.Text("vehicle.state.annunciators.hit"));
        Assert.Equal("DEPLOYED", frame.Text("vehicle.state.flight.state.gear"));
        Assert.Equal(212.5f, frame.Float("vehicle.state.flight.instruments.speed"));
        Assert.Equal(9f, frame.Float("vehicle.state.flight.instruments.g_meter.max"));
        Assert.Equal("CF-337 Panther", frame.Text("weapons.weapons[1].name"));
        Assert.True(frame.Bool("weapons.weapons[0].ready_to_fire"));
        Assert.False(frame.Has("weapons.weapons[1].ready_to_fire"));
        Assert.Equal("DECOY", frame.Text("weapons.countermeasures[0].type"));
        Assert.Equal(24, frame.Long("weapons.countermeasures[0].amount"));
        Assert.Equal(1_250_000, frame.Long("actor.state.uec_balance"));
        Assert.Equal("SEATED", frame.Text("actor.state.locomotion"));
    }

    [Fact]
    public void A_negative_int32_reads_negative_rather_than_as_a_huge_number()
    {
        // int32 negatives travel as ten-byte sign-extended varints.
        var frame = TelemetryFrame.Decode(Flying());

        Assert.Equal(-1, frame.Long("actor.vitals.intoxication_level"));
    }

    [Fact]
    public void Sections_carry_the_presence_scalars_cannot()
    {
        // An empty flight message still says "flying"; no flight message says not.
        var parked = new ProtoWriter().Message(3, v => v.Message(2, s => s.Text(1, "Aurora").Message(8, _ => { }))).ToArray();
        var walking = new ProtoWriter().Message(6, a => a.Message(2, s => s.Varint(1, 1))).ToArray();

        Assert.Contains("vehicle.state.flight", TelemetryFrame.Decode(parked).Sections);
        Assert.Null(TelemetryFrame.Decode(parked).Float("vehicle.state.flight.instruments.speed"));
        Assert.DoesNotContain("vehicle", TelemetryFrame.Decode(walking).Sections);
    }

    [Fact]
    public void A_field_the_table_does_not_know_is_reported_by_number_not_dropped()
    {
        var bytes = new ProtoWriter()
            .Message(3, v => v.Message(2, s => s.Text(1, "Aurora").Float(42, 1f)))
            .Message(9, _ => { })
            .ToArray();

        var frame = TelemetryFrame.Decode(bytes);

        Assert.Equal("Aurora", frame.Text("vehicle.state.name"));
        Assert.Equal(["vehicle.state.#42", "#9"], frame.Unknown);
    }

    [Fact]
    public void A_known_field_with_another_wire_type_is_a_schema_change_not_a_value()
    {
        // speed arriving as a varint means the field was retyped or renumbered.
        var bytes = new ProtoWriter().Message(3, v => v.Message(2, s => s.Message(8, f => f.Message(3, i => i.Varint(1, 212))))).ToArray();

        var frame = TelemetryFrame.Decode(bytes);

        Assert.False(frame.Has("vehicle.state.flight.instruments.speed"));
        Assert.Equal(["vehicle.state.flight.instruments.speed (wire type 0)"], frame.Unknown);
    }

    [Fact]
    public void An_enum_value_this_table_lacks_comes_out_as_its_number()
    {
        var bytes = new ProtoWriter().Message(5, e => e.Message(1, g => g.Varint(1, 2)).Message(1, g => g.Varint(1, 9))).ToArray();

        var frame = TelemetryFrame.Decode(bytes);

        Assert.Equal("ACTOR_DEAD", frame.Text("events.events[0].type"));
        Assert.Equal("9", frame.Text("events.events[1].type"));
    }

    [Fact]
    public void Truncated_bytes_fail_loudly()
    {
        var bytes = Flying();

        Assert.Throws<FormatException>(() => TelemetryFrame.Decode(bytes.AsMemory(0, bytes.Length - 3)));
    }
}

/// <summary>
/// The client against a Kestrel h2c endpoint standing in for the game, so the
/// HTTP/2 and gRPC framing are exercised for real and not only the decoder.
/// </summary>
public class TelemetryClientTests
{
    private static async Task<(WebApplication App, string Endpoint)> Serve(RequestDelegate handler)
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, 0, o => o.Protocols = HttpProtocols.Http2));
        var app = builder.Build();
        app.MapPost($"/{TelemetrySchema.Package}.{TelemetrySchema.Service}/{TelemetrySchema.StreamMethod}", handler);
        await app.StartAsync();
        return (app, app.Urls.First());
    }

    private static async Task Frame(HttpResponse response, byte[] message)
    {
        var prefix = new byte[5];
        BinaryPrimitives.WriteUInt32BigEndian(prefix.AsSpan(1), (uint)message.Length);
        await response.Body.WriteAsync(prefix);
        await response.Body.WriteAsync(message);
        await response.Body.FlushAsync();
    }

    [Fact]
    public async Task A_stream_of_frames_arrives_whole_and_in_order()
    {
        string? contentType = null;
        long? requestLength = null;
        var (app, endpoint) = await Serve(async context =>
        {
            contentType = context.Request.ContentType;
            using var body = new MemoryStream();
            await context.Request.Body.CopyToAsync(body);
            requestLength = body.Length;

            context.Response.ContentType = "application/grpc";
            await Frame(context.Response, TelemetryFrameTests.Flying());
            await Frame(context.Response, []);
            await Frame(context.Response, new ProtoWriter().Message(8, t => t.Bool(1, true)).ToArray());
            context.Response.AppendTrailer("grpc-status", "0");
        });
        await using var _ = app;

        using var client = new TelemetryClient(endpoint);
        var frames = new List<TelemetryFrame>();
        await foreach (var message in client.StreamAsync())
            frames.Add(TelemetryFrame.Decode(message));

        Assert.Equal("application/grpc", contentType);
        Assert.Equal(5, requestLength);
        Assert.Equal(3, frames.Count);
        Assert.Equal(212.5f, frames[0].Float("vehicle.state.flight.instruments.speed"));
        Assert.Empty(frames[1].Sections);
        Assert.True(frames[2].Bool("turret.light_amplification"));
    }

    [Fact]
    public async Task A_refused_call_says_which_status_it_got()
    {
        var (app, endpoint) = await Serve(context =>
        {
            context.Response.ContentType = "application/grpc";
            context.Response.Headers["grpc-status"] = "12";
            context.Response.Headers["grpc-message"] = "telemetry%20disabled";
            return Task.CompletedTask;
        });
        await using var _ = app;

        using var client = new TelemetryClient(endpoint);
        var e = await Assert.ThrowsAsync<TelemetryUnavailableException>(async () =>
        {
            await foreach (var __ in client.StreamAsync()) { }
        });

        Assert.Equal(TelemetryFailure.GrpcStatus, e.Failure);
        Assert.Contains("UNIMPLEMENTED", e.Message);
        Assert.Contains("telemetry disabled", e.Message);
    }

    [Fact]
    public async Task An_error_after_frames_still_surfaces()
    {
        var (app, endpoint) = await Serve(async context =>
        {
            context.Response.ContentType = "application/grpc";
            await Frame(context.Response, TelemetryFrameTests.Flying());
            context.Response.AppendTrailer("grpc-status", "14");
        });
        await using var _ = app;

        using var client = new TelemetryClient(endpoint);
        var got = 0;
        var e = await Assert.ThrowsAsync<TelemetryUnavailableException>(async () =>
        {
            await foreach (var __ in client.StreamAsync()) got++;
        });

        Assert.Equal(1, got);
        Assert.Contains("UNAVAILABLE", e.Message);
    }

    [Fact]
    public async Task A_plain_web_server_is_not_mistaken_for_the_game()
    {
        var (app, endpoint) = await Serve(context =>
        {
            context.Response.ContentType = "text/html";
            return context.Response.WriteAsync("<html></html>");
        });
        await using var _ = app;

        using var client = new TelemetryClient(endpoint);
        var e = await Assert.ThrowsAsync<TelemetryUnavailableException>(async () =>
        {
            await foreach (var __ in client.StreamAsync()) { }
        });

        Assert.Equal(TelemetryFailure.NotGrpc, e.Failure);
    }

    [Fact]
    public async Task No_game_running_reads_as_nothing_listening()
    {
        // A port that was free a moment ago: bound, read, closed.
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();

        using var client = new TelemetryClient($"http://127.0.0.1:{port}");
        var e = await Assert.ThrowsAsync<TelemetryUnavailableException>(async () =>
        {
            await foreach (var __ in client.StreamAsync()) { }
        });

        Assert.Equal(TelemetryFailure.NotListening, e.Failure);
    }
}

/// <summary>
/// The schema check, run over a fake exe: the table serialized back into
/// FileDescriptorProtos the way the C++ runtime stores them, buried in noise.
/// </summary>
public class TelemetrySchemaCheckTests
{
    private static readonly Dictionary<TelemetryKind, int> Types = new()
    {
        [TelemetryKind.Bool] = 8, [TelemetryKind.Float] = 2, [TelemetryKind.Int32] = 5, [TelemetryKind.Int64] = 3,
        [TelemetryKind.UInt32] = 13, [TelemetryKind.String] = 9, [TelemetryKind.Enum] = 14, [TelemetryKind.Message] = 11,
    };

    private static string Screaming(string pascal) =>
        System.Text.RegularExpressions.Regex.Replace(pascal, "(?<=[a-z0-9])(?=[A-Z])", "_").ToUpperInvariant();

    /// <summary>The table as descriptors, with <paramref name="edit"/> applied to each field on the way.</summary>
    private static byte[] FakeExe(Func<string, TelemetryField, TelemetryField>? edit = null)
    {
        edit ??= (_, f) => f;
        var pkg = "." + TelemetrySchema.Package + ".";

        void Enum(ProtoWriter w, string full)
        {
            var shortName = full[(full.LastIndexOf('.') + 1)..];
            w.Text(1, shortName);
            var names = TelemetrySchema.Enums[full];
            for (var i = 0; i < names.Length; i++)
                w.Message(2, v => v.Text(1, $"{Screaming(shortName)}_{names[i]}").Varint(2, (ulong)i));
        }

        void Message(ProtoWriter w, string full)
        {
            w.Text(1, full[(full.LastIndexOf('.') + 1)..]);
            foreach (var original in TelemetrySchema.Messages[full])
            {
                var f = edit(full, original);
                w.Message(2, d =>
                {
                    d.Text(1, f.Name).Varint(3, (ulong)f.Number).Varint(4, f.Repeated ? 3UL : 1UL).Varint(5, (ulong)Types[f.Kind]);
                    if (f.Type is not null) d.Text(6, pkg + f.Type);
                });
            }
            foreach (var nested in TelemetrySchema.Messages.Keys.Where(k => k.StartsWith(full + ".", StringComparison.Ordinal) && !k[(full.Length + 1)..].Contains('.')))
                w.Message(3, n => Message(n, nested));
            foreach (var nested in TelemetrySchema.Enums.Keys.Where(k => k.StartsWith(full + ".", StringComparison.Ordinal)))
                w.Message(4, n => Enum(n, nested));
        }

        var types = new ProtoWriter().Text(1, "sc/game/telemetry/v1/types.proto").Text(2, TelemetrySchema.Package);
        foreach (var name in TelemetrySchema.Messages.Keys.Where(k => !k.Contains('.') && k is not "TelemetryStreamRequest" and not TelemetrySchema.Root))
            types.Message(4, m => Message(m, name));
        foreach (var name in TelemetrySchema.Enums.Keys.Where(k => !k.Contains('.')))
            types.Message(5, e => Enum(e, name));
        types.Text(12, "proto3");

        var api = new ProtoWriter().Text(1, "sc/game/telemetry/v1/api.proto").Text(2, TelemetrySchema.Package)
            .Text(3, "sc/game/telemetry/v1/types.proto");
        api.Message(4, m => Message(m, "TelemetryStreamRequest"));
        api.Message(4, m => Message(m, TelemetrySchema.Root));
        api.Message(6, s => s.Text(1, TelemetrySchema.Service).Message(2, m => m
            .Text(1, TelemetrySchema.StreamMethod).Text(2, pkg + "TelemetryStreamRequest").Text(3, pkg + TelemetrySchema.Root).Bool(6, true)));
        api.Text(12, "proto3");

        // Noise either side, and the bare file name as a plain string the way
        // the exe also carries it, which must not count as a descriptor.
        var noise = new byte[4096];
        new Random(7).NextBytes(noise);
        using var exe = new MemoryStream();
        exe.Write(noise);
        exe.Write(Encoding.ASCII.GetBytes("\0sc/game/telemetry/v1/types.proto\0"));
        exe.Write(types.ToArray());
        exe.Write(noise);
        exe.Write(api.ToArray());
        exe.Write(noise);
        return exe.ToArray();
    }

    [Fact]
    public void The_table_reads_back_from_its_own_descriptors_with_no_differences()
    {
        var found = TelemetrySchemaCheck.Read(FakeExe());

        Assert.NotNull(found);
        Assert.Equal(["sc/game/telemetry/v1/types.proto", "sc/game/telemetry/v1/api.proto"], found.Files);
        Assert.Equal(TelemetrySchema.Messages.Count, found.Messages.Count);
        Assert.Equal(TelemetrySchema.Enums.Count, found.Enums.Count);
        Assert.Empty(TelemetrySchemaCheck.Compare(found));
    }

    [Fact]
    public void A_renumbered_field_is_named()
    {
        // The failure the check exists for: speed moved, and would otherwise
        // decode as whatever took its number.
        var found = TelemetrySchemaCheck.Read(FakeExe((message, f) =>
            message == "VehicleFlightInstruments" && f.Name == "speed" ? f with { Number = 11 } : f))!;

        var diffs = TelemetrySchemaCheck.Compare(found);

        Assert.Contains("VehicleFlightInstruments.speed = 11: not in the table", diffs);
        Assert.Contains("VehicleFlightInstruments.speed = 1: gone from the exe", diffs);
    }

    [Fact]
    public void A_retyped_field_is_named()
    {
        var found = TelemetrySchemaCheck.Read(FakeExe((message, f) =>
            message == "ActorState" && f.Name == "uec_balance" ? f with { Kind = TelemetryKind.Float } : f))!;

        Assert.Single(TelemetrySchemaCheck.Compare(found), d => d.StartsWith("ActorState field 4:", StringComparison.Ordinal));
    }

    [Fact]
    public void An_exe_without_the_api_says_so()
    {
        Assert.Null(TelemetrySchemaCheck.Read(Encoding.ASCII.GetBytes("nothing here sc/game/telemetry/v1/types.proto at all")));
    }
}
