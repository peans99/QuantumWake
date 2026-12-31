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
        + "where:{ source:'game', place:'Port Tressler', system:'Stanton System', kind:'place', chain:['Stanton System','microTech','Port Tressler'], within:['microTech','Stanton System'] }";

    private const string Logged = "inGame:true, gameState:'playing', location:'Lorville', "
        + "where:{ source:'log', place:'Lorville', system:'Stanton', chain:['Stanton','Hurston','Lorville'], within:['Hurston','Stanton'], confidence:'Medium' }";

    [Theory]
    [InlineData(Told, "Port Tressler", "microTech · Stanton System", "from the game")]
    [InlineData(Logged, "Lorville", "Hurston · Stanton", "medium confidence")]
    public void Every_surface_names_the_one_place(string state, string place, string within, string how)
    {
        var page = Now(state);

        page.Do("var said = nowReadingsModel(nowState).session.find(r => r[0] === 'Place');");
        Assert.EndsWith(place, page.Text("said[1]"));
        Assert.StartsWith(within.Split(" · ")[^1], page.Text("said[1]"));
        Assert.Equal(how, page.Text("said[2][0]"));
        Assert.Equal(place, page.NodeText("#telemetry-location"));
        Assert.Equal(place, page.Text("nowConsoleModel(nowState).where.at(-1)"));
        Assert.Equal(how, page.Text("nowConsoleModel(nowState).confidence"));
        Assert.Equal(place, page.Text("overlayStripLines(nowState, null, null, null, null).where"));
        Assert.Equal(place, page.Text("nowFocus(nowState, null).detail"));
        Assert.Equal(place, page.Text("QwDisplay.headline(nowState).where.at(-1)"));
        Assert.Equal(place, page.Text("QwMfd.rows(0, nowState, {}).find(r => r[0] === 'LOCATION')?.[1]"));
    }

    private const string Space = "inGame:true, gameState:'playing', location:'Lorville', locationId:'lor', locationBody:'Hurston', locationSystem:'Stanton', confidence:'Medium', "
        + "where:{ source:'game', kind:'space', place:'Open space', system:'Stanton System', chain:['Stanton System','Open space'], within:['Stanton System'], lastKnown:'Lorville' }";

    /// <summary>1.4.74 showed "Stanton System" as the system and again as the place on all of these (1.4.76).</summary>
    [Fact]
    public void Open_space_is_said_once_and_the_logs_last_place_only_as_the_last()
    {
        var page = Now(Space + ", ship:'RSI Zeus CL', seat:{ where:'ship', warnings:[], attention:[] }, situation:'flight'");
        const string Last = "last known Lorville, game log";

        Assert.Equal("Stanton System", page.NodeText("#telemetry-system"));
        Assert.Equal("Open space", page.NodeText("#telemetry-location"));
        Assert.Equal(Last, page.Text("$('#telemetry-location').title"));
        Assert.Equal("Stanton System › Open space|from the game|" + Last, page.Text("(r => r[1] + '|' + r[2].join('|'))(nowReadingsModel(nowState).session.find(r => r[0] === 'Place'))"));
        Assert.Equal("Stanton System > Open space", page.Text("nowConsoleModel(nowState).where.join(' > ')"));
        Assert.Equal(Last, page.Text("nowHeadlineModel(nowState, nowConsoleModel(nowState)).lastKnown"));
        page.Do("var strip = overlayStripLines(nowState, null, null, null, null, nowHeadlineModel(nowState, nowConsoleModel(nowState)));");
        Assert.Equal("Flying the Zeus CL · Open space", page.Text("strip.where + ' · ' + strip.ship"));
        Assert.Equal("In open space|Stanton System · " + Last, page.Text("(f => f.title + '|' + f.detail)(nowFocus(nowState, null))"));
        Assert.Equal("Stanton System > Open space", page.Text("QwDisplay.headline(nowState).where.join(' > ')"));
        Assert.Equal(Last, page.Text("QwDisplay.headline(nowState).lastKnown"));
        page.Do("var row = (id, name) => QwMfd.rows(QwMfd.pageIds.indexOf(id), nowState, {}, false, { map: { bodies: [] } }).find(r => r[0] === name)?.[1];");
        Assert.Equal("Open space", page.Text("row('nav', 'LOCATION')"));
        Assert.Equal("From the game · " + Last, page.Text("row('nav', 'LOCATION SOURCE')"));
        Assert.Equal("Open space", page.Text("row('map', 'LOCATION')"));
    }

    [Theory]
    [InlineData("on-foot", "On foot in open space")]
    [InlineData("eva", "EVA in open space")]
    public void Off_the_seat_the_sentence_reads_and_the_strip_does_not_repeat_it(string seat, string said)
    {
        var page = Now(Space + $", seat:{{ where:'{seat}', warnings:[], attention:[] }}");

        page.Do("var head = nowHeadlineModel(nowState, nowConsoleModel(nowState)), strip = overlayStripLines(nowState, null, null, null, null, head);");
        Assert.Equal(said, page.Text("head.headline"));
        Assert.Equal(said, page.Text("QwDisplay.headline(nowState).text"));
        Assert.Equal(said + "|", page.Text("strip.where + '|' + strip.ship"));
    }

    [Fact]
    public void In_a_jump_the_destination_leads_and_open_space_is_where_you_are()
    {
        var page = Now(Space + ", travelling:true, travellingTo:'Port Tressler'");

        Assert.Equal("Port Tressler", page.NodeText("#telemetry-location"));
        Assert.Equal("", page.Text("$('#telemetry-location').title"));
        Assert.Equal("Open space", page.Text("nowConsoleModel(nowState).where.at(-1)"));
        Assert.Equal("Port Tressler", page.Text("nowConsoleModel(nowState).quantum.destination"));
        Assert.Equal("In quantum", page.Text("nowFocus(nowState, null).title"));
        Assert.Equal("In quantum → Port Tressler", page.Text("overlayStripLines(nowState, null, null, null, null).where"));
        Assert.Equal("Port Tressler|Open space", page.Text("(rows => rows[0][1] + '|' + rows[1][1])(QwMfd.rows(QwMfd.pageIds.indexOf('nav'), nowState, {}))"));
    }

    [Fact]
    public void The_maps_keep_the_marker_and_say_it_is_the_last_place()
    {
        var page = Now(Told);
        page.Do("atlas = [{ rawId:'lor', name:'Lorville', system:'Stanton', body:'Hurston' }]; nodeAt.set('lor', { x: 0, y: 0 });");
        page.Do($"renderNow({{ connected:true, recentEvents:[], {Space} }});");

        Assert.Equal("Last · Lorville", page.NodeText("#map-here-label"));
        Assert.Contains("LAST KNOWN PLACE", page.NodeText("#starmap"));
        Assert.DoesNotContain("YOU ARE HERE", page.NodeText("#starmap"));
        page.Do("""
            var __atlas = { positions: { stanton: { Hurston: { x: 1e9, y: 0 }, Crusader: { x: 0, y: 2e9 } } }, nodes: [{ rawId: 'ori', body: 'Crusader' }] };
            var __plan = { stops: [{ placeId: 'ori', place: 'Orison' }] };
            var __view = QwMfd.mapView(__atlas, nowState, __plan);
            var __nav = QwMfd.pageInstrument("nav", { state: nowState, briefing: __plan, map: __view });
            """);
        Assert.Contains("last known Hurston", page.Text("__view.note"));
        Assert.Equal("Last: Hurston|2", page.Text("__nav.nodes[0].name + '|' + __nav.confidence"));
    }

    [Fact]
    public void In_the_main_menu_no_surface_keeps_the_last_place()
    {
        var page = Now("inGame:true, gameState:'menu', location:'Lorville', confidence:'High', game:{ state:'FRONT_END', menuOpen:false }");

        Assert.Equal("", page.Text("nowReadingsModel(nowState).session.map(r => r[0]).filter(l => l === 'Place').join()"));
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
        Assert.Contains("boostLow", names);
        Assert.Contains("hullWatch", names);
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
