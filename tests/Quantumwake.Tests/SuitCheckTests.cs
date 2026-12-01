using Quantumwake.Core.GameData;
using Quantumwake.Core.State;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>The worn suit against the air the game reports (1.2.78).</summary>
public class SuitCheckTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 29, 21, 0, 0, TimeSpan.Zero);
    private static readonly GameClimateData Climate = GameClimateData.Empty with { BodyMin = 4, BodyMax = 35 };

    private static ArmourPiece Piece(string cls, string slot, string family, double min, double max) =>
        new(cls, $"{family} {slot}", slot, "Light", $"Armor: {slot}", "RRS", family, null, [], min, max,
            0, 0, 0, 0, 0, 0, 0, 0, 0);

    // Testudo pieces all read -50 to 80 (docs/armoury.md); Novikov's -225 to 75.
    private static readonly ArmourPiece[] Armour =
    [
        Piece("testudo_helmet_01", "Helmet", "Testudo", -50, 80),
        Piece("testudo_core_01", "Core", "Testudo", -50, 80),
        Piece("testudo_arms_01", "Arms", "Testudo", -50, 80),
        Piece("testudo_legs_01", "Legs", "Testudo", -50, 80),
        Piece("novikov_undersuit_01", "Undersuit", "Novikov Exploration", -225, 75),
        Piece("pembroke_helmet_01", "Helmet", "Pembroke", -75, 225),
    ];

    private static LoadoutItem Worn(string port, string cls, int minute) =>
        new(port, cls, T0.AddMinutes(minute), T0.AddMinutes(minute));

    [Fact]
    public void A_set_is_its_narrowest_piece_and_names_its_core()
    {
        var suit = SuitCheck.Worn(
        [
            Worn("Armor_Helmet", "testudo_helmet_01", 0), Worn("Armor_Torso", "testudo_core_01", 0),
            Worn("Armor_Arms", "testudo_arms_01", 0), Worn("Armor_Legs", "testudo_legs_01", 0),
        ], Armour, Climate)!;

        Assert.Equal("Testudo", suit.Name);
        Assert.Equal((-50.0, 80.0), (suit.Min, suit.Max));
        Assert.False(suit.Mixed);
    }

    [Fact]
    public void Only_the_newest_item_in_a_port_is_worn()
    {
        // The log re-announces every item on each spawn; the last sighting is what is on.
        var suit = SuitCheck.Worn(
        [
            Worn("Armor_Helmet", "testudo_helmet_01", 0), Worn("Armor_Helmet", "pembroke_helmet_01", 5),
            Worn("Armor_Torso", "testudo_core_01", 0),
        ], Armour, Climate)!;

        Assert.True(suit.Mixed);
        Assert.Equal((-50.0, 80.0), (suit.Min, suit.Max));   // the Testudo core is the narrow one
        Assert.Contains("Pembroke Helmet", suit.Pieces);
        Assert.DoesNotContain("Testudo Helmet", suit.Pieces);
    }

    [Fact]
    public void Without_a_core_or_undersuit_the_body_is_unprotected()
    {
        var suit = SuitCheck.Worn([Worn("Armor_Helmet", "testudo_helmet_01", 0)], Armour, Climate)!;

        Assert.Equal("No suit", suit.Name);
        Assert.Equal((4.0, 35.0), (suit.Min, suit.Max));
    }

    [Fact]
    public void Classes_match_regardless_of_case_as_the_log_and_the_files_differ()
    {
        var suit = SuitCheck.Worn([Worn("Armor_Undersuit", "NOVIKOV_UNDERSUIT_01", 0)], Armour, Climate)!;

        Assert.Equal("Novikov Exploration", suit.Name);
    }

    private static TelemetryFrame Air(float outside, bool breathable = true, float body = 36.5f) =>
        TelemetryFrame.Decode(TelemetryEncoder.Encode(new Dictionary<string, object>
        {
            ["actor.environment.external_temperature"] = outside,
            ["actor.environment.breathable_atmosphere"] = breathable,
            ["actor.vitals.body_temperature.current"] = body,
        }));

    [Theory]
    [InlineData(22f, "ok", null)]
    [InlineData(-73.1f, "cold", 23.1)]
    [InlineData(95f, "hot", 15.0)]
    public void The_outside_reading_is_set_against_the_suit(float outside, string verdict, double? by)
    {
        var suit = new SuitRange("Testudo", -50, 80, false, []);

        var now = SuitCheck.Now(Air(outside), suit)!;

        Assert.Equal(verdict, now.Verdict);
        Assert.Equal(by, now.By);
        Assert.Equal(36.5, now.Body);
    }

    [Fact]
    public void Zero_degrees_inside_an_environment_message_is_zero_not_unknown()
    {
        // proto3 leaves 0 out; the message itself still came.
        var now = SuitCheck.Now(Air(0f), new SuitRange("Testudo", -50, 80, false, []))!;

        Assert.Equal(0, now.Outside);
        Assert.Equal("ok", now.Verdict);
    }

    [Fact]
    public void No_frame_or_no_actor_says_nothing()
    {
        Assert.Null(SuitCheck.Now(null, null));
        Assert.Null(SuitCheck.Now(TelemetryFrame.Decode(TelemetryEncoder.Encode(
            new Dictionary<string, object> { ["vehicle.state.name"] = "X" })), null));
    }

    [Fact]
    public void Stepping_out_is_said_once_and_again_only_after_a_while_back_inside()
    {
        var watch = new TelemetryWatch();

        Assert.Equal([TelemetryWatch.ColdLines[0]], watch.SeeSuit("cold", T0).Select(c => c.Text));
        Assert.Empty(watch.SeeSuit("cold", T0.AddSeconds(5)));
        Assert.Empty(watch.SeeSuit("ok", T0.AddSeconds(6)));
        Assert.Empty(watch.SeeSuit("cold", T0.AddSeconds(10)));   // a doorway, not a new trip out
        Assert.Empty(watch.SeeSuit("ok", T0.AddSeconds(11)));
        Assert.Empty(watch.SeeSuit("ok", T0.AddSeconds(32)));
        Assert.Equal([TelemetryWatch.HotLines[0]], watch.SeeSuit("hot", T0.AddSeconds(40)).Select(c => c.Text));
        Assert.Empty(watch.SeeSuit(null, T0.AddSeconds(41)));
    }

    [Fact]
    public void Each_trip_out_is_the_next_line_and_says_which_way()
    {
        var watch = new TelemetryWatch();
        watch.SeeSuit("cold", T0);
        watch.SeeSuit("ok", T0.AddSeconds(1));
        watch.SeeSuit("ok", T0.AddSeconds(25));   // 20 s back inside re-arms it

        Assert.Equal([TelemetryWatch.ColdLines[1]], watch.SeeSuit("cold", T0.AddSeconds(30)).Select(c => c.Text));
        Assert.All(TelemetryWatch.ColdLines, l => Assert.StartsWith("Too cold for this suit.", l));
        Assert.All(TelemetryWatch.HotLines, l => Assert.StartsWith("Too hot for this suit.", l));
    }

    [Fact]
    public void Absolute_zero_while_the_game_loads_is_no_reading()
    {
        // 2026-11-29: -273.15 °C for 185 frames a second after spawning,
        // with no breathable flag, then 21 °C.
        var loading = TelemetryFrame.Decode(TelemetryEncoder.Encode(new Dictionary<string, object>
        {
            ["actor.environment.external_temperature"] = -273.15f,
            ["actor.vitals.body_temperature.current"] = 36.5f,
        }));

        var now = SuitCheck.Now(loading, new SuitRange("Arden-SL", -30, 60, true, []))!;

        Assert.Null(now.Outside);
        Assert.Null(now.Verdict);
        Assert.Empty(new TelemetryWatch().SeeSuit(now.Verdict, T0));
    }
}
