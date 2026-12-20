using Quantumwake.Core.Telemetry;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// Recording the game's telemetry stream to a file (1.3.81), so an evening
/// of 5.0 can be read before anything is built on what it sends.
/// </summary>
public sealed class TelemetryRecorderTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qw-rec-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset T0 = new(2026, 12, 19, 20, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static (byte[] Message, TelemetryFrame Frame) Frame(float speed, string gear = "RETRACTED", bool died = false)
    {
        var values = new List<KeyValuePair<string, object>>
        {
            new("vehicle.state.flight.instruments.speed", speed),
            new("vehicle.state.flight.state.gear", gear),
        };
        if (died) values.Add(new("events.events[0].type", "ACTOR_DEAD"));
        var message = TelemetryEncoder.Encode(values);
        return (message, TelemetryFrame.Decode(message));
    }

    [Fact]
    public void A_timed_recording_reads_back_with_its_times_and_a_raw_one_without()
    {
        var (message, _) = Frame(100);
        var timed = TelemetryRecording.Magic.Concat(TelemetryRecording.Record(T0, message)).Concat(TelemetryRecording.Record(T0.AddSeconds(1), message)).ToArray();
        var raw = BitConverter.GetBytes(message.Length).Concat(message).ToArray();

        var read = TelemetryRecording.Read(timed);
        Assert.Equal([T0, T0.AddSeconds(1)], read.Select(e => e.At!.Value));
        Assert.Equal(message, read[1].Message.ToArray());

        var old = Assert.Single(TelemetryRecording.Read(raw));
        Assert.Null(old.At);
        Assert.Equal(message, old.Message.ToArray());
    }

    [Fact]
    public void A_record_cut_short_ends_the_list_rather_than_throwing()
    {
        var (message, _) = Frame(100);
        var whole = TelemetryRecording.Magic.Concat(TelemetryRecording.Record(T0, message)).ToArray();
        var cut = whole.Concat(TelemetryRecording.Record(T0, message)[..20]).ToArray();

        Assert.Single(TelemetryRecording.Read(cut));
    }

    [Fact]
    public void Drifting_gauges_are_kept_once_a_second_and_a_change_or_an_event_at_once()
    {
        var thinning = new TelemetryThinning();
        var kept = new List<int>();
        for (var i = 0; i < 32; i++)
        {
            // 16 a second, speed drifting every frame; the gear moves at 10, a
            // death at 20, and its section going away at 21 is a change too.
            var (_, frame) = Frame(100 + i, gear: i >= 10 ? "DEPLOYING" : "RETRACTED", died: i == 20);
            if (thinning.Keep(frame, T0.AddMilliseconds(i * 62.5))) kept.Add(i);
        }

        Assert.Equal([0, 10, 20, 21], kept);
    }

    [Fact]
    public void Off_it_writes_nothing_on_it_writes_a_timed_file_and_off_closes_it()
    {
        var recorder = new TelemetryRecorder(_dir);
        var (message, frame) = Frame(100);
        recorder.Offer(message, frame, T0);
        Assert.Empty(recorder.State().Files);

        recorder.Switch(true);
        recorder.Offer(message, frame, T0);
        recorder.Offer(message, frame, T0.AddMilliseconds(60));
        var (moved, movedFrame) = Frame(101, gear: "DEPLOYING");
        recorder.Offer(moved, movedFrame, T0.AddMilliseconds(120));
        var during = recorder.State();
        Assert.Equal(2, during.Frames);
        Assert.NotNull(during.File);

        var off = recorder.Switch(false);
        Assert.Null(off.File);
        var file = Assert.Single(off.Files);
        var read = TelemetryRecording.Read(File.ReadAllBytes(Path.Combine(off.Folder, file.Name)));
        Assert.Equal([T0, T0.AddMilliseconds(120)], read.Select(e => e.At!.Value));
    }

    [Fact]
    public void A_recording_is_on_disk_within_a_second_while_it_is_still_open()
    {
        // 2026-12-19: the app closed without disposing the recorder and the
        // last 64 KiB buffer never reached the file. Read here as another
        // process would, without switching off, which is what flushes.
        var recorder = new TelemetryRecorder(_dir);
        recorder.Switch(true);
        for (var i = 0; i < 3; i++)
        {
            var (message, frame) = Frame(100 + i);
            recorder.Offer(message, frame, T0.AddSeconds(i * 1.5));
        }
        var (death, deathFrame) = Frame(103, died: true);
        recorder.Offer(death, deathFrame, T0.AddSeconds(3.2));
        var path = Path.Combine(recorder.Folder, recorder.State().File!);

        using var stream = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite);
        using var copy = new MemoryStream();
        stream.CopyTo(copy);
        var read = TelemetryRecording.Read(copy.ToArray());

        Assert.Equal([T0, T0.AddSeconds(1.5), T0.AddSeconds(3), T0.AddSeconds(3.2)], read.Select(e => e.At!.Value));
        recorder.Switch(false);
    }

    [Fact]
    public void The_switch_survives_a_restart()
    {
        new TelemetryRecorder(_dir).Switch(true);

        Assert.True(new TelemetryRecorder(_dir).State().On);
    }

    [Fact]
    public void Only_a_finished_recording_in_the_folder_can_be_deleted()
    {
        var recorder = new TelemetryRecorder(_dir);
        recorder.Switch(true);
        var (message, frame) = Frame(100);
        recorder.Offer(message, frame, T0);
        var current = recorder.State().File!;

        Assert.False(recorder.Delete(current));
        Assert.False(recorder.Delete("..\\telemetry-recording.json"));
        Assert.False(recorder.Delete("tablets.json"));

        recorder.Switch(false);
        Assert.True(recorder.Delete(current));
        Assert.Empty(recorder.State().Files);
    }

    /// <summary>
    /// The recorder shares its files for reading so the CLI can replay one,
    /// and Windows will not delete a file somebody holds open: the answer is
    /// "not now", not an exception out of the endpoint (1.4.52).
    /// </summary>
    [Fact]
    public void A_recording_somebody_is_reading_is_not_deleted_and_nothing_is_thrown()
    {
        var recorder = new TelemetryRecorder(_dir);
        recorder.Switch(true);
        var (message, frame) = Frame(100);
        recorder.Offer(message, frame, T0);
        var finished = recorder.State().File!;
        recorder.Switch(false);

        using (File.Open(Path.Combine(recorder.Folder, finished), FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            // Only Windows holds a file its reader has open; elsewhere it is
            // simply deleted, and the point is that neither way throws.
            var deleted = recorder.Delete(finished);
            if (!OperatingSystem.IsWindows()) return;
            Assert.False(deleted);
        }
        Assert.Single(recorder.State().Files);
        Assert.True(recorder.Delete(finished));
    }

    /// <summary>
    /// A fault while writing ends the recording and says so in the app's own
    /// words (1.4.52). The file's handle taken away under it stands in for a
    /// full disk: before, the close threw again from inside the catch, the
    /// recorder kept pointing at a dead stream, and its state answered 500.
    /// </summary>
    [Fact]
    public void A_write_that_fails_ends_the_recording_without_throwing_and_the_next_one_starts_clean()
    {
        var recorder = new TelemetryRecorder(_dir);
        recorder.Switch(true);
        var (message, frame) = Frame(100);
        recorder.Offer(message, frame, T0);

        var file = (FileStream)typeof(TelemetryRecorder).GetField("_file", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.GetValue(recorder)!;
        file.Dispose();
        var (next, changed) = Frame(250);
        recorder.Offer(next, changed, T0.AddSeconds(2));

        var state = recorder.State();
        Assert.False(state.On);
        Assert.Null(state.File);
        Assert.StartsWith("Stopped:", state.Stopped);
        Assert.DoesNotContain(_dir, state.Stopped);

        Assert.True(recorder.Switch(true).On);
        recorder.Offer(next, changed, T0.AddSeconds(5));
        Assert.Equal(1, recorder.State().Frames);
        recorder.Switch(false);
    }
}
