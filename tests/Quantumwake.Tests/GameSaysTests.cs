using Quantumwake.Core.Telemetry;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// What 5.0's telemetry says outright about the pilot (1.4.4), and the
/// situation the Now page follows.
/// </summary>
public sealed class GameSaysTests
{
    private static TelemetryFrame F(params (string Path, object Value)[] values) =>
        TelemetryFrame.Decode(TelemetryEncoder.Encode(values.Select(v => new KeyValuePair<string, object>(v.Path, v.Value))));

    [Fact]
    public void Place_law_crime_and_contract_are_read_as_the_game_states_them()
    {
        var says = GameSays.From(F(
            ("actor.state.locomotion", "ON_FOOT"),
            ("actor.state.location.hierarchy[0].display_name", "Stanton"),
            ("actor.state.location.hierarchy[1].display_name", "ArcCorp"),
            ("actor.state.location.hierarchy[2].id", "area18"),
            ("actor.state.location.jurisdiction.display_name", "ArcCorp"),
            ("actor.state.location.armistice_zone", true),
            ("actor.state.crime_stat", 2L),
            ("actor.state.tracked_contract.details.title", "Deliver medical supplies"),
            ("actor.state.tracked_contract.details.giver_name", "Covalex"),
            ("actor.state.tracked_contract.details.current_objective.text", "Pick up the crates"),
            ("actor.state.tracked_contract.details.objectives_completed", 1L),
            ("actor.state.tracked_contract.details.objectives_total", 3L),
            ("actor.state.tracked_contract.details.ends_at_unix_ms", 1_797_000_000_000L)))!;

        Assert.Equal(["Stanton", "ArcCorp", "area18"], says.Place);
        Assert.Equal("ArcCorp", says.Law);
        Assert.True(says.Armistice);
        Assert.Equal(2, says.CrimeStat);
        Assert.Equal("Pick up the crates", says.Contract?.Objective);
        Assert.Equal(3, says.Contract?.Total);
        Assert.Equal(DateTimeOffset.FromUnixTimeMilliseconds(1_797_000_000_000L), says.Contract?.EndsAt);
    }

    [Fact]
    public void A_stream_without_the_5_0_fields_says_nothing_rather_than_empty_values()
    {
        // 4.10's stream: a body and a ship, nothing about place or law.
        Assert.Null(GameSays.From(F(("actor.state.locomotion", "SEATED"), ("actor.vitals.health", 1.0f), ("vehicle.state.class_name", "AEGS_Gladius"))));
        Assert.Null(GameSays.From(null));
        // Outside a zone the field is a protobuf false, which is never sent:
        // the same as not saying, so nothing is claimed.
        Assert.Null(GameSays.From(F(("actor.state.locomotion", "ON_FOOT"), ("actor.state.location.armistice_zone", false))));
    }

    [Fact]
    public void The_situation_is_the_one_the_deck_follows()
    {
        Assert.Equal("foot", StreamDeckSituation.Of(F(("actor.state.locomotion", "ON_FOOT"), ("vehicle.state.class_name", "AEGS_Gladius"))));
        Assert.Equal("mining", StreamDeckSituation.Of(F(("actor.state.locomotion", "SEATED"), ("actor.state.operator_mode", "MINING"))));
        Assert.Equal("flight", StreamDeckSituation.Of(F(("actor.state.locomotion", "SEATED"), ("vehicle.state.class_name", "AEGS_Gladius"))));
    }
}
