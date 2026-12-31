namespace Quantumwake.WebTests;

/// <summary>
/// The line that says why there are no readings, and the button beside it:
/// one wording per state, wherever it is shown, and gone for good once the
/// pilot has put it away.
/// </summary>
public sealed class TelemetryGapTests
{
    private static string State(bool enabled, string link, bool? cfgOn = true, bool running = false, bool dismissed = false, bool available = true) => $$$"""
        {"available":{{{(available ? "true" : "false")}}},"enabled":{{{(enabled ? "true" : "false")}}},"link":"{{{link}}}","ageMs":null,"values":{},"lit":{},"figures":{},
         "lineDismissed":{{{(dismissed ? "true" : "false")}}},"game":{"running":{{{(running ? "true" : "false")}}}},
         "userCfg":{"found":{{{(cfgOn is null ? "false" : "true")}}},"on":{{{(cfgOn is true ? "true" : "false")}}},"serves":{{{(cfgOn is true ? "true" : "false")}}}}}
        """;

    private static Page Now(string state, string? search = null, string now = "gameState:'playing', inGame:true, ship:'Drake Cutter'")
    {
        var page = new Page(search: search);
        page.Serve("/api/telemetry", state);
        page.Do($"shownView = 'now'; nowState = {{ {now} }}; overlayApplied = {{ cards: ['console'] }}; telemetryState = {{ available: true }}; await readTelemetry();");
        return page;
    }

    private const string Buttons = "__dom.node('#console-note').querySelectorAll('button')";
    private static string Line(Page page) => page.NodeText("#console-note");

    [Fact]
    public void Off_says_what_is_missing_and_what_setting_it_up_changes()
    {
        var page = Now(State(enabled: false, link: "off", cfgOn: false));

        Assert.False(page.Truth("__dom.node('#console-note').hidden"));
        Assert.StartsWith("Game telemetry is off, so there is no speed, shields, fuel or warning lights here", Line(page));
        Assert.Contains("adds two lines to Star Citizen’s user.cfg, which the game reads when it next starts", Line(page));
        Assert.Equal("Set it up|Don’t show this", page.Text($"[...{Buttons}].map(b => b.textContent).join('|')"));

        // Nothing about the file where the file needs nothing.
        Assert.DoesNotContain("user.cfg", Line(Now(State(enabled: false, link: "off"))));
    }

    [Theory]
    [InlineData("not-listening", false, false, "Star Citizen is not set to send it", "Set it up")]
    [InlineData("connecting", false, false, "Star Citizen is not set to send it", "Set it up")]
    [InlineData("not-listening", true, false, "appear when Star Citizen runs", "")]
    [InlineData("not-listening", true, true, "running but not sending telemetry", "")]
    [InlineData("quiet", true, true, "once you are in the world", "")]
    [InlineData("stalled", true, true, "once you are in the world", "")]
    [InlineData("unauthenticated", true, true, "refused the telemetry passphrase", "Open Settings")]
    [InlineData("bad-frame", true, true, "could not be read", "Open Settings")]
    public void On_and_silent_says_which_silence_it_is(string link, bool cfgOn, bool running, string said, string button)
    {
        var page = Now(State(enabled: true, link: link, cfgOn: cfgOn, running: running));

        Assert.Contains(said, Line(page));
        Assert.DoesNotContain("is off,", Line(page));
        Assert.Equal((button + "|Don’t show this").TrimStart('|'), page.Text($"[...{Buttons}].map(b => b.textContent).join('|')"));
    }

    [Fact]
    public void A_game_without_the_stream_is_named_as_a_possibility_not_a_fact()
    {
        Assert.Contains("may have telemetry switched off", Line(Now(State(enabled: true, link: "not-listening", running: true))));
    }

    [Theory]
    [InlineData("gameState:'playing', seat:{ where:'on-foot', warnings:[], attention:[] }", "quiet")] // the snapshot knows before the next look
    [InlineData("gameState:'playing'", "streaming")]
    public void Readings_arriving_take_the_line_away(string now, string link)
    {
        Assert.True(Now(State(enabled: true, link: link), now: now).Truth("__dom.node('#console-note').hidden"));
    }

    [Fact]
    public void Nothing_is_said_before_the_app_has_answered()
    {
        Assert.True(new Page().Truth("telemetryGap(null) === null"));
    }

    [Fact]
    public void One_press_turns_it_on_and_adds_the_lines_and_the_line_moves_on()
    {
        var page = Now(State(enabled: false, link: "off", cfgOn: false));
        page.Serve("/api/telemetry", State(enabled: true, link: "connecting", cfgOn: false));
        page.Serve("/api/telemetry/user-cfg", State(enabled: true, link: "not-listening"));
        page.Do($"{Buttons}[0].click(); await new Promise(r => setTimeout(r, 0));");

        Assert.Equal("""{"enabled":true}""", page.BodyOf("/api/telemetry"));
        Assert.Contains("POST /api/telemetry/user-cfg", page.Fetched());
        Assert.Contains("Game telemetry is set up", Line(page));
    }

    [Fact]
    public void A_press_that_fails_says_where_else_to_do_it()
    {
        var page = Now(State(enabled: false, link: "off", cfgOn: false));
        page.Fail("/api/telemetry", 500, "{}");
        page.Do($"{Buttons}[0].click(); await new Promise(r => setTimeout(r, 0));");

        Assert.Contains("That did not work. Settings, Game telemetry", Line(page));
    }

    /// <summary>A pilot who said no is not asked again by the page, only told where he looks for it.</summary>
    [Fact]
    public void Put_away_it_stays_away_and_the_app_is_told()
    {
        var page = Now(State(enabled: false, link: "off", cfgOn: false));
        page.Serve("/api/telemetry", State(enabled: false, link: "off", cfgOn: false, dismissed: true));
        page.Do($"{Buttons}[1].click(); await new Promise(r => setTimeout(r, 0));");

        Assert.Equal("""{"lineDismissed":true}""", page.BodyOf("/api/telemetry"));
        Assert.True(page.Truth("__dom.node('#console-note').hidden"));
        // The next visit reads it back from the app.
        Assert.True(Now(State(enabled: false, link: "off", dismissed: true)).Truth("__dom.node('#console-note').hidden"));
        // The bare panel still says why in a few words, and All readings, opened, offers the button.
        Assert.Equal("Game telemetry is off: no speed, shields or fuel here.", page.Text("nowPanelModel(nowConsoleModel(nowState), nowHeadlineModel(nowState, nowConsoleModel(nowState))).note"));
        page.Do("__dom.node('#now-readings').open = true; renderNowReadings();");
        Assert.Contains("Game telemetry is off, so", page.NodeText("#now-readings-off"));
        Assert.Contains("Set it up", page.NodeText("#now-readings-off"));
    }

    [Fact]
    public void The_overlay_has_the_short_of_it_and_only_when_something_is_wrong()
    {
        var off = Now(State(enabled: false, link: "off", cfgOn: false), "?overlay=1");
        Assert.Equal("Game telemetry is off: no speed, shields or fuel here.×", Line(off));
        // All readings, right under it, does not say it a second time.
        off.Do("__dom.node('#now-readings').open = true; renderNowReadings();");
        Assert.True(off.Truth("__dom.node('#now-readings-off').hidden"));
        // Waiting for the game needs nothing from the pilot.
        Assert.True(Now(State(enabled: true, link: "not-listening"), "?overlay=1").Truth("__dom.node('#console-note').hidden"));
    }

    [Fact]
    public void The_performance_card_gives_the_same_reason_before_its_own()
    {
        var off = Now(State(enabled: false, link: "off"));
        Assert.Contains("Game telemetry is off, so", off.NodeText("#now-perf-gap"));
        Assert.True(off.Truth("__dom.node('#now-perf-off').hidden"));

        // Streaming without the game's debug figures: now it is that setting.
        var on = Now(State(enabled: true, link: "streaming"));
        Assert.True(on.Truth("__dom.node('#now-perf-gap').hidden"));
        Assert.Contains("Game Telemetry Debug Info", on.NodeText("#now-perf-off"));
    }

    [Fact]
    public void A_build_without_telemetry_says_so_with_nothing_to_press()
    {
        var page = Now(State(enabled: false, link: "off", available: false));

        Assert.Contains("does not read the game’s telemetry", Line(page));
        Assert.Equal(0, page.Count($"{Buttons}.length"));
    }

    // ---- what is offered, and in what order ----

    private static string Markup() => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "index.html"));

    [Fact]
    public void The_start_question_leads_with_telemetry_recommended_and_unticked()
    {
        var html = Markup();
        var ask = html[html.IndexOf("id=\"live-ask\"", StringComparison.Ordinal)..html.IndexOf("id=\"live-ask-yes\"", StringComparison.Ordinal)];

        int At(string id) => ask.IndexOf($"id=\"{id}\"", StringComparison.Ordinal);
        Assert.True(At("live-ask-telemetry") > 0 && At("live-ask-telemetry") < At("live-ask-read") && At("live-ask-read") < At("live-ask-voice"));
        Assert.Single(System.Text.RegularExpressions.Regex.Matches(ask, ">Recommended<"));
        Assert.True(ask.IndexOf(">Recommended<", StringComparison.Ordinal) < At("live-ask-cfg-row"));
        Assert.DoesNotContain("checked", ask);
        // Reading and running actions are two permissions, and only one is asked here.
        Assert.DoesNotContain("sends nothing to the game", ask);
        Assert.Contains("Game Telemetry Actions", ask);
    }

    [Fact]
    public void Settings_leads_with_telemetry_and_its_groups_count_from_one()
    {
        var html = Markup();
        var groups = System.Text.RegularExpressions.Regex.Matches(html, "settings-group-index\">(\\d\\d)</span>\\s*<span class=\"settings-group-copy\"><strong>([^<]+)");

        Assert.Equal(["01 Game telemetry", "02 Data sources", "03 Account care", "04 Voice &amp; callouts", "05 Log maintenance", "06 AI assistants"],
            groups.Select(g => $"{g.Groups[1].Value} {g.Groups[2].Value}"));
        // 5.0 sends the place and a quantum destination.
        Assert.DoesNotContain("It has no position", html);
    }
}
