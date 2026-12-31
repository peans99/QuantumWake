namespace Quantumwake.WebTests;

/// <summary>
/// Tonight so far told as legs (1.4.38), against the first real 5.0 evening:
/// 2026-12-19 21:19 to 00:34 local (UTC−5), 577 logbook lines and the
/// session's 53 timeline lines, the pilot's handle taken out. What it must
/// say is what those files say: a Constellation hopping between New Babbage,
/// Port Tressler and Area18, then a Hornet out to Crusader, a missile warning
/// by Comm Array ST2-28 at 05:31:31 UTC, and Seraphim Station.
/// </summary>
public sealed class TonightStoryTests
{
    private static string Fixture(string name) =>
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Fixtures", name));

    /// <summary>His evening, told with the times said in his own zone so the test reads like the card.</summary>
    private static Page Evening(bool live = false, string extra = "")
    {
        var page = new Page();
        page.Do($$"""
            var __book = {{Fixture("tonight-2026-12-19-logbook.json")}};
            var __feed = {{Fixture("tonight-2026-12-19-evening.json")}};
            {{extra}}
            var __clock = function (t) { return new Date(t - 5 * 3600000).toISOString().slice(11, 16); };
            globalThis.__s = tonightStory(__book, __feed, { since: Date.parse('2026-12-20T02:18:42Z'), now: Date.parse('2026-12-20T05:35:00Z'), live: {{(live ? "true" : "false")}}, clock: __clock,
              shipNames: { RSI_Constellation_Mk5_Centaurus: 'RSI Constellation Mk V Centaurus', ANVL_Hornet_F7CM_Mk2: 'Anvil F7C-M Super Hornet Mk II', MRAI_Pulse: 'Mirai Pulse' } });
            globalThis.__all = __s.legs.map(function (l) { return l.said.map(function (x) { return x.text; }).join(' '); }).join(' ');
            """);
        return page;
    }

    [Fact]
    public void The_evening_is_twelve_legs_from_New_Babbage_to_Seraphim_Station_oldest_first()
    {
        var page = Evening();

        Assert.Equal(
            "On foot at New Babbage|RSI Constellation Mk V Centaurus|On foot at Port Tressler|RSI Constellation Mk V Centaurus|On foot at New Babbage|RSI Constellation Mk V Centaurus|On foot at Port Tressler|RSI Constellation Mk V Centaurus|On foot at Area18|Main menu|On foot at Area18|Anvil F7C-M Super Hornet Mk II",
            page.Text("__s.legs.map(function (l) { return l.title; }).join('|')"));
        Assert.Equal("21:20", page.Text("__clock(__s.legs[0].from)"));
        Assert.Equal("Area18 → Seraphim Station", page.Text("__s.legs[__s.legs.length - 1].route"));
    }

    [Fact]
    public void A_quantum_trip_is_one_sentence_with_from_to_and_how_long()
    {
        var page = Evening();

        // 03:07:25.7 UTC aligning for Port Tressler, idle at 03:07:27.2 and
        // the station named at 03:08:19.0: the 53 s is said for what it is.
        Assert.Contains("Quantum from New Babbage to Port Tressler, 53 s from aligning to arriving.", page.Text("__all"));
        Assert.DoesNotContain("53 s in quantum", page.Text("__all"));
        // Two jumps close together are one trip: the planet, then the city on it.
        Assert.Contains("Quantum from Port Tressler to Area18 by way of ArcCorp, 5 min from aligning to arriving.", page.Text("__all"));
    }

    /// <summary>
    /// The hops the logbook names no destination for (1.4.50). Two of them
    /// were to party members: the game log picked targets 1004158582810 at
    /// 05:11:43 and 990899243347 at 05:29:55 UTC, both ids of party markers
    /// streamed in at 04:56:59, and the evening's feed now says them so. The
    /// one at 05:09:01 had no target picked since the jump before it, and
    /// nothing anywhere names where any of the three came out in Stanton
    /// System, so those stay as literal as the record.
    /// </summary>
    [Fact]
    public void A_hop_takes_the_game_logs_name_for_its_target_only_where_the_log_has_one()
    {
        var page = Evening();

        Assert.Contains("Quantum from Stanton System with no destination named, out after 3 min still in Stanton System.", page.Text("__all"));
        Assert.Contains("Quantum from Stanton System for a party member, as the game log names the target, out after 67 s still in Stanton System.", page.Text("__all"));
        Assert.Contains("Quantum from Crusader for a party member, as the game log names the target, out after 17 s at Comm Array ST2-28.", page.Text("__all"));
        Assert.Contains("Quantum from ArcCorp for Crusader, out after 6 s in Stanton System.", page.Text("__all"));
        Assert.Equal("10", page.Text("String(__all.split('Quantum from').length - 1)"));
    }

    [Fact]
    public void A_target_the_log_says_only_as_a_number_names_nothing()
    {
        // The feed as it was before the party markers were read.
        var page = Evening(extra: """
            __feed = __feed.map(function (f) { return f.text === 'Quantum to a party member' ? Object.assign({}, f, { text: 'Quantum to 1004158582810' }) : f; });
            """);

        Assert.DoesNotContain("1004158582810", page.Text("__all"));
        Assert.DoesNotContain("as the game log names the target", page.Text("__all"));
        Assert.Contains("Quantum from Crusader with no destination named, out after 17 s at Comm Array ST2-28.", page.Text("__all"));
    }

    /// <summary>
    /// The jump is made for the last target picked (1.4.52). With only the
    /// named picks listed, a station picked after a party member left the
    /// party member as the newest name, and the jump was told as his.
    /// </summary>
    [Theory]
    [InlineData("990528995780")]
    [InlineData("an unnamed destination")] // the server's words since 1.4.73
    public void A_target_picked_after_a_party_member_takes_the_jump_from_him(string said)
    {
        var page = Evening(extra: $$"""
            __feed = __feed.concat([{ at: '2026-12-20T05:11:42.56+00:00', kind: 'quantum', text: 'Quantum to {{said}}', detail: 'Stanton' }]);
            """);

        // Unnamed, it is no longer a trip of its own: it joins the unnamed hop three minutes before it.
        Assert.DoesNotContain("Quantum from Stanton System for a party member", page.Text("__all"));
        Assert.Equal("1", page.Text("String(__all.split('for a party member').length - 1)"));
        // The other hop, picked for a party member and not picked again, keeps his name.
        Assert.Contains("Quantum from Crusader for a party member, as the game log names the target, out after 17 s at Comm Array ST2-28.", page.Text("__all"));
    }

    /// <summary>
    /// Lines the endpoint left out are not lines the logbook never had
    /// (1.4.52): the card said "before that only the game log was kept" of an
    /// evening whose start the newest-1,000 rule had dropped.
    /// </summary>
    [Fact]
    public void An_evening_told_from_a_cut_logbook_says_so_and_a_whole_one_does_not()
    {
        var page = Evening();
        Assert.Equal("", page.Text("__s.note || ''"));

        page.Do("""
            var __late = __book.filter(function (e) { return Date.parse(e.at) >= Date.parse('2026-12-20T04:00:00Z'); });
            var __opts = { since: Date.parse('2026-12-20T02:18:42Z'), now: Date.parse('2026-12-20T05:35:00Z'), clock: __clock };
            globalThis.__cut = tonightStory(__late, __feed, Object.assign({ cut: true }, __opts)).note;
            globalThis.__short = tonightStory(__late, __feed, __opts).note;
            """);
        Assert.StartsWith("This starts at 23:0", page.Text("__cut"));
        Assert.Contains("holds more of the evening than is told here", page.Text("__cut"));
        // Telemetry switched on mid-evening is the other case, and still says its own line.
        Assert.Contains("before that only the game log was kept", page.Text("__short"));
    }

    [Fact]
    public void The_missile_and_the_countermeasures_are_one_sentence_joined_by_time_not_by_a_cause()
    {
        var page = Evening();

        Assert.Contains(
            "Missile warning at 00:31 by Comm Array ST2-28, Cellin, for 6 s; 2 decoys and 2 noise fired by the time it went out.",
            page.Text("__all"));
        // The prose (1.4.47) is held to the same rule: its sentences are
        // joined by "then" and "later", never by a reason.
        var prose = page.Text("tonightProse(__s, { clock: __clock }).paragraphs.map(function (p) { return p.parts.map(function (x) { return x.text; }).join(' '); }).join(' ')");
        Assert.Contains("2 decoys and 2 noise were fired by the time it went out.", prose);
        foreach (var cause in new[] { "because", "to shake", "dodged", "evaded", "beat", "defeated", "so the", "so that", "therefore",
                     "thanks to", "in order to", "which made", "led to", "caused", "forced", "in response", "to escape", "managed to" })
        {
            Assert.DoesNotContain(cause, page.Text("__all"));
            Assert.DoesNotContain(cause, prose, StringComparison.OrdinalIgnoreCase);
        }
    }

    [Fact]
    public void A_moment_out_of_the_seat_does_not_end_the_flight()
    {
        var page = Evening();

        // 05:02:02 to 05:02:23 out, 05:07:58 to 05:08:18 out and on EVA between.
        Assert.Contains("Out of the seat 2 times, 41 s in all, on EVA.", page.Text("__all"));
    }

    [Fact]
    public void Vehicles_sat_in_briefly_are_a_line_in_the_stop_and_a_name_the_game_did_not_send_says_whose_it_is()
    {
        var page = Evening();

        var area18 = page.Text("__s.legs[8].said.map(function (x) { return x.text; }).join(' ')");
        Assert.Contains("the Mirai Pulse (25 s)", area18);
        Assert.Contains("the RSI Ursa Medivac, as the game log names it (61 s)", area18);
        Assert.Contains("2 times, 63 s in all", area18);
    }

    [Fact]
    public void Money_is_said_per_shop_with_its_total_and_the_leg_carries_it()
    {
        var page = Evening();

        Assert.Equal("542686", page.Text("String(__s.legs[6].money.out)"));
        Assert.Contains("Bought 3 items at Pharmacy, 422,405 aUEC.", page.Text("__all"));
        Assert.Contains("Stor*All 1 SCU Self-Storage Container ×2 at Cargo Services, 4,200 aUEC.", page.Text("__all"));
    }

    [Fact]
    public void Another_server_is_said_and_the_ending_says_where_he_was_last()
    {
        var page = Evening();

        Assert.Contains("Joined another server, US East.", page.Text("__all"));
        Assert.Equal("Out of the game at 00:34, last at Seraphim Station.", page.Text("__s.ending"));
        Assert.Equal("false", page.Text("String(__s.legs[__s.legs.length - 1].now)"));
    }

    [Fact]
    public void While_the_game_streams_the_last_leg_is_now_and_there_is_no_ending()
    {
        var page = Evening(live: true);

        Assert.Equal("true", page.Text("String(__s.legs[__s.legs.length - 1].now)"));
        Assert.Equal("null", page.Text("String(__s.ending)"));
    }

    [Fact]
    public void A_stretch_the_logbook_did_not_see_is_said_as_a_gap()
    {
        var page = Evening(extra: """
            __book = __book.concat([
              { at: '2026-12-20T05:15:00Z', topic: 'stream', value: 'off' },
              { at: '2026-12-20T05:20:00Z', topic: 'stream', value: 'on' } ]);
            """);

        Assert.Contains("No telemetry from 00:15 to 00:20: nothing in the logbook for those 5 min.", page.Text("__all"));
    }

    [Fact]
    public void The_card_shows_the_first_leg_and_the_last_four_and_opens_the_middle_in_place()
    {
        var page = Evening();
        page.Do("""
            var __m = { legs: __s.legs.map(function (l) { return Object.assign({}, l, { time: __clock(l.from) }); }), fold: { from: 1, to: __s.legs.length - 4 } };
            nowTonightOpen = false;
            globalThis.__ol = document.createElement('ol');
            renderNowStory(__ol, __m);
            """);

        Assert.Equal("5", page.Text("String(__ol.byClass('now-leg').length)"));
        Assert.Equal("7 more legs, 22:04 to 22:59", page.Text("__ol.byClass('now-leg-open')[0].textContent"));

        // Opening it draws every leg; renderNowRight needs the page's state, so stand it in.
        page.Do("""
            renderNowRight = function () { renderNowStory(__ol, __m); };
            __ol.byClass('now-leg-open')[0].click();
            """);
        Assert.Equal("12", page.Text("String(__ol.byClass('now-leg').length)"));
    }

    [Fact]
    public void Without_the_logbook_the_card_keeps_the_game_logs_lines()
    {
        var page = new Page();

        Assert.Equal("null", page.Text("String(nowStoryModel({ sessionStarted: '2026-12-19T20:00:00Z', recentEvents: [] }, null, null))"));
    }
}
