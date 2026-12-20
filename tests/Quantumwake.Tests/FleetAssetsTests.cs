using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// The Fleet page gives a ship known only from a photographed loadout a card
/// and counts it in the roster. Until 1.4.59 the priced fleet was the flown
/// ships alone, so that ship was worth nothing and its card said "not sold in
/// game" without anybody having looked.
/// </summary>
public class FleetAssetsTests
{
    [Fact]
    public void A_ship_only_ever_photographed_joins_the_priced_fleet_once()
    {
        var only = FleetAssets.PhotographedOnly(
            ["Cutlass Black", "F7C Hornet Mk II"],
            ["Constellation Andromeda", "cutlass black", null, " ", "constellation andromeda", "Prospector"]);

        Assert.Equal(["Constellation Andromeda", "Prospector"], only);
    }

    [Fact]
    public void With_no_photographs_the_fleet_is_the_flown_ships()
    {
        Assert.Empty(FleetAssets.PhotographedOnly(["Cutlass Black"], []));
    }
}
