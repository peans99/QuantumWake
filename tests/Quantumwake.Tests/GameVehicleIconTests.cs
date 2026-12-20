using Quantumwake.Core.GameData;

namespace Quantumwake.Tests;

/// <summary>
/// A hull's picture is its own or none (1.4.22). The 5.0 files point the
/// RSI Constellation Mk V Centaurus at <c>VehicleIcon_DRAK_Cutlass</c>, and the
/// Now page drew a Cutlass Black for a pilot flying the Mk V. Of the 933
/// records in this install that name an icon, 77 name another hull's; every
/// pair below is one of the install's own.
/// </summary>
public sealed class GameVehicleIconTests
{
    [Theory]
    // Another maker's hull.
    [InlineData("RSI_Constellation_Mk5_Centaurus", "RSI Constellation Mk V Centaurus", "VehicleIcon_DRAK_Cutlass")]
    [InlineData("RSI_Aurora_Mk2", "RSI Aurora Mk II", "VehicleIcon_DRAK_Cutlass")]
    [InlineData("RSI_Skylark", "RSI Skylark", "VehicleIcon_DRAK_Cutlass")]
    [InlineData("RSI_Hermes", "RSI Hermes", "VehicleIcon_DRAK_Corsair")]
    [InlineData("DRAK_Marauder", "Drake Marauder", "VehicleIcon_ORIG_M50")]
    [InlineData("MRAI_Pulse", "Mirai Pulse", "VehicleIcon_CNOU_HoverQuad")]
    [InlineData("VNCL_Mauler", "Vanduul Mauler Destroyer", "VehicleIcon_AEGS_Gladius")]
    // The same maker's other hull.
    [InlineData("ANVL_Liberator", "Anvil Liberator", "VehicleIcon_ANVL_Carrack")]
    [InlineData("DRAK_Ironclad", "Drake Ironclad", "VehicleIcon_DRAK_Caterpillar")]
    [InlineData("RSI_Meteor", "RSI Meteor", "VehicleIcon_RSI_Mantis")]
    [InlineData("KRIG_L21_Wolf", "Kruger L-21 Wolf", "VehicleIcon_KRIG_Merlin")]
    [InlineData("ORIG_m80", "Origin M80", "VehicleIcon_ORIG_M50")]
    [InlineData("TMBL_Storm", "Tumbril Storm", "VehicleIcon_Nova")]
    public void A_picture_named_for_another_hull_is_not_this_hulls(string cls, string name, string icon)
    {
        Assert.False(GameVehicles.IconNamesThisHull(cls, name, icon));
    }

    [Theory]
    [InlineData("DRAK_Cutlass_Black", "Drake Cutlass Black", "VehicleIcon_DRAK_Cutlass")]
    [InlineData("ANVL_Hornet_F7C_Mk2", "Anvil F7C Hornet Mk II", "VehicleIcon_ANVL_Hornet")]
    [InlineData("KRIG_P52_Merlin", "Kruger P-52 Merlin", "VehicleIcon_KRIG_Merlin")]
    // A family word, not the start of the class.
    [InlineData("ANVL_C8R_Pisces", "Anvil C8R Pisces Rescue", "VehicleIcon_ANVL_Pisces")]
    // A shortened word.
    [InlineData("ORIG_890Jump", "Origin 890 Jump", "VehicleIcon_ORIG_890J")]
    // The game's own spelling.
    [InlineData("DRAK_Buccaneer_EA_Outlaws", "Drake Buccaneer", "VehicleIcon_bucaneer")]
    // An Origin series.
    [InlineData("ORIG_325a", "Origin 325a", "VehicleIcon_ORIG_300i")]
    [InlineData("ORIG_135c", "Origin 135c", "VehicleIcon_ORIG_100i")]
    // No maker code on the file.
    [InlineData("AEGS_Sabre_Firebird", "Aegis Sabre Firebird", "VehicleIcon_sabre")]
    [InlineData("TMBL_Cyclone_AA", "Tumbril Cyclone AA", "VehicleIcon_cyclone")]
    public void A_hulls_own_picture_or_its_familys_is_kept(string cls, string name, string icon)
    {
        Assert.True(GameVehicles.IconNamesThisHull(cls, name, icon));
    }
}
