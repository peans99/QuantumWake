namespace Quantumwake.WebTests;

/// <summary>The Logbook card on the Telemetry page (1.4.2).</summary>
public sealed class TelemetryLogbookCardTests
{
    [Fact]
    public void Lines_say_the_value_plainly()
    {
        var page = new Page();

        Assert.Equal("started", page.Text("logbookLine({ at: '2026-12-19T20:00:00Z', topic: 'stream', value: 'on' }).value"));
        Assert.Equal("no longer sent", page.Text("logbookLine({ at: '2026-12-19T20:00:00Z', topic: 'ship', value: null }).value"));
        Assert.Equal("all clear", page.Text("logbookLine({ at: '2026-12-19T20:00:00Z', topic: 'lights', value: 'none' }).value"));
        Assert.Equal("Activity", page.Text("logbookLine({ at: '2026-12-19T20:00:00Z', topic: 'mode', value: 'MINING' }).topic"));
    }

    [Fact]
    public void An_empty_logbook_says_what_it_will_keep_and_a_full_one_draws_its_lines()
    {
        var page = new Page();

        Assert.Contains("Nothing kept yet", page.Text("telemetryLogbookState({ folder: 'C:\\\\qw\\\\telemetry-logbook', since: null })"));

        page.Do("""
            renderTelemetryLogbook({ count: 2, since: '2026-12-19', bytes: 2048, folder: 'C:\\qw',
              entries: [{ at: '2026-12-19T20:01:00Z', topic: 'event', value: 'ACTOR_DOWNED' }, { at: '2026-12-19T20:00:00Z', topic: 'stream', value: 'on' }] });
            """);
        Assert.Contains("2 entries", page.NodeText("#telemetry-logbook-state"));
        Assert.Contains("ACTOR_DOWNED", page.NodeText("#telemetry-logbook-list"));
        Assert.Contains("started", page.NodeText("#telemetry-logbook-list"));
    }
}

public sealed class TelemetryLogbookShownTests
{
    [Fact]
    public void Leaving_a_ship_is_one_line_not_three()
    {
        var page = new Page();

        Assert.Equal("ship|seat", page.Text("""
            logbookShown([
              { at: 't1', topic: 'ship', value: null }, { at: 't1', topic: 'lights', value: null },
              { at: 't1', topic: 'countermeasures', value: null }, { at: 't1', topic: 'seat', value: 'ON_FOOT' },
            ]).map((e) => e.topic).join('|')
            """));
    }
}
