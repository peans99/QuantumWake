using Quantumwake.Core.Telemetry;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// 1.2.141: the guns by name for POWER, being downed held from a one-frame
/// event, and Follow the action's own record.
/// </summary>
public class MfdMoreTests
{
    private static TelemetryFrame Frame(Dictionary<string, object> values) => TelemetryFrame.Decode(TelemetryEncoder.Encode(values));

    [Fact]
    public void Guns_are_named_by_their_class_once_per_class()
    {
        // The two lasers the Hull B carried on 2026-11-29, by entity.
        var frame = Frame(new()
        {
            ["weapons.weapons[0].name"] = "AMRS_LaserCannon_S3_961684292600",
            ["weapons.weapons[1].name"] = "AMRS_LaserCannon_S3_961684292601",
            ["weapons.weapons[2].name"] = "KLWE_LaserRepeater_S2_900000009",
        });
        var asked = new List<string>();
        var guns = new TelemetryGuns();
        string Name(string cls) { asked.Add(cls); return cls == "AMRS_LaserCannon_S3" ? "Omnisky IX Cannon" : cls; }

        var names = guns.Names(frame, Name);
        guns.Names(frame, Name);

        Assert.Equal("Omnisky IX Cannon", names["AMRS_LaserCannon_S3"]);
        // A class the install cannot name is left out: the page shows the class.
        Assert.False(names.ContainsKey("KLWE_LaserRepeater_S2"));
        Assert.Equal(["AMRS_LaserCannon_S3", "KLWE_LaserRepeater_S2"], asked);
        Assert.Empty(guns.Names(null, Name));
        // A class ending in a short number keeps it; only an entity id comes off.
        Assert.Equal("BEHR_BallisticGatling_S2_01", TelemetryGuns.ClassOf("BEHR_BallisticGatling_S2_01"));
        Assert.Equal("BEHR_BallisticGatling_S2_01", TelemetryGuns.ClassOf("BEHR_BallisticGatling_S2_01_967422019700"));
        Assert.Empty(guns.Names(frame, null));
    }

    [Fact]
    public void Downed_holds_from_the_event_until_a_seat_a_spawn_or_the_time_runs_out()
    {
        var t0 = new DateTimeOffset(2026, 12, 12, 20, 0, 0, TimeSpan.Zero);
        var downed = new TelemetryDowned();
        var quiet = Frame(new() { ["actor.state.locomotion"] = "ON_FOOT" });
        var down = Frame(new() { ["events.events[0].type"] = "ACTOR_DOWNED" });
        var seat = Frame(new() { ["events.events[0].type"] = "ACTOR_ENTER_SEAT" });

        downed.See(quiet, t0);
        Assert.Null(downed.Since(t0));
        downed.See(down, t0);
        // The event is one frame; the frames after it say nothing, and it stands.
        downed.See(quiet, t0.AddSeconds(30));
        Assert.Equal(t0, downed.Since(t0.AddSeconds(30)));
        // A revive nobody announced does not hold the page for ever.
        Assert.Null(downed.Since(t0 + TelemetryDowned.HoldFor));

        downed.See(down, t0);
        downed.See(seat, t0.AddSeconds(40));
        Assert.Null(downed.Since(t0.AddSeconds(41)));

        // Down and up again in one frame: the later event wins.
        downed.See(Frame(new() { ["events.events[0].type"] = "ACTOR_DOWNED", ["events.events[1].type"] = "ACTOR_RESPAWN" }), t0);
        Assert.Null(downed.Since(t0));
    }

    [Fact]
    public async Task The_mocks_event_reaches_the_next_frame_sent_and_not_the_control_pages_look()
    {
        await using var mock = new Quantumwake.LogSim.TelemetryMock(new Quantumwake.LogSim.TelemetryFlight());
        mock.Seek(Quantumwake.LogSim.TelemetryFlight.Spawn + 20);
        mock.Pause(true);
        mock.Event("ACTOR_DOWNED");
        static string? Event(byte[]? frame) => frame is null ? null : TelemetryFrame.Decode(frame).Text("events.events[0].type");

        var previous = mock.Now;
        // The control page's own look (POST /event answers with it) leaves the event waiting.
        Assert.Equal("ACTOR_DOWNED", Event(mock.FrameNow(ref previous, consume: false)));
        Assert.Equal("ACTOR_DOWNED", Event(mock.FrameNow(ref previous)));
        Assert.Null(Event(mock.FrameNow(ref previous)));
    }

    [Fact]
    public void The_follow_record_keeps_known_entries_and_counts_a_quick_no_against_its_switch()
    {
        var dir = Path.Combine(Path.GetTempPath(), "qw-follow-" + Guid.NewGuid().ToString("N"));
        try
        {
            var log = new MfdFollowLog(Path.Combine(dir, "mfd-follow.jsonl"));
            var t0 = new DateTimeOffset(2026, 12, 12, 20, 0, 0, TimeSpan.Zero);
            Assert.True(log.Add(new(t0, "right", "switch", "fight", "target")));
            Assert.True(log.Add(new(t0.AddSeconds(4), "right", "declined", "fight", "target")));
            Assert.True(log.Add(new(t0.AddMinutes(5), "right", "switch", "fight", "target")));
            Assert.True(log.Add(new(t0.AddMinutes(6), "right", "back", "fight", "task")));
            Assert.True(log.Add(new(t0.AddMinutes(7), "right", "cue", "landing", "fly")));
            // A switch pressed away from after a minute was wanted for that minute.
            Assert.True(log.Add(new(t0.AddMinutes(8), "right", "switch", "landing", "fly")));
            Assert.True(log.Add(new(t0.AddMinutes(9), "right", "declined", "landing", "fly")));
            // Unknown words are refused rather than kept to confuse a later count.
            Assert.False(log.Add(new(t0, "right", "teleport", "fight", "target")));
            Assert.False(log.Add(new(t0, "right", "switch", "boredom", "target")));
            Assert.False(log.Add(new(t0, "middle", "switch", "fight", "target")));
            // A Target opened by hand has no reason, and is still kept.
            Assert.True(log.Add(new(t0.AddDays(-2), "left", "back", null, "task")));

            // What was read rides with a switch to Target (1.4.34): one line of it, cut at the limit, and no field at all without one.
            Assert.True(log.Add(new(t0.AddDays(-20), "right", "switch", "fight", "target", "  name \"Vanduul Blade\" · hostile · 4.2 km  ")));
            Assert.True(log.Add(new(t0.AddDays(-20), "right", "switch", "fight", "target", new string('x', 400))));
            var lines = File.ReadAllLines(log.Path);
            Assert.DoesNotContain("\"read\"", lines[0]);
            Assert.Contains("\"read\":\"name \\u0022Vanduul Blade\\u0022 \\u00B7 hostile \\u00B7 4.2 km\"", lines[^2]);

            var all = log.Read();
            Assert.Equal(10, all.Count);
            Assert.Null(all[0].Read);
            Assert.Equal("name \"Vanduul Blade\" · hostile · 4.2 km", all[^2].Read);
            Assert.Equal(MfdFollowLog.MaxRead, all[^1].Read!.Length);
            var week = MfdFollowLog.Summarise(all, t0.AddHours(1), 7, TimeZoneInfo.Utc);
            Assert.Equal(3, week.Switches);
            Assert.Equal(1, week.QuickNo);
            Assert.Equal(2, week.Evenings);
            var fight = week.Reasons.Single(r => r.Reason == "fight");
            Assert.Equal((2, 1, 0, 1, 1), (fight.Switches, fight.Backs, fight.Cues, fight.Declined, fight.QuickNo));
            var landing = week.Reasons.Single(r => r.Reason == "landing");
            Assert.Equal((1, 0, 1, 1, 0), (landing.Switches, landing.Backs, landing.Cues, landing.Declined, landing.QuickNo));
            // Outside the window counts nothing.
            Assert.Equal(0, MfdFollowLog.Summarise(all, t0.AddDays(30), 7, TimeZoneInfo.Utc).Switches);
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }

    [Fact]
    public void The_follow_record_survives_a_torn_line()
    {
        var dir = Path.Combine(Path.GetTempPath(), "qw-follow-" + Guid.NewGuid().ToString("N"));
        try
        {
            var path = Path.Combine(dir, "mfd-follow.jsonl");
            var log = new MfdFollowLog(path);
            log.Add(new(DateTimeOffset.UtcNow, "left", "cue", "foot", "fly"));
            File.AppendAllText(path, "{\"at\":\"2026-12-");
            Assert.Single(log.Read());
        }
        finally
        {
            if (Directory.Exists(dir)) Directory.Delete(dir, true);
        }
    }
}
