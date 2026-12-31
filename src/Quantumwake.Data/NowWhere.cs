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
/// </remarks>
/// <param name="Source">"game" or "log". Only the log's place is a guess, so only it has a confidence.</param>
/// <param name="Place">The innermost name: "Lorville". In open space the game names only the system, and that is the place then.</param>
/// <param name="System">The outermost, or null when the log's place belongs to no system the app knows.</param>
/// <param name="Chain">Outermost first, no name twice: "Stanton", "Hurston", "Lorville".</param>
/// <param name="Within">What the place is in, nearest first and two at most: "Hurston", "Stanton".</param>
/// <param name="Confidence">"Low", "Medium" or "High" from the log; null from the game.</param>
public sealed record NowWhere(
    string Source,
    string Place,
    string? System,
    IReadOnlyList<string> Chain,
    IReadOnlyList<string> Within,
    string? Confidence)
{
    public const string FromGame = "game";
    public const string FromLog = "log";

    /// <param name="says">From a fresh frame, or null: this does not judge freshness, <c>TelemetryService.Fresh</c> does.</param>
    /// <param name="phase">The same frame's game block. In the main menu or a loading screen there is no place to name, and the log's last one is not where the pilot is.</param>
    /// <param name="log">What the log state machine believes.</param>
    public static NowWhere? Resolve(GameSays? says, GamePhase? phase, PlayerLocation log)
    {
        if (phase?.OutOfWorld == true) return null;

        if (says?.Place is { Count: > 0 } place)
            return new NowWhere(FromGame, place[^1], place[0], place, [.. place.SkipLast(1).Reverse().Take(2)], null);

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
