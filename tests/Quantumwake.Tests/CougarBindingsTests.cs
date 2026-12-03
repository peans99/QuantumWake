using System.Xml.Linq;
using Quantumwake.Core.Controls;
using Quantumwake.Data;
using Quantumwake.Core.GameData;

namespace Quantumwake.Tests;

/// <summary>Which Cougar buttons the game reads for itself (1.2.80).</summary>
public class CougarBindingsTests
{
    // The shape of this install's profile: the Cougars are joystick instances
    // named "F16 MFD n {guid}", and the instance numbers are whatever order
    // they were plugged in, so MFD 1 is js3 here and not js1.
    private static readonly ControlProfile Profile = ControlProfile.Parse(XDocument.Parse("""
        <ActionMaps><ActionProfiles profileName="default" version="1">
         <options type="keyboard" instance="1"/>
         <options type="joystick" instance="1" Product="Joystick - HOTAS Warthog {0402044F-0000-0000-0000-504944564944}"/>
         <options type="joystick" instance="3" Product="F16 MFD 1 {B351044F-0000-0000-0000-504944564944}"/>
         <options type="joystick" instance="4" Product="F16 MFD 2 {B352044F-0000-0000-0000-504944564944}"/>
         <options type="joystick" instance="5" Product="F16 MFD 10 {B35A044F-0000-0000-0000-504944564944}"/>
         <actionmap name="spaceship_power">
          <action name="v_power_set_shields_on"><rebind input="js3_button16"/></action>
          <action name="v_power_set_weapons_off"><rebind input="js3_button20"/></action>
          <action name="v_power_toggle_shields"><rebind input="js1_button16"/></action>
         </actionmap>
         <actionmap name="spaceship_movement">
          <action name="v_master_mode_cycle_long"><rebind input="js3_button13"/></action>
          <action name="v_ifcs_toggle_vector_decoupling"><rebind input="js4_button5"/></action>
          <action name="v_atc_request"><rebind input="js5_button2"/></action>
         </actionmap>
        </ActionProfiles></ActionMaps>
        """));

    [Fact]
    public void Each_Cougar_lists_its_own_buttons_by_name_not_instance()
    {
        Assert.Equal([13, 16, 20], CougarBindings.On(Profile, 1).Select(b => b.Button));
        Assert.Equal("v_master_mode_cycle_long", CougarBindings.On(Profile, 1)[0].Action);
        Assert.Equal([5], CougarBindings.On(Profile, 2).Select(b => b.Button));
    }

    [Fact]
    public void A_stick_button_with_the_same_number_is_not_the_Cougars()
    {
        // js1 button16 is the Warthog's.
        Assert.DoesNotContain(CougarBindings.On(Profile, 1), b => b.Action == "v_power_toggle_shields");
    }

    [Fact]
    public void MFD_1_does_not_take_MFD_10s_buttons()
    {
        Assert.DoesNotContain(CougarBindings.On(Profile, 1), b => b.Action == "v_atc_request");
    }

    [Fact]
    public void Removing_a_Cougar_binding_frees_the_button_and_a_new_key_takes_the_action()
    {
        // The change list /api/mfd/free-cougars builds, applied the way
        // /api/controls/bindings applies it.
        var document = XDocument.Parse("""
            <ActionMaps><ActionProfiles profileName="default" version="1">
             <options type="keyboard" instance="1"/>
             <options type="joystick" instance="6" Product="F16 MFD 1  {B351044F-0000-0000-0000-504944564944}"/>
             <actionmap name="spaceship_power">
              <action name="v_power_set_shields_on"><rebind input="js6_button16"/></action>
             </actionmap>
             <actionmap name="spaceship_movement">
              <action name="v_master_mode_cycle_long"><rebind input="kb1_b"/><rebind input="js6_button13"/></action>
             </actionmap>
            </ActionProfiles></ActionMaps>
            """);
        var before = ControlProfile.Parse(document);
        Assert.Equal([13, 16], CougarBindings.On(before, 1).Select(b => b.Button));
        Assert.Equal("js6_button16", CougarBindings.On(before, 1)[1].Input);

        var after = ControlProfile.Parse(ControlsExport.ApplyBindings(document,
        [
            new BindingChange("spaceship_power", "v_power_set_shields_on", "js6_button16", Remove: true),
            new BindingChange("spaceship_power", "v_power_set_shields_on", "kb1_rctrl+np_5"),
            new BindingChange("spaceship_movement", "v_master_mode_cycle_long", "js6_button13", Remove: true),
        ]));

        Assert.Empty(CougarBindings.On(after, 1));
        Assert.Contains(after.Bindings, b => b.Action == "v_power_set_shields_on" && b.Input.Raw == "kb1_rctrl+np_5");
        // The keyboard key the action already had is left alone.
        Assert.Contains(after.Bindings, b => b.Action == "v_master_mode_cycle_long" && b.Input.Raw == "kb1_b");
    }

    // Who runs the Cougars (1.2.104): handed to the app, then given back.
    private const string Before = """
        <ActionMaps><ActionProfiles profileName="default" version="1">
         <options type="keyboard" instance="1"/>
         <options type="joystick" instance="5" Product="F16 MFD 2  {B352044F-0000-0000-0000-504944564944}"/>
         <options type="joystick" instance="6" Product="F16 MFD 1  {B351044F-0000-0000-0000-504944564944}"/>
         <actionmap name="spaceship_doors">
          <action name="v_toggle_all_doors"><rebind input="js6_button15"/></action>
          <action name="v_close_all_doors"><rebind input="js6_button15"/><rebind input="js5_button20"/></action>
         </actionmap>
         <actionmap name="spaceship_movement">
          <action name="v_master_mode_cycle_long"><rebind input="kb1_b"/><rebind input="js6_button13" activationMode="delayed_press_long"/></action>
         </actionmap>
        </ActionProfiles></ActionMaps>
        """;

    private static List<BindingChange> TakeAll(ControlProfile profile) =>
        [.. new[] { 1, 2 }.SelectMany(c => CougarBindings.On(profile, c)).Select(b => new BindingChange(b.ActionMap, b.Action, b.Input, Remove: true))];

    [Fact]
    public void Given_back_every_binding_returns_as_it_was()
    {
        var document = XDocument.Parse(Before);
        var before = ControlProfile.Parse(document);
        var taken = CougarBindings.Both(before);
        Assert.Equal(4, taken.Count);

        var freed = ControlsExport.ApplyBindings(document, TakeAll(before));
        Assert.Empty(CougarBindings.Both(ControlProfile.Parse(freed)));

        var (back, unplugged) = CougarBindings.GiveBack(ControlProfile.Parse(freed), taken);
        Assert.Empty(unplugged);
        var after = ControlProfile.Parse(ControlsExport.ApplyBindings(freed, back));

        Assert.Equal(
            before.Bindings.Select(b => $"{b.ActionMap}/{b.Action}/{b.Input.Raw}/{b.ActivationMode}").Order(),
            after.Bindings.Select(b => $"{b.ActionMap}/{b.Action}/{b.Input.Raw}/{b.ActivationMode}").Order());
    }

    [Fact]
    public void Two_actions_on_one_button_both_come_back()
    {
        // Back (15) carried both door actions: an ordinary binding change moves
        // an input off every other action, so the second would take it from the first.
        var freed = ControlsExport.ApplyBindings(XDocument.Parse(Before), TakeAll(ControlProfile.Parse(XDocument.Parse(Before))));
        var (back, _) = CougarBindings.GiveBack(ControlProfile.Parse(freed), CougarBindings.Both(ControlProfile.Parse(XDocument.Parse(Before))));
        var after = ControlProfile.Parse(ControlsExport.ApplyBindings(freed, back));

        Assert.Equal(["v_close_all_doors", "v_toggle_all_doors"],
            after.Bindings.Where(b => b.Input.Raw == "js6_button15").Select(b => b.Action).Order());
    }

    [Fact]
    public void A_Cougar_plugged_in_another_order_gets_its_own_buttons_back()
    {
        var taken = CougarBindings.Both(ControlProfile.Parse(XDocument.Parse(Before)));
        // Plugged the other way round since: MFD 1 is js5 now, MFD 2 js6.
        var renumbered = ControlProfile.Parse(XDocument.Parse("""
            <ActionMaps><ActionProfiles profileName="default" version="1">
             <options type="joystick" instance="5" Product="F16 MFD 1  {B351044F-0000-0000-0000-504944564944}"/>
             <options type="joystick" instance="6" Product="F16 MFD 2  {B352044F-0000-0000-0000-504944564944}"/>
            </ActionProfiles></ActionMaps>
            """));

        var (back, _) = CougarBindings.GiveBack(renumbered, taken);

        Assert.Contains(back, c => c.Action == "v_master_mode_cycle_long" && c.Input == "js5_button13" && c.ActivationMode == "delayed_press_long");
        Assert.Contains(back, c => c.Action == "v_close_all_doors" && c.Input == "js6_button20");
    }

    [Fact]
    public void An_unplugged_Cougar_waits_rather_than_landing_on_another_stick()
    {
        var taken = CougarBindings.Both(ControlProfile.Parse(XDocument.Parse(Before)));
        var onlyOne = ControlProfile.Parse(XDocument.Parse("""
            <ActionMaps><ActionProfiles profileName="default" version="1">
             <options type="joystick" instance="5" Product="F16 MFD 1  {B351044F-0000-0000-0000-504944564944}"/>
            </ActionProfiles></ActionMaps>
            """));

        var (back, unplugged) = CougarBindings.GiveBack(onlyOne, taken);

        Assert.Equal([2], unplugged.Select(b => b.Cougar).Distinct());
        Assert.DoesNotContain(back, c => c.Input.StartsWith("js6", StringComparison.Ordinal));
    }

    [Fact]
    public void A_binding_already_back_is_not_given_twice()
    {
        var profile = ControlProfile.Parse(XDocument.Parse(Before));
        var (back, unplugged) = CougarBindings.GiveBack(profile, CougarBindings.Both(profile));
        Assert.Empty(back);
        Assert.Empty(unplugged);
    }

    [Fact]
    public void What_was_handed_over_is_kept_and_added_to()
    {
        var path = Path.Combine(Path.GetTempPath(), "qw-cougars-" + Guid.NewGuid().ToString("N"), "cougars.json");
        try
        {
            var store = new CougarHandoverStore(path);
            Assert.Empty(store.Load());
            store.Add([new CougarHandedOver(1, 13, "spaceship_movement", "v_master_mode_cycle_long", "delayed_press_long")]);
            store.Add([new CougarHandedOver(1, 13, "spaceship_movement", "v_master_mode_cycle_long", "delayed_press_long"),
                new CougarHandedOver(2, 20, "spaceship_doors", "v_close_all_doors")]);

            var kept = new CougarHandoverStore(path).Load();
            Assert.Equal(2, kept.Count);
            Assert.Equal("delayed_press_long", kept[0].ActivationMode);

            store.Clear();
            Assert.Empty(store.Load());
        }
        finally
        {
            Directory.Delete(Path.GetDirectoryName(path)!, recursive: true);
        }
    }

    [Fact]
    public void No_profile_means_no_game_buttons()
    {
        Assert.Empty(CougarBindings.On(null, 1));
    }
}
