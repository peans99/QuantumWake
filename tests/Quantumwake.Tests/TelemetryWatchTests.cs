using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>Callouts from the game's telemetry (1.2.74).</summary>
public class TelemetryWatchTests
{
    private static readonly DateTimeOffset T0 = new(2026, 11, 29, 21, 0, 0, TimeSpan.Zero);

    private static TelemetryFrame Ship(string misl = "NOMINAL", string hit = "NOMINAL", float? hydrogen = 0.9f, string name = "ANVL_Hornet_F7C_Mk2_1")
    {
        var values = new Dictionary<string, object>
        {
            ["vehicle.state.name"] = name,
            ["vehicle.state.annunciators.misl"] = misl,
            ["vehicle.state.annunciators.hit"] = hit,
            ["actor.vitals.oxygen.current"] = 1f,
            ["actor.vitals.oxygen.max"] = 1f,
        };
        if (hydrogen is { } h) values["vehicle.state.flight.instruments.hydrogen_fuel"] = h;
        return TelemetryFrame.Decode(TelemetryEncoder.Encode(values, ["vehicle.state.flight.instruments"]));
    }

    private static TelemetryFrame OnFoot(float oxygen) => TelemetryFrame.Decode(TelemetryEncoder.Encode(new Dictionary<string, object>
    {
        ["actor.state.locomotion"] = "EVA", ["actor.vitals.oxygen.current"] = oxygen, ["actor.vitals.oxygen.max"] = 1f,
    }));

    private static string[] Said(TelemetryWatch watch, TelemetryFrame? frame, double seconds) =>
        [.. watch.See(frame, T0.AddSeconds(seconds)).Select(c => c.Text)];

    [Theory]
    [InlineData("MAJOR_FLASHING")]
    [InlineData("MAJOR_ON")]
    [InlineData("MINOR_FLASHING")]
    [InlineData("MINOR_ON")]
    public void A_missile_light_at_any_level_is_one_callout(string level)
    {
        var watch = new TelemetryWatch();

        Assert.Empty(Said(watch, Ship(), 0));
        Assert.Equal(["Missile inbound"], Said(watch, Ship(misl: level), 1));
        Assert.Empty(Said(watch, Ship(misl: level), 2));
        Assert.Empty(Said(watch, Ship(misl: level), 8));
    }

    [Fact]
    public void A_light_is_said_again_only_after_staying_dark()
    {
        var watch = new TelemetryWatch();
        Said(watch, Ship(misl: "MAJOR_FLASHING"), 0);

        Assert.Empty(Said(watch, Ship(), 1));
        Assert.Empty(Said(watch, Ship(misl: "MAJOR_FLASHING"), 2)); // dark for 1 s: same missile
        Assert.Empty(Said(watch, Ship(), 3));
        Assert.Empty(Said(watch, Ship(), 8.5));                     // dark 5.5 s: re-armed
        Assert.Equal(["Missile inbound"], Said(watch, Ship(misl: "MAJOR_ON"), 9));
    }

    [Fact]
    public void Hits_wait_longer_to_repeat_than_missiles()
    {
        var watch = new TelemetryWatch();
        Assert.Equal(["Taking hits"], Said(watch, Ship(hit: "MAJOR_ON"), 0));
        Said(watch, Ship(), 1);

        Assert.Empty(Said(watch, Ship(hit: "MAJOR_ON"), 10));
        Said(watch, Ship(), 11);
        Said(watch, Ship(), 27);
        Assert.Equal(["Taking hits"], Said(watch, Ship(hit: "MAJOR_ON"), 28));
    }

    [Fact]
    public void Hydrogen_is_said_once_below_a_fifth_and_rearms_above_three_tenths()
    {
        var watch = new TelemetryWatch();

        Assert.Empty(Said(watch, Ship(hydrogen: 0.21f), 0));
        Assert.Equal(["Hydrogen low"], Said(watch, Ship(hydrogen: 0.19f), 1));
        Assert.Empty(Said(watch, Ship(hydrogen: 0.22f), 2));  // a wobble back over the line
        Assert.Empty(Said(watch, Ship(hydrogen: 0.18f), 3));
        Assert.Empty(Said(watch, Ship(hydrogen: 0.8f), 60));  // refuelled
        Assert.Equal(["Hydrogen low"], Said(watch, Ship(hydrogen: 0.15f), 90));
    }

    [Fact]
    public void A_ship_with_no_hydrogen_value_is_not_called_low()
    {
        // A ground vehicle, or anything the game sends no tank for.
        Assert.Empty(Said(new TelemetryWatch(), Ship(hydrogen: null), 0));
    }

    [Fact]
    public void A_different_ship_gets_its_own_hydrogen_call()
    {
        var watch = new TelemetryWatch();
        Said(watch, Ship(hydrogen: 0.1f), 0);

        Assert.Equal(["Hydrogen low"], Said(watch, Ship(hydrogen: 0.1f, name: "DRAK_Cutlass_Black_2"), 30));
    }

    [Fact]
    public void Oxygen_low_is_said_in_EVA_and_rearms_at_half()
    {
        var watch = new TelemetryWatch();

        Assert.Empty(Said(watch, OnFoot(0.4f), 0));
        Assert.Equal(["Oxygen low"], Said(watch, OnFoot(0.2f), 1));
        Assert.Empty(Said(watch, OnFoot(0.1f), 2));
        Said(watch, OnFoot(0.9f), 3);
        Assert.Equal(["Oxygen low"], Said(watch, OnFoot(0.2f), 4));
    }

    [Fact]
    public void A_stale_frame_says_nothing_and_forgets_nothing()
    {
        var watch = new TelemetryWatch();
        Said(watch, Ship(misl: "MAJOR_ON"), 0);

        Assert.Empty(Said(watch, null, 1));
        Assert.Empty(Said(watch, Ship(misl: "MAJOR_ON"), 2));
    }

    [Fact]
    public void Every_telemetry_callout_has_a_row_and_a_recorded_clip()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        using var manifest = File.OpenRead(Path.Combine(dir!.FullName, "src", "Quantumwake.Ocr", "Voices", "af_bella", "manifest.json"));
        var pack = VoicePack.Load(manifest);
        foreach (var kind in new[] { TelemetryWatch.MissileKind, TelemetryWatch.HitKind, TelemetryWatch.FuelKind, TelemetryWatch.OxygenKind, TelemetryWatch.SuitKind })
        {
            var row = Callouts.Find(kind);
            Assert.NotNull(row);
            Assert.True(pack!.Clips(row.Sample) is { Count: 1 }, $"no clip for \"{row.Sample}\"");
        }
    }
}
