using Quantumwake.Core.Events;
using Quantumwake.Core.Logging;
using Quantumwake.Core.Parsing;
using Quantumwake.Core.State;

namespace Quantumwake.Tests;

/// <summary>
/// A quantum jump to a party member (1.4.50). SC 5.0's route lines name the
/// target by entity id alone; on 2026-12-19 two of the nine targets were
/// party members' markers, and the feed and the evening said them as
/// "Quantum to 1004158582810". The marker's own line, minutes earlier, is
/// what says what that number is. Lines from that evening's Game.log, the
/// other player's entity id replaced.
/// </summary>
public class PartyMarkerJumpTests
{
    private const string Marker =
        "<2026-12-20T04:56:59.756Z> [Notice] <CPartyMarkerComponent RWES> Streamed in party marker id 1004158582810. " +
        "TrackedEntityId: 200000000001 [Team_GameServices][EntitySubscription]";

    private static string Route(string at, string origin, string destination) =>
        $"<{at}> [Notice] <Calculate Route> [ItemNavigation][CL][30276] | NOT AUTH | " +
        "ANVL_Hornet_F7CM_Mk2_1008003103712[1008003103712]|CSCItemNavigation::CalculateRoute|" +
        $"Projected Start Location is {origin} for route to destination {destination} [Team_CGP4][QuantumTravel]";

    private static SessionSummary Build(params string[] raw)
    {
        var parser = new LogEventParser();
        var builder = new SessionBuilder("Game.log");
        foreach (var text in raw)
        {
            Assert.True(LogEnvelope.TryParse(text, out var line));
            if (parser.Parse(line) is { } ev)
                builder.Add(ev);
        }
        Assert.Equal(0, parser.UnmatchedKnownTags);
        return builder.Build();
    }

    [Fact]
    public void The_marker_line_is_read_for_its_id()
    {
        Assert.True(LogEnvelope.TryParse(Marker, out var line));
        var ev = Assert.IsType<PartyMarkerEvent>(new LogEventParser().Parse(line));

        Assert.Equal("1004158582810", ev.MarkerId);
    }

    [Fact]
    public void A_jump_to_a_party_members_marker_says_so_and_another_number_is_unnamed()
    {
        var session = Build(
            Marker,
            Route("2026-12-20T05:11:42.060Z", "Stanton", "1004158582810"),
            Route("2026-12-20T05:28:20.652Z", "Stanton", "991513291448"));

        var jumps = session.Timeline.Where(t => t.Kind == "quantum").Select(t => t.Text).ToList();
        Assert.Equal(["Quantum to a party member", "Quantum to an unnamed destination"], jumps);
        // The jump keeps the id: a person's position is not a place to believe in.
        Assert.Equal("1004158582810", session.Jumps[0].ToId);
    }

    [Fact]
    public void A_marker_seen_only_after_the_jump_does_not_rename_it()
    {
        var session = Build(
            Route("2026-12-20T05:11:42.060Z", "Stanton", "1004158582810"),
            Marker.Replace("04:56:59.756", "05:20:00.000"));

        Assert.Equal("Quantum to an unnamed destination", session.Timeline.Single(t => t.Kind == "quantum").Text);
    }
}
