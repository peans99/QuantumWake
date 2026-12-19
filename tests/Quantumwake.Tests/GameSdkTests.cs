using Quantumwake.Core.Telemetry;
using Quantumwake.LogSim;

namespace Quantumwake.Tests;

/// <summary>The bench's game behind the action calls (1.3.57).</summary>
public class GameSdkTests
{
    private sealed class Clock : TimeProvider
    {
        public DateTimeOffset Now = new(2026, 12, 18, 23, 0, 0, TimeSpan.Zero);
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private static readonly Dictionary<string, object> InShip = new()
    {
        ["vehicle.state.class_name"] = "ANVL_Hornet_F7C_Mk2", ["actor.vitals.health.max"] = 100f, ["actor.vitals.health.current"] = 100f,
    };

    private static readonly Dictionary<string, object> OnFoot = new() { ["actor.vitals.health.max"] = 100f, ["actor.vitals.health.current"] = 100f };

    private static (GameSdk Sdk, Clock Clock, List<string> Ran) Game()
    {
        var clock = new Clock();
        var ran = new List<string>();
        var sdk = new GameSdk([new("v_toggle_landing_system", "spaceship_movement", false), new("mobiglas", "spaceship_hud", false),
            new("v_invoke_ping", "spaceship_radar", true)], clock)
        {
            Effect = (action, hold) => { ran.Add(action + (hold is { } h ? $" {h}" : "")); return "moved"; },
        };
        return (sdk, clock, ran);
    }

    [Fact]
    public void The_answer_comes_from_where_the_bench_is()
    {
        var (sdk, _, _) = Game();

        Assert.Equal(TriggerStatus.Filtered, sdk.Trigger("v_toggle_landing_system", null, null).Status);
        Assert.Equal(TriggerStatus.MapInactive, sdk.Trigger("v_toggle_landing_system", null, OnFoot).Status);
        Assert.Equal(TriggerStatus.Ok, sdk.Trigger("mobiglas", null, OnFoot).Status);
        Assert.Equal(TriggerStatus.Filtered, sdk.Trigger("mobiglas", null, new Dictionary<string, object>(OnFoot) { ["game.menu_open"] = true }).Status);
        // Downed: the max beside a current proto3 left out.
        Assert.Equal(TriggerStatus.Filtered, sdk.Trigger("mobiglas", null, new Dictionary<string, object> { ["actor.vitals.health.max"] = 100f }).Status);
        Assert.Equal(TriggerStatus.UnknownAction, sdk.Trigger("v_self_destruct", null, InShip).Status);
        Assert.Equal(TriggerStatus.HoldNotAllowed, sdk.Trigger("v_toggle_landing_system", 500, InShip).Status);
        Assert.Equal(TriggerStatus.Ok, sdk.Trigger("v_toggle_landing_system", null, InShip).Status);
    }

    [Fact]
    public void A_repeat_inside_the_debounce_or_during_its_hold_is_rate_limited()
    {
        var (sdk, clock, ran) = Game();

        Assert.Equal(TriggerStatus.Ok, sdk.Trigger("v_toggle_landing_system", null, InShip).Status);
        clock.Now = clock.Now.AddMilliseconds(100);
        Assert.Equal(TriggerStatus.RateLimited, sdk.Trigger("v_toggle_landing_system", null, InShip).Status);
        clock.Now = clock.Now.AddMilliseconds(100);
        Assert.Equal(TriggerStatus.Ok, sdk.Trigger("v_toggle_landing_system", null, InShip).Status);

        Assert.Equal(TriggerStatus.Ok, sdk.Trigger("v_invoke_ping", 1500, InShip).Status);
        clock.Now = clock.Now.AddMilliseconds(1000);
        Assert.Equal(TriggerStatus.RateLimited, sdk.Trigger("v_invoke_ping", null, InShip).Status);
        clock.Now = clock.Now.AddMilliseconds(600);
        Assert.Equal(TriggerStatus.Ok, sdk.Trigger("v_invoke_ping", null, InShip).Status);

        // Only an OK reaches the ship.
        Assert.Equal(["spaceship_movement/v_toggle_landing_system", "spaceship_movement/v_toggle_landing_system",
            "spaceship_radar/v_invoke_ping 1500", "spaceship_radar/v_invoke_ping"], ran);
    }

    [Fact]
    public void The_page_can_turn_actions_off_force_an_answer_or_withhold_one()
    {
        var (sdk, _, ran) = Game();

        sdk.Setup = new SdkSetup(ActionsOn: false, OffAnswer: "Filtered");
        Assert.Equal(TriggerStatus.Filtered, sdk.Trigger("v_toggle_landing_system", null, InShip).Status);
        sdk.Setup = new SdkSetup(Force: "Failed", DelayMs: 300);
        Assert.Equal((TriggerStatus.Failed, 300), (sdk.Trigger("mobiglas", null, OnFoot).Status!.Value, sdk.Trigger("mobiglas", null, OnFoot).DelayMs));
        sdk.Setup = new SdkSetup(Force: GameSdk.NoAnswer);
        Assert.Null(sdk.Trigger("mobiglas", null, OnFoot).Status);
        Assert.Empty(ran);

        sdk.Setup = new SdkSetup();
        Assert.True(sdk.Withdraw("spaceship_hud/mobiglas", true));
        Assert.DoesNotContain(sdk.Offered(), a => a.Name == "mobiglas");
        Assert.Equal(TriggerStatus.UnknownAction, sdk.Trigger("mobiglas", null, OnFoot).Status);
        sdk.Withdraw("spaceship_hud/mobiglas", false);
        Assert.Equal(TriggerStatus.Ok, sdk.Trigger("mobiglas", null, OnFoot).Status);
        Assert.False(sdk.Withdraw("nowhere/nothing", true));
    }

    /// <summary>Every action the bench offers moves something it can show; a name in the list with no effect would be a lie on the page.</summary>
    [Fact]
    public void Every_action_the_bench_offers_has_an_effect()
    {
        var mock = new TelemetryMock(new TelemetryFlight());
        mock.Hold(new Dictionary<string, object> { ["vehicle.state.class_name"] = "ANVL_Hornet_F7C_Mk2" });
        var presses = new BenchPresses(mock);

        foreach (var action in BenchPresses.Modelled)
            Assert.NotEqual("pressed; the bench does not model this action", presses.Apply(new BenchPress(action, null, null)));
        Assert.Equal(BenchPresses.Modelled.Count(), BenchPresses.Modelled.Distinct().Count());
    }

    /// <summary>The whole way: the app's client against the mock, a trigger that moves the gear and one refused in the menu.</summary>
    [Fact]
    public async Task Through_the_wire_an_ok_moves_the_ship_and_a_refusal_says_why()
    {
        await using var mock = new TelemetryMock(new TelemetryFlight(), TimeSpan.FromMilliseconds(20));
        await mock.StartAsync();
        var presses = new BenchPresses(mock);
        mock.Sdk.Effect = (action, hold) => presses.Apply(new BenchPress(action, null, "through the game"));
        mock.Seek(70); // in space, gear up
        using var client = new TelemetryClient(mock.Endpoint);

        Assert.True((await client.TriggerAsync("v_toggle_landing_system")).Ok);
        Assert.Equal("DEPLOYING", mock.CurrentValues()["vehicle.state.flight.state.gear"]);

        mock.World(false);
        var refused = await client.TriggerAsync("v_lights");
        Assert.Equal(TriggerStatus.Filtered, refused.Status);
        Assert.Contains("menu", refused.Message);
    }
}
