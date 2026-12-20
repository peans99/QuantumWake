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
        var frame = F(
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
            ("actor.state.tracked_contract.details.ends_at_unix_ms", 1_797_000_000_000L));
        var says = GameSays.From(frame, new ContractMemory().Take(frame))!;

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

    /// <summary>
    /// types.proto, SDK 5.0.4: details are "sent once per revision... Otherwise
    /// unset: keep the last details received". Read frame by frame (1.4.2,
    /// 1.4.4) the contract showed for one frame and was gone the next.
    /// </summary>
    [Fact]
    public void A_contracts_details_come_once_and_are_kept_until_the_game_says_otherwise()
    {
        const string c = "actor.state.tracked_contract.";
        var memory = new ContractMemory();
        var first = F(("actor.state.locomotion", "ON_FOOT"), (c + "revision", 4L), (c + "details.contract_id", "covalex_delivery_small"),
            (c + "details.title", "Deliver supplies"), (c + "details.objectives_total", 3L));
        var bare = F(("actor.state.locomotion", "ON_FOOT"), (c + "revision", 4L));

        Assert.Equal("Deliver supplies", memory.Take(first)?.Title);
        Assert.Equal("covalex_delivery_small", memory.Take(bare)?.Id);
        Assert.Equal("Deliver supplies", GameSays.From(bare, memory.Take(bare))?.Contract?.Title);

        // A new revision before its details: the last ones stand, then the new ones replace them.
        Assert.Equal("Deliver supplies", memory.Take(F(("actor.state.locomotion", "ON_FOOT"), (c + "revision", 5L)))?.Title);
        var next = memory.Take(F(("actor.state.locomotion", "ON_FOOT"), (c + "revision", 5L), (c + "details.title", "Deliver supplies"),
            (c + "details.objectives_completed", 1L), (c + "details.objectives_total", 3L)));
        Assert.Equal((5, 1), (next!.Revision, next.Done));

        // A frame with no pilot in it says nothing; one with a pilot and no contract ends it.
        Assert.NotNull(memory.Take(F(("game.state", "LOADING"))));
        Assert.Null(memory.Take(F(("actor.state.locomotion", "ON_FOOT"))));
        Assert.Null(GameSays.From(F(("actor.state.locomotion", "ON_FOOT")), memory.Take(F(("actor.state.locomotion", "ON_FOOT")))));
    }

    [Fact]
    public void The_logbook_writes_a_contract_once_not_every_time_its_details_are_missing()
    {
        const string c = "actor.state.tracked_contract.";
        var dir = Path.Combine(Path.GetTempPath(), "qw-book-" + Guid.NewGuid().ToString("N"));
        try
        {
            var t0 = new DateTimeOffset(2026, 12, 19, 20, 0, 0, TimeSpan.Zero);
            using (var book = new TelemetryLogbook(dir))
            {
                book.Take(F(("actor.state.locomotion", "ON_FOOT"), (c + "revision", 1L), (c + "details.title", "Deliver supplies")), t0);
                for (var i = 1; i < 40; i++) book.Take(F(("actor.state.locomotion", "ON_FOOT"), (c + "revision", 1L)), t0.AddMilliseconds(i * 50));
                book.Take(F(("actor.state.locomotion", "ON_FOOT")), t0.AddSeconds(3));
            }
            using var read = new TelemetryLogbook(dir);
            Assert.Equal(["Deliver supplies", null], read.Read(t0.AddMinutes(-1)).Where(e => e.Topic == "contract").Select(e => e.Value));
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void The_situation_is_the_one_the_deck_follows()
    {
        Assert.Equal("foot", StreamDeckSituation.Of(F(("actor.state.locomotion", "ON_FOOT"), ("vehicle.state.class_name", "AEGS_Gladius"))));
        Assert.Equal("mining", StreamDeckSituation.Of(F(("actor.state.locomotion", "SEATED"), ("actor.state.operator_mode", "MINING"))));
        Assert.Equal("flight", StreamDeckSituation.Of(F(("actor.state.locomotion", "SEATED"), ("vehicle.state.class_name", "AEGS_Gladius"))));
    }
}
