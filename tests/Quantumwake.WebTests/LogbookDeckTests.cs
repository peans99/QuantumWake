namespace Quantumwake.WebTests;

/// <summary>
/// The logbook should make its mixed timeline useful before the pilot reads
/// every line: the newest event, what kinds of activity occurred, and only
/// the net of values the log actually recorded.
/// </summary>
public class LogbookDeckTests
{
    [Fact]
    public void Logbook_brief_summarises_latest_activity_and_recorded_trade_balance()
    {
        var page = new Page();
        page.Serve("/api/logbook?days=0", """
            [
              { "at": "2026-09-27T15:00:00Z", "kind": "session", "what": "Session aboard Drake Corsair", "place": "Orison", "detail": "1h 20m", "amount": null },
              { "at": "2026-09-27T14:00:00Z", "kind": "sold", "what": "Agricium", "place": "Area18", "detail": "TDD", "amount": 250000 },
              { "at": "2026-09-27T13:00:00Z", "kind": "bought", "what": "RMC", "place": "Orison", "detail": "Admin", "amount": -100000 },
              { "at": "2026-09-27T12:00:00Z", "kind": "loot", "what": "Coda Pistol", "place": "Orison", "detail": "First seen", "amount": null }
            ]
            """);

        page.Do("await loadLogbook();");

        Assert.Equal("Session aboard Drake Corsair", page.NodeText("#logbook-latest-title"));
        Assert.Contains("Orison", page.NodeText("#logbook-latest-detail"));
        Assert.Equal("1 session · 2 trade records · 1 discovery", page.NodeText("#logbook-activity-title"));
        Assert.Equal("+150,000 aUEC", page.NodeText("#logbook-net-title"));
        Assert.Contains("2 recorded trade entries", page.NodeText("#logbook-net-detail"));
    }

    /// <summary>
    /// The server sends the newest 150 entries, so a full list is a cut and its
    /// counts are floors: on a real install 62 sessions where the range held 71.
    /// </summary>
    [Fact]
    public void A_full_logbook_says_its_counts_are_of_the_latest_entries()
    {
        var rows = string.Join(",", Enumerable.Range(0, 150).Select(i => i % 2 == 0
            ? $$"""{ "at": "2026-09-27T{{i % 24:D2}}:00:00Z", "kind": "session", "what": "Session on foot", "place": "", "detail": "1h 00m", "amount": null }"""
            : $$"""{ "at": "2026-09-27T{{i % 24:D2}}:00:00Z", "kind": "sold", "what": "Agricium", "place": "Area18", "detail": "TDD", "amount": 1000 }"""));
        var page = new Page();
        page.Serve("/api/logbook?days=0", $"[{rows}]");

        page.Do("await loadLogbook();");

        Assert.Equal("75 sessions · 75 trade records", page.NodeText("#logbook-activity-title"));
        Assert.Contains("latest 150 events only", page.NodeText("#logbook-activity-detail"));
        Assert.Contains("in the latest 150 events, not the whole range", page.NodeText("#logbook-net-detail"));
    }

    [Fact]
    public void Logbook_brief_explains_an_empty_record_range()
    {
        var page = new Page();
        page.Serve("/api/logbook?days=0", "[]");

        page.Do("await loadLogbook();");

        Assert.Equal("No activity recorded", page.NodeText("#logbook-latest-title"));
        Assert.Equal("Nothing in this range", page.NodeText("#logbook-activity-title"));
        Assert.Equal("No recorded trade value", page.NodeText("#logbook-net-title"));
    }
}
