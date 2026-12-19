using Quantumwake.Core.GameData;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// The WEAPONS page's names (1.3.14): the telemetry names a gun by its class
/// with the ship's instance number on the end, and the catalogue by its class.
/// </summary>
public class WeaponNamesTests
{
    private static readonly Dictionary<string, GameItem> Facts = new(StringComparer.Ordinal)
    {
        ["GATS_BallisticGatling_S3"] = new("Mantis GT-220 Gatling", "WeaponGun", "Gun", 3, 1, "Gallenson Tactical Systems"),
        ["Turret_Mount_01"] = new("Turret Mount", "Turret", "", 2, 1, ""),
    };

    [Theory]
    [InlineData("GATS_BallisticGatling_S3_967422019700", "Mantis GT-220 Gatling")]
    [InlineData("GATS_BallisticGatling_S3", "Mantis GT-220 Gatling")]
    [InlineData("gats_ballisticgatling_s3_967422019700", "Mantis GT-220 Gatling")]
    [InlineData("Turret_Mount_01", "Turret Mount")]
    public void The_instance_number_comes_off_and_the_class_is_found(string telemetry, string name) =>
        Assert.Equal(name, GameActions.WeaponFact(Facts, telemetry)?.Name);

    [Theory]
    [InlineData("AMRS_LaserCannon_S3_967422019711")]
    [InlineData("Turret_Mount_02")]
    public void A_gun_the_catalogue_lacks_has_no_name(string telemetry) =>
        Assert.Null(GameActions.WeaponFact(Facts, telemetry));
}
