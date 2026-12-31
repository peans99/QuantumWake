using System.Reflection;
using Quantumwake.Data;

namespace Quantumwake.WebTests;

/// <summary>
/// One place, one game state, one freshness and one set of levels (1.4.74).
/// The server decides the first two and every surface shows them; the last
/// two are the C# figures, copied into mfd-core.js and held to them here.
/// </summary>
public sealed class OneAnswerTests
{
    private static Page Now(string state)
    {
        var page = new Page();
        page.Serve("/api/briefing", "{}");
        page.Serve("/api/trips", "[]");
        page.Do(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "display-core.js")));
        page.Do($"renderNow({{ connected:true, recentEvents:[], {state} }});");
        return page;
    }

    /// <summary>The log's place is another one, as it was when the status card and the header disagreed.</summary>
    private const string Told = "inGame:true, gameState:'playing', location:'Lorville', locationBody:'Hurston', locationSystem:'Stanton', confidence:'Medium', "
        + "where:{ source:'game', place:'Port Tressler', system:'Stanton System', chain:['Stanton System','Stanton','microTech','Port Tressler'], within:['microTech','Stanton'] }";

    private const string Logged = "inGame:true, gameState:'playing', location:'Lorville', "
        + "where:{ source:'log', place:'Lorville', system:'Stanton', chain:['Stanton','Hurston','Lorville'], within:['Hurston','Stanton'], confidence:'Medium' }";

    [Theory]
    [InlineData(Told, "Port Tressler", "microTech · Stanton", "from the game")]
    [InlineData(Logged, "Lorville", "Hurston · Stanton", "medium confidence")]
    public void Every_surface_names_the_one_place(string state, string place, string within, string how)
    {
        var page = Now(state);

        Assert.Equal(place, page.NodeText("#now-location"));
        Assert.Equal(within, page.NodeText("#now-location-sub"));
        Assert.Equal(how, page.NodeText("#now-confidence"));
        Assert.Equal(place, page.NodeText("#telemetry-location"));
        Assert.Equal(place, page.Text("nowConsoleModel(nowState).where.at(-1)"));
        Assert.Equal(how, page.Text("nowConsoleModel(nowState).confidence"));
        Assert.Equal(place, page.Text("overlayStripLines(nowState, null, null, null, null).where"));
        Assert.Equal(place, page.Text("nowFocus(nowState, null).detail"));
        Assert.Equal(place, page.Text("QwDisplay.headline(nowState).where.at(-1)"));
        Assert.Equal(place, page.Text("QwMfd.rows(0, nowState, {}).find(r => r[0] === 'LOCATION')?.[1]"));
    }

    [Fact]
    public void In_the_main_menu_no_surface_keeps_the_last_place()
    {
        var page = Now("inGame:true, gameState:'menu', location:'Lorville', confidence:'High', game:{ state:'FRONT_END', menuOpen:false }");

        Assert.Equal("Main menu", page.NodeText("#now-location"));
        Assert.Equal("", page.NodeText("#now-confidence"));
        Assert.Equal("Main menu", page.NodeText("#telemetry-system"));
        Assert.Equal("Main menu", page.Text("QwDisplay.headline(nowState).text"));
        Assert.Equal("Main menu", page.Text("nowHeadlineModel(nowState, nowConsoleModel(nowState)).headline"));
    }

    /// <summary>A level renamed or retuned on one side and not the other fails here.</summary>
    [Fact]
    public void The_pages_levels_are_the_servers()
    {
        var page = new Page();
        var levels = typeof(ReadingLevels).GetFields(BindingFlags.Public | BindingFlags.Static)
            .ToDictionary(f => char.ToLowerInvariant(f.Name[0]) + f.Name[1..], f => Convert.ToDouble(f.GetRawConstantValue()));
        var names = page.Text("Object.keys(QwMfd.LEVELS).join(',')").Split(',');

        Assert.Contains("hydrogenLow", names);
        foreach (var name in names)
        {
            Assert.True(levels.TryGetValue(name, out var level), $"{name} is not in ReadingLevels.cs");
            Assert.True(page.Truth($"QwMfd.LEVELS.{name} === {level.ToString(System.Globalization.CultureInfo.InvariantCulture)}"), name);
        }
    }

    [Fact]
    public void The_pages_freshness_is_the_servers()
    {
        var page = new Page();

        Assert.Equal((int)Freshness.Frame.TotalMilliseconds, page.Count("QwMfd.FRESH_MS"));
        Assert.Equal((int)Freshness.Screen.TotalMilliseconds, page.Count("QwMfd.PIPS_STALE"));
        page.Do("var at = (age) => QwMfd.liveValues({ enabled: true, link: 'streaming', ageMs: 0, values: { a: 1 } }, 0, age);");
        Assert.True(page.Truth("at(QwMfd.FRESH_MS).a === 1 && at(QwMfd.FRESH_MS + 1) === null"));
    }
}
