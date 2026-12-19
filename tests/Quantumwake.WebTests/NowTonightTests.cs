namespace Quantumwake.WebTests;

/// <summary>
/// The right-hand side of the Now page (1.4.12): "Tonight so far" from the
/// telemetry logbook and the live feed, and "Money tonight" from the balance
/// the game streams. Only what was written down is listed, and a missing
/// record says why rather than showing an empty card.
/// </summary>
public sealed class NowTonightTests
{
    private const string State = """
        { sessionStarted: '2026-12-19T20:00:00Z', ship: 'ANVL Hornet F7C Mk2',
          shipFacts: { class: 'ANVL_Hornet_F7C_Mk2', name: 'Anvil F7C Hornet Mk II', maker: 'Anvil Aerospace', makerFrom: 'files', picture: true, kind: 'Spaceship' },
          recentEvents: [
            { at: '2026-12-19T20:31:00Z', kind: 'bought', text: 'Bought ammunition', detail: '9,619 aUEC · CenterMass' },
            { at: '2026-12-19T20:40:00Z', kind: 'sold', text: 'Sold 12 SCU of Agricium', detail: '41,200 aUEC · TDD' },
            { at: '2026-12-19T20:12:00Z', kind: 'ship', text: 'Retrieved the Hornet', detail: null },
            { at: '2026-12-19T20:50:00Z', kind: 'death', text: 'Killed by a Vanduul', detail: null },
            { at: '2026-12-19T19:10:00Z', kind: 'sold', text: 'Sold before the session', detail: '5 aUEC' },
            { at: '2026-12-19T20:41:00Z', kind: 'prices-read', text: 'Prices read', detail: null } ] }
        """;

    private const string Book = """
        { entries: [
            { at: '2026-12-19T20:50:01Z', topic: 'event', value: 'ACTOR_DEAD' },
            { at: '2026-12-19T20:44:00Z', topic: 'contract', value: 'Deliver 12 SCU of medical supplies' },
            { at: '2026-12-19T20:19:00Z', topic: 'quantum', value: 'TRAVELING to Hurston' },
            { at: '2026-12-19T20:19:30Z', topic: 'quantum', value: 'IDLE' },
            { at: '2026-12-19T20:11:00Z', topic: 'seat', value: 'SEATED · PILOT' },
            { at: '2026-12-19T20:11:00Z', topic: 'ship', value: 'ANVL_Hornet_F7C_Mk2' },
            { at: '2026-12-19T20:11:00Z', topic: 'event', value: 'ACTOR_ENTER_SEAT' },
            { at: '2026-12-19T20:11:00Z', topic: 'countermeasures', value: 'DECOY 48 · NOISE 5' },
            { at: '2026-12-19T20:04:00Z', topic: 'event', value: 'ACTOR_SPAWN' },
            { at: '2026-12-19T18:00:00Z', topic: 'place', value: 'Stanton > Somewhere earlier' } ] }
        """;

    private static Page With(string book)
    {
        var page = new Page();
        page.Do($"globalThis.__t = nowTonightModel({State}, {book}, Date.parse('2026-12-19T21:00:00Z'));");
        return page;
    }

    [Fact]
    public void The_evening_is_told_oldest_first_from_the_logbook_with_the_feeds_money_and_deaths()
    {
        var page = With(Book);

        Assert.Equal("telemetry", page.Text("__t.source"));
        Assert.Equal(
            "Woke up|Into the F7C Hornet Mk II, pilot seat|Quantum to Hurston|Bought ammunition|Sold 12 SCU of Agricium|Tracking Deliver 12 SCU of medical supplies|Killed by a Vanduul",
            page.Text("__t.lines.map((l) => l.text).join('|')"));
        Assert.Equal("-9619,41200", page.Text("__t.lines.filter((l) => l.amount != null).map((l) => l.amount).join()"));
    }

    [Fact]
    public void With_the_logbook_the_feed_does_not_repeat_the_ship_and_a_bare_died_gives_way_to_the_log()
    {
        var page = With(Book);

        Assert.DoesNotContain("Retrieved the Hornet", page.Text("__t.lines.map((l) => l.text).join('|')"));
        Assert.DoesNotContain("Died", page.Text("__t.lines.map((l) => l.text).join('|')"));
        Assert.DoesNotContain("Prices read", page.Text("__t.lines.map((l) => l.text).join('|')"));
    }

    [Fact]
    public void Only_this_session_is_tonight_and_the_rest_is_counted_not_dropped_silently()
    {
        var page = new Page();
        page.Do($"globalThis.__t = nowTonightModel({State}, {Book}, Date.parse('2026-12-19T21:00:00Z'), 3);");

        Assert.Equal("Sold 12 SCU of Agricium|Tracking Deliver 12 SCU of medical supplies|Killed by a Vanduul",
            page.Text("__t.lines.map((l) => l.text).join('|')"));
        Assert.Equal("4", page.Text("__t.more"));
        Assert.DoesNotContain("earlier", page.Text("__t.lines.map((l) => l.text).join('|')"));
    }

    [Fact]
    public void Without_the_logbook_the_game_log_tells_it_and_says_what_telemetry_would_add()
    {
        var page = With("null");

        Assert.Equal("log", page.Text("__t.source"));
        Assert.Equal("Retrieved the Hornet|Bought ammunition|Sold 12 SCU of Agricium|Killed by a Vanduul", page.Text("__t.lines.map((l) => l.text).join('|')"));
        Assert.Contains("telemetry", page.Text("__t.note"));
    }

    [Fact]
    public void An_empty_evening_says_so()
    {
        var page = new Page();
        page.Do("globalThis.__t = nowTonightModel({ sessionStarted: '2026-12-19T20:00:00Z', recentEvents: [] }, null, Date.parse('2026-12-19T21:00:00Z'));");

        Assert.Equal("0", page.Text("String(__t.lines.length)"));
        Assert.Contains("Nothing", page.Text("__t.note"));
    }

    [Fact]
    public void Money_tonight_is_the_balance_the_streamed_rate_and_the_ledgers_own_kinds()
    {
        var page = new Page();
        page.Do("""
            globalThis.__m = nowMoneyModel(
              { balance: 1250000, estimate: 1250000, movementsSince: 0, source: 'telemetry', live: true, shotAt: '2026-12-19T20:59:00Z' },
              { net: 120000, gained: 160000, spent: 40000, hours: 1.5, perHour: 80000,
                cameFrom: [{ kind: 'Trading', amount: 100000, moves: 3 }, { kind: 'Not in the log', amount: 60000, moves: 2 }],
                sessions: [{ from: '2026-12-19T19:30:00Z', to: '2026-12-19T20:58:00Z', hours: 1.47, net: 118000 }] },
              null, Date.parse('2026-12-19T21:00:00Z'));
            """);

        Assert.Equal("Balance, live from the game", page.Text("__m.balance.note"));
        Assert.StartsWith("+80", page.Text("__m.rate.value"));
        Assert.Contains("streamed", page.Text("__m.rate.words"));
        Assert.Equal("Trading:63|Not in the log: contracts, bounties, refunds:38", page.Text("__m.sources.map((s) => s.name + ':' + s.share).join('|')"));
        Assert.NotEqual("null", page.Text("String(__m.session)"));
    }

    [Fact]
    public void Money_with_no_balance_record_falls_back_to_the_trading_floor_and_says_what_is_missing()
    {
        var page = new Page();
        page.Do("""
            telemetryState = { available: true, enabled: false };
            globalThis.__m = nowMoneyModel(null, { net: 0, gained: 0, spent: 0, hours: null, perHour: null, cameFrom: [], sessions: [] },
              { basis: 'recent', window: { perHour: 30000 }, lifetime: { perHour: 20000 }, balance: { leads: false } });
            """);

        Assert.Equal("null", page.Text("String(__m.balance)"));
        Assert.Contains("floor", page.Text("__m.rate.words"));
        Assert.Equal("0", page.Text("String(__m.sources.length)"));
        Assert.NotEqual("", page.Text("__m.note || ''"));
    }

    [Fact]
    public void A_ship_and_a_seat_written_at_one_moment_are_one_line()
    {
        var page = new Page();
        page.Do("""
            globalThis.__t = nowTonightModel({ sessionStarted: '2026-12-19T20:00:00Z', recentEvents: [] }, { entries: [
              { at: '2026-12-19T20:30:00Z', topic: 'seat', value: 'ON_FOOT' },
              { at: '2026-12-19T20:30:00Z', topic: 'ship' },
              { at: '2026-12-19T20:20:00Z', topic: 'seat', value: 'SEATED · CO_PILOT' },
              { at: '2026-12-19T20:20:00Z', topic: 'ship', value: 'DRAK_Cutlass_Black' },
              { at: '2026-12-19T20:25:00Z', topic: 'seat', value: 'SEATED · TURRET' } ] }, Date.parse('2026-12-19T21:00:00Z'));
            """);

        Assert.Equal("Into the DRAK Cutlass Black, co pilot seat|In the turret seat|Left the ship, on foot",
            page.Text("__t.lines.map((l) => l.text).join('|')"));
    }

    [Fact]
    public void A_ship_flown_earlier_keeps_its_name_after_the_pilot_walks_away()
    {
        var page = new Page();
        page.Do("""
            globalThis.__book = { entries: [{ at: '2026-12-19T20:20:00Z', topic: 'ship', value: 'ANVL_Hornet_F7C_Mk2' }] };
            nowTonightModel({ sessionStarted: '2026-12-19T20:00:00Z', ship: 'ANVL_Hornet_F7C_Mk2', shipFacts: { class: 'ANVL_Hornet_F7C_Mk2', name: 'Anvil F7C Hornet Mk II', kind: 'Spaceship' }, recentEvents: [] }, __book, Date.parse('2026-12-19T21:00:00Z'));
            globalThis.__t = nowTonightModel({ sessionStarted: '2026-12-19T20:00:00Z', recentEvents: [] }, __book, Date.parse('2026-12-19T21:00:00Z'));
            """);

        Assert.DoesNotContain("ANVL", page.Text("__t.lines[0].text"));
        Assert.Contains("Hornet", page.Text("__t.lines[0].text"));
    }
}
