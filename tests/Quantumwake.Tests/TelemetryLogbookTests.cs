using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// The telemetry logbook (1.4.2): what changed, kept so an evening can be
/// looked back on, a line per change rather than a frame per sixteenth.
/// </summary>
public sealed class TelemetryLogbookTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qw-book-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset T0 = new(2026, 12, 19, 20, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static TelemetryFrame F(params (string Path, object Value)[] values) =>
        TelemetryFrame.Decode(TelemetryEncoder.Encode(values.Select(v => new KeyValuePair<string, object>(v.Path, v.Value))));

    private static readonly (string, object)[] Seated =
    [
        ("vehicle.state.class_name", "DRAK_Cutlass_Black"),
        ("actor.state.locomotion", "SEATED"),
        ("actor.state.crew_role", "PILOT"),
        ("vehicle.state.annunciators.misl", "OFF"),
        ("weapons.countermeasures[0].type", "DECOY"),
        ("weapons.countermeasures[0].amount", 8L),
    ];

    [Fact]
    public void Only_changes_are_written_and_the_first_frame_says_where_things_stand()
    {
        using var book = new TelemetryLogbook(_dir);
        for (var i = 0; i < 48; i++) book.Take(F(Seated), T0.AddMilliseconds(i * 62.5));
        book.Take(F([.. Seated[..4], ("vehicle.state.annunciators.misl", "MAJOR_FLASHING"), Seated[4], ("weapons.countermeasures[0].amount", 6L)]), T0.AddSeconds(5));

        var lines = book.Read(T0.AddMinutes(-1));

        Assert.Equal(
        [
            ("stream", "on"), ("ship", "DRAK_Cutlass_Black"), ("seat", "SEATED · PILOT"), ("lights", "none"), ("countermeasures", "DECOY 8"),
            ("lights", "misl MAJOR_FLASHING"), ("countermeasures", "DECOY 6"),
        ], lines.Select(l => (l.Topic, l.Value)));
        Assert.Equal(T0.AddSeconds(5), lines[^1].At);
    }

    [Fact]
    public void Leaving_the_seat_is_said_and_events_are_kept()
    {
        using var book = new TelemetryLogbook(_dir);
        book.Take(F(Seated), T0);
        book.Take(F(("actor.state.locomotion", "ON_FOOT"), ("events.events[0].type", "ACTOR_LEAVE_SEAT")), T0.AddSeconds(1));

        var lines = book.Read(T0).Skip(5).Select(l => (l.Topic, l.Value)).ToList();

        Assert.Contains(("ship", (string?)null), lines);
        Assert.Contains(("seat", "ON_FOOT"), lines);
        Assert.Contains(("event", "ACTOR_LEAVE_SEAT"), lines);
    }

    [Fact]
    public void A_long_silence_closes_the_stream_at_the_last_frame_and_the_next_says_everything_again()
    {
        using var book = new TelemetryLogbook(_dir);
        book.Take(F(Seated), T0);
        book.Take(F(Seated), T0.AddSeconds(30));
        book.Take(F(Seated), T0.AddMinutes(45));

        var lines = book.Read(T0);

        Assert.Equal(new LogbookEntry(T0.AddSeconds(30), "stream", "off"), lines[5]);
        Assert.Equal(new LogbookEntry(T0.AddMinutes(45), "stream", "on"), lines[6]);
        Assert.Equal(("ship", "DRAK_Cutlass_Black"), (lines[7].Topic, lines[7].Value));
        Assert.Equal(11, lines.Count);
    }

    [Fact]
    public void Reading_skips_a_line_cut_short_and_keeps_to_the_period()
    {
        using (var book = new TelemetryLogbook(_dir))
        {
            book.Take(F(Seated), T0);
            book.Take(F(("actor.state.locomotion", "ON_FOOT")), T0.AddHours(1));
        }
        var file = Directory.GetFiles(Path.Combine(_dir, "telemetry-logbook")).Single();
        File.AppendAllText(file, "{\"at\":\"2026-12-19T21:30");

        var later = new TelemetryLogbook(_dir).Read(T0.AddMinutes(30));

        Assert.All(later, l => Assert.True(l.At >= T0.AddMinutes(30)));
        Assert.Contains(later, l => l.Topic == "seat" && l.Value == "ON_FOOT");
    }

    [Fact]
    public void The_place_reads_outermost_first_and_the_law_carries_armistice()
    {
        var topics = TelemetryTopics.Read(F(
            ("actor.state.location.hierarchy[0].display_name", "Stanton"),
            ("actor.state.location.hierarchy[1].display_name", "ArcCorp"),
            ("actor.state.location.hierarchy[2].display_name", "Area18"),
            ("actor.state.location.jurisdiction.display_name", "ArcCorp"),
            ("actor.state.location.armistice_zone", true)), null);

        Assert.Equal("Stanton > ArcCorp > Area18", topics[TelemetryTopics.Place]);
        Assert.Equal("ArcCorp · armistice", topics[TelemetryTopics.Law]);
        Assert.Null(topics[TelemetryTopics.Ship]);
    }
}
