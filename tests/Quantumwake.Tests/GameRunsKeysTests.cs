using System.Xml.Linq;
using Quantumwake.Core.Controls;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;
using Quantumwake.LogSim;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// Keys the game no longer needs (1.4.3): which of the app's chords can go
/// once the game runs their actions, what has to be true first, and the
/// record that lets them come back.
/// </summary>
public class GameRunsKeysTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("qw-gameruns-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    private static readonly ControlCatalogue Game = ControlCatalogue.Parse(XDocument.Parse(VoiceCommandTests.Catalogue), new Dictionary<string, string>());

    private static ControlProfile Profile(string actionmaps) => ControlProfile.Parse(XDocument.Parse($"""
        <ActionMaps><ActionProfiles profileName="default" version="1">
         <options type="keyboard" instance="1"/>
         {actionmaps}
        </ActionProfiles></ActionMaps>
        """));

    private static TriggerableList Listed(params (string Map, string Name, bool Holdable)[] actions) =>
        new("5.0.1", DateTimeOffset.UnixEpoch, actions.Select(a => new TriggerableAction(a.Name, a.Map, a.Holdable)).ToList(), Current: true);

    [Fact]
    public void Only_the_apps_chords_on_tapped_actions_the_game_runs_are_found()
    {
        var profile = Profile("""
            <actionmap name="spaceship_general">
             <action name="v_open_all_doors"><rebind input="kb1_rctrl+np_0"/></action>
             <action name="v_self_destruct"><rebind input="kb1_ralt+f9"/></action>
            </actionmap>
            <actionmap name="seat_general"><action name="v_toggle_guns_mode"><rebind input="kb1_lctrl+g"/></action></actionmap>
            <actionmap name="spaceship_defensive">
             <action name="v_shield_raise_level_forward"><rebind input="kb1_rctrl+f2"/></action>
             <action name="v_shield_raise_level_back"><rebind input="kb1_rctrl+f3"/></action>
            </actionmap>
            """);
        var known = Listed(("spaceship_general", "v_open_all_doors", false), ("spaceship_general", "v_self_destruct", true),
            ("seat_general", "v_toggle_guns_mode", false), ("spaceship_defensive", "v_shield_raise_level_forward", false));

        var found = GameRunsKeys.Find(profile, Game, known);

        // Doors and the forward shield: the app's chords, and the game runs both with a tap.
        Assert.Equal(["v_open_all_doors", "v_shield_raise_level_forward"], found.Select(k => k.Action).Order());
        // Not self destruct (it waits for a held key, which is its safety
        // catch), not Ctrl + G (the pilot's own chord), not the back shield
        // (the game does not run it).
        Assert.DoesNotContain(found, k => k.Action is "v_self_destruct" or "v_toggle_guns_mode" or "v_shield_raise_level_back");
        Assert.Equal("kb1_rctrl+np_0", found.Single(k => k.Action == "v_open_all_doors").Input);
    }

    [Fact]
    public void The_steps_are_said_in_the_order_a_pilot_takes_them()
    {
        var empty = new TriggerableList(null, null, [], false);
        var known = Listed(("spaceship_general", "v_open_all_doors", false));
        var proof = new GameProof(DateTimeOffset.UnixEpoch, 1);

        Assert.Contains("off in Settings", GameRunsKeys.NotYet(false, known, proof, true));
        Assert.Contains("does not let it run any", GameRunsKeys.NotYet(true, empty, null, false));
        Assert.Contains("has not said", GameRunsKeys.NotYet(true, empty, null, true));
        Assert.Contains("not the one installed", GameRunsKeys.NotYet(true, known with { Current = false }, null, true));
        // A list alone is not enough: nothing has shown actions are switched on.
        Assert.Contains("Press any deck key", GameRunsKeys.NotYet(true, known, null, true));
        Assert.Contains("Game Telemetry Actions in the game's Comms options", GameRunsKeys.NotYet(true, known, null, false));
        Assert.Null(GameRunsKeys.NotYet(true, known, proof, false));
    }

    [Fact]
    public async Task A_press_the_game_ran_is_kept_as_proof_and_survives_a_fresh_read_of_the_list()
    {
        await using var mock = new TelemetryMock(new TelemetryFlight(), TimeSpan.FromMilliseconds(20));
        await mock.StartAsync();
        mock.Seek(70);
        var store = new TelemetryStore(_dir, available: true);
        store.Change(s => s with { Enabled = true, Endpoint = mock.Endpoint });
        TelemetryActionService Service() => new(store, Microsoft.Extensions.Logging.Abstractions.NullLogger<TelemetryActionService>.Instance, directory: _dir);
        var service = Service();

        await service.RefreshAsync();
        Assert.Null(service.Proof());
        // A refusal proves nothing.
        await service.TriggerAsync("v_weapon_fire");
        Assert.Null(service.Proof());

        Assert.True((await service.TriggerAsync("v_toggle_landing_system")).Ok);
        Assert.Equal(1, service.Proof()?.Count);

        await service.RefreshAsync();
        var again = Service();
        Assert.Equal(1, again.Proof()?.Count);
        Assert.NotEmpty(again.Known().Actions);
    }

    [Fact]
    public void What_was_taken_off_is_kept_until_the_profile_has_it_back()
    {
        var store = new GameRunsKeysStore(Path.Combine(_dir, "controls", "game-runs-keys.json"));
        var doors = new KeyTakenOff("spaceship_general", "v_open_all_doors", "kb1_rctrl+np_0", null, DateTimeOffset.UnixEpoch);
        var gear = new KeyTakenOff("spaceship_movement", "v_deploy_landing_system", "kb1_rctrl+np_9", "press", DateTimeOffset.UnixEpoch);

        store.Add([doors, gear]);
        store.Add([doors with { At = DateTimeOffset.UtcNow }]);
        Assert.Equal(2, store.Load().Count);
        Assert.Equal(DateTimeOffset.UnixEpoch, store.Load().Single(k => k.Action == "v_open_all_doors").At);

        store.Forget([gear with { Input = "KB1_RCTRL+NP_9" }]);
        Assert.Equal(["v_open_all_doors"], store.Load().Select(k => k.Action));
        store.Forget([doors]);
        Assert.Empty(store.Load());
        Assert.False(File.Exists(Path.Combine(_dir, "controls", "game-runs-keys.json")));
    }
}
