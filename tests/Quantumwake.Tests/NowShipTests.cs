using Quantumwake.Core.GameData;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// The ship the Now headline names and pictures (1.4.11): the game files
/// first, the stream's maker only when the files have none, and nothing
/// guessed for a text that resolves to no hull.
/// </summary>
public sealed class NowShipTests
{
    private static readonly GameVehicle Hornet = new("ANVL_Hornet_F7C_Mk2", "Anvil F7C Hornet Mk II", 22, 22, 6, "path/to/icon.dds", "Spaceship");

    private static GameVehicle? Files(string cls) => cls == Hornet.Class ? Hornet : null;

    private static TelemetryFrame F(params (string Path, object Value)[] values) =>
        TelemetryFrame.Decode(TelemetryEncoder.Encode(values.Select(v => new KeyValuePair<string, object>(v.Path, v.Value))));

    [Fact]
    public void The_logs_ship_text_resolves_to_the_files_hull_name_maker_and_picture()
    {
        var ship = NowShip.Of("ANVL Hornet F7C Mk2", null, Files, _ => "Anvil Aerospace");

        Assert.NotNull(ship);
        Assert.Equal("ANVL_Hornet_F7C_Mk2", ship.Class);
        Assert.Equal("Anvil F7C Hornet Mk II", ship.Name);
        Assert.Equal("Anvil Aerospace", ship.Maker);
        Assert.Equal("files", ship.MakerFrom);
        Assert.True(ship.Picture);
        Assert.Equal("Spaceship", ship.Kind);
    }

    [Fact]
    public void The_streams_class_wins_over_the_log_text()
    {
        var ship = NowShip.Of("DRAK Cutlass Black", F(("vehicle.state.class_name", "ANVL_Hornet_F7C_Mk2")), Files, _ => "Anvil Aerospace");

        Assert.Equal("ANVL_Hornet_F7C_Mk2", ship?.Class);
    }

    [Fact]
    public void The_streams_maker_is_used_only_when_the_files_have_none()
    {
        var frame = F(("vehicle.state.class_name", "ANVL_Hornet_F7C_Mk2"), ("vehicle.state.manufacturer", "Anvil (stream)"));

        Assert.Equal("files", NowShip.Of(null, frame, Files, _ => "Anvil Aerospace")?.MakerFrom);

        // A localisation key or a bare code is not a maker's name.
        var fromGame = NowShip.Of(null, frame, Files, _ => "ANVL");
        Assert.Equal("Anvil (stream)", fromGame?.Maker);
        Assert.Equal("game", fromGame?.MakerFrom);
        Assert.Equal("game", NowShip.Of(null, frame, Files, _ => "@manufacturer_anvl")?.MakerFrom);
    }

    [Fact]
    public void A_hull_the_files_do_not_know_is_described_only_if_the_stream_names_its_maker()
    {
        Assert.Null(NowShip.Of("Some Ship", null, Files, _ => null));

        var newer = NowShip.Of(null, F(("vehicle.state.class_name", "XNAA_New"), ("vehicle.state.manufacturer", "Aopoa")), Files, _ => null);
        Assert.Equal("Aopoa", newer?.Maker);
        Assert.False(newer?.Picture);
        Assert.Null(newer?.Name);
    }

    [Fact]
    public void No_ship_is_no_ship()
    {
        Assert.Null(NowShip.Of(null, null, Files, _ => "Anvil Aerospace"));
        Assert.Null(NowShip.Of("", F(("actor.state.crew_role", "PILOT")), Files, _ => "Anvil Aerospace"));
    }
}
