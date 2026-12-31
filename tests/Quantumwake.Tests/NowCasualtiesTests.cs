using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Logging.Abstractions;
using Quantumwake.Core.Events;
using Quantumwake.Core.State;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// The live count of deaths and downs: the stream's events set against the
/// log's inference, one figure and never the sum. The times are those of the
/// two real deaths on 2026-12-29, whose corpse lines came 30 s behind.
/// </summary>
public sealed class NowCasualtiesTests : IDisposable
{
    private static readonly DateTimeOffset T0 = new(2026, 12, 29, 5, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Died = new(2026, 12, 29, 5, 13, 15, 497, TimeSpan.Zero);

    private readonly string _dir = Directory.CreateTempSubdirectory("qw-casualties-").FullName;
    private readonly SessionStore _sessions = new(":memory:");
    private readonly SetClock _clock = new() { Now = T0 };
    private readonly SessionBuilder _log = new("live");
    private TelemetryLogbook _book;
    private TelemetryService _telemetry;

    public NowCasualtiesTests()
    {
        _log.Add(new LocationInventoryEvent(T0, "nekron", "Stanton4_NewBabbage"));
        _book = new TelemetryLogbook(_dir);
        _telemetry = Service();
    }

    public void Dispose()
    {
        _telemetry.Dispose();
        _book.Dispose();
        _sessions.Dispose();
        try { Directory.Delete(_dir, true); } catch (IOException) { }
    }

    private TelemetryService Service() =>
        new(new TelemetryStore(_dir), NullLogger<TelemetryService>.Instance, gameRunning: () => false, clock: _clock, logbook: _book);

    private static TelemetryFrame F(params string[] events) =>
        TelemetryFrame.Decode(TelemetryEncoder.Encode(events
            .Select((e, i) => new KeyValuePair<string, object>($"events.events[{i}].type", e))
            .Prepend(new("actor.state.locomotion", "ON_FOOT"))));

    /// <summary>One frame as the connection hands it on: counted, then written down at the same moment.</summary>
    private void Frame(DateTimeOffset at, params string[] events)
    {
        _clock.Now = at;
        var frame = F(events);
        _book.Take(frame, _telemetry.Take(frame));
    }

    private void Corpse(DateTimeOffset at)
    {
        _log.Add(new CorpseItemEvent(at, "body_01_noMagicPocket", "Body_ItemPort"));
        _log.Add(new CorpseItemEvent(at, "MobiGlas", "mobiglas_attach"));
    }

    private void Quiet(DateTimeOffset at) => _log.Add(new LocationInventoryEvent(at, "nekron", "Stanton4_NewBabbage"));

    private (int Count, int FromGame, string Source) Deaths()
    {
        var d = _telemetry.Casualties(_log.Build()).Deaths;
        return (d.Count, d.FromGame, d.Source);
    }

    private List<string?> Verdicts() =>
        [.. _book.Read(T0.AddDays(-1)).Where(e => e.Topic == TelemetryLogbook.Casualty).Select(e => e.Value)];

    [Fact]
    public void An_event_shows_a_death_at_once_and_the_logs_line_for_it_adds_nothing()
    {
        Assert.Equal((0, 0, "log"), Deaths());

        Frame(Died, "ACTOR_LEAVE_SEAT", "ACTOR_DEAD", "ACTOR_DOWNED");
        Assert.Equal((1, 1, "game"), Deaths());
        Assert.Empty(Verdicts());

        Corpse(Died.AddSeconds(29.7));
        Assert.Equal((1, 1, "game"), Deaths());
        Assert.Equal("ACTOR_DEAD at 05:13:15.4 UTC: the log's death came 29.7 s later", Assert.Single(Verdicts()));

        // The snapshot is made every two seconds; the logbook is told once.
        Deaths();
        Assert.Single(Verdicts());
    }

    [Fact]
    public void The_log_alone_is_the_count_it_always_was()
    {
        Corpse(Died);
        Corpse(Died.AddMinutes(4));

        Assert.Equal((2, 0, "log"), Deaths());
        Assert.Empty(Verdicts());
    }

    [Fact]
    public void An_event_and_a_log_line_too_far_apart_are_two_deaths()
    {
        Frame(Died, "ACTOR_DEAD");
        Corpse(Died + NowCasualties.LogBehind + TimeSpan.FromSeconds(1));

        Assert.Equal((2, 1, "both"), Deaths());
        Assert.Equal("ACTOR_DEAD at 05:13:15.4 UTC: no death in the log within 90 s", Assert.Single(Verdicts()));
    }

    [Theory]
    [InlineData(-10, 1)]
    [InlineData(-10.1, 2)]
    [InlineData(90, 1)]
    [InlineData(90.1, 2)]
    public void The_window_has_edges(double lag, int count)
    {
        Assert.Equal(count, NowTally.Of(NowCasualties.Match([Died], [Died.AddSeconds(lag)]), 1).Count);
    }

    [Fact]
    public void Two_quick_deaths_are_two_whichever_side_saw_them()
    {
        // The second event falls inside the first one's window for the log.
        Assert.Equal(2, NowTally.Of(NowCasualties.Match([Died, Died.AddSeconds(60)], [Died.AddSeconds(30), Died.AddSeconds(90)]), 2).Count);
        // One line cannot answer both.
        Assert.Equal(2, NowTally.Of(NowCasualties.Match([Died, Died.AddSeconds(60)], [Died.AddSeconds(90)]), 1).Count);
    }

    [Fact]
    public void An_event_held_over_many_frames_is_one_death()
    {
        for (var i = 0; i < 20 * 60; i++) Frame(Died.AddMilliseconds(i * 50), "ACTOR_DEAD");
        Assert.Equal((1, 1, "game"), Deaths());

        // Back within the grace after a dropped frame or a new connection, and still the same one.
        Frame(Died.AddSeconds(66), "ACTOR_DEAD");
        Assert.Equal((1, 1, "game"), Deaths());

        Frame(Died.AddMinutes(4), "ACTOR_DEAD");
        Assert.Equal((2, 2, "game"), Deaths());
    }

    [Fact]
    public void A_stream_switched_on_mid_session_keeps_the_deaths_from_before_it()
    {
        Corpse(T0.AddMinutes(5));
        Frame(Died, "ACTOR_DEAD");
        Corpse(Died.AddSeconds(30));

        Assert.Equal((2, 1, "both"), Deaths());
        // Nobody was listening for the first, so nothing is said against the events.
        Assert.Single(Verdicts());
    }

    [Fact]
    public void A_death_while_the_stream_is_down_is_the_logs_and_the_one_before_it_stays()
    {
        Frame(Died, "ACTOR_DEAD");
        Corpse(Died.AddSeconds(30));
        // Nothing from the stream for ten minutes.
        Corpse(Died.AddMinutes(5));
        Assert.Equal((2, 1, "both"), Deaths());

        Frame(Died.AddMinutes(10));
        Frame(Died.AddMinutes(12), "ACTOR_DEAD");
        Assert.Equal((3, 2, "both"), Deaths());
        Assert.DoesNotContain(Verdicts(), v => v!.Contains("no ACTOR_DEAD"));
    }

    [Fact]
    public void A_restart_reads_the_events_back_and_counts_and_writes_nothing_twice()
    {
        Frame(Died, "ACTOR_DEAD");
        Corpse(Died.AddSeconds(30));
        Frame(Died.AddMinutes(20), "ACTOR_DEAD");
        Assert.Equal((2, 2, "game"), Deaths());
        var said = Verdicts();

        _telemetry.Dispose();
        _book.Dispose();
        _book = new TelemetryLogbook(_dir);
        _telemetry = Service();

        Assert.Equal((2, 2, "game"), Deaths());
        Assert.Equal(said, Verdicts());
        // The game still holding the event when the app comes back.
        Frame(Died.AddMinutes(20).AddSeconds(5), "ACTOR_DEAD");
        Assert.Equal((2, 2, "game"), Deaths());
    }

    [Fact]
    public void Last_nights_deaths_are_not_this_sessions()
    {
        Frame(T0.AddHours(-3), "ACTOR_DEAD");
        Assert.Equal((0, 0, "log"), Deaths());
    }

    [Fact]
    public void A_death_only_the_log_saw_while_the_stream_ran_is_written_down_and_still_counted()
    {
        // 2026-12-21 03:07:28 UTC: a corpse burst, the pilot seated at health 91, and no event.
        for (var i = 0; i < 300; i++) Frame(Died.AddSeconds(i));
        Corpse(Died.AddSeconds(120));

        Assert.Equal((1, 0, "log"), Deaths());
        Assert.Equal("The log's death at 05:15:15.4 UTC: no ACTOR_DEAD came", Assert.Single(Verdicts()));
    }

    [Fact]
    public void Downs_are_settled_the_same_way()
    {
        Frame(Died, "ACTOR_DEAD", "ACTOR_DOWNED");
        _log.Add(new NotificationEvent(Died.AddSeconds(.2), "Incapacitated: While incapacitated, ask others", "96", null));
        _log.Add(new NotificationEvent(Died.AddMinutes(3), "Incapacitated: While incapacitated, ask others", "102", null));

        var downs = _telemetry.Casualties(_log.Build()).Downs;
        Assert.Equal((2, 1, "both"), (downs.Count, downs.FromGame, downs.Source));
    }

    [Fact]
    public void The_total_is_never_below_the_logs_whatever_the_pairing_makes_of_it()
    {
        Assert.Equal(5, NowTally.Of(NowCasualties.Match([Died], [Died]), 5).Count);
    }

    [Fact]
    public void The_snapshot_carries_the_settled_figure_beside_the_logs_own()
    {
        var live = new LiveSessionService(new NoHub(), new LogLibrary(_sessions), NullLogger<LiveSessionService>.Instance, telemetry: _telemetry)
        {
            GameProcessRunning = () => false,
        };
        live.OnEvent(new LocationInventoryEvent(T0, "nekron", "Stanton4_NewBabbage"));
        Frame(Died, "ACTOR_DEAD");

        var now = live.Snapshot();
        Assert.Equal((0, 1, "game"), (now.Deaths, now.Casualties!.Deaths.Count, now.Casualties.Deaths.Source));

        // No telemetry at all: the log's figures under the same field.
        var plain = new LiveSessionService(new NoHub(), new LogLibrary(_sessions), NullLogger<LiveSessionService>.Instance) { GameProcessRunning = () => false };
        plain.OnEvent(new CorpseItemEvent(Died, "body_01_noMagicPocket", "Body_ItemPort"));
        Assert.Equal(new NowTally(1, 0, "log"), plain.Snapshot().Casualties!.Deaths);
    }

    [Fact]
    public void Dead_and_downed_in_one_frame_is_dead()
    {
        var downed = new TelemetryDowned();
        downed.See(F("ACTOR_LEAVE_SEAT", "ACTOR_DEAD", "ACTOR_DOWNED"), Died);
        Assert.Null(downed.Since(Died));
    }

    private sealed class SetClock : TimeProvider
    {
        public DateTimeOffset Now;
        public override DateTimeOffset GetUtcNow() => Now;
    }

    private sealed class NoHub : IHubContext<LiveHub>
    {
        public IHubClients Clients => throw new NotSupportedException("these tests never broadcast");
        public IGroupManager Groups => throw new NotSupportedException("these tests never broadcast");
    }
}
