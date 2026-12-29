using Quantumwake.Core.Telemetry;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// The server's memory of a quantum jump (1.4.65), for the MFD's QUANTUM
/// page. The sequences follow what the stream sent on 2026-12-29.
/// </summary>
public class TelemetryQuantumLegTests
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 29, 4, 15, 45, TimeSpan.Zero);

    private static TelemetryFrame Frame(Dictionary<string, object> values) => TelemetryFrame.Decode(TelemetryEncoder.Encode(values));

    /// <summary>The pilot's location, outermost first, as the stream lists it.</summary>
    private static Dictionary<string, object> At(params string[] names)
    {
        var values = new Dictionary<string, object> { ["actor.state.locomotion"] = "SEATED" };
        for (var i = 0; i < names.Length; i++) values[$"actor.state.location.hierarchy[{i}].display_name"] = names[i];
        return values;
    }

    private static Dictionary<string, object> Drive(string state, string? to = null, float? eta = null, double? left = null)
    {
        var values = new Dictionary<string, object> { ["vehicle.state.class_name"] = "RSI_Zeus_CL", ["vehicle.state.quantum_travel.state"] = state };
        if (to is not null) values["vehicle.state.quantum_travel.destination.display_name"] = to;
        if (eta is not null) values["vehicle.state.quantum_travel.eta_seconds"] = eta.Value;
        if (left is not null) values["vehicle.state.quantum_travel.remaining_distance_m"] = left.Value;
        return values;
    }

    private static Dictionary<string, object> Both(Dictionary<string, object> a, Dictionary<string, object> b) =>
        a.Concat(b).ToDictionary(p => p.Key, p => p.Value);

    [Fact]
    public void A_jump_starts_where_the_pilot_was_before_the_location_shrank_to_the_system()
    {
        var leg = new TelemetryQuantumLeg();
        leg.See(Frame(Both(At("Nyx System", "Nyx", "Stanton Gateway"), Drive("IDLE"))), T0);
        leg.See(Frame(Both(At("Nyx System", "Nyx", "Stanton Gateway"), Drive("TRAVELING", "People's Service Station Theta", 208f, 54.027e9))), T0.AddSeconds(60));
        // Five seconds in, the stream says only the system.
        leg.See(Frame(Both(At("Nyx System"), Drive("TRAVELING", "People's Service Station Theta", 203f, 53.9e9))), T0.AddSeconds(65));

        var now = leg.Now()!;
        Assert.Equal("Stanton Gateway", now.From);
        Assert.Equal("Nyx", now.System);
        Assert.Equal("People's Service Station Theta", now.To);
        Assert.Equal(54.027e9, now.StartMetres!.Value, 3);
        Assert.Equal(208, now.StartEta!.Value, 1);
        Assert.Null(now.EndedAt);
    }

    [Fact]
    public void Open_space_is_no_place()
    {
        var leg = new TelemetryQuantumLeg();
        leg.See(Frame(Both(At("Stanton System", "Stanton"), Drive("IDLE"))), T0);
        leg.See(Frame(Drive("TRAVELING", null, 334f, 95.023e9)), T0.AddSeconds(1));

        Assert.Null(leg.Now()!.From);
        Assert.Equal("Stanton", leg.Now()!.System);
    }

    /// <summary>The 04:06 jump to the Nyx Gateway came with no destination; the arrival named it.</summary>
    [Fact]
    public void A_jump_that_came_unnamed_is_named_by_where_it_arrived()
    {
        var leg = new TelemetryQuantumLeg();
        leg.See(Frame(Both(At("Stanton System"), Drive("TRAVELING", null, 334f, 95.023e9))), T0);
        leg.See(Frame(Drive("TRAVELING", null, 0.2f, 1e5)), T0.AddSeconds(334));
        leg.See(Frame(Drive("IDLE")), T0.AddSeconds(335));
        leg.See(Frame(Both(At("Stanton System", "Stanton", "Nyx Gateway"), Drive("COOLDOWN"))), T0.AddSeconds(337));

        var now = leg.Now()!;
        Assert.True(now.Arrived);
        Assert.Equal("Nyx Gateway", now.To);

        // Too late to be the arrival: the pilot has flown on.
        var late = new TelemetryQuantumLeg();
        late.See(Frame(Drive("TRAVELING", null, 10f, 1e9)), T0);
        late.See(Frame(Drive("TRAVELING", null, 0.1f, 1e4)), T0.AddSeconds(10));
        late.See(Frame(Drive("IDLE")), T0.AddSeconds(11));
        late.See(Frame(Both(At("Stanton System", "Stanton", "Hurston"), Drive("IDLE"))), T0.AddSeconds(11) + TelemetryQuantumLeg.NamedWithin + TimeSpan.FromSeconds(1));
        Assert.Null(late.Now()!.To);
    }

    /// <summary>04:16:45: TRAVELING with 208 s to go, IDLE seventy seconds later.</summary>
    [Fact]
    public void A_jump_given_up_far_out_stopped_short()
    {
        var leg = new TelemetryQuantumLeg();
        leg.See(Frame(Drive("TRAVELING", "People's Service Station Theta", 208f, 54e9)), T0);
        leg.See(Frame(Drive("TRAVELING", "People's Service Station Theta", 138f, 36e9)), T0.AddSeconds(70));
        leg.See(Frame(Drive("IDLE")), T0.AddSeconds(70.2));

        Assert.False(leg.Now()!.Arrived);
        Assert.Equal(T0.AddSeconds(70.2), leg.Now()!.EndedAt);
    }

    [Fact]
    public void Lining_up_and_letting_go_is_no_jump_and_keeps_the_last_one()
    {
        var leg = new TelemetryQuantumLeg();
        leg.See(Frame(Drive("TRAVELING", "Nyx I", 106f, 20.745e9)), T0);
        leg.See(Frame(Drive("TRAVELING", "Nyx I", 0.1f, 1e4)), T0.AddSeconds(106));
        leg.See(Frame(Drive("IDLE")), T0.AddSeconds(107));
        leg.See(Frame(Drive("ALIGNING", "Levski")), T0.AddSeconds(200));
        Assert.Equal("Levski", leg.Now()!.To);
        leg.See(Frame(Drive("IDLE")), T0.AddSeconds(203));

        Assert.Equal("Nyx I", leg.Now()!.To);
        Assert.True(leg.Now()!.Arrived);
    }

    [Fact]
    public void A_frame_without_the_drive_is_no_news_until_the_silence_lasts()
    {
        var leg = new TelemetryQuantumLeg();
        var walking = Frame(new() { ["actor.state.locomotion"] = "ON_FOOT" });
        leg.See(Frame(Drive("TRAVELING", "Hurston", 60f, 9e9)), T0);
        leg.See(walking, T0.AddSeconds(10));
        Assert.Null(leg.Now()!.EndedAt);

        leg.See(walking, T0 + TelemetryQuantumLeg.LostAfter + TimeSpan.FromSeconds(1));
        Assert.NotNull(leg.Now()!.EndedAt);
        Assert.False(leg.Now()!.Arrived);
    }

    [Fact]
    public void The_distance_at_the_start_is_the_largest_seen_however_late_it_comes()
    {
        var leg = new TelemetryQuantumLeg();
        leg.See(Frame(Drive("ALIGNING", "ArcCorp")), T0);
        leg.See(Frame(Drive("TRAVELING", "ArcCorp")), T0.AddSeconds(1));
        leg.See(Frame(Drive("TRAVELING", "ArcCorp", 90f, 30e9)), T0.AddSeconds(1.1));
        leg.See(Frame(Drive("TRAVELING", "ArcCorp", 80f, 27e9)), T0.AddSeconds(11));

        Assert.Equal(30e9, leg.Now()!.StartMetres!.Value, 3);
        Assert.Equal(T0.AddSeconds(1), leg.Now()!.TravelledAt);
    }
}
