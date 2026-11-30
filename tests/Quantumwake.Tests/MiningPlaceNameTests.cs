using Quantumwake.Core.GameData;

namespace Quantumwake.Tests;

/// <summary>
/// Deposit tables the star map leaves unnamed read by what the game does say
/// (1.2.92). The lookups stand for 4.10.3's: the English table has
/// <c>AaronHalo</c> and calls Nyx's belts "Glaciem Ring" and "Keeger Belt",
/// <c>Stanton2c</c> is Yela, and Nyx and Pyro have no star-map name of their own.
/// </summary>
public class MiningPlaceNameTests
{
    static readonly Dictionary<string, string> English = new()
    {
        ["AaronHalo"] = "Aaron Halo", ["Nyx_AsteroidBelt1"] = "Glaciem Ring", ["Nyx_AsteroidBelt2"] = "Keeger Belt", ["x"] = "Belt",
    };
    static readonly Dictionary<string, string> Stars = new() { ["Stanton2c"] = "Yela" };
    static readonly HashSet<string> Numbered = ["Nyx", "Pyro", "Stanton"];

    static string? Name(string designation) => GameSpawns.PlaceName(designation,
        k => English.GetValueOrDefault(k), English.ContainsValue, k => Stars.GetValueOrDefault(k), Numbered.Contains);

    [Theory]
    [InlineData("AaronHalo", "Aaron Halo")]
    [InlineData("Nyx_GlaciemRing", "Glaciem Ring")]
    [InlineData("Nyx_KeegerBelt", "Keeger Belt")]
    [InlineData("Stanton2c_Belt", "Yela Belt")]
    [InlineData("Pyro_DeepSpaceAsteroids", "Pyro Deep Space Asteroids")]
    [InlineData("Pyro_Cool01", "Pyro Cool01")]
    public void Unnamed_tables_read_by_what_the_game_says(string designation, string name) =>
        Assert.Equal(name, Name(designation));

    [Theory] [InlineData("ShipGraveyard_001")] [InlineData("AsteroidCluster_Low_Yield")]
    public void A_feature_with_nothing_to_go_on_is_left_to_the_caller(string designation) =>
        Assert.Null(Name(designation));

    [Theory] [InlineData("Nyx_GlaciemRing", "Nyx")] [InlineData("Pyro_Cool01", "Pyro")] [InlineData("ShipGraveyard_001", null)]
    public void Only_a_word_the_star_map_numbers_bodies_under_is_a_system(string designation, string? system) =>
        Assert.Equal(system, GameSpawns.SystemName(designation, k => Stars.GetValueOrDefault(k), Numbered.Contains));
}
