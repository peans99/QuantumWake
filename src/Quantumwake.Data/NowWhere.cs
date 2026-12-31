using Quantumwake.Core.Locations;
using Quantumwake.Core.State;
using Quantumwake.Core.Telemetry;

namespace Quantumwake.Data;

/// <summary>
/// Where the pilot is, decided once (1.4.74): the place the game's telemetry
/// names while a frame is fresh, otherwise the log's guess with its confidence.
/// </summary>
/// <remarks>
/// Until 1.4.74 the server sent both and each surface chose for itself: five
/// copies of the choice, and the status card never made it, so it could show
/// an old log place under a header naming the right one. The log's own fields
/// stay on <c>NowState</c> beside this one, because the briefing, the trade
/// advice and the flight plan need the log's place id and the stream sends
/// none the app can join to its own.
/// <para>
/// The game answers in open space too, by naming the system and nothing in it
/// ("Nyx System", or "Stanton System > Stanton" with the star). Until 1.4.76
/// that name was shown as the system and again as the place. It is a positive
/// answer, so the log's last station is not put back as the place: it is
/// offered beside it as <see cref="LastKnown"/>.
/// </para>
/// </remarks>
/// <param name="Source">"game" or "log". Only the log's place is a guess, so only it has a confidence.</param>
/// <param name="Place">The innermost name: "Lorville". "Open space" when the game names only the system.</param>
/// <param name="System">The outermost, or null when the log's place belongs to no system the app knows.</param>
/// <param name="Chain">Outermost first, the system once: "Stanton System", "Hurston", "Lorville".</param>
/// <param name="Within">What the place is in, nearest first and two at most: "Hurston", "Stanton System".</param>
/// <param name="Confidence">"Low", "Medium" or "High" from the log; null from the game.</param>
/// <param name="Kind">"place", "body" when the game names a planet or moon and nothing on it, or "space".</param>
/// <param name="LastKnown">The log's last named place, only when the game names none now. Where the pilot was, never where they are.</param>
public sealed record NowWhere(
    string Source,
    string Place,
    string? System,
    IReadOnlyList<string> Chain,
    IReadOnlyList<string> Within,
    string? Confidence,
    string Kind = NowWhere.AtPlace,
    string? LastKnown = null)
{
    public const string FromGame = "game";
    public const string FromLog = "log";
    public const string AtPlace = "place", AtBody = "body", InSpace = "space";
    public const string OpenSpace = "Open space";

    /// <summary>
    /// The game's names with the system said once: it lists the star under the
    /// system by the system's own name ("Stanton System > Stanton > microTech"),
    /// and being nowhere but at the star is open space.
    /// </summary>
    public static (string Kind, IReadOnlyList<string> Chain) Read(IReadOnlyList<string> names)
    {
        var system = names[0];
        var bare = system.EndsWith(" System", StringComparison.Ordinal) ? system[..^" System".Length] : system;
        List<string> inside = [.. names.Skip(1).Where((n, i) => i > 0 || !Same(n, bare))];
        // A lone name is a system only if it says so: calling a place the
        // stream sent without its system "open space" would be a wrong claim.
        if (inside.Count == 0)
            return names.Count > 1 || bare != system || Systems.Contains(system)
                ? (InSpace, [system, OpenSpace]) : (AtPlace, [system]);
        return (IsBody(inside[^1], bare) ? AtBody : AtPlace, [system, .. inside]);
    }

    private static readonly HashSet<string> Systems = new(StringComparer.OrdinalIgnoreCase) { "Stanton", "Pyro", "Nyx" };

    /// <summary>
    /// A planet or moon by name. The stream sends no type, and a station at
    /// the star ("Nyx System > Nyx > Stanton Gateway") sits as deep as a
    /// planet does. A body not known here reads as any other place.
    /// </summary>
    private static bool IsBody(string name, string system) =>
        Universe.StantonBodies.Values.Contains(name, StringComparer.OrdinalIgnoreCase)
        || Universe.PyroBodies.Values.Contains(name, StringComparer.OrdinalIgnoreCase)
        || Same(name, "Delamar")
        || (name.StartsWith(system + " ", StringComparison.OrdinalIgnoreCase) && name[(system.Length + 1)..].All(c => c is 'I' or 'V'));

    private static bool Same(string a, string b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <param name="says">From a fresh frame, or null: this does not judge freshness, <c>TelemetryService.Fresh</c> does.</param>
    /// <param name="phase">The same frame's game block. In the main menu or a loading screen there is no place to name, and the log's last one is not where the pilot is.</param>
    /// <param name="log">What the log state machine believes.</param>
    public static NowWhere? Resolve(GameSays? says, GamePhase? phase, PlayerLocation log)
    {
        if (phase?.OutOfWorld == true) return null;

        if (says?.Place is { Count: > 0 } place)
        {
            var (kind, chain) = Read(place);
            var last = kind == AtPlace ? null : log.Current?.DisplayName;
            return new NowWhere(FromGame, chain[^1], chain[0], chain, [.. chain.SkipLast(1).Reverse().Take(2)], null,
                kind, last is null || Same(last, chain[^1]) ? null : last);
        }

        if (log.Current is not { } at) return null;
        string?[] names = [at.System, at.Body, at.DisplayName];
        string?[] within = [at.Body, at.System];
        return new NowWhere(FromLog, at.DisplayName, at.System,
            [.. names.OfType<string>().Where(n => n.Length > 0).Distinct()],
            [.. within.OfType<string>().Where(n => n.Length > 0)],
            log.Confidence.ToString());
    }
}

/// <summary>
/// Whether the game is closed, in its menus, loading or being played, decided
/// once (1.4.74) from the frame, the process and the log.
/// </summary>
public static class GameStateNow
{
    public const string Closed = "closed", Menu = "menu", Loading = "loading", Playing = "playing";

    /// <remarks>
    /// A fresh frame is the game speaking, so it outweighs a process check
    /// that missed and a log that stopped: the cockpit display already took
    /// it that way and the Now page did not. A game block that is not the
    /// menu or a loading screen is play, the pause menu included. A frame with
    /// no game block (4.10) proves only that the game runs, and the log's
    /// gamerules say the rest, as they do with no frame at all.
    /// </remarks>
    public static string Resolve(bool running, bool freshFrame, GamePhase? phase, bool logInGame)
    {
        if (!freshFrame && !running) return Closed;
        if (freshFrame && phase is not null)
            return !phase.OutOfWorld ? Playing : phase.State == GamePhase.Loading ? Loading : Menu;
        return logInGame ? Playing : Menu;
    }
}
