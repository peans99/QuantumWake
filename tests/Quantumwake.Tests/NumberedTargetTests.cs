using Quantumwake.Core.Events;
using Quantumwake.Core.Locations;
using Quantumwake.Core.State;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// Quantum targets given as bare numbers (1.4.73): the header said
/// "990872376970" for HUR-L2 on 2026-12-30. Times and ids are that evening's.
/// </summary>
public class NumberedTargetTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 31, 4, 1, 2, TimeSpan.Zero);

    private static SessionSummary Build(params GameEvent[] events)
    {
        var builder = new SessionBuilder("Game.log");
        foreach (var ev in events) builder.Add(ev);
        return builder.Build();
    }

    private static TelemetryQuantumLeg.Leg Leg(string? to, double? endedAfter = null, bool? arrived = null) =>
        new("Orbituary", "Pyro", to, T0, T0, EndedAt: endedAfter is { } s ? T0.AddSeconds(s) : null, Arrived: arrived);

    [Theory]
    [InlineData("990872376970", true)]
    [InlineData("RR_HUR_L2", false)]
    [InlineData("42", false)]
    [InlineData(null, false)]
    public void Only_a_bare_entity_number_is_one(string? id, bool numbered) =>
        Assert.Equal(numbered, LocationResolver.IsNumbered(id));

    [Fact]
    public void A_number_is_never_shown_as_a_name()
    {
        var place = LocationResolver.Resolve("990872376970");

        Assert.Equal("Unnamed destination", place.DisplayName);
        Assert.Equal("990872376970", place.RawId);
        Assert.False(place.IsResolved);
    }

    [Fact]
    public void The_place_reached_soon_after_names_the_jump()
    {
        var session = Build(
            new QuantumRouteEvent(T0, "MISC_Hull_B", null, "990872333546"),
            new LocationInventoryEvent(T0.AddMinutes(3), "nekron", "RR_P3_L1"));

        Assert.Equal("RR_P3_L1", session.Jumps.Single().ToId);
        Assert.DoesNotContain(session.Timeline, t => t.Text.Contains("unnamed"));
    }

    [Fact]
    public void A_place_seen_half_an_hour_later_does_not()
    {
        // 990872414066 was Orbituary; the next inventory was three jumps on.
        var session = Build(
            new QuantumRouteEvent(T0, "MISC_Hull_B", null, "990872414066"),
            new LocationInventoryEvent(T0.AddMinutes(31), "nekron", "RR_P5_L5"));

        Assert.Equal("Unnamed destination", session.Jumps.Single().ToName);
        Assert.Contains(session.Timeline, t => t.Text == "Quantum to an unnamed destination");
    }

    [Fact]
    public void The_drive_names_the_jump_and_a_number_is_dropped()
    {
        Assert.Equal((true, "HUR-L2", null), TelemetryQuantumLeg.Travel(true, "Unnamed destination", "990872376970", T0, true, Leg("HUR-L2")));
        Assert.Equal((true, null, null), TelemetryQuantumLeg.Travel(true, "Unnamed destination", "990872376970", T0, true, Leg(null)));
        // Without telemetry the log's word stands, when it is one.
        Assert.Equal((true, "Orison", "Stanton2_Orison"), TelemetryQuantumLeg.Travel(true, "Orison", "Stanton2_Orison", T0, false, null));
        Assert.Equal((true, null, null), TelemetryQuantumLeg.Travel(true, "Unnamed destination", "990872376970", T0, false, null));
    }

    [Fact]
    public void Arriving_ends_it_even_once_the_pilot_has_left_the_seat()
    {
        var there = Leg("HUR-L2", endedAfter: 60, arrived: true);

        Assert.False(TelemetryQuantumLeg.Travel(true, null, "990872376970", T0, driveSaid: false, there).Travelling);
        // A route picked after that arrival is a new one.
        Assert.True(TelemetryQuantumLeg.Travel(true, null, "990872376970", T0.AddMinutes(5), driveSaid: false, there).Travelling);
        // Picked but the drive is idle: not in quantum yet.
        Assert.False(TelemetryQuantumLeg.Travel(true, null, "990872376970", T0.AddMinutes(5), driveSaid: true, there).Travelling);
        // Up from the seat mid-jump: the drive is silent and the jump did not arrive.
        Assert.True(TelemetryQuantumLeg.Travel(true, null, "990872376970", T0, driveSaid: false, Leg("HUR-L2", 60, false)).Travelling);
    }
}
