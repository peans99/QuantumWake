using Quantumwake.Core.GameData;

namespace Quantumwake.Tests;

/// <summary>
/// A hull's capacity from the grids its loadout places: whole 1.25 m cells,
/// each grid counted as often as the loadout places it.
/// </summary>
public class CargoGridsTests
{
    private static CargoGrid Grid(string cls, double x, double y, double z, double scu) =>
        new(cls, null, x, y, z, scu, new Vec3(0, 0, 0), new Vec3(0, 0, 0), false);

    /// <summary>
    /// The Freelancer's mid grid is placed on a left and a right port: counted
    /// twice it is the 66 SCU the type-sum missed by 6.
    /// </summary>
    [Fact]
    public void A_grid_placed_twice_counts_twice()
    {
        var hull = new InstallCargoHull(true,
        [
            Grid("MISC_Freelancer_CargoGrid_Rear", 2.5, 11.25, 3.75, 54),
            Grid("MISC_Freelancer_CargoGrid_Mid", 1.25, 2.5, 1.25, 2),
            Grid("MISC_Freelancer_CargoGrid_Mid", 1.25, 2.5, 1.25, 2),
        ]);

        Assert.Equal(58, hull.Scu);
        Assert.Equal(58, GameCargoGrids.Scu(hull.Grids));
    }

    /// <summary>
    /// A crafting bench's grid is placed like a hold's but is not one: on the
    /// 5.0 PTU it made the Clipper 14 SCU and the Carrack 457.
    /// </summary>
    [Theory]
    [InlineData("libs/foundry/records/entities/scitem/ships/cargogrid/drak/clipper/drak_clipper_cargogrid_main.xml", true)]
    [InlineData("libs/foundry/records/entities/scitem/vehicles/cargogrid/argo_mpuv_cargogrid_main.xml", true)]
    [InlineData("libs/foundry/records/entities/basebuilding/cargogrids/basebuilding_fpscraftingbench_cargogridentity.xml", false)]
    [InlineData("libs/foundry/records/entities/basebuilding/cargogrids/basebuilding_fpscraftingbench_cargogridentity_1scu.xml", false)]
    public void A_crafting_bench_grid_is_not_hold_space(string fileName, bool hold) =>
        Assert.Equal(hold, GameCargoGrids.IsHold(fileName));
}
