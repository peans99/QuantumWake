using System.Xml.Linq;
using Quantumwake.Core.Controls;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// Voice commands that check the game's state through telemetry first
/// (1.2.72): gear down and up, whose own actions have no key by default.
/// </summary>
public class VoiceStateGuardTests
{
    // The landing actions as Alpha 4.10's defaultProfile.xml has them: deploy
    // and retract unbound, the toggle on N.
    private const string Catalogue = """
        <profile version="1">
         <ActivationModes>
          <ActivationMode name="press" onPress="1" onHold="0" onRelease="0" multiTap="1" multiTapBlock="1" pressTriggerThreshold="-1" releaseTriggerThreshold="-1" releaseTriggerDelay="0" retriggerable="0"/>
         </ActivationModes>
         <actionmap name="spaceship_power">
          <action name="v_power_toggle_shields" activationMode="press" keyboard="o"/>
          <action name="v_power_set_shields_on" activationMode="press" keyboard=" "/>
          <action name="v_power_set_shields_off" activationMode="press" keyboard=" "/>
         </actionmap>
         <actionmap name="spaceship_movement">
          <action name="v_toggle_landing_system" activationMode="press" keyboard="n"/>
          <action name="v_deploy_landing_system" activationMode="press" keyboard=" "/>
          <action name="v_retract_landing_system" activationMode="press" keyboard=" "/>
         </actionmap>
        </profile>
        """;

    private static readonly ControlCatalogue Game = ControlCatalogue.Parse(XDocument.Parse(Catalogue), new Dictionary<string, string>());

    private static ControlProfile Mine(string actions) => ControlProfile.Parse(XDocument.Parse($"""
        <ActionMaps><ActionProfiles profileName="default" version="1">
         <options type="keyboard" instance="1"/>
         <actionmap name="spaceship_movement">{actions}</actionmap>
        </ActionProfiles></ActionMaps>
        """));

    private static Func<VoiceCommand, KeyPlan> Plans(ControlProfile? profile = null) =>
        command => VoiceBinding.Plan(command, Game, profile);

    private static VoiceCommand Say(string id) => VoiceCommands.Find(id)!;

    private static TelemetryFrame Gear(string state) => TelemetryFrame.Decode(TelemetryEncoder.Encode(
        new Dictionary<string, object> { ["vehicle.state.class_name"] = "MISC_Hull_B", [VoiceStateGuards.GearPath] = state }));

    [Fact]
    public void Without_telemetry_gear_down_is_what_it_always_was()
    {
        var chosen = VoiceStateGuards.Choose(Say("geardown"), null, Plans());

        Assert.Equal(GuardState.Unknown, chosen.Check.State);
        Assert.NotNull(chosen.Plan);
        Assert.False(chosen.Plan.CanPress);
        Assert.Equal("", chosen.Via);
    }

    [Fact]
    public void Gear_down_with_the_gear_up_presses_the_toggle()
    {
        var chosen = VoiceStateGuards.Choose(Say("geardown"), Gear("RETRACTED"), Plans());

        Assert.True(chosen.Plan!.CanPress);
        Assert.Equal("N", chosen.Plan.Shown);
        Assert.Contains("the gear was up", chosen.Via);
    }

    [Theory]
    [InlineData("geardown", "DEPLOYED")]
    [InlineData("geardown", "DEPLOYING")]
    [InlineData("gearup", "RETRACTED")]
    [InlineData("gearup", "RETRACTING")]
    public void Gear_already_there_or_on_its_way_presses_nothing(string id, string state)
    {
        // A toggle while it moves would send it back the other way.
        var chosen = VoiceStateGuards.Choose(Say(id), Gear(state), Plans());

        Assert.Equal(GuardState.Already, chosen.Check.State);
        Assert.Null(chosen.Plan);
    }

    [Fact]
    public void Gear_up_with_the_gear_down_presses_the_toggle_too()
    {
        var chosen = VoiceStateGuards.Choose(Say("gearup"), Gear("DEPLOYED"), Plans());

        Assert.Equal("N", chosen.Plan!.Shown);
        Assert.Contains("the gear was down", chosen.Via);
    }

    [Fact]
    public void A_pilot_who_bound_deploy_keeps_their_key()
    {
        // Deploy only ever lowers the gear, so it is the safer key when there is one.
        var chosen = VoiceStateGuards.Choose(Say("geardown"), Gear("RETRACTED"),
            Plans(Mine("""<action name="v_deploy_landing_system"><rebind input="kb1_lalt+g"/></action>""")));

        Assert.True(chosen.Plan!.CanPress);
        Assert.NotEqual("N", chosen.Plan.Shown);
        Assert.Equal("", chosen.Via);
    }

    [Fact]
    public void A_cleared_toggle_leaves_it_unable_to_press()
    {
        var chosen = VoiceStateGuards.Choose(Say("geardown"), Gear("RETRACTED"),
            Plans(Mine("""<action name="v_toggle_landing_system"><rebind input="kb1_ "/></action>""")));

        Assert.False(chosen.Plan!.CanPress);
    }

    [Fact]
    public void On_foot_there_is_no_gear_to_check()
    {
        var walking = TelemetryFrame.Decode(TelemetryEncoder.Encode(
            new Dictionary<string, object> { ["actor.state.locomotion"] = "ON_FOOT" }));

        Assert.Equal(GuardState.Unknown, VoiceStateGuards.Choose(Say("geardown"), walking, Plans()).Check.State);
    }

    [Fact]
    public void Commands_without_a_guard_are_left_alone()
    {
        var chosen = VoiceStateGuards.Choose(Say("geartoggle"), Gear("DEPLOYED"), Plans());

        Assert.Null(chosen.Check.Guard);
        Assert.Equal("N", chosen.Plan!.Shown);
    }

    private static TelemetryFrame Power(bool shields) => TelemetryFrame.Decode(TelemetryEncoder.Encode(
        new Dictionary<string, object> { ["vehicle.state.power.engines"] = true, [VoiceStateGuards.ShieldPath] = shields }));

    [Fact]
    public void Shields_on_with_them_off_presses_the_toggle_and_with_them_on_presses_nothing()
    {
        var off = VoiceStateGuards.Choose(Say("shieldson"), Power(false), Plans());
        var on = VoiceStateGuards.Choose(Say("shieldson"), Power(true), Plans());

        Assert.Equal("O", off.Plan!.Shown);
        Assert.Contains("the shields were off", off.Via);
        Assert.Null(on.Plan);
        Assert.Equal("The shields are already on", on.Check.Guard!.AlreadyLine);
    }

    [Fact]
    public void Shields_off_mirrors_it()
    {
        Assert.Equal("O", VoiceStateGuards.Choose(Say("shieldsoff"), Power(true), Plans()).Plan!.Shown);
        Assert.Null(VoiceStateGuards.Choose(Say("shieldsoff"), Power(false), Plans()).Plan);
    }

    [Fact]
    public void A_missing_power_message_is_not_read_as_shields_off()
    {
        // proto3 drops a false, so without the power message nothing is known.
        var noPower = TelemetryFrame.Decode(TelemetryEncoder.Encode(new Dictionary<string, object> { ["vehicle.state.name"] = "X" }));

        Assert.Equal(GuardState.Unknown, VoiceStateGuards.Choose(Say("shieldson"), noPower, Plans()).Check.State);
    }

    [Fact]
    public void Every_guard_names_a_real_command_and_its_toggle_exists_in_the_game()
    {
        foreach (var (id, guard) in VoiceStateGuards.ById)
        {
            Assert.NotNull(VoiceCommands.Find(id));
            Assert.NotNull(Game.Find(guard.ToggleMap, guard.Toggle));
            Assert.Equal($"{VoiceCommands.Find(id)!.ActionMap}/{VoiceCommands.Find(id)!.Action}", guard.State.Action);
            Assert.NotNull(guard.State.Asks);
        }
    }
}
