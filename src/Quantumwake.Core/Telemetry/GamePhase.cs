namespace Quantumwake.Core.Telemetry;

/// <summary>
/// Where the game itself says it is (1.4.6): the main menu, a loading screen
/// or the world; whether the pause menu is up; and which game mode is running.
/// From 5.0's <c>game</c> block, which the SDK's types.proto says is in every
/// frame, menus included. 4.10 has no such block, and the stand-in game does
/// not send one unless told to, so everything that reads this treats a null as
/// "the game did not say" and carries on as before.
/// </summary>
/// <param name="State">FRONT_END, LOADING or IN_GAME; null when not sent (UNSPECIFIED is zero, and protobuf never sends a zero).</param>
/// <param name="MenuOpen">The pause menu. Only ever true: a false is never sent either.</param>
/// <param name="Mode">The game mode's record name, <c>SC_Default</c> for the universe; null when not sent.</param>
public sealed record GamePhase(string? State, bool MenuOpen, string? Mode)
{
    public const string FrontEnd = "FRONT_END";
    public const string Loading = "LOADING";
    public const string InGame = "IN_GAME";

    /// <summary>
    /// The LIVE exe on this machine names 28 game modes beside the universe,
    /// every one <c>EA_</c>: Arena Commander's, Star Marine's and the races',
    /// EA_Duel, EA_FreeFlight, EA_VanduulSwarm, EA_TheatersOfWar, EA_GravRace.
    /// The universe is <c>SC_Default</c> and the main menu <c>SC_Frontend</c>.
    /// </summary>
    public bool Arena => Mode is { } m && m.StartsWith("EA_", StringComparison.Ordinal);

    /// <summary>The main menu or a loading screen, by the state or the mode's name.</summary>
    public bool OutOfWorld => State is FrontEnd or Loading
        || string.Equals(Mode, "SC_Frontend", StringComparison.Ordinal);

    /// <summary>
    /// Whether this moment is universe play, for the hours a rate divides by.
    /// The pause menu counts: the universe does not stop while it is up, a jump
    /// or a refinery job carries on, and the log's own in-game hours, which the
    /// trading rate uses, count it too. A mode the app has never heard of
    /// counts as well, rather than losing an evening to a name CIG renamed.
    /// </summary>
    public bool CountsAsPlay => !OutOfWorld && !Arena;

    /// <summary>The game block of a frame, or null when the frame has none.</summary>
    public static GamePhase? Of(TelemetryFrame? frame)
    {
        if (frame is null) return null;
        var state = frame.Text("game.state") is { Length: > 0 } s and not "UNSPECIFIED" ? s : null;
        var mode = frame.Text("game.game_mode") is { Length: > 0 } m ? m : null;
        var menu = frame.Bool("game.menu_open");
        return state is null && mode is null && !menu ? null : new GamePhase(state, menu, mode);
    }

    /// <summary>One line for the logbook: "in game · SC_Default · menu open".</summary>
    public string Describe()
    {
        var parts = new List<string>
        {
            State switch { FrontEnd => "front end", Loading => "loading", InGame => "in game", _ => "state not sent" },
        };
        if (Mode is not null) parts.Add(Mode);
        if (MenuOpen) parts.Add("menu open");
        return string.Join(" · ", parts);
    }
}
