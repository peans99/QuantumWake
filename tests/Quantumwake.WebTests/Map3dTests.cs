using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// What the dashboard hands the 3D map (1.4.68): "I would like an alternate 3d
/// map version for the web version" (Nicolas, 2026-12-30). The module draws
/// it; which places, in what state and where, is decided in <c>app.js</c>.
/// </summary>
public class Map3dTests
{
    private static Page Loaded()
    {
        var page = new Page();
        page.Do("""
            atlas = [
              { rawId: 'lor', name: 'Lorville', system: 'Stanton', body: 'Hurston', kind: 'City', visits: 4 },
              { rawId: 'lost', name: 'Perlman', system: 'Stanton', body: 'Hurston', kind: 'Outpost', visits: 0 },
              { rawId: 'qv', name: 'QV Station', system: 'Stanton', body: null, kind: 'Station', visits: 1 },
              { rawId: 'many', name: 'Derelict Outpost', system: 'Stanton', body: 'Hurston', kind: 'Outpost', visits: 0 }
            ];
            bodyPositions = { stanton: {
              Ita: { x: 12.83e9, y: 0.11e9, radius: 325000 },
              Hurston: { x: 12.85e9, y: 0, radius: 1000000 },
              microTech: { x: 22.4e9, y: 37.1e9, radius: 1000000 } } };
            mapPlaces = { stanton: { lorville: { x: 12.85e9, y: 0.0006e9, z: -0.0008e9 } } };
            mapSpread = { stanton: { 'QV Station': [10e9, 20e9], 'Derelict Outpost': [10e9, 20e9] } };
            mapLandmarks = { stanton: [
              { name: 'Nyx Gateway', type: 'Manmade', x: -62.3e9, y: 23.5e9, z: 20.2e9 },
              { name: 'Dunboro', type: 'Outpost', x: 1, y: 2, z: 3 } ] };
            var model = () => map3dModel(atlas, 'Stanton');
            var place = (name) => model().places.find((p) => p.name === name);
            """);
        return page;
    }

    [Fact]
    public void The_switch_is_there_on_the_jump_network_and_3d_leaves_it()
    {
        var page = Loaded();
        page.Do("$('#map-mode').value = 'network'; loadMap3d = () => new Promise(() => {}); syncMap3d(atlas);");
        Assert.False(page.Truth("$('#map-dim').hidden"));

        page.Do("setMapDim('3d', false);");
        Assert.Equal("system", page.Text("mapMode()"));
    }

    [Fact]
    public void A_place_is_put_at_its_own_spot_height_and_all()
    {
        var page = Loaded();

        Assert.Equal(-0.0008e9, page.Number("place('Lorville').z"));
        Assert.Equal(20.2e9, page.Number("place('Nyx Gateway').z"));
    }

    [Fact]
    public void A_place_with_no_spot_is_counted_rather_than_put_somewhere()
    {
        var page = Loaded();

        // Perlman, and the outpost whose range spans the system though its planet is known.
        Assert.Equal(2, page.Number("model().unplaced"));
        Assert.False(page.Truth("!!place('Perlman')"));
        Assert.False(page.Truth("!!place('Derelict Outpost')"));
        // "You are here" can still say which planet.
        Assert.Equal("Hurston", page.Text("model().spots.get('lost').body"));
        Assert.False(page.Truth("model().spots.get('lost').exact"));
        Assert.Contains("2 places have no exact spot", page.Text("map3dNote(model())"));
    }

    [Fact]
    public void A_place_in_open_space_with_only_a_range_is_an_estimate()
    {
        var page = Loaded();

        Assert.True(page.Truth("!!place('QV Station').estimate"));
        Assert.Equal(15e9, page.Number("Math.hypot(place('QV Station').x, place('QV Station').y)"), 0);
    }

    [Fact]
    public void A_small_body_beside_a_large_one_is_its_moon()
    {
        var page = Loaded();

        Assert.Equal("Ita", page.Text("model().bodies.filter((b) => b.moon).map((b) => b.name).join()"));
        Assert.Equal(4, page.Number("model().bodies.reduce((n, b) => n + b.sites.length, 1)"));
    }

    [Fact]
    public void Starmap_only_places_answer_a_search_by_name_and_no_question_about_visits()
    {
        var page = Loaded();
        Assert.Equal(2, page.Number("model().landmarks"));
        Assert.Contains("no record of yours", page.Text("map3dNote(model())"));

        page.Do("$('#map-search').value = 'gateway';");
        Assert.True(page.Truth("place('Nyx Gateway').lit"));
        Assert.True(page.Truth("place('Lorville').dim"));

        page.Do("$('#map-search').value = ''; mapServiceFilter = 'refuel';");
        Assert.Equal(0, page.Number("model().landmarks"));

        page.Do("mapServiceFilter = ''; $('#map-visited-only').checked = true;");
        Assert.Equal(0, page.Number("model().landmarks"));
    }

    [Fact]
    public void A_dataset_without_sizes_asks_for_a_refresh()
    {
        var page = Loaded();
        page.Do("for (const b of Object.values(bodyPositions.stanton)) delete b.radius;");

        Assert.Contains("Refresh the community data", page.Text("map3dNote(model())"));
    }

    [Fact]
    public void The_jump_is_drawn_between_the_two_real_spots_at_the_share_covered()
    {
        var page = Loaded();
        page.Do("""
            map3dScene = model(); hereId = 'lor'; travelId = 'qv';
            mapLiveModel = { phase: 'travelling', from: 'Lorville', to: 'QV Station', system: 'Stanton', progress: 0.75 };
            """);

        Assert.Equal(0.75, page.Number("map3dLive().travel.share"));
        Assert.Equal(12.85e9, page.Number("map3dLive().travel.from.x"));
        Assert.Equal("YOU ARE HERE", page.Text("map3dLive().here.label"));

        page.Do("hereId = 'lost'; mapLiveModel = null; travelId = null;");
        Assert.Contains("somewhere on Hurston", page.Text("map3dLive().here.label"));
        Assert.True(page.Truth("map3dLive().travel === null"));
    }

    [Fact]
    public void Only_points_of_the_system_shown_are_drawn()
    {
        var page = Loaded();
        page.Do("""
            map3dScene = model();
            mapPoints = [{ system: 'Stanton', x: 1, y: 2, z: 3, label: 'Wreck' }, { system: 'Pyro', x: 1, y: 2, z: 3, label: 'Base' }, { x: 1, y: 2, z: 3, label: 'Lost' }];
            """);

        Assert.Equal("Wreck", page.Text("map3dLive().points.map((p) => p.label).join()"));
    }

    [Fact]
    public void The_flat_map_is_the_default_and_3D_never_shows_the_jump_network()
    {
        var page = Loaded();
        Assert.Equal("flat", page.Text("mapDim"));

        page.Do("mapDim = '3d'; $('#map-mode').value = 'system'; $('#map-system').value = 'Stanton';");
        Assert.True(page.Truth("map3dWanted()"));
        page.Do("$('#map-mode').value = 'network';");
        Assert.False(page.Truth("map3dWanted()"));
    }

    [Fact]
    public void A_place_asked_for_before_3D_has_loaded_is_kept_for_when_it_has()
    {
        var page = Loaded();
        page.Do("mapDim = '3d'; $('#map-mode').value = 'system'; $('#map-system').value = 'Stanton'; centreOn('lor');");
        Assert.Equal("lor", page.Text("map3dPending"));

        page.Do("var asked = null; map3dScene = model(); map3dView = { focus: (p) => { asked = p; } }; centreOn('lor');");
        Assert.Equal(12.85e9, page.Number("asked.x"));
        Assert.False(page.Truth("centreOn('nowhere')"));
    }

    [Fact]
    public void The_tip_says_what_only_3D_knows()
    {
        var page = Loaded();
        page.Do("showMapTip({ ...place('Nyx Gateway').location, height: 20.2e9, with: ['A', 'B', 'C', 'D', 'E', 'F'] });");

        var tip = page.NodeText("#map-tip");
        Assert.Contains("20.2 Gm above the plane", tip);
        Assert.Contains("and 2 more", tip);
        Assert.Contains("no record of yours", tip);
        Assert.DoesNotContain("never visited", tip);
    }
}

/// <summary>
/// The arithmetic in <c>web/map3d.js</c>, loaded the way <see cref="Viewer"/>
/// loads the ship viewer: three.js is a stub, so this is what the map decides
/// and never what WebGL drew.
/// </summary>
public class Map3dModuleTests
{
    private readonly Engine _engine = new(options => options.TimeoutInterval(TimeSpan.FromSeconds(10)));

    public Map3dModuleTests()
    {
        _engine.SetValue("host_log", new Action<string>(_ => { }));
        _engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "dom.js")));
        _engine.Execute(Viewer.ThreeStub);
        _engine.Modules.Add("map3d", Viewer.WithoutVendorImports(
            File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "map3d.js")), "map3d.js",
            "toPicture, hiddenBy, bulge, gather, flightAt, standFor, zoomed, groundAt, scaleBar, nameSpot"));
        _engine.Modules.Import("map3d");
        _engine.Execute("var m = globalThis.__viewerModule;");
    }

    private double Number(string js) => Convert.ToDouble(_engine.Evaluate(js).ToObject());
    private bool Truth(string js) => (bool)_engine.Evaluate(js).ToObject()!;

    [Fact]
    public void The_picture_is_turned_and_never_mirrored()
    {
        // X, Y and Z of a right-handed frame stay right-handed: x cross y is z.
        // A mirrored globe would put every outpost on the wrong side of the next.
        _engine.Execute("""
            var o = { x: 0, y: 0, z: 0 };
            var a = m.toPicture({ x: 1e6, y: 0, z: 0 }, o), b = m.toPicture({ x: 0, y: 1e6, z: 0 }, o), c = m.toPicture({ x: 0, y: 0, z: 1e6 }, o);
            var cross = { x: a.y * b.z - a.z * b.y, y: a.z * b.x - a.x * b.z, z: a.x * b.y - a.y * b.x };
            """);
        Assert.Equal(1, Number("cross.x * c.x + cross.y * c.y + cross.z * c.z"), 9);
    }

    [Fact]
    public void Metres_survive_at_the_far_side_of_a_system()
    {
        // A float cannot tell these two apart at 43 Gm; relative to the focus it can.
        Assert.Equal(0.0005, Number("m.toPicture({ x: 43e9 + 500, y: 0, z: 0 }, { x: 43e9, y: 0, z: 0 }).x"), 9);
    }

    [Fact]
    public void A_globe_hides_its_far_side_and_not_its_near_one()
    {
        _engine.Execute("var eye = { x: 5e6, y: 0, z: 0 }, c = { x: 0, y: 0, z: 0 };");
        Assert.False(Truth("m.hiddenBy(eye, { x: 1e6, y: 0, z: 0 }, c, 1e6)"));
        Assert.True(Truth("m.hiddenBy(eye, { x: -1e6, y: 0, z: 0 }, c, 1e6)"));
        // Wala's lowest place lies at 0.992 of its radius and must not hide itself.
        Assert.False(Truth("m.hiddenBy(eye, { x: 0.992e6, y: 0, z: 0 }, c, 1e6)"));
        // Behind the globe but clear of it.
        Assert.False(Truth("m.hiddenBy(eye, { x: -3e6, y: 4e6, z: 0 }, c, 1e6)"));
    }

    [Fact]
    public void Marks_on_the_same_pixels_are_counted_into_the_first()
    {
        _engine.Execute("""
            var kept = m.gather([
              { n: 'site', px: 104, py: 100, priority: 1, lit: true },
              { n: 'planet', px: 100, py: 100, priority: 9 },
              { n: 'far', px: 200, py: 100, priority: 1 } ]);
            """);
        Assert.Equal(2, Number("kept.length"));
        Assert.True(Truth("kept[0].n === 'planet' && kept[0].held.length === 1 && kept[0].heldLit === 1"));
    }

    [Fact]
    public void A_flight_starts_and_ends_where_it_says()
    {
        _engine.Execute("""
            var from = { focus: { x: 0, y: 0, z: 0 }, distance: 1e11 }, near = { focus: { x: 13e9, y: 0, z: 0 }, distance: 4e6 };
            var other = { focus: { x: -19e9, y: 0, z: 0 }, distance: 4e6 };
            """);
        foreach (var (a, b) in new[] { ("from", "near"), ("near", "from"), ("near", "other"), ("near", "near") })
        {
            Assert.Equal(Number($"{a}.focus.x"), Number($"m.flightAt({a}, {b}, 0).focus.x"), 0);
            Assert.Equal(Number($"{b}.focus.x"), Number($"m.flightAt({a}, {b}, 1).focus.x"), 0);
            Assert.Equal(Number($"{b}.distance"), Number($"m.flightAt({a}, {b}, 1).distance"), 0);
        }
        // Planet to planet backs out far enough to see both.
        Assert.True(Number("m.flightAt(near, other, 0.5).distance") > 30e9);
    }

    [Fact]
    public void A_place_on_a_planet_is_looked_at_from_above_it()
    {
        _engine.Execute("""
            var hurston = { x: 13e9, y: 0, z: 0, radius: 1e6 };
            var on = m.standFor({ x: 13e9, y: 0, z: 1e6 }, [hurston], 43e9);
            var off = m.standFor({ x: -62e9, y: 23e9, z: 20e9 }, [hurston], 43e9);
            """);
        Assert.True(Truth("on.focus.x === 13e9 && on.focus.z === 0 && on.from.z === 1e6"));
        Assert.True(Truth("off.focus.z === 20e9 && off.from === null"));
    }

    [Fact]
    public void Zooming_in_on_a_globe_comes_down_to_the_ground_and_stops_there()
    {
        Assert.Equal(50, Number("m.zoomed(100, 0.5, 1)"));
        Assert.Equal(1.5, Number("m.zoomed(2, 0.5, 1)"), 9);
        Assert.Equal(1.02, Number("m.zoomed(1.02, 0.5, 1)"), 9);
        Assert.Equal(1.04, Number("m.zoomed(1.02, 2, 1)"), 9);
    }

    [Fact]
    public void The_ruler_rounds_to_a_distance_that_fits_and_converts_units_as_you_zoom()
    {
        Assert.True(Truth("m.scaleBar(8e7).label === '5 Gm'"));
        Assert.True(Truth("m.scaleBar(2400).label === '200 km'"));
        Assert.Equal(200000.0 / 2400, Number("m.scaleBar(2400).width"), 9);
        Assert.Equal(100, Number("m.scaleBar(1e4).width"), 9);
    }

    [Fact]
    public void A_planets_name_takes_the_nearest_free_spot_and_is_never_dropped()
    {
        // Crowded close in, as microTech is by its two Lagrange stations.
        _engine.Execute("var taken = [[380, 280, 480, 320]]; var s = m.nameSpot(400, 300, 70, 20, taken, 1000, 800);");
        Assert.True(Truth("s.found"));
        Assert.True(Truth("taken.every((o) => s.x - 35 >= o[2] || s.x + 35 <= o[0] || s.y - 10 >= o[3] || s.y + 10 <= o[1])"));
        Assert.True(Truth("Math.hypot(s.x - 400, s.y - 300) < 110"));

        // In a corner it stays in the picture.
        _engine.Execute("s = m.nameSpot(995, 5, 70, 20, [], 1000, 800);");
        Assert.True(Truth("s.found && s.x + 35 <= 996 && s.y - 10 >= 4"));

        // No room anywhere: still a name.
        _engine.Execute("s = m.nameSpot(400, 300, 70, 20, [[0, 0, 1000, 800]], 1000, 800);");
        Assert.True(Truth("!s.found && s.x === 451 && s.y === 300"));
    }

    [Fact]
    public void The_ground_under_the_pointer_is_the_near_side()
    {
        Assert.Equal(1, Number("m.groundAt({ x: 4, y: 0, z: 0 }, { x: -2, y: 0, z: 0 }, 1).x"), 9);
        Assert.True(Truth("m.groundAt({ x: 4, y: 0, z: 0 }, { x: 0, y: 1, z: 0 }, 1) === null"));
        Assert.True(Truth("m.groundAt({ x: 4, y: 0, z: 0 }, { x: 1, y: 0, z: 0 }, 1) === null"));
    }
}
