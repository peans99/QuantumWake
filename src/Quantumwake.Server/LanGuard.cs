namespace Quantumwake.Server;

/// <summary>
/// What a machine other than this one may do, when the server is opened up.
/// </summary>
/// <remarks>
/// <para>
/// Binding to every interface binds the API with the dashboard, and neither has
/// a login. The purpose of <c>-Lan</c> is a tablet showing the dashboard, which
/// needs reads and the live feed and nothing else - so from off this machine,
/// that is all it gets.
/// </para>
/// <para>
/// The rule is stated by method rather than by a list of paths on purpose. A
/// deny-list of sensitive endpoints is a list somebody forgets to add to: the
/// endpoints that store UEX credentials, install StarStrings into the game
/// folder, move the wipe line and force a rescan are all POSTs, and so is
/// whatever gets added next week. Reads are the whitelist.
/// </para>
/// </remarks>
public static class LanGuard
{
    /// <summary>
    /// Whether a request from another machine may proceed.
    /// </summary>
    /// <param name="method">HTTP method, as written on the request.</param>
    /// <param name="path">Request path.</param>
    /// <remarks>
    /// The hub is allowed despite negotiating over POST: <c>LiveHub</c> declares
    /// no callable methods, so it only ever broadcasts outwards, and refusing it
    /// would take the live feed off the second screen - which is the feature.
    /// </remarks>
    /// <param name="paired">
    /// Whether the request carries a paired device's secret (1.3.77). It opens
    /// exactly one write, pressing a game action, and nothing else: a tablet
    /// was paired to be the Actions page, not to change settings.
    /// </param>
    public static bool AllowsFromElsewhere(string method, string path, bool paired = false) =>
        IsRead(method) || IsHub(path) || IsPairing(method, path) || (paired && IsPress(method, path));

    /// <summary>The path a device trades the PC's code at. The code is the proof; there is no other.</summary>
    private static bool IsPairing(string method, string path) =>
        method.Equals("POST", StringComparison.OrdinalIgnoreCase)
        && path.Equals("/api/tablets/pair", StringComparison.OrdinalIgnoreCase);

    /// <summary>The press a paired device may make, matched whole.</summary>
    public static bool IsPress(string method, string path) =>
        method.Equals("POST", StringComparison.OrdinalIgnoreCase)
        && path.Equals("/api/game/press", StringComparison.OrdinalIgnoreCase);

    private static bool IsRead(string method) =>
        method.Equals("GET", StringComparison.OrdinalIgnoreCase)
        || method.Equals("HEAD", StringComparison.OrdinalIgnoreCase)
        || method.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The SignalR endpoint, matched on whole segments.
    /// </summary>
    /// <remarks>
    /// StartsWith on the raw string would also admit "/hubbub" and anything else
    /// merely beginning those four characters, which is how a path allow-list
    /// turns into a hole.
    /// </remarks>
    private static bool IsHub(string path) =>
        path.Equals("/hub", StringComparison.OrdinalIgnoreCase)
        || path.StartsWith("/hub/", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Whether the Host a request from another address names is this machine
    /// (1.4.52): its address as digits, its Windows name, or that name on mDNS.
    /// </summary>
    /// <remarks>
    /// The loopback guard already refuses a Host naming another site, which is
    /// DNS rebinding to 127.0.0.1. With the network switch on the same trick
    /// works against the PC's LAN address: a page the pilot is reading points
    /// its own name at 192.168.x.y, and the browser then reads the history for
    /// it as same-origin. Such a request arrives from the LAN address, not
    /// loopback, so that guard never saw it. A tablet is given the address in
    /// digits (Settings prints it that way), so nothing real is turned away;
    /// a router's own suffix ("pc.lan") is, because a name ending in the
    /// machine's is exactly what an attacker can register.
    /// </remarks>
    public static bool NamesThisMachine(string host, string machineName)
    {
        if (System.Net.IPAddress.TryParse(host.Trim('[', ']'), out _)) return true;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase)) return true;
        return machineName.Length > 0
            && (host.Equals(machineName, StringComparison.OrdinalIgnoreCase)
                || host.Equals(machineName + ".local", StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>What to tell a request that came under another name.</summary>
    public const string WrongName =
        "Quantum Wake answers over the network only at this PC's address in digits, "
        + "as Settings shows it, or at the PC's own name.";

    /// <summary>What to tell whoever was refused.</summary>
    public const string Refusal =
        "Quantum Wake is read-only over the network. Changes have to be made on "
        + "the machine running it.";
}
