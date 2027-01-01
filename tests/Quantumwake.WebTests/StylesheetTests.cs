namespace Quantumwake.WebTests;

/// <summary>
/// The stylesheet's shape, since nothing else checks it.
/// </summary>
/// <remarks>
/// <c>node --check</c> guards the script and every WebTest exercises it; the
/// stylesheet had no guard at all, and one selector list left with a stray
/// brace rendered the whole dashboard unstyled - every rule after it ignored,
/// the page still "working", and nothing red anywhere until a screenshot.
/// Braces and comments balancing is not proof the CSS is right, but it is the
/// failure that actually happened.
/// </remarks>
public class StylesheetTests
{
    private static string Css(string name = "app.css") => File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", name));

    [Theory]
    [InlineData("app.css")]
    [InlineData("console.css")]
    public void Braces_balance_and_never_go_negative(string name)
    {
        var css = Css(name);
        var depth = 0;
        var line = 1;

        foreach (var ch in css)
        {
            if (ch == '\n') line++;
            if (ch == '{') depth++;
            if (ch == '}') depth--;
            Assert.True(depth >= 0, $"a closing brace with nothing open at line {line}");
        }

        Assert.Equal(0, depth);
    }

    /// <summary>
    /// A rule that sets <c>display</c> outranks the <c>hidden</c> attribute,
    /// so each of these - which the script shows and hides by that attribute -
    /// needs its own <c>[hidden]</c> rule or it never goes away. The command
    /// palette covered the dashboard on every load that way; the rest were
    /// found by hooking the <c>hidden</c> setter in a real browser and asking
    /// which elements stayed displayed: an empty focus strip, the crack calculator beside its own "not ready" note, the
    /// goal form still open under a goal already set.
    /// </summary>
    [Theory]
    [InlineData("command-palette")]
    [InlineData("now-focus")]
    [InlineData("statline")]
    [InlineData("mining-salvage-brief")]
    [InlineData("crack")]
    [InlineData("controls-device")]
    [InlineData("part-tags")]
    [InlineData("map-info-services")]
    [InlineData("map-info-amenities")]
    [InlineData("goal-form")]
    [InlineData("qw-prompt")]
    [InlineData("prompt-summary")]
    public void An_element_the_script_hides_by_attribute_is_not_kept_on_screen_by_its_display_rule(string name)
    {
        var css = Css();

        Assert.Matches(new System.Text.RegularExpressions.Regex(
            $@"^\s*\.{name}\s*\{{[^}}]*display\s*:\s*(grid|flex)", System.Text.RegularExpressions.RegexOptions.Multiline), css);
        Assert.Matches($@"\.{name}\[hidden\][^{{]*\{{\s*display\s*:\s*none", css);
    }

    /// <summary>
    /// The page-heading diamond overrides the plain heading's tick, which is
    /// absolutely placed, filled and centred by a translate. Leaving any of
    /// that to inheritance drew the diamond solid, low and over the title's
    /// first letter on every page, so the override restates all three.
    /// </summary>
    [Fact]
    public void The_page_heading_diamond_is_hollow_centred_and_clear_of_the_title()
    {
        var rule = System.Text.RegularExpressions.Regex.Match(Css(), @"\.section-bar h2::before\s*\{(?<body>[^}]*)\}").Groups["body"].Value;

        Assert.Contains("position: absolute", rule);
        Assert.Contains("background: transparent", rule);
        Assert.Contains("translateY(-50%) rotate(45deg)", rule);
        Assert.Matches(@"\.section-bar h2\s*\{\s*padding-left:\s*1[6-9]px", Css());
    }

    [Theory]
    [InlineData("app.css")]
    [InlineData("console.css")]
    public void Comments_open_and_close_in_pairs(string name)
    {
        var css = Css(name);
        Assert.Equal(CountOf(css, "/*"), CountOf(css, "*/"));
    }

    /// <summary>A selector list that ends in a comma has lost the rule it was leading to.</summary>
    [Theory]
    [InlineData("app.css")]
    [InlineData("console.css")]
    public void No_selector_list_dangles(string name)
    {
        var lines = Css(name).Split('\n');
        for (var i = 0; i < lines.Length - 1; i++)
        {
            if (!lines[i].TrimEnd().EndsWith(',')) continue;
            var next = lines[i + 1].Trim();
            Assert.False(next.Length == 0 || next.StartsWith("/*") || next.EndsWith(':'), $"selector list dangles at line {i + 1}");
        }
    }

    /// <summary>
    /// console.css restyles the header and nothing else. 1.2.18 used it to
    /// restyle every page and was taken back in 1.2.19 because the old pages
    /// were preferred; page styles belong in app.css.
    /// </summary>
    [Fact]
    public void Console_stylesheet_only_touches_the_header()
    {
        var header = new[] { ".topbar", ".brand", ".status", ".search-box", ".tabs", "#tabs", ".group-menu" };
        var underIt = new[] { ".flight-telemetry", ".context-rail", ".deck-summary" };
        var css = System.Text.RegularExpressions.Regex.Replace(Css("console.css"), @"/\*.*?\*/", "", System.Text.RegularExpressions.RegexOptions.Singleline);

        foreach (System.Text.RegularExpressions.Match rule in System.Text.RegularExpressions.Regex.Matches(css, @"([^{}]+)\{[^{}]*\}"))
        {
            foreach (var selector in rule.Groups[1].Value.Split(','))
            {
                var s = selector.Trim();
                if (s == "body:not(.overlay)") continue;
                Assert.StartsWith("body:not(.overlay) ", s);
                Assert.True(header.Concat(underIt).Any(s.Contains), $"console.css styles something outside the header: {s}");
            }
        }
    }

    /// <summary>
    /// 1.2.19 kept 1.2.18's orange under the active menu by redefining --cyan
    /// inside .topbar; Nicolas wanted the pages' cyan there. Redefining it
    /// again would bring the orange back without touching a single rule.
    /// </summary>
    [Fact]
    public void Console_header_keeps_the_pages_cyan()
    {
        var css = System.Text.RegularExpressions.Regex.Replace(Css("console.css"), @"/\*.*?\*/", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        Assert.DoesNotMatch(@"--cyan(-hot)?\s*:", css);
    }

    /// <summary>
    /// The MFD's edge legends are lit by a box, a fill and a colour, never a
    /// halo (1.4.23): "the quantum, safe, VTOL and map button still have the
    /// glow we removed on others" (Nicolas, 2026-12-19). A box-shadow on a
    /// legend may only be the inset 1px edge, and no legend rule may blur.
    /// </summary>
    [Fact]
    public void Mfd_legends_are_lit_without_a_glow()
    {
        var css = System.Text.RegularExpressions.Regex.Replace(Css("mfd.css"), @"/\*.*?\*/", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        var rules = System.Text.RegularExpressions.Regex.Matches(css, @"([^{}]+)\{([^{}]*)\}");
        var legends = rules.Where(r => r.Groups[1].Value.Contains(".edge button") || r.Groups[1].Value.Contains(".menu-key")).ToList();
        Assert.NotEmpty(legends);
        foreach (var rule in legends)
        {
            var body = rule.Groups[2].Value;
            Assert.DoesNotContain("drop-shadow", body);
            Assert.DoesNotContain("text-shadow", body);
            foreach (System.Text.RegularExpressions.Match shadow in System.Text.RegularExpressions.Regex.Matches(body, @"box-shadow\s*:\s*([^;]+)"))
                foreach (var part in shadow.Groups[1].Value.Split(", "))
                    Assert.True(part.TrimStart().StartsWith("inset") || part.Trim() == "none" || part.Contains("var(--key-light)"),
                        $"{rule.Groups[1].Value.Trim()} glows: {part.Trim()}");
        }
        // Still lit: the on legend keeps its fill and its edge.
        Assert.Matches(@"\.edge button\.on b\s*\{[^}]*background:[^}]*box-shadow: inset 0 0 0 1px", css);
    }

    /// <summary>
    /// Nothing inside an MFD page blurs either (1.4.36). 1.3.72 and 1.4.23 took
    /// the frame's and the legends' glows away, and the pages kept theirs: a
    /// drop-shadow under every arc, shield face, lamp, hostile chip and route
    /// node, in mfd.css and in mfd-draw.css, which the cockpit display shares.
    /// A shadow may draw a line - inset, a 0-blur ring, or the 1px outline
    /// round a picture - but not a halo.
    /// </summary>
    [Theory]
    [InlineData("mfd.css")]
    [InlineData("mfd-draw.css")]
    [InlineData("display.css")]
    public void Mfd_pages_draw_without_a_blur(string name)
    {
        var css = System.Text.RegularExpressions.Regex.Replace(Css(name), @"/\*.*?\*/", "", System.Text.RegularExpressions.RegexOptions.Singleline);
        // The see-through cockpit display (1.4.35) edges its words in black so
        // they read over the game behind the window: a shadow, not a glow.
        // Said without html for the widgets, which in a panel are not under it (1.4.88).
        css = System.Text.RegularExpressions.Regex.Replace(css, @"(?:html)?\.clear[^{}]*\{[^{}]*\}", "");
        Assert.DoesNotContain("text-shadow", css);
        Assert.DoesNotMatch(@"filter\s*:[^;}]*blur\(", css);
        foreach (System.Text.RegularExpressions.Match shadow in System.Text.RegularExpressions.Regex.Matches(css, @"drop-shadow\(\s*\S+\s+\S+\s+([\d.]+)(px)?"))
            Assert.True(double.Parse(shadow.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture) <= 1, $"{name}: {shadow.Value}) blurs");
        foreach (System.Text.RegularExpressions.Match shadow in System.Text.RegularExpressions.Regex.Matches(css, @"box-shadow\s*:\s*([^;}]+)"))
            foreach (var part in System.Text.RegularExpressions.Regex.Split(shadow.Groups[1].Value, @",\s*(?![^()]*\))"))
            {
                var p = part.Trim();
                if (p == "none" || p.StartsWith("inset") || p.StartsWith("var(")) continue;
                var lengths = p.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                Assert.True(lengths.Length >= 3 && System.Text.RegularExpressions.Regex.IsMatch(lengths[2], @"^0(px)?$"), $"{name}: box-shadow {p} blurs");
            }
    }

    /// <summary>What the lamps' halos said is still said without them: lit is a fill, and flashing blinks.</summary>
    [Fact]
    public void Mfd_lamps_are_lit_by_their_fill_and_flash_by_blinking()
    {
        var css = Css("mfd.css");
        Assert.Matches(@"#instrument \.lamp\.minor \{[^}]*background: linear-gradient\(180deg, #ffc777", css);
        Assert.Matches(@"#instrument \.lamp\.major \{[^}]*background: linear-gradient\(180deg, #ff6f61", css);
        Assert.Matches(@"#instrument \.lamp\.flash \{[^}]*animation: qw-lamp-flash", css);
        Assert.Matches(@"\.instruments \.chip\.hostile \{[^}]*fill: #d93a2f", Css("mfd-draw.css"));
    }

    private static int CountOf(string text, string token)
    {
        var count = 0;
        for (var at = text.IndexOf(token, StringComparison.Ordinal); at >= 0; at = text.IndexOf(token, at + token.Length, StringComparison.Ordinal))
            count++;
        return count;
    }
}
