using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Runtime.CompilerServices;

namespace Quantumwake.Core.Telemetry;

public enum TelemetryFailure
{
    /// <summary>Nothing accepts a connection on the port: the game is not running, or the API is off.</summary>
    NotListening,
    /// <summary>Something listens but does not speak gRPC over HTTP/2.</summary>
    NotGrpc,
    /// <summary>The service answered with a gRPC error status.</summary>
    GrpcStatus,
    /// <summary>The game refused the passphrase, or the call had none (5.0, gRPC status 16).</summary>
    Unauthenticated,
    /// <summary>A frame arrived that was not a complete gRPC message.</summary>
    BadFrame,
}

public sealed class TelemetryUnavailableException(TelemetryFailure failure, string message, Exception? inner = null)
    : Exception(message, inner)
{
    public TelemetryFailure Failure { get; } = failure;

    /// <summary>The gRPC status the game answered with, when it answered with one.</summary>
    public int? GrpcCode { get; init; }
}

/// <summary>
/// The game's <c>GameTelemetryService</c> calls, made by hand over HTTP/2:
/// <c>TelemetryStream</c>, and in 5.0 <c>ListTriggerableActions</c> and
/// <c>TriggerGameAction</c>.
/// </summary>
/// <remarks>
/// <para>
/// A server-streaming call is one POST whose response body is a run of
/// length-prefixed messages, and the call takes an empty request, so the whole
/// of gRPC needed here is the five-byte prefix and the <c>grpc-status</c>
/// trailer. Grpc.Net.Client would bring a package, generated code and the
/// regeneration problem <see cref="ProtoReader"/> exists to avoid.
/// </para>
/// <para>
/// The game listens in cleartext on loopback, so this is HTTP/2 with prior
/// knowledge (h2c): <see cref="HttpVersionPolicy.RequestVersionExact"/> makes
/// .NET open with the HTTP/2 preface instead of trying HTTP/1.1 first, which a
/// gRPC-only listener would drop.
/// </para>
/// </remarks>
/// <param name="endpoint">The game's address, or a stand-in's.</param>
/// <param name="passphrase">
/// Sent as <c>authorization: Bearer</c> when given: Star Citizen 5.0 refuses a
/// call without it (see <see cref="TelemetryPassphrase"/>). LIVE 4.10 asks for
/// none, and a call without the header is what it has always had.
/// </param>
public sealed class TelemetryClient(string endpoint = TelemetrySchema.DefaultEndpoint, string? passphrase = null) : IDisposable
{
    private readonly HttpClient _http = new(new SocketsHttpHandler
    {
        ConnectTimeout = TimeSpan.FromSeconds(2),
        // Loopback only: a proxy configured for the browser has no business here.
        UseProxy = false,
    })
    {
        Timeout = Timeout.InfiniteTimeSpan,
    };

    public string Endpoint { get; } = endpoint.TrimEnd('/');

    /// <summary>
    /// Opens the stream and yields each message's bytes as it arrives, until
    /// the game ends the call or <paramref name="cancel"/> fires.
    /// </summary>
    /// <param name="accepted">
    /// Called once the game has answered the call with a gRPC stream, before
    /// any frame: in the main menu that is all that happens, and a reader
    /// needs to tell "connected, nothing to send" from "still connecting".
    /// </param>
    /// <exception cref="TelemetryUnavailableException">The call could not be made or ended in error.</exception>
    public async IAsyncEnumerable<ReadOnlyMemory<byte>> StreamAsync(Action? accepted = null, [EnumeratorCancellation] CancellationToken cancel = default)
    {
        // An empty TelemetryStreamRequest.
        using var response = await SendAsync(TelemetrySchema.StreamMethod, [], cancel);
        accepted?.Invoke();
        await using var body = await response.Content.ReadAsStreamAsync(cancel);
        await foreach (var message in Messages(body, cancel))
            yield return message;
        if (Status(response.TrailingHeaders) is { } end && end.Code != 0)
            throw StatusError(end);
    }

    /// <summary>
    /// <c>ListTriggerableActions</c>: the actions the game will run for an
    /// application, which it filters to what is not used in combat.
    /// </summary>
    /// <exception cref="TelemetryUnavailableException">The call could not be made or ended in error.</exception>
    public async Task<IReadOnlyList<TriggerableAction>> ListActionsAsync(CancellationToken cancel = default) =>
        TelemetryActions.DecodeList(await CallAsync(TelemetryActions.ListMethod, [], cancel));

    /// <summary>
    /// <c>TriggerGameAction</c>: has the game run one action, whatever the
    /// player's key bindings are.
    /// </summary>
    /// <remarks>
    /// Only ever in answer to something the player did. The SDK's terms allow a
    /// display to follow telemetry by itself, never a command, and the game
    /// rate-limits these hard: a loop would be refused as well as forbidden.
    /// </remarks>
    /// <param name="holdMs">Press, then release after this long (the game clamps it to 10 s). Holdable actions only.</param>
    /// <exception cref="TelemetryUnavailableException">The call could not be made or ended in error.</exception>
    public async Task<TriggerResult> TriggerAsync(string action, uint? holdMs = null, CancellationToken cancel = default) =>
        TelemetryActions.DecodeTrigger(await CallAsync(TelemetryActions.TriggerMethod, TelemetryActions.EncodeTrigger(action, holdMs), cancel));

    /// <summary>A unary call: one request message, one response message.</summary>
    private async Task<ReadOnlyMemory<byte>> CallAsync(string method, byte[] payload, CancellationToken cancel)
    {
        using var response = await SendAsync(method, payload, cancel);
        await using var body = await response.Content.ReadAsStreamAsync(cancel);
        ReadOnlyMemory<byte>? reply = null;
        await foreach (var message in Messages(body, cancel))
            reply ??= message;
        if (Status(response.TrailingHeaders) is { } end && end.Code != 0)
            throw StatusError(end);
        return reply ?? throw new TelemetryUnavailableException(TelemetryFailure.BadFrame,
            $"{Endpoint} ended {method} without a reply.");
    }

    /// <summary>
    /// Posts one gRPC request and returns the response once its headers show a
    /// gRPC answer, or throws with what came back instead.
    /// </summary>
    private async Task<HttpResponseMessage> SendAsync(string method, byte[] payload, CancellationToken cancel)
    {
        var framed = new byte[5 + payload.Length];
        BinaryPrimitives.WriteUInt32BigEndian(framed.AsSpan(1), (uint)payload.Length);
        payload.CopyTo(framed, 5);
        // Not disposed here: an HTTP/2 request body can still be on its way
        // out when the response headers arrive, and a ByteArrayContent holds
        // nothing that needs releasing early.
        var request = new HttpRequestMessage(HttpMethod.Post,
            $"{Endpoint}/{TelemetrySchema.Package}.{TelemetrySchema.Service}/{method}")
        {
            Version = HttpVersion.Version20,
            VersionPolicy = HttpVersionPolicy.RequestVersionExact,
            Content = new ByteArrayContent(framed),
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/grpc");
        request.Headers.TryAddWithoutValidation("te", "trailers");
        request.Headers.TryAddWithoutValidation("grpc-accept-encoding", "identity");
        if (!string.IsNullOrEmpty(passphrase))
            request.Headers.TryAddWithoutValidation("authorization", $"Bearer {passphrase}");

        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancel);
        }
        catch (HttpRequestException e) when (Refused(e))
        {
            throw new TelemetryUnavailableException(TelemetryFailure.NotListening,
                $"Nothing is listening on {Endpoint}.", e);
        }
        catch (TaskCanceledException e) when (!cancel.IsCancellationRequested && e.InnerException is TimeoutException)
        {
            // Windows does not fail a connect to a closed loopback port at once:
            // it retries the SYN for about two seconds, so "refused" arrives as
            // the connect timeout running out instead.
            throw new TelemetryUnavailableException(TelemetryFailure.NotListening,
                $"Nothing accepted a connection on {Endpoint}.", e);
        }
        catch (HttpRequestException e)
        {
            throw new TelemetryUnavailableException(TelemetryFailure.NotGrpc,
                $"{Endpoint} answered, but not as an HTTP/2 gRPC service: {e.Message}", e);
        }

        // A call refused outright comes back "trailers-only": the status is
        // in the headers and there is no body.
        if (Status(response.Headers) is { } early && early.Code != 0)
        {
            response.Dispose();
            throw StatusError(early);
        }

        var type = response.Content.Headers.ContentType?.MediaType ?? "";
        if (response.StatusCode != HttpStatusCode.OK || !type.StartsWith("application/grpc", StringComparison.Ordinal))
        {
            response.Dispose();
            throw new TelemetryUnavailableException(TelemetryFailure.NotGrpc,
                $"{Endpoint} answered HTTP {(int)response.StatusCode} with '{type}', not a gRPC stream.");
        }
        return response;
    }

    /// <summary>The length-prefixed messages of a gRPC response body, until it ends.</summary>
    private static async IAsyncEnumerable<ReadOnlyMemory<byte>> Messages(Stream body, [EnumeratorCancellation] CancellationToken cancel)
    {
        var prefix = new byte[5];
        while (true)
        {
            var got = await ReadFully(body, prefix, cancel);
            if (got == 0)
                yield break;
            if (got < prefix.Length)
                throw new TelemetryUnavailableException(TelemetryFailure.BadFrame,
                    $"The stream ended {got} bytes into a message header.");
            if (prefix[0] != 0)
                throw new TelemetryUnavailableException(TelemetryFailure.BadFrame,
                    "The game sent a compressed message although only identity was offered.");

            var length = BinaryPrimitives.ReadUInt32BigEndian(prefix.AsSpan(1));
            if (length > 16 * 1024 * 1024)
                throw new TelemetryUnavailableException(TelemetryFailure.BadFrame,
                    $"A message claims {length:N0} bytes.");

            var message = new byte[length];
            if (await ReadFully(body, message, cancel) < message.Length)
                throw new TelemetryUnavailableException(TelemetryFailure.BadFrame,
                    "The stream ended part way through a message.");
            yield return message;
        }
    }

    private static async Task<int> ReadFully(Stream stream, byte[] into, CancellationToken cancel)
    {
        var at = 0;
        while (at < into.Length)
        {
            var n = await stream.ReadAsync(into.AsMemory(at), cancel);
            if (n == 0)
                break;
            at += n;
        }
        return at;
    }

    private static (int Code, string Message)? Status(HttpHeaders headers)
    {
        if (!headers.TryGetValues("grpc-status", out var codes) || !int.TryParse(codes.FirstOrDefault(), out var code))
            return null;
        var message = headers.TryGetValues("grpc-message", out var m) ? Uri.UnescapeDataString(m.FirstOrDefault() ?? "") : "";
        return (code, message);
    }

    private TelemetryUnavailableException StatusError((int Code, string Message) status) =>
        new(status.Code == 16 ? TelemetryFailure.Unauthenticated : TelemetryFailure.GrpcStatus,
            $"{Endpoint} refused the call: gRPC status {status.Code} ({StatusName(status.Code)})"
            + (status.Message.Length > 0 ? $": {status.Message}" : ".")
            + Meaning(status.Code))
        { GrpcCode = status.Code };

    /// <summary>
    /// What the 5.0 service means by the codes that are not plain refusals
    /// (api.proto, SDK 5.0.4), so a pilot reading the status line knows
    /// whether to wait, copy the passphrase again, or turn something on.
    /// </summary>
    private static string Meaning(int code) => code switch
    {
        8 => " The game locks every call out for up to a second after a burst of wrong passphrases.",
        14 => " The game has no telemetry passphrase yet.",
        16 => " Copy the passphrase from the game's Options again: making a new one ends every open stream.",
        _ => "",
    };

    /// <summary>The gRPC status names, for the codes a refused stream is likely to carry.</summary>
    public static string StatusName(int code) => code switch
    {
        1 => "CANCELLED", 2 => "UNKNOWN", 3 => "INVALID_ARGUMENT", 4 => "DEADLINE_EXCEEDED",
        5 => "NOT_FOUND", 7 => "PERMISSION_DENIED", 8 => "RESOURCE_EXHAUSTED", 9 => "FAILED_PRECONDITION",
        12 => "UNIMPLEMENTED", 13 => "INTERNAL", 14 => "UNAVAILABLE", 16 => "UNAUTHENTICATED",
        _ => code.ToString(),
    };

    private static bool Refused(HttpRequestException e) =>
        e.HttpRequestError == HttpRequestError.ConnectionError
        && e.InnerException is SocketException { SocketErrorCode: SocketError.ConnectionRefused or SocketError.TimedOut };

    public void Dispose() => _http.Dispose();
}
