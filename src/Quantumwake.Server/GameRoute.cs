using Quantumwake.Core.Telemetry;

namespace Quantumwake.Server;

/// <summary>Whether a press goes to the game's action call, and why not when it does not.</summary>
/// <param name="Game">True when the game offers the action and can run it as asked.</param>
/// <param name="Name">The game's own name for the action, as its list gave it.</param>
/// <param name="HoldMs">The hold to ask for, on a holdable action that needs one.</param>
/// <param name="Why">Why the key is used instead; null when the route is the game.</param>
public sealed record RouteChoice(bool Game, string? Name = null, uint? HoldMs = null, string? Why = null)
{
    public static RouteChoice Key(string why) => new(false, Why: why);
}

/// <summary>What became of a press sent to the game.</summary>
public enum GameRun
{
    /// <summary>The game ran it.</summary>
    Ran,

    /// <summary>
    /// The game was asked and said no for a reason a key would not get round:
    /// the action is not available where the pilot is, a menu is open, or it
    /// was pressed again too soon. Pressing the key then would do whatever
    /// else that key does in the map that is active.
    /// </summary>
    Refused,

    /// <summary>The game cannot be used for this press; the key is pressed as before.</summary>
    UseKey,
}

/// <param name="Word">For a refusal, the reason in a word or two the key can show for a moment (1.3.58): "not here", "blocked", "too soon".</param>
public sealed record GameRunResult(GameRun Run, string Message, string? Word = null)
{
    public bool Ran => Run == GameRun.Ran;
    public bool UseKey => Run == GameRun.UseKey;
    public static GameRunResult Key(string why) => new(GameRun.UseKey, why);
}

/// <summary>
/// Presses through Star Citizen 5.0's own action call (S2, docs/plan-streamdeck.md):
/// the deck, voice and the MFD's buttons all ask here first, and press the
/// key as before only when the game cannot run the action.
/// </summary>
/// <remarks>
/// <para>
/// Through the game an action works with no key bound and with the game in
/// the background. Its limits are the game's: it runs only what its list
/// offers, never combat, and only while the pilot has turned on Game
/// Telemetry Actions.
/// </para>
/// <para>
/// The game is asked only while its telemetry is streaming. A connect to a
/// closed loopback port takes Windows about two seconds to refuse, and every
/// press with the game closed would wait that long before reaching the key.
/// </para>
/// </remarks>
public sealed class GameRoute(TelemetryActionService actions, ILogger<GameRoute> logger, TelemetryService? telemetry = null, TimeProvider? clock = null)
{
    /// <summary>
    /// How long a press waits on the game before falling back to the key. A
    /// local call answers in milliseconds; a game stuck loading may not answer
    /// at all, and a deck key held that long reads as broken.
    /// </summary>
    public static readonly TimeSpan Wait = TimeSpan.FromSeconds(1);

    /// <summary>
    /// <see cref="Wait"/>, unless a test says otherwise. A property rather
    /// than a constant because the tests' stand-in for the game is a real
    /// HTTP/2 server: on a slow CI runner (run 50636009449, the suite at
    /// 1 m 48 s instead of 1 m 10 s) its first answer took over a second, and
    /// two tests about what the game answered failed on the fallback instead.
    /// </summary>
    public TimeSpan WaitFor { get; init; } = Wait;

    /// <summary>The list is read again at most this often when a press finds it missing or from another build.</summary>
    public static readonly TimeSpan RefreshEvery = TimeSpan.FromMinutes(1);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Lock _gate = new();
    private DateTimeOffset _refreshedAt = DateTimeOffset.MinValue;

    /// <summary>
    /// Whether the game will run <paramref name="name"/> from <paramref name="map"/>,
    /// with a hold of <paramref name="holdSeconds"/> (0 for a plain press).
    /// </summary>
    /// <remarks>
    /// Matched by name within its action map first: the game's category is the
    /// action map, and a name alone is taken only when it is the one entry by
    /// that name. A hold the game cannot do leaves the press to the key rather
    /// than turning it into a tap: the hold is how the action is meant to be
    /// pressed, and for self destruct it is the safety catch.
    /// </remarks>
    public static RouteChoice Choose(bool enabled, TriggerableList known, string map, string name, double holdSeconds)
    {
        if (!enabled)
            return RouteChoice.Key("game telemetry is off");
        if (known.Actions.Count == 0)
            return RouteChoice.Key("the game has not been asked for its list of actions");
        if (!known.Current)
            return RouteChoice.Key($"the game's list of actions is from build {known.Build ?? "unknown"}, not the one installed");
        var offered = known.Actions.FirstOrDefault(a => a.Name == name && a.Category == map)
            ?? (known.Actions.Count(a => a.Name == name) == 1 ? known.Actions.First(a => a.Name == name) : null);
        if (offered is null)
            return RouteChoice.Key("the game does not offer it");
        if (holdSeconds <= 0)
            return new RouteChoice(true, offered.Name);
        if (!offered.Holdable)
            return RouteChoice.Key("it is pressed by holding, and the game cannot hold it");
        var ms = (uint)Math.Clamp(Math.Round(holdSeconds * 1000), 1, TelemetryActions.MaxHoldMs);
        return new RouteChoice(true, offered.Name, ms);
    }

    /// <summary>The route against the list as kept, without asking the game anything.</summary>
    /// <remarks>
    /// This is where a press is sent first, and nothing more: the list says
    /// what the game <em>can</em> run, not that it will. The pages ask
    /// <see cref="Runs"/> before they promise a command needs no key.
    /// </remarks>
    public RouteChoice Offer(string map, string name, double holdSeconds = 0) =>
        Choose(actions.Enabled, actions.Known(), map, name, holdSeconds);

    /// <summary>The game has run a press for the app on the installed build (<see cref="TelemetryActionService.Proof"/>).</summary>
    public bool Proven => actions.Proof() is not null;

    /// <summary>
    /// Whether a page may say the game runs this, so it needs no key (1.4.21):
    /// on the list as it is pressed, <b>and</b> proven on this build.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The list alone is not enough. On the first real 5.0 evening
    /// (2026-12-19) the game answered <c>ListTriggerableActions</c> with all
    /// 191 actions, the doors among them, while its user.cfg had no actions
    /// line and Game Telemetry Actions had never run a press. The pages took
    /// the list at its word: the free-key finder offered the doors no key, the
    /// deck marked them GAME, and every press went to a game that would not run
    /// it and then to a key that did not exist. "Still can't map the door"
    /// (Nicolas). 1.4.3 already asked for proof before taking keys
    /// <em>off</em> (<see cref="GameRunsKeys.NotYet"/>); this asks for the
    /// same before withholding one.
    /// </para>
    /// <para>
    /// A key given before the proof is then one of the app's chords on an
    /// action the game runs, which the "Pressed by the game" card finds and
    /// offers to take off (<see cref="GameRunsKeys.Find"/>).
    /// </para>
    /// </remarks>
    public bool Runs(string map, string name, double holdSeconds = 0) =>
        Offer(map, name, holdSeconds).Game && Proven;

    /// <summary>On the list but not proven yet (1.4.21): the game can run it once Game Telemetry Actions is on.</summary>
    public bool OnceSwitchedOn(string map, string name, double holdSeconds = 0) =>
        Offer(map, name, holdSeconds).Game && !Proven;

    /// <summary>The way to let the game run actions, in the words the pages use (1.4.21).</summary>
    public const string SwitchHelp =
        "turn on Game Telemetry Actions in Star Citizen (Options, Comms, FOIP, VR & Head Tracking), or add the actions line to its user.cfg";

    /// <summary>
    /// Has the game run the action if it can. <see cref="GameRun.UseKey"/> means
    /// nothing reached the game, or the game could not run it, and the caller
    /// presses the key as it always has.
    /// </summary>
    public async Task<GameRunResult> RunAsync(string map, string name, double holdSeconds = 0, CancellationToken cancel = default)
    {
        var choice = Offer(map, name, holdSeconds);
        var live = telemetry?.Fresh() is not null;
        if (!choice.Game)
        {
            // A list missing, or from before a patch, is read again while the
            // game is up: this press goes by key, the next by the game.
            if (live && actions.Known() is { } known && (known.Actions.Count == 0 || !known.Current))
                RefreshSoon();
            return GameRunResult.Key(choice.Why!);
        }
        if (!live)
            return GameRunResult.Key("the game's telemetry is not streaming");

        using var wait = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        wait.CancelAfter(WaitFor);
        TriggerOutcome outcome;
        try
        {
            outcome = await actions.TriggerAsync(choice.Name!, choice.HoldMs, wait.Token);
        }
        catch (OperationCanceledException) when (!cancel.IsCancellationRequested)
        {
            return GameRunResult.Key("the game did not answer in time");
        }
        if (outcome.Bounced)
            return new GameRunResult(GameRun.Refused, outcome.Message, "too soon");
        if (!outcome.Sent)
            return GameRunResult.Key(outcome.Message);
        switch (outcome.Status)
        {
            case TriggerStatus.Ok:
                return new GameRunResult(GameRun.Ran, outcome.Message);
            case TriggerStatus.MapInactive or TriggerStatus.Filtered or TriggerStatus.RateLimited:
                return new GameRunResult(GameRun.Refused, outcome.Message, Word(outcome.Status.Value));
            case TriggerStatus.UnknownAction:
                // Gone since the list was read: read it again, and press the key.
                RefreshSoon();
                return GameRunResult.Key(outcome.Message);
            default:
                // FAILED, HOLD_NOT_ALLOWED or no status: the game did not run
                // it, so the key is pressed. What FAILED covers is not
                // documented, and what a game with Game Telemetry Actions off
                // answers has still not been seen (docs/telemetry.md). So when
                // nothing has ever run on this build, the likeliest reason is
                // the switch, and the answer says so - an assumption, worded
                // as one, until a real refusal is recorded.
                logger.LogInformation("Game action {Action} answered {Status}; pressing the key instead", choice.Name, outcome.Status);
                return GameRunResult.Key(Proven ? outcome.Message
                    : $"the game did not run it ({outcome.Status?.ToString() ?? "no status"}), and it has never run one for the app on this build: Game Telemetry Actions is probably off. To let it, {SwitchHelp}");
        }
    }

    /// <summary>A refusal in the fewest words a key can hold, for the band a press leaves on it.</summary>
    internal static string Word(TriggerStatus status) => status switch
    {
        TriggerStatus.MapInactive => "not here",
        TriggerStatus.Filtered => "blocked",
        TriggerStatus.RateLimited => "too soon",
        _ => "refused",
    };

    /// <summary>
    /// Reads the list while the game streams, when it is missing or from
    /// another build (1.4.3). Until then it was read only when a press found it
    /// so, and an install whose pilot never pressed anything with the stream up
    /// kept no list at all: the deck page offered keys for every command, the
    /// game's own included. Asking for the list is not a game action, so the
    /// rule against anything on a timer does not reach it.
    /// </summary>
    /// <summary>
    /// Telemetry is on but the game's list is missing or from another build
    /// (1.4.3): which commands need a key cannot be told yet, so pages say so
    /// before handing out chords the game may not need.
    /// </summary>
    public bool ListUnknown => actions.Enabled && actions.Known() is var k && (k.Actions.Count == 0 || !k.Current);

    public void ReadListWhileStreaming()
    {
        if (!actions.Enabled || telemetry?.Fresh() is null) return;
        var known = actions.Known();
        if (known.Actions.Count == 0 || !known.Current) RefreshSoon();
    }

    private void RefreshSoon()
    {
        var now = _clock.GetUtcNow();
        lock (_gate)
        {
            if (now - _refreshedAt < RefreshEvery) return;
            _refreshedAt = now;
        }
        _ = Task.Run(async () =>
        {
            try
            {
                await actions.RefreshAsync();
            }
            catch (Exception e)
            {
                logger.LogDebug(e, "Reading the game's action list again failed");
            }
        });
    }
}

/// <summary>Looks every few seconds whether the game's list wants reading (1.4.3); see <see cref="GameRoute.ReadListWhileStreaming"/>.</summary>
public sealed class GameListWatch(GameRoute route, TimeProvider? clock = null) : BackgroundService
{
    public static readonly TimeSpan Every = TimeSpan.FromSeconds(5);

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        using var timer = new PeriodicTimer(Every, clock ?? TimeProvider.System);
        while (await timer.WaitForNextTickAsync(stoppingToken).ConfigureAwait(false))
            route.ReadListWhileStreaming();
    }
}
