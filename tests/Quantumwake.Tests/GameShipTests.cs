using Quantumwake.Core.Telemetry;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>The ship the pilot sits in, from telemetry (1.2.76).</summary>
public class GameShipTests
{
    private static TelemetryFrame Frame(Dictionary<string, object> values) => TelemetryFrame.Decode(TelemetryEncoder.Encode(values));

    [Fact]
    public void The_class_name_reads_the_way_the_log_names_the_ship()
    {
        // The Hull B and its pilot seat as the real stream sent them, 2026-11-29.
        var ship = LiveSessionService.GameShip(Frame(new()
        {
            ["vehicle.state.class_name"] = "MISC_Hull_B",
            ["vehicle.state.name"] = "MISC_Hull_B_961684292478",
            ["actor.state.crew_role"] = "PILOT",
        }));

        Assert.Equal(("MISC Hull B", "pilot"), ship);
    }

    [Fact]
    public void On_foot_or_without_telemetry_the_log_keeps_its_say()
    {
        Assert.Null(LiveSessionService.GameShip(null));
        Assert.Null(LiveSessionService.GameShip(Frame(new() { ["actor.state.locomotion"] = "ON_FOOT" })));
    }

    [Fact]
    public void A_seat_with_no_role_names_the_ship_alone()
    {
        Assert.Equal(("ANVL Hornet F7C Mk2", (string?)null),
            LiveSessionService.GameShip(Frame(new() { ["vehicle.state.class_name"] = "ANVL_Hornet_F7C_Mk2" })));
    }
}
