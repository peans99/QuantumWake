using System.Text.Json;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Quantumwake.Core.Controls;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// Controls → Keyboard &amp; mouse (1.2.89): one list of every action the app
/// presses, and a mouse button counted as a key the app can press.
/// </summary>
public class AppKeysTests
{
    private static readonly ControlCatalogue Game = ControlCatalogue.Parse(XDocument.Parse("""
        <profile version="1">
         <ActivationModes>
          <ActivationMode name="press" onPress="1" onHold="0" onRelease="0" multiTap="1" multiTapBlock="1" pressTriggerThreshold="-1" releaseTriggerThreshold="-1" releaseTriggerDelay="0" retriggerable="0"/>
         </ActivationModes>
         <actionmap name="spaceship_movement">
          <action name="v_vtol_toggle" activationMode="press" keyboard=" "/>
          <action name="v_toggle_landing_system" activationMode="press" keyboard="n"/>
          <action name="v_ifcs_toggle_esp" activationMode="press" keyboard=" " mouse="mouse5"/>
          <action name="v_ifcs_speed_limiter_toggle" activationMode="press" keyboard="lalt+l" mouse="mouse4"/>
          <action name="v_strafe_up" activationMode="press" keyboard=" " mouse="mwheel_up"/>
         </actionmap>
        </profile>
        """), new Dictionary<string, string>());

    private static ControlProfile Profile(string rebinds) => ControlProfile.Parse(XDocument.Parse($"""
        <ActionMaps>
         <ActionProfiles version="1" optionsVersion="2" rebindVersion="2" profileName="default">
          <options type="keyboard" instance="1" Product="Keyboard  {"{6F1D2B61-D5A0-11CF-BFC7-444553540000}"}"/>
          <actionmap name="spaceship_movement">
           {rebinds}
          </actionmap>
         </ActionProfiles>
        </ActionMaps>
        """));

    private static VoiceCommand Command(string action) => new("game:" + action, action, [], "spaceship_movement", action, "");

    [Fact]
    public void An_action_on_a_mouse_button_alone_is_pressed_with_it()
    {
        var plan = VoiceBinding.Plan(Command("v_vtol_toggle"), Game,
            Profile("""<action name="v_vtol_toggle"><rebind input="mo1_mouse4"/></action>"""));

        Assert.True(plan.CanPress);
        Assert.Equal(["mouse4"], plan.Keys);
        Assert.Equal("Mouse 4", plan.Shown);
        Assert.True(plan.FromProfile);
    }

    [Fact]
    public void The_game_default_mouse_button_counts_when_there_is_no_key()
    {
        var plan = VoiceBinding.Plan(Command("v_ifcs_toggle_esp"), Game, null);

        Assert.True(plan.CanPress);
        Assert.Equal(["mouse5"], plan.Keys);
        Assert.False(plan.FromProfile);
    }

    [Fact]
    public void The_keyboard_still_wins_so_nothing_that_pressed_a_key_now_clicks()
    {
        var plan = VoiceBinding.Plan(Command("v_ifcs_speed_limiter_toggle"), Game, null);

        Assert.Equal(["lalt", "l"], plan.Keys);
    }

    [Fact]
    public void The_wheel_is_not_a_button_and_still_asks_for_a_key()
    {
        var plan = VoiceBinding.Plan(Command("v_strafe_up"), Game, null);

        Assert.False(plan.CanPress);
        Assert.True(plan.NeedsKey);
        Assert.Contains("no keyboard key or mouse button", plan.Why);
    }

    [Fact]
    public void A_cleared_key_with_a_mouse_button_uses_the_button()
    {
        var plan = VoiceBinding.Plan(Command("v_toggle_landing_system"), Game,
            Profile("""<action name="v_toggle_landing_system"><rebind input="kb1_ "/><rebind input="mo1_mouse5"/></action>"""));

        Assert.Equal(["mouse5"], plan.Keys);
    }

    [Fact]
    public void A_cleared_mouse_default_is_not_pressed()
    {
        var plan = VoiceBinding.Plan(Command("v_ifcs_toggle_esp"), Game,
            Profile("""<action name="v_ifcs_toggle_esp"><rebind input="mo1_ "/></action>"""));

        Assert.False(plan.CanPress);
        Assert.True(plan.NeedsKey);
    }

    [Fact]
    public void Each_action_is_listed_once_with_everything_that_presses_it()
    {
        var needed = AppKeys.Needed(new VoiceCommandSettings(), []);
        var gear = needed.Single(n => n.Action == "v_toggle_landing_system");

        Assert.Equal(needed.Count, needed.Select(n => $"{n.ActionMap}/{n.Action}").Distinct().Count());
        Assert.Contains(gear.Uses, u => u.Kind == "voice");
        Assert.Contains(gear.Uses, u => u.Kind == "mfd" && u.Text == "FLIGHT page");
    }

    [Fact]
    public void A_voice_command_switched_off_is_not_counted()
    {
        var all = AppKeys.Needed(new VoiceCommandSettings(), []);
        var off = AppKeys.Needed(new VoiceCommandSettings(Off: VoiceCommands.All.Select(c => c.Id).ToList()), []);

        Assert.Contains(all, n => n.Uses.Any(u => u.Kind == "voice"));
        Assert.DoesNotContain(off, n => n.Uses.Any(u => u.Kind == "voice"));
        Assert.Equal(AppKeys.MfdActions.Count, off.Count);
    }

    [Fact]
    public void The_deck_choice_resolves_presets_to_their_action()
    {
        var dir = Directory.CreateTempSubdirectory("qw-appkeys-");
        try
        {
            var setups = new SetupStore(dir.FullName);
            setups.Save(SetupStore.Deck, "Last used", JsonDocument.Parse("""
                {"model":"15","source":"current","actions":["preset/Flight/gear","spaceship_power/v_power_toggle_shields","preset/nope"]}
                """).RootElement);

            var deck = AppKeys.DeckActions(setups).ToList();

            Assert.Equal([("spaceship_movement/v_toggle_landing_system", "Landing Gear"), ("spaceship_power/v_power_toggle_shields", "")], deck);
        }
        finally { dir.Delete(true); }
    }

    [Fact]
    public void The_mfd_list_is_the_one_the_pages_press()
    {
        // The pages live in web/mfd-core.js, which the dashboard never loads,
        // so the server keeps its own copy: held to the file here.
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        var core = File.ReadAllText(Path.Combine(dir!.FullName, "web", "mfd-core.js"));
        var start = core.IndexOf("const pageSides", StringComparison.Ordinal);
        var end = core.IndexOf("const pageGameActions", start, StringComparison.Ordinal);
        var inJs = Regex.Matches(core[start..end], @"g\('([a-z0-9_]+/[a-z0-9_]+)'\)").Select(m => m.Groups[1].Value).ToHashSet();

        Assert.Equal(inJs.Order(), AppKeys.MfdActions.Select(a => a.Id).Order());
    }
}
