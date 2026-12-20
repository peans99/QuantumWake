using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>
/// Pairing a tablet so the Actions page presses from it (1.3.77). The rules
/// about who may call what are <see cref="LanGuard"/>'s; this is the API the
/// page uses on either side.
/// </summary>
public static class TabletEndpoints
{
    /// <summary>The header a paired device sends its secret in.</summary>
    /// <remarks>
    /// A header rather than a cookie: a browser attaches a cookie to a form
    /// another site posts here, and never a header a page cannot read.
    /// </remarks>
    public const string Header = "X-Quantumwake-Tablet";

    public static void Map(WebApplication app, bool listening, int port)
    {
        app.MapGet("/api/tablets", (HttpContext ctx, TabletPairingStore store) =>
        {
            if (!Here(ctx))
            {
                // Another device learns only whether it is paired: the list of
                // devices and the code are this machine's to see.
                return Results.Ok(new { here = false, listening, paired = store.Knows(ctx.Request.Headers[Header]) });
            }
            var code = store.Code;
            return Results.Ok(new
            {
                here = true,
                listening,
                network = store.Current.Network,
                addresses = listening ? Addresses(port) : [],
                code = code?.Code,
                codeExpiresAt = code?.ExpiresAt,
                tablets = store.Tablets.Select(t => new { t.Id, t.Name, t.PairedAt, t.LastPress }),
            });
        });

        app.MapPost("/api/tablets/code", (TabletPairingStore store) => Results.Ok(store.NewCode()));
        app.MapDelete("/api/tablets/code", (TabletPairingStore store) =>
        {
            store.CancelCode();
            return Results.NoContent();
        });

        app.MapPost("/api/tablets/pair", (TabletPairBody body, TabletPairingStore store) =>
            store.Pair(body.Code, body.Name) is { } paired
                ? Results.Ok(new { paired.Tablet.Id, paired.Tablet.Name, token = paired.Token })
                : Results.Json(
                    new { message = "That code is not the one showing on the PC, or it has run out. Make a new one on the PC's Actions page." },
                    statusCode: StatusCodes.Status403Forbidden));

        app.MapDelete("/api/tablets/{id}", (string id, TabletPairingStore store) =>
            store.Forget(id) ? Results.NoContent() : Results.NotFound());

        app.MapPost("/api/tablets/network", (TabletNetworkBody body, TabletPairingStore store) =>
        {
            var now = store.SetNetwork(body.On);
            return Results.Ok(new { network = now.Network, listening, restart = now.Network != listening });
        });
    }

    /// <summary>
    /// The LAN guard's answer for a request from another machine, with a
    /// paired device's secret looked at only for the one press it opens.
    /// </summary>
    public static bool AllowsFromElsewhere(HttpContext ctx, TabletPairingStore store)
    {
        var method = ctx.Request.Method;
        var path = ctx.Request.Path.Value ?? "/";
        var paired = LanGuard.IsPress(method, path) && store.Press(ctx.Request.Headers[Header]) is not null;
        return LanGuard.AllowsFromElsewhere(method, path, paired);
    }

    internal static bool Here(HttpContext ctx) =>
        ctx.Connection.RemoteIpAddress is not { } remote || IPAddress.IsLoopback(remote);

    /// <summary>
    /// Where a tablet can reach this machine: the IPv4 address of every
    /// network that is up, the way a person types it.
    /// </summary>
    private static string[] Addresses(int port)
    {
        try
        {
            return [.. NetworkInterface.GetAllNetworkInterfaces()
                .Where(n => n.OperationalStatus == OperationalStatus.Up && n.NetworkInterfaceType != NetworkInterfaceType.Loopback)
                .SelectMany(n => n.GetIPProperties().UnicastAddresses)
                .Select(a => a.Address)
                .Where(a => a.AddressFamily == AddressFamily.InterNetwork && !IPAddress.IsLoopback(a))
                // 169.254 is Windows giving up on DHCP: nothing reaches it.
                .Where(a => a.GetAddressBytes() is not [169, 254, ..])
                .Select(a => $"http://{a}:{port}/")
                .Distinct()];
        }
        catch (NetworkInformationException)
        {
            return [];
        }
    }
}

public sealed record TabletPairBody(string? Code, string? Name);
public sealed record TabletNetworkBody(bool On);
