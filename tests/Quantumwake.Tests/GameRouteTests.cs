using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.Logging.Abstractions;
using Quantumwake.Core.Controls;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// S2 (1.3.54): which presses go to the game's own action call, and what a
/// press does with each answer the game can give.
/// </summary>
public class GameRouteChoiceTests
{
    private static TriggerableList List(bool current = true, params TriggerableAction[] actions) =>
        new("5.0.205", DateTimeOffset.UnixEpoch, actions, current);

    private static readonly TriggerableAction Gear = new("v_toggle_landing_system", "spaceship_movement", false);
    private static readonly TriggerableAction Ping = new("v_invoke_ping", "spaceship_radar", true);

    [Fact]
    public void A_plain_press_of_an_offered_action_goes_to_the_game()
    {
        var choice = GameRoute.Choose(true, List(true, Gear), "spaceship_movement", "v_toggle_landing_system", 0);

        Assert.True(choice.Game);
        Assert.Equal("v_toggle_landing_system", choice.Name);
        Assert.Null(choice.HoldMs);
    }

    [Fact]
    public void Off_unread_stale_or_not_offered_presses_the_key_and_says_why()
    {
        Assert.Contains("telemetry is off", GameRoute.Choose(false, List(true, Gear), "spaceship_movement", "v_toggle_landing_system", 0).Why);
        Assert.Contains("not been asked", GameRoute.Choose(true, List(true), "spaceship_movement", "v_toggle_landing_system", 0).Why);
        Assert.Contains("5.0.205", GameRoute.Choose(true, List(false, Gear), "spaceship_movement", "v_toggle_landing_system", 0).Why);
        Assert.Contains("does not offer", GameRoute.Choose(true, List(true, Gear), "spaceship_general", "v_self_destruct", 0).Why);
    }

    /// <summary>
    /// A hold is how the action is meant to be pressed. The game carries it on a
    /// holdable action; on any other the key keeps it rather than the game
    /// turning it into a tap, which for self destruct would take the catch off.
    /// </summary>
    [Fact]
    public void A_hold_goes_to_the_game_only_on_a_holdable_action()
    {
        var held = GameRoute.Choose(true, List(true, Ping, Gear), "spaceship_radar", "v_invoke_ping", 0.2);
        Assert.True(held.Game);
        Assert.Equal(200u, held.HoldMs);

        var kept = GameRoute.Choose(true, List(true, Ping, Gear), "spaceship_movement", "v_toggle_landing_system", 0.7);
        Assert.False(kept.Game);
        Assert.Contains("holding", kept.Why);

        Assert.Equal(TelemetryActions.MaxHoldMs, GameRoute.Choose(true, List(true, Ping), "spaceship_radar", "v_invoke_ping", 60).HoldMs);
    }

    [Fact]
    public void A_name_is_matched_in_its_own_map_first_and_alone_only_when_it_is_the_one()
    {
        var twice = List(true, new("v_lights", "lights_controller", false), new("v_lights", "vehicle_general", false));

        Assert.True(GameRoute.Choose(true, twice, "lights_controller", "v_lights", 0).Game);
        Assert.False(GameRoute.Choose(true, twice, "spaceship_general", "v_lights", 0).Game);
        Assert.True(GameRoute.Choose(true, List(true, Gear), "seat_general", "v_toggle_landing_system", 0).Game);
    }
}

/// <summary>What the deck asks the game for, and how its keys are marked and built.</summary>
public class GameRouteDeckTests
{
    [Fact]
    public void A_deck_key_sends_its_tap_or_fixed_hold_and_keeps_the_finger_on_the_key()
    {
        Assert.Equal(0, StreamDeckProfiles.DeckHold(new("a/b", 0, Tap: true), 0.7));
        Assert.Equal(0, StreamDeckProfiles.DeckHold(new("a/b"), 0));
        Assert.Equal(1.5, StreamDeckProfiles.DeckHold(new("a/b", 1500), 0.7));
        Assert.Equal(0.7, StreamDeckProfiles.DeckHold(new("a/b", 300), 0.7));
        // No fixed hold on an action that waits for a held key: the plugin
        // mirrors the finger there (1.2.9), which the game's one hold cannot.
        Assert.Null(StreamDeckProfiles.DeckHold(new("a/b"), 0.7));
    }

    private static DeckCommand Command(string id, string key, string? problem = null, double holdFor = 0) =>
        new(id, "Flight", id, key, "press", problem, HoldFor: holdFor);

    [Fact]
    public void A_command_the_game_runs_is_marked_and_one_with_no_key_becomes_usable()
    {
        var commands = new List<DeckCommand>
        {
            Command("spaceship_movement/v_toggle_landing_system", "n"),
            Command("spaceship_general/v_toggle_all_doors", "", "No supported keyboard or mouse binding."),
            Command("spaceship_general/v_self_destruct", "backspace", holdFor: 0.5),
            Command("spaceship_general/v_eject", "", "No supported keyboard or mouse binding."),
        };
        var offered = new HashSet<string> { "v_toggle_landing_system", "v_toggle_all_doors", "v_self_destruct" };

        var routed = StreamDeckProfiles.Routed(commands, (_, name, hold) => offered.Contains(name) && hold == 0, proven: true)
            .ToDictionary(c => c.Id);

        Assert.True(routed["spaceship_movement/v_toggle_landing_system"].Game);
        Assert.Equal("n", routed["spaceship_movement/v_toggle_landing_system"].Key);
        Assert.True(routed["spaceship_general/v_toggle_all_doors"].Game);
        Assert.Null(routed["spaceship_general/v_toggle_all_doors"].Problem);
        Assert.False(routed["spaceship_general/v_self_destruct"].Game);
        Assert.False(routed["spaceship_general/v_eject"].Game);
        Assert.NotNull(routed["spaceship_general/v_eject"].Problem);
    }

    [Fact]
    public void Every_key_carries_its_action_and_the_press_address_and_only_lit_ones_poll()
    {
        var doors = Command("spaceship_hud/mobiglas", "");
        var gear = Command("spaceship_movement/v_toggle_landing_system", "n");

        var plain = JsonSerializer.SerializeToElement(StreamDeckProfiles.KeySettings(doors, "http://127.0.0.1:31337/api/streamdeck/state", "http://127.0.0.1:31337/api/streamdeck/press"));
        Assert.Equal("spaceship_hud/mobiglas", plain.GetProperty("action").GetString());
        Assert.Equal("http://127.0.0.1:31337/api/streamdeck/press", plain.GetProperty("pressUrl").GetString());
        Assert.False(plain.TryGetProperty("stateUrl", out _));

        var lit = JsonSerializer.SerializeToElement(StreamDeckProfiles.KeySettings(gear, "http://127.0.0.1:31337/api/streamdeck/state", null));
        Assert.True(lit.TryGetProperty("stateUrl", out _));
        Assert.False(lit.TryGetProperty("pressUrl", out _));

        var neither = JsonSerializer.SerializeToElement(StreamDeckProfiles.KeySettings(doors, null, null));
        Assert.False(neither.TryGetProperty("action", out _));
    }

    [Fact]
    public void The_hold_an_action_needs_comes_from_its_activation_mode()
    {
        var game = ControlCatalogue.Parse(XDocument.Parse(VoiceCommandTests.Catalogue), new Dictionary<string, string>());

        Assert.Equal(0.5 + VoiceBinding.HoldMargin, VoiceBinding.HoldNeeded(game, null, "seat_general", "v_self_destruct"), 6);
        Assert.Equal(0, VoiceBinding.HoldNeeded(game, null, "spaceship_general", "v_atc_request"));
        Assert.Equal(3, VoiceBinding.HoldNeeded(game, null, "spaceship_general", "v_atc_request", 3));
        Assert.Equal(0, VoiceBinding.HoldNeeded(game, null, "nowhere", "nothing"));
    }
}

/// <summary>A press run through the stand-in game: every answer, and the rule that a closed game is never dialled.</summary>
public class GameRouteRunTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("qw-route-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private sealed record Setup(GameRoute Route, TelemetryService Telemetry);

    private sealed class FrozenClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => new(2026, 12, 18, 21, 0, 0, TimeSpan.Zero);
    }

    private async Task<Setup> Ready(string endpoint, TimeProvider? clock = null, TimeSpan? wait = null)
    {
        var store = new TelemetryStore(_dir, available: true);
        store.Change(s => s with { Enabled = true, Endpoint = endpoint, Passphrase = "pass" });
        var actions = new TelemetryActionService(store, NullLogger<TelemetryActionService>.Instance, clock: clock, directory: _dir);
        Assert.Null((await actions.RefreshAsync()).Error);
        var telemetry = new TelemetryService(store, NullLogger<TelemetryService>.Instance, gameRunning: () => false);
        // Long enough that a slow runner's first HTTP/2 answer is not mistaken for a game that never answered;
        // these tests are about what the game said, and the one-second fallback has its own.
        return new Setup(new GameRoute(actions, NullLogger<GameRoute>.Instance, telemetry) { WaitFor = wait ?? TimeSpan.FromSeconds(30) }, telemetry);
    }

    private static void Live(TelemetryService telemetry) =>
        telemetry.Take(TelemetryFrame.Decode(TelemetryEncoder.Encode(new Dictionary<string, object> { ["vehicle.state.class_name"] = "DRAK_Cutter" }, ["vehicle"])));

    private static Task<(Microsoft.AspNetCore.Builder.WebApplication App, string Endpoint)> Game(TriggerStatus answer, List<(string Action, uint? Hold)> seen) =>
        TelemetryActionsTests.Serve(async (method, body, context) =>
        {
            if (method == TelemetryActions.ListMethod)
            {
                await TelemetryActionsTests.Reply(context, TelemetryActions.EncodeList(
                [
                    new("v_toggle_landing_system", "spaceship_movement", false),
                    new("v_invoke_ping", "spaceship_radar", true),
                ]));
                return;
            }
            lock (seen) seen.Add(TelemetryActions.DecodeTriggerRequest(body));
            await TelemetryActionsTests.Reply(context, TelemetryActions.EncodeTriggerResult(answer));
        });

    [Fact]
    public async Task The_game_runs_it_and_a_hold_travels_with_it()
    {
        var seen = new List<(string, uint?)>();
        var (app, endpoint) = await Game(TriggerStatus.Ok, seen);
        await using var _ = app;
        var setup = await Ready(endpoint);
        Live(setup.Telemetry);

        Assert.True((await setup.Route.RunAsync("spaceship_movement", "v_toggle_landing_system")).Ran);
        Assert.True((await setup.Route.RunAsync("spaceship_radar", "v_invoke_ping", 0.2)).Ran);

        Assert.Equal([("v_toggle_landing_system", null), ("v_invoke_ping", 200u)], seen);
    }

    /// <summary>
    /// Without a live stream the game is not dialled: Windows takes about two
    /// seconds to refuse a closed loopback port, and the key would wait for it.
    /// </summary>
    [Fact]
    public async Task With_no_live_stream_the_key_is_pressed_without_asking()
    {
        var seen = new List<(string, uint?)>();
        var (app, endpoint) = await Game(TriggerStatus.Ok, seen);
        await using var _ = app;
        var setup = await Ready(endpoint);

        var run = await setup.Route.RunAsync("spaceship_movement", "v_toggle_landing_system");

        Assert.True(run.UseKey);
        Assert.Contains("not streaming", run.Message);
        Assert.Empty(seen);
    }

    /// <summary>A game stuck loading holds the call open: the key is pressed once the wait is up.</summary>
    [Fact]
    public async Task A_game_that_does_not_answer_in_time_leaves_the_press_to_the_key()
    {
        var (app, endpoint) = await TelemetryActionsTests.Serve(async (method, body, context) =>
        {
            if (method == TelemetryActions.ListMethod)
            {
                await TelemetryActionsTests.Reply(context, TelemetryActions.EncodeList([new("v_toggle_landing_system", "spaceship_movement", false)]));
                return;
            }
            try { await Task.Delay(Timeout.Infinite, context.RequestAborted); } catch (OperationCanceledException) { }
        });
        await using var _ = app;
        var setup = await Ready(endpoint, wait: TimeSpan.FromMilliseconds(200));
        Live(setup.Telemetry);

        var run = await setup.Route.RunAsync("spaceship_movement", "v_toggle_landing_system");

        Assert.True(run.UseKey);
        Assert.Contains("did not answer in time", run.Message);
        Assert.Equal(TimeSpan.FromSeconds(1), GameRoute.Wait);
    }

    [Theory]
    [InlineData(TriggerStatus.MapInactive, GameRun.Refused, "not here")]
    [InlineData(TriggerStatus.Filtered, GameRun.Refused, "blocked")]
    [InlineData(TriggerStatus.RateLimited, GameRun.Refused, "too soon")]
    [InlineData(TriggerStatus.UnknownAction, GameRun.UseKey, null)]
    [InlineData(TriggerStatus.Failed, GameRun.UseKey, null)]
    [InlineData(TriggerStatus.HoldNotAllowed, GameRun.UseKey, null)]
    public async Task A_refusal_the_key_would_not_get_round_stops_and_any_other_falls_back(TriggerStatus answer, GameRun expected, string? word)
    {
        var (app, endpoint) = await Game(answer, []);
        await using var _ = app;
        var setup = await Ready(endpoint);
        Live(setup.Telemetry);

        var run = await setup.Route.RunAsync("spaceship_movement", "v_toggle_landing_system");

        Assert.Equal(expected, run.Run);
        Assert.False(string.IsNullOrEmpty(run.Message));
        // The word the key shows for a moment (1.3.58); a press that goes by key has none.
        Assert.Equal(word, run.Word);
    }

    /// <summary>
    /// The list the game gave on 2026-12-19 (build 5.0.205.33738, 191 actions)
    /// named every door action while its user.cfg had no actions line and it
    /// had never run a press: the doors were left with no key and nothing to
    /// run them. The door names and map are the real list's.
    /// </summary>
    private static Task<(Microsoft.AspNetCore.Builder.WebApplication App, string Endpoint)> Doors(TriggerStatus answer) =>
        TelemetryActionsTests.Serve(async (method, body, context) =>
        {
            if (method == TelemetryActions.ListMethod)
            {
                await TelemetryActionsTests.Reply(context, TelemetryActions.EncodeList(
                [
                    new("v_open_all_doors", "seat_general", false),
                    new("v_close_all_doors", "seat_general", false),
                    new("v_toggle_all_doors", "seat_general", false),
                    new("v_lock_all_doors", "seat_general", false),
                ]));
                return;
            }
            await TelemetryActionsTests.Reply(context, TelemetryActions.EncodeTriggerResult(answer));
        });

    private static DeckCommand Unbound(string id) =>
        new(id, "seat_general", id, "", "press", "No supported keyboard or mouse binding. Bind this action in Star Citizen, then refresh.");

    private static Dictionary<string, DeckCommand> Deck(GameRoute route) =>
        StreamDeckProfiles.Routed([Unbound("seat_general/v_open_all_doors"), Unbound("seat_general/v_eject")],
            (map, name, hold) => route.Offer(map, name, hold).Game, route.Proven).ToDictionary(c => c.Id);

    [Fact]
    public async Task Listed_doors_are_offered_a_key_until_the_game_has_run_a_press()
    {
        var (app, endpoint) = await Doors(TriggerStatus.Failed);
        await using var _ = app;
        var setup = await Ready(endpoint);

        // A press still asks the game first...
        Assert.True(setup.Route.Offer("seat_general", "v_open_all_doors").Game);
        // ...but no page may say the game runs it: the free-key finder, voice
        // and the MFD ask Runs, and offer the doors a key.
        Assert.False(setup.Route.Proven);
        Assert.False(setup.Route.Runs("seat_general", "v_open_all_doors"));
        Assert.True(setup.Route.OnceSwitchedOn("seat_general", "v_open_all_doors"));
        Assert.False(setup.Route.OnceSwitchedOn("seat_general", "v_eject"));

        var deck = Deck(setup.Route);
        var doors = deck["seat_general/v_open_all_doors"];
        Assert.False(doors.Game);
        Assert.True(doors.GameOnceOn);
        // Still a problem, so the deck page offers it a key, in words that name the switch too.
        Assert.Equal(StreamDeckProfiles.NotYetRun, doors.Problem);
        Assert.Contains("Game Telemetry Actions", doors.Problem);
        Assert.False(deck["seat_general/v_eject"].GameOnceOn);

        // The refusal says what is assumed: nothing has ever run, so the switch is probably off.
        Live(setup.Telemetry);
        var run = await setup.Route.RunAsync("seat_general", "v_open_all_doors");
        Assert.True(run.UseKey);
        Assert.Contains("Game Telemetry Actions is probably off", run.Message);
        Assert.Contains("user.cfg", run.Message);
    }

    [Fact]
    public async Task Once_the_game_has_run_a_press_the_doors_are_its_and_need_no_key()
    {
        var (app, endpoint) = await Doors(TriggerStatus.Ok);
        await using var _ = app;
        var setup = await Ready(endpoint);
        Live(setup.Telemetry);

        Assert.True((await setup.Route.RunAsync("seat_general", "v_close_all_doors")).Ran);

        Assert.True(setup.Route.Proven);
        Assert.True(setup.Route.Runs("seat_general", "v_open_all_doors"));
        Assert.False(setup.Route.OnceSwitchedOn("seat_general", "v_open_all_doors"));
        var doors = Deck(setup.Route)["seat_general/v_open_all_doors"];
        Assert.True(doors.Game);
        Assert.False(doors.GameOnceOn);
        Assert.Null(doors.Problem);
    }

    [Fact]
    public async Task A_bounce_is_not_pressed_again_on_the_key()
    {
        var (app, endpoint) = await Game(TriggerStatus.Ok, []);
        await using var _ = app;
        // Frozen, so the second press is inside the floor however long the first took.
        var setup = await Ready(endpoint, new FrozenClock());
        Live(setup.Telemetry);

        Assert.True((await setup.Route.RunAsync("spaceship_movement", "v_toggle_landing_system")).Ran);
        var again = await setup.Route.RunAsync("spaceship_movement", "v_toggle_landing_system");

        Assert.Equal(GameRun.Refused, again.Run);
        Assert.Equal("too soon", again.Word);
    }
}
