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
        Assert.Equal([TelemetryWatch.OxygenLines[0]], Said(watch, OnFoot(0.2f), 1));
        Assert.Empty(Said(watch, OnFoot(0.1f), 2));
        Said(watch, OnFoot(0.9f), 3);
        // The next time is the next line, and every line leads with the warning.
        Assert.Equal([TelemetryWatch.OxygenLines[1]], Said(watch, OnFoot(0.2f), 4));
        Assert.All(TelemetryWatch.OxygenLines, line => Assert.StartsWith("Oxygen low.", line));
    }

    [Fact]
    public void A_stale_frame_says_nothing_and_forgets_nothing()
    {
        var watch = new TelemetryWatch();
        Said(watch, Ship(misl: "MAJOR_ON"), 0);

        Assert.Empty(Said(watch, null, 1));
        Assert.Empty(Said(watch, Ship(misl: "MAJOR_ON"), 2));
    }

    private static TelemetryFrame Flying(float radarAltitude, float verticalSpeed, bool landed = false, string name = "RSI_Constellation_Mk5_Centaurus_1")
    {
        var values = new Dictionary<string, object>
        {
            ["vehicle.state.name"] = name,
            ["vehicle.state.flight.instruments.radar_altitude"] = radarAltitude,
        };
        // proto3 leaves a zero out, as the stream does for a ship standing still.
        if (verticalSpeed != 0f) values["vehicle.state.flight.instruments.vertical_speed_indicator"] = verticalSpeed;
        if (landed) values["vehicle.state.flight.state.is_landed"] = true;
        return TelemetryFrame.Decode(TelemetryEncoder.Encode(values, ["vehicle.state.flight.instruments"]));
    }

    [Fact]
    public void A_dive_too_fast_to_stop_before_the_ground_is_one_pull_up()
    {
        var watch = new TelemetryWatch();

        // 100 m/s down: 0.75 g stops it in 680 m. At 700 m it still can.
        Assert.Empty(Said(watch, Flying(700, -100), 0));
        // Inside, but not yet for the hold.
        Assert.Empty(Said(watch, Flying(650, -100), 0.15));
        Assert.Empty(Said(watch, Flying(635, -100), 0.30));
        Assert.Equal(["Pull up"], Said(watch, Flying(620, -100), 0.45));
        Assert.Empty(Said(watch, Flying(500, -100), 1.5));

        // Pulled out for over five seconds, then another dive is another call.
        Assert.Empty(Said(watch, Flying(900, 20), 3));
        Assert.Empty(Said(watch, Flying(900, 20), 8.5));
        Assert.Empty(Said(watch, Flying(300, -80), 9));
        Assert.Equal(["Pull up"], Said(watch, Flying(280, -80), 9.3));
    }

    /// <summary>
    /// The 2026-12-19 recording's firmest approach and its last metres, as the
    /// stream sent them (UTC): quick, gear out, and landed. None of it may warn.
    /// </summary>
    [Theory]
    [InlineData(2122f, -81.0f)]   // 03:22:38
    [InlineData(495f, -67.4f)]    // 03:22:39, the radar altitude having jumped 1,600 m in a second
    [InlineData(400f, -53.8f)]
    [InlineData(342f, -40.4f)]
    [InlineData(304f, -33.3f)]
    [InlineData(87f, -24.8f)]     // 03:22:56
    [InlineData(38f, -22.5f)]
    [InlineData(16f, -19.4f)]     // 03:22:59, a second before is_landed
    public void A_real_approach_says_nothing(float radarAltitude, float verticalSpeed)
    {
        var watch = new TelemetryWatch();

        for (var i = 0; i < 6; i++)
            Assert.Empty(Said(watch, Flying(radarAltitude, verticalSpeed), i * 0.15));
        Assert.False(TelemetryWatch.TerrainCloses(radarAltitude, verticalSpeed, landed: false));
    }

    [Fact]
    public void One_wild_radar_reading_no_ground_or_a_landed_ship_says_nothing()
    {
        var watch = new TelemetryWatch();

        // 04:04:59.81 UTC, leaving quantum: 21.7 m for one 50 ms frame between FLT_MAX and 5.9e10.
        Assert.Empty(Said(watch, Flying(float.MaxValue, 156.9f), 0));
        Assert.Empty(Said(watch, Flying(21.702095f, -168.5823f), 0.15));
        Assert.Empty(Said(watch, Flying(5.9462136e10f, -168.8404f), 0.30));
        Assert.Empty(Said(watch, Flying(5.9462136e10f, -169.2f), 0.45));
        // The blip did not start the hold for a later dive either.
        Assert.Empty(Said(watch, Flying(600, -100), 0.60));

        // Past the ceiling the figure is not a height, however fast the ship falls toward the body.
        Assert.False(TelemetryWatch.TerrainCloses(TelemetryWatch.TerrainCeiling, -1000f, landed: false));
        // On the pad the game can report a sink it does not have.
        Assert.False(TelemetryWatch.TerrainCloses(14f, -60f, landed: true));
        // No reading is not zero metres.
        Assert.False(TelemetryWatch.TerrainCloses(null, -200f, landed: false));
        Assert.False(TelemetryWatch.TerrainCloses(500f, null, landed: false));
    }

    /// <summary>
    /// The watch looks every 150 ms at the newest frame, and a frame stays the
    /// newest for two seconds once the stream stalls - which it does on leaving
    /// quantum, while the planet streams in. Looked at three times, the blip is
    /// still one reading (1.4.52).
    /// </summary>
    [Fact]
    public void One_wild_reading_looked_at_again_and_again_is_still_one_reading()
    {
        var watch = new TelemetryWatch();
        var blip = Flying(21.702095f, -168.5823f);

        Assert.Empty(Said(watch, Flying(float.MaxValue, 156.9f), 0));
        for (var look = 1; look <= 12; look++)
            Assert.Empty(Said(watch, blip, look * 0.15));
        Assert.Empty(Said(watch, Flying(5.9462136e10f, -169.2f), 2.0));
    }

    [Fact]
    public void A_dive_before_the_stream_went_quiet_does_not_shorten_the_hold_after_it()
    {
        var watch = new TelemetryWatch();

        // One reading inside, then a loading screen: no frame for longer than a frame stays fresh.
        Assert.Empty(Said(watch, Flying(650, -100), 0));
        Assert.Empty(Said(watch, null, 3));
        // Back, and inside again: the hold starts here, not three seconds ago.
        Assert.Empty(Said(watch, Flying(640, -100), 20));
        Assert.Empty(Said(watch, Flying(628, -100), 20.15));
        Assert.Equal(["Pull up"], Said(watch, Flying(610, -100), 20.30));
    }

    [Fact]
    public void Sinking_as_fast_as_the_ground_falls_away_is_not_a_dive()
    {
        var watch = new TelemetryWatch();

        // Down a slope at 35 m/s with a steady 50 m underneath: by the vertical
        // speed alone that is 1.25 g to stop, but nothing is getting closer.
        for (var look = 0; look < 20; look++)
            Assert.Empty(Said(watch, Flying(50f + look % 2, -35f), look * 0.15));
        // Nor is a height that creeps down a metre a second under a ship sinking at 35.
        for (var look = 0; look < 20; look++)
            Assert.Empty(Said(watch, Flying(49f - look * 0.15f, -35f), 3 + look * 0.15));
    }

    [Fact]
    public void Every_telemetry_callout_has_a_row_and_a_recorded_clip()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        using var manifest = File.OpenRead(Path.Combine(dir!.FullName, "src", "Quantumwake.Ocr", "Voices", "af_bella", "manifest.json"));
        var pack = VoicePack.Load(manifest);
        foreach (var kind in TelemetryWatch.Kinds)
        {
            var row = Callouts.Find(kind);
            Assert.NotNull(row);
            Assert.True(pack!.Clips(row.Sample) is { Count: 1 }, $"no clip for \"{row.Sample}\"");
        }
        // Every line said in turn, not only the one the row plays.
        foreach (var line in new[] { TelemetryWatch.DecoyText, TelemetryWatch.NoiseText }.Concat(TelemetryWatch.HydrationLines).Concat(TelemetryWatch.NutritionLines).Concat(TelemetryWatch.OxygenLines).Concat(TelemetryWatch.ColdLines).Concat(TelemetryWatch.HotLines)
                     // 1.4.9: every line in the table, plain and playful.
                     .Concat(CalloutLines.All()))
            Assert.True(pack!.Clips(line) is { Count: 1 }, $"no clip for \"{line}\"");
    }

    private static TelemetryFrame Armed(long? decoys, long? noise, string name = "ANVL_Hornet_F7C_Mk2_1")
    {
        var values = new Dictionary<string, object> { ["vehicle.state.name"] = name };
        var i = 0;
        if (decoys is { } d) { values[$"weapons.countermeasures[{i}].type"] = "DECOY"; values[$"weapons.countermeasures[{i++}].amount"] = (uint)d; }
        if (noise is { } n) { values[$"weapons.countermeasures[{i}].type"] = "NOISE"; values[$"weapons.countermeasures[{i}].amount"] = (uint)n; }
        return TelemetryFrame.Decode(TelemetryEncoder.Encode(values));
    }

    [Fact]
    public void Decoys_and_noise_are_called_once_each_at_three_and_again_after_a_resupply()
    {
        var watch = new TelemetryWatch();
        // The Hull B's load at take-off on 2026-11-29: 48 decoys, 5 noise.
        Assert.Empty(Said(watch, Armed(48, 5), 0));
        Assert.Empty(Said(watch, Armed(4, 4), 1));
        Assert.Equal([TelemetryWatch.DecoyText], Said(watch, Armed(3, 4), 2));
        Assert.Empty(Said(watch, Armed(0, 4), 3));
        Assert.Equal([TelemetryWatch.NoiseText], Said(watch, Armed(0, 2), 4));
        Assert.Empty(Said(watch, Armed(0, 0), 5));

        // Restocked, then spent again: a second call each.
        Assert.Empty(Said(watch, Armed(48, 5), 60));
        Assert.Equal([TelemetryWatch.DecoyText, TelemetryWatch.NoiseText], Said(watch, Armed(2, 1), 61));
    }

    [Fact]
    public void A_ship_that_never_carried_more_than_three_is_not_told_it_is_low()
    {
        var watch = new TelemetryWatch();
        Assert.Empty(Said(watch, Armed(24, 2), 0));
        Assert.Empty(Said(watch, Armed(24, 1), 1));
        Assert.Empty(Said(watch, Armed(24, 0), 2));

        // Another ship starts its own count, so it is not low on what the last one carried.
        Assert.Empty(Said(watch, Armed(3, null, "AEGS_Gladius_2"), 3));
        Assert.Empty(Said(watch, Armed(null, null, "AEGS_Gladius_2"), 4));
        Assert.Empty(Said(watch, Armed(12, null, "AEGS_Gladius_2"), 5));
        Assert.Equal([TelemetryWatch.DecoyText], Said(watch, Armed(3, null, "AEGS_Gladius_2"), 6));
    }

    private static TelemetryFrame Body(float thirst, float hunger = 100f) => TelemetryFrame.Decode(TelemetryEncoder.Encode(new Dictionary<string, object>
    {
        ["actor.state.locomotion"] = "ON_FOOT",
        ["actor.vitals.oxygen.current"] = 1f, ["actor.vitals.oxygen.max"] = 1f,
        ["actor.vitals.thirst.current"] = thirst, ["actor.vitals.thirst.max"] = 100f,
        ["actor.vitals.hunger.current"] = hunger, ["actor.vitals.hunger.max"] = 100f,
    }));

    [Fact]
    public void Hydration_low_is_said_once_below_a_quarter_and_the_next_time_is_the_next_line()
    {
        var watch = new TelemetryWatch();

        // 2026-11-29: thirst sat at 100 for an hour, then fell 0.7 a minute.
        Assert.Empty(Said(watch, Body(100f), 0));
        Assert.Empty(Said(watch, Body(26f), 60));
        Assert.Equal([TelemetryWatch.HydrationLines[0]], Said(watch, Body(24.9f), 120));
        Assert.Empty(Said(watch, Body(26f), 180));   // a wobble is not a drink
        Assert.Empty(Said(watch, Body(10f), 240));
        Said(watch, Body(100f), 300);                // drank: back to 100, as the game does
        Assert.Equal([TelemetryWatch.HydrationLines[1]], Said(watch, Body(20f), 6000));
    }

    [Fact]
    public void Nutrition_low_has_its_own_lines_and_its_own_count()
    {
        var watch = new TelemetryWatch();

        Assert.Equal([TelemetryWatch.NutritionLines[0]], Said(watch, Body(100f, hunger: 20f), 0));
        Assert.Equal([TelemetryWatch.HydrationLines[0]], Said(watch, Body(20f, hunger: 20f), 1));
    }

    [Fact]
    public void A_frame_without_the_gauge_says_nothing_about_food()
    {
        Assert.Empty(Said(new TelemetryWatch(), OnFoot(0.9f), 0));
    }
}
