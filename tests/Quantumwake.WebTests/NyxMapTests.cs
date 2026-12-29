namespace Quantumwake.WebTests;

/// <summary>
/// A system with no planet to hang its places on (1.4.64). Nyx's stations sit
/// in two asteroid belts; before this every one of them went into a single
/// unlabelled heap, because the map placed things only by their body.
/// </summary>
public class NyxMapTests
{
    private const string NyxAtlas = """
        atlas = [
          { rawId: 'levski', name: 'Levski', system: 'Nyx', body: null, kind: 'City', visits: 3 },
          { rawId: 'pss', name: "People's Service Station Lambda", system: 'Nyx', body: null, kind: 'Station', visits: 1 },
          { rawId: 'qv6', name: 'QV Extraction Station 006', system: 'Nyx', body: null, kind: 'Station', visits: 1 },
          { rawId: 'jp', name: 'Nyx - Odin Jump Point', system: 'Nyx', body: null, kind: 'JumpPoint', visits: 0 }
        ];
        bodyPositions = { nyx: {} };
        mapBands = { nyx: [
          { name: 'Glaciem Ring', inner: 14.99e9, outer: 15.01e9 },
          { name: 'Keeger Belt', inner: 47.9e9, outer: 48.0e9 }
        ] };
        __dom.node('#map-mode').value = 'system';
        __dom.node('#map-system').value = 'Nyx';
        """;

    private const string Placed = """
        mapPlaces = { nyx: {
          'Levski': { x: 15e9, y: 0 },
          "People's Service Station Lambda": { x: 0, y: 48e9 }
        } };
        mapSpread = { nyx: { 'QV Extraction Station 006': [18.7e9, 37.1e9] } };
        """;

    [Fact]
    public void A_station_with_no_planet_is_drawn_where_the_starmap_puts_it()
    {
        var page = new Page();
        page.Do(NyxAtlas + Placed + """
            drawMap();
            const centre = SYSTEM_LAYOUT.Nyx;
            __levski = nodeAt.get('levski');
            __pss = nodeAt.get('pss');
            __ring = realPoint('Nyx', centre, 15e9, 0);
            __cx = centre.x; __cy = centre.y;
            """);

        // On its true bearing (east for +x, south for +y in screen terms) and
        // at the Glaciem Ring's radius, not in a heap.
        Assert.Equal(page.Number("__ring.x"), page.Number("__levski.x"), 3);
        Assert.Equal(page.Number("__cy"), page.Number("__levski.y"), 3);
        Assert.True(page.Number("__pss.y") > page.Number("__cy"));
        Assert.True(page.Number("__pss.y - __cy") > page.Number("__levski.x - __cx") * 3);
    }

    [Fact]
    public void Belts_are_drawn_as_bands_with_their_names()
    {
        var page = new Page();
        page.Do(NyxAtlas + Placed + "drawMap();");

        Assert.Equal(2, page.Count("__dom.node('#starmap').byClass('map-band').length"));
        Assert.Contains("Glaciem Ring", page.NodeText("#starmap"));
        Assert.Contains("Keeger Belt", page.NodeText("#starmap"));
    }

    /// <summary>
    /// Forty QV Extraction Stations share a name, so the starmap names no one
    /// of them; the map draws the visited one inside the range they span and
    /// says that it is guessing.
    /// </summary>
    [Fact]
    public void A_place_the_starmap_gives_only_a_range_for_is_marked_as_an_estimate()
    {
        var page = new Page();
        page.Do(NyxAtlas + Placed + """
            drawMap();
            const centre = SYSTEM_LAYOUT.Nyx;
            const at = nodeAt.get('qv6');
            __from = Math.hypot(at.x - centre.x, at.y - centre.y);
            __near = realPoint('Nyx', centre, 18.7e9, 0).radius;
            __far = realPoint('Nyx', centre, 37.1e9, 0).radius;
            showMapTip({ ...atlas[2], estimate: { range: [18.7e9, 37.1e9], star: 'Nyx' } });
            """);

        Assert.Equal(1, page.Count("__dom.node('#starmap').byClass('map-estimate').length"));
        Assert.InRange(page.Number("__from"), page.Number("__near"), page.Number("__far"));
        Assert.Contains("between 18.7 and 37.1 Gm from Nyx", page.NodeText("#map-tip"));
    }

    [Fact]
    public void What_the_starmap_cannot_place_is_kept_apart_and_called_unknown()
    {
        var page = new Page();
        page.Do(NyxAtlas + Placed + "drawMap();");

        Assert.Contains("position unknown", page.NodeText("#starmap"));
        Assert.True(page.Truth("nodeAt.has('jp')"));
    }

    [Fact]
    public void A_dataset_from_before_place_positions_asks_for_a_refresh()
    {
        var page = new Page();
        page.Do(NyxAtlas + "mapPlaces = null; mapSpread = {}; drawMap();");

        Assert.Contains("refresh the community data", page.NodeText("#map-count"));
        Assert.DoesNotContain("position unknown", page.NodeText("#starmap"));
    }

    /// <summary>
    /// The pilot's own marks go where their coordinates say, and only on the
    /// system they belong to: every system's numbers start from its own star,
    /// so a Stanton point drawn on Nyx would be a point nowhere.
    /// </summary>
    [Fact]
    public void Points_and_the_last_showlocation_are_drawn_on_their_own_system_only()
    {
        var page = new Page();
        page.Do(NyxAtlas + Placed + """
            mapPoints = [
              { label: 'Mother ship', system: 'Nyx', x: 48e9, y: 0, z: 0 },
              { label: 'Hurston drop', system: 'Stanton', x: 12e9, y: 0, z: 0 },
              { label: 'No system', system: null, x: 1e9, y: 0, z: 0 }
            ];
            mapLastFix = { at: '2026-12-29T13:42:00Z', system: 'Nyx', x: 20e9, y: -21e9, z: 0 };
            drawMap();
            """);

        var map = page.NodeText("#starmap");
        Assert.Contains("Mother ship", map);
        Assert.DoesNotContain("Hurston drop", map);
        Assert.DoesNotContain("No system", map);
        Assert.Contains("LAST /SHOWLOCATION", map);
        Assert.Equal(1, page.Count("__dom.node('#starmap').byClass('map-fix').length"));
    }

    [Fact]
    public void A_place_past_the_last_belt_is_held_at_the_edge_and_says_how_far_it_is()
    {
        var page = new Page();
        page.Do(NyxAtlas + Placed + """
            const centre = SYSTEM_LAYOUT.Nyx ?? { x: 0, y: 0, orbit: 100 };
            __edge = realPoint('Nyx', centre, 48e9, 0);
            __far = realPoint('Nyx', centre, 480e9, 0);
            """);

        Assert.False(page.Truth("__edge.beyond"));
        Assert.Equal(480e9, page.Number("__far.beyond"));
        Assert.True(page.Number("__far.radius") < page.Number("__edge.radius") * 1.2);
    }

    [Fact]
    public void A_bearing_from_a_name_separates_names_that_differ_by_one_digit()
    {
        var page = new Page();
        page.Do("""
            __a = nameAngle('QV Extraction Station 006');
            __b = nameAngle('QV Extraction Station 029');
            __again = nameAngle('QV Extraction Station 006');
            """);

        Assert.Equal(page.Number("__a"), page.Number("__again"));
        var apart = Math.Abs(page.Number("__a") - page.Number("__b"));
        Assert.True(Math.Min(apart, 2 * Math.PI - apart) > 0.2, $"only {apart:0.000} rad apart");
    }
}
