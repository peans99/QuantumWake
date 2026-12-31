using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>The ship and body you are in, from telemetry, for the Now page and the strip (1.2.95).</summary>
public class SeatNowTests
{
    private static TelemetryFrame Frame(Dictionary<string, object> values, params string[] sections) =>
        TelemetryFrame.Decode(TelemetryEncoder.Encode(values, sections));

    /// <summary>A Hull B in flight, shaped like the 2026-11-29 recording.</summary>
    private static Dictionary<string, object> HullB(Action<Dictionary<string, object>>? change = null)
    {
        var v = new Dictionary<string, object>
        {
            ["vehicle.state.name"] = "MISC_Hull_B_961684292478",
            ["vehicle.state.class_name"] = "MISC_Hull_B",
            ["vehicle.state.flight.state.gear"] = "RETRACTED",
            ["vehicle.state.flight.settings.ifcs_coupled.active"] = true,
            ["vehicle.state.flight.instruments.speed"] = 615.3f,
            ["vehicle.state.flight.instruments.hydrogen_fuel"] = 0.999f,
            ["vehicle.state.annunciators.prox"] = "MAJOR_ON",
            ["vehicle.state.annunciators.shld"] = "MINOR_ON",
            ["vehicle.state.annunciators.hit"] = "NOMINAL",
            ["weapons.weapons[0].name"] = "AMRS_LaserCannon_S3_1",
            ["weapons.weapons[0].ready_to_fire"] = true,
            ["weapons.weapons[1].name"] = "AMRS_LaserCannon_S3_2",
            ["weapons.countermeasures[0].type"] = "DECOY",
            ["weapons.countermeasures[0].amount"] = 48,
            ["weapons.countermeasures[1].type"] = "NOISE",
            ["weapons.countermeasures[1].amount"] = 5,
            ["actor.state.locomotion"] = "SEATED",
            ["actor.vitals.health.current"] = 100f,
            ["actor.vitals.health.max"] = 100f,
            ["actor.vitals.oxygen.current"] = 1f,
            ["actor.vitals.oxygen.max"] = 1f,
            ["actor.vitals.hunger.current"] = 72.6f,
            ["actor.vitals.hunger.max"] = 100f,
            ["actor.vitals.thirst.current"] = 65.1f,
            ["actor.vitals.thirst.max"] = 100f,
        };
        change?.Invoke(v);
        return v;
    }

    [Fact]
    public void A_ship_frame_gives_the_cockpit_figures()
    {
        var seat = SeatNow.From(Frame(HullB()))!;

        Assert.Equal("ship", seat.Where);
        Assert.Equal(615, seat.Speed);
        Assert.Equal(0.999, seat.Hydrogen);
        Assert.Equal("RETRACTED", seat.Gear);
        Assert.True(seat.Coupled);
        Assert.False(seat.Landed); // is_landed not sent inside flight: false
        Assert.Equal(2, seat.Guns);
        Assert.Equal(1, seat.GunsReady);
        Assert.Equal(48, seat.Decoys);
        Assert.Equal(5, seat.Noise);
        Assert.Equal(0.726, seat.Nutrition);
        Assert.Equal(0.651, seat.Hydration);
        // Worst first, and only lit ones.
        Assert.Equal(["PROX", "SHLD"], seat.Warnings.Select(l => l.Name));
        Assert.Equal("major", seat.Warnings[0].Level);
    }

    [Fact]
    public void Lights_that_flash_in_ordinary_flight_stay_off_the_strip()
    {
        // PROX went MAJOR 114 times around pads on 2026-11-29; THR stayed
        // MAJOR for half a minute of ordinary flight.
        var seat = SeatNow.From(Frame(HullB(v => v["vehicle.state.annunciators.thr"] = "MAJOR_ON")))!;

        Assert.Empty(seat.Attention);
    }

    [Fact]
    public void A_hit_is_raised_at_any_level_with_the_countermeasures_left()
    {
        var seat = SeatNow.From(Frame(HullB(v => v["vehicle.state.annunciators.hit"] = "MINOR_FLASHING")))!;

        Assert.Equal(["HIT", "Decoys 48 · Noise 5"], seat.Attention.Select(a => a.Text));
        Assert.Equal("danger", seat.Attention[0].Tone);
    }

    [Fact]
    public void A_major_light_other_than_the_busy_ones_is_raised()
    {
        var seat = SeatNow.From(Frame(HullB(v => v["vehicle.state.annunciators.cool"] = "MAJOR_FLASHING")))!;

        Assert.Equal(["COOL"], seat.Attention.Select(a => a.Text));
    }

    [Theory]
    [InlineData(0.42f, "Hydrogen 42%", "warn")]
    [InlineData(0.22f, "Hydrogen 22%", "warn")]
    [InlineData(0.19f, "Hydrogen 19%", "danger")]
    public void Hydrogen_under_half_is_raised_and_is_red_only_where_it_is_low(float hydrogen, string text, string tone)
    {
        var seat = SeatNow.From(Frame(HullB(v => v["vehicle.state.flight.instruments.hydrogen_fuel"] = hydrogen)))!;

        var item = Assert.Single(seat.Attention);
        Assert.Equal(text, item.Text);
        Assert.Equal(tone, item.Tone);
    }

    [Fact]
    public void Hydration_and_nutrition_are_raised_below_three_tenths()
    {
        var seat = SeatNow.From(Frame(HullB(v =>
        {
            v["actor.vitals.thirst.current"] = 22f;
            v["actor.vitals.hunger.current"] = 12f;
        })))!;

        Assert.Equal(["Hydration 22%", "Nutrition 12%"], seat.Attention.Select(a => a.Text));
        Assert.Equal(["warn", "danger"], seat.Attention.Select(a => a.Tone));
    }

    [Fact]
    public void On_foot_there_is_no_ship_and_no_made_up_zero()
    {
        var seat = SeatNow.From(Frame(new Dictionary<string, object>
        {
            ["actor.state.locomotion"] = "ON_FOOT",
            ["actor.vitals.heart_rate"] = 111.4f,
            ["actor.vitals.health.current"] = 100f,
            ["actor.vitals.health.max"] = 100f,
        }))!;

        Assert.Equal("on-foot", seat.Where);
        Assert.Equal(111, seat.HeartRate);
        Assert.Null(seat.Speed);
        Assert.Null(seat.Hydrogen);
        Assert.Null(seat.Guns);
        Assert.Null(seat.Decoys);
        // Never sent this frame, so unknown rather than empty.
        Assert.Null(seat.Hydration);
        Assert.Empty(seat.Attention);
    }

    [Fact]
    public void A_ship_with_no_hydrogen_value_is_not_called_empty()
    {
        var seat = SeatNow.From(Frame(HullB(v => v.Remove("vehicle.state.flight.instruments.hydrogen_fuel"))))!;

        Assert.Null(seat.Hydrogen);
        Assert.DoesNotContain(seat.Attention, a => a.Kind == "hydrogen");
    }

    [Fact]
    public void No_frame_is_no_seat()
    {
        Assert.Null(SeatNow.From(null));
        Assert.Null(SeatNow.From(Frame(new())));
    }
}
