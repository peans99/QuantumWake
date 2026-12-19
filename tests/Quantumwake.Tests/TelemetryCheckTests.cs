using Quantumwake.Core.Telemetry;

namespace Quantumwake.Tests;

/// <summary>
/// A recording read against the telemetry review's checklist (1.3.82): each
/// 5.0 field said when it changes, so an evening reads against Game.log.
/// </summary>
public sealed class TelemetryCheckTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 19, 22, 0, 0, TimeSpan.Zero);

    private static TelemetryRecording.Entry At(int second, params (string Path, object Value)[] values) =>
        new(T0.AddSeconds(second), TelemetryEncoder.Encode(values.Select(v => new KeyValuePair<string, object>(v.Path, v.Value))));

    private static readonly (string, object)[] Station =
    [
        ("actor.state.location.hierarchy[0].display_name", "Stanton"),
        ("actor.state.location.hierarchy[1].display_name", "Port Tressler"),
        ("actor.state.location.jurisdiction.display_name", "UEE"),
        ("actor.state.location.armistice_zone", true),
    ];

    [Fact]
    public void Each_topic_is_said_when_it_changes_and_not_on_every_frame()
    {
        var lines = TelemetryCheck.Read(
        [
            At(0, Station),
            At(1, Station),
            At(2, [.. Station[..3], ("vehicle.state.quantum_travel.state", "ALIGNING"), ("vehicle.state.quantum_travel.destination.display_name", "Hurston")]),
            At(3, [.. Station[..3], ("vehicle.state.quantum_travel.state", "TRAVELING"), ("vehicle.state.quantum_travel.destination.display_name", "Hurston"),
                ("vehicle.state.quantum_travel.eta_seconds", 41f), ("vehicle.state.quantum_travel.remaining_distance_m", 12.5e9)]),
            At(4, [.. Station[..3], ("vehicle.state.quantum_travel.state", "TRAVELING"), ("vehicle.state.quantum_travel.destination.display_name", "Hurston"),
                ("vehicle.state.quantum_travel.eta_seconds", 40f)]),
        ]);

        Assert.Equal(
        [
            "Stanton > Port Tressler · UEE · armistice",
            "Stanton > Port Tressler · UEE",
        ], lines.Where(l => l.Topic == TelemetryCheck.Location).Select(l => l.Text));
        Assert.Equal(
        [
            "(not sent)",
            "ALIGNING to Hurston",
            "TRAVELING to Hurston  (ETA 41 s, 12.5 Gm left)",
        ], lines.Where(l => l.Topic == TelemetryCheck.Quantum).Select(l => l.Text));
        Assert.Equal(T0.AddSeconds(2), lines.First(l => l.Text.StartsWith("ALIGNING")).At);
    }

    [Fact]
    public void Events_the_contract_and_the_mode_are_read_whole()
    {
        var lines = TelemetryCheck.Read(
        [
            At(0, ("actor.state.operator_mode", "MINING"),
                ("actor.state.tracked_contract.revision", 3L),
                ("actor.state.tracked_contract.details.title", "Covalex recovery"),
                ("actor.state.tracked_contract.details.current_objective.text", "Recover the cargo"),
                ("actor.state.tracked_contract.details.objectives_completed", 1L),
                ("actor.state.tracked_contract.details.objectives_total", 3L)),
            At(5, ("events.events[0].type", "ACTOR_DOWNED")),
        ]);

        Assert.Equal("MINING", lines.Single(l => l.Topic == TelemetryCheck.Mode && l.Frame == 0).Text);
        Assert.Equal("Covalex recovery · 1/3 · \"Recover the cargo\" · rev 3", lines.Single(l => l.Topic == TelemetryCheck.Contract && l.Frame == 0).Text);
        Assert.Equal(T0.AddSeconds(5), lines.Single(l => l.Topic == TelemetryCheck.Event).At);
        Assert.Equal("ACTOR_DOWNED", lines.Single(l => l.Topic == TelemetryCheck.Event).Text);
    }

    [Fact]
    public void A_field_the_table_lacks_is_said_once()
    {
        // Field 99 on the root, a varint: what a later build adding a part would send.
        var extra = TelemetryEncoder.Encode([new("actor.state.player_name", "nekron")]).Concat(new byte[] { 0x98, 0x06, 0x01 }).ToArray();

        var lines = TelemetryCheck.Read([new(T0, extra), new(T0.AddSeconds(1), extra)]);

        Assert.Equal("field not in the table: #99", lines.Single(l => l.Topic == TelemetryCheck.Schema).Text);
    }
}
