using System.Globalization;
using System.Text;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// Where the starmap puts places, belts and the places it names more than once
/// (1.4.64). Fixtures follow scunpacked's <c>starmap_positions.json</c> and
/// <c>starmap.json</c>, with the fields we do not read left in.
/// </summary>
public class MapPlacesDigestTests
{
    private const string Star = "11111111-1111-1111-1111-111111111111";
    private const string Planet = "22222222-2222-2222-2222-222222222222";
    private const string StantonStar = "33333333-3333-3333-3333-333333333333";

    /// <summary>A starmap: a star, a planet with a city, a station, a name used twice, and two runs of rocks.</summary>
    private static string Starmap()
    {
        // Invariant, or a French machine writes "1,5E+10" and the fixture is not JSON.
        static string N(double value) => value.ToString("R", CultureInfo.InvariantCulture);
        var json = new StringBuilder("""{"version":"x","entities":[""");
        void Add(string type, string system, string name, double x, double y, string? parent = null, string? uuid = null) =>
            json.Append($$"""{"type":"{{type}}","system":"{{system}}","name":"{{name}}","uuid":"{{uuid ?? Guid.NewGuid().ToString()}}","parent_uuid":{{(parent is null ? "null" : $"\"{parent}\"")}},"x":{{N(x)}},"y":{{N(y)}},"z":0,"tag":"ignored"},""");

        Add("Star", "nyx", "Nyx", 0, 0, uuid: Star);
        Add("Planet", "nyx", "Nyx I", 5e9, 0, Star, Planet);
        Add("Star", "stanton", "Stanton", 0, 0, uuid: StantonStar);
        Add("LandingZone", "nyx", "Somewhere City", 5.0001e9, 0, Planet);
        Add("Manmade", "nyx", "Levski", 15e9, 0, Star);
        // One name at two spots far apart names neither, but gives a range.
        Add("Manmade", "nyx", "QV Extraction Station", 0, 20e9, Star);
        Add("Manmade", "nyx", "QV Extraction Station", 0, -36e9, Star);
        Add("Manmade", "nyx", "Glaciem Ring Mission Location", -15e9, 0, Star);
        Add("Manmade", "nyx", "Keeger Belt Mission Location", 0, 48e9, Star);
        // A ring of 40 rocks at 15 Gm and 40 at 48 Gm, and one stray between.
        for (var i = 0; i < 40; i++)
        {
            var angle = i * Math.PI * 2 / 40;
            Add("AsteroidField", "nyx", "Asteroid Cluster", Math.Cos(angle) * (15e9 + i * 1e5), Math.Sin(angle) * (15e9 + i * 1e5), Star);
            Add("AsteroidField", "nyx", "Asteroid Cluster", Math.Cos(angle) * (48e9 + i * 1e5), Math.Sin(angle) * (48e9 + i * 1e5), Star);
        }
        Add("AsteroidField", "nyx", "Asteroid Cluster", 30e9, 0, Star);
        json.Length--; // the last comma
        json.Append("]}");
        return json.ToString();
    }

    private const string Info = $$$"""
        [
          {"UUID":"{{{StantonStar}}}","Name":"Stanton","Size":696000000,
           "AsteroidRing":{"InnerRadius":19000000000,"OuterRadius":20500000000,"Density":0.4}},
          {"UUID":"{{{Star}}}","Name":"Nyx","Size":500000000}
        ]
        """;

    [Fact]
    public void A_place_named_once_is_kept_at_its_spot()
    {
        var digest = CommunityData.DigestPlaces(Starmap(), Info);

        var levski = digest.Places["nyx"]["Levski"];
        Assert.Equal(15e9, levski.X);
        Assert.Equal(0, levski.Y);
        Assert.True(digest.Places["nyx"].ContainsKey("Somewhere City"));
    }

    [Fact]
    public void Stars_planets_and_moons_are_not_places()
    {
        var digest = CommunityData.DigestPlaces(Starmap(), Info);

        Assert.False(digest.Places["nyx"].ContainsKey("Nyx"));
        Assert.False(digest.Places["nyx"].ContainsKey("Nyx I"));
    }

    [Fact]
    public void A_name_used_at_two_spots_names_neither_but_gives_their_range()
    {
        var digest = CommunityData.DigestPlaces(Starmap(), Info);

        Assert.False(digest.Places["nyx"].ContainsKey("QV Extraction Station"));
        Assert.Equal([20e9, 36e9], digest.Spread!["nyx"]["QV Extraction Station"]);
    }

    /// <summary>
    /// Nyx has no ring record of its own: its belts are where its rocks are,
    /// named from what is placed in them. One stray rock between them neither
    /// joins a belt nor makes one.
    /// </summary>
    [Fact]
    public void Belts_are_found_from_the_rocks_and_named_from_their_places()
    {
        var digest = CommunityData.DigestPlaces(Starmap(), Info);

        var belts = digest.Bands["nyx"];
        Assert.Equal(2, belts.Count);
        Assert.Equal("Glaciem Ring", belts[0].Name);
        Assert.Equal("Keeger Belt", belts[1].Name);
        Assert.InRange(belts[0].Inner, 14.9e9, 15.1e9);
        Assert.InRange(belts[1].Outer, 47.9e9, 48.1e9);
    }

    [Fact]
    public void A_stars_own_ring_record_is_a_belt_too()
    {
        var digest = CommunityData.DigestPlaces(Starmap(), Info);

        var ring = Assert.Single(digest.Bands["stanton"]);
        Assert.Equal(19e9, ring.Inner);
        Assert.Equal(20.5e9, ring.Outer);
    }

    [Fact]
    public void A_numbered_station_borrows_its_familys_range()
    {
        var digest = CommunityData.DigestPlaces(Starmap(), Info);
        var place = new PlaceTotal("qv", "QV Extraction Station 006", "Nyx", null, "Station", 1);

        Assert.Equal("QV Extraction Station", CommunityData.Family(place.Name));
        Assert.Equal([20e9, 36e9], MapBands.Of(digest, place)!);
    }

    [Fact]
    public void A_place_the_resolver_put_in_a_belt_takes_the_belts_range()
    {
        var digest = CommunityData.DigestPlaces(Starmap(), Info);
        var place = new PlaceTotal("x", "Unheard-of Outpost", "Nyx", "Keeger Belt", "Outpost", 0);

        var range = MapBands.Of(digest, place);
        Assert.NotNull(range);
        Assert.InRange(range[0], 47.9e9, 48.1e9);
    }

    [Fact]
    public void Nothing_known_is_nothing_guessed()
    {
        var digest = CommunityData.DigestPlaces(Starmap(), Info);

        Assert.Null(MapBands.Of(digest, new PlaceTotal("x", "Nowhere", "Nyx", null, "Station", 0)));
        Assert.Null(MapBands.Of(digest, new PlaceTotal("y", "Levski", null, null, "City", 1)));
    }

    [Fact]
    public void A_starmap_without_entities_digests_to_nothing()
    {
        var digest = CommunityData.DigestPlaces("""{"version":"x"}""", null);

        Assert.Empty(digest.Places);
        Assert.Empty(digest.Bands);
    }

    // ---- what the 3D map needs (1.4.68) ----

    private const string Small = """
        {"entities":[
          {"type":"Planet","system":"stanton","name":"Hurston","uuid":"a","x":12850457093.0,"y":0,"z":0},
          {"type":"Moon","system":"stanton","name":"Ita","uuid":"b","x":12830000000.0,"y":114900000.0,"z":0},
          {"type":"Manmade","system":"stanton","name":"Nyx Gateway","uuid":"c","hidden":false,"qt_valid":true,"x":-62300000000.0,"y":23500000000.0,"z":20198400000.0},
          {"type":"Outpost","system":"stanton","name":"Onyx Facility S4C10","uuid":"d","hidden":true,"qt_valid":true,"x":1,"y":2,"z":3},
          {"type":"LagrangePoint","system":"stanton","name":"CRU L3","uuid":"e","hidden":false,"qt_valid":false,"x":4,"y":5,"z":6}
        ]}
        """;

    [Fact]
    public void A_body_carries_its_radius_when_the_starmap_gives_one()
    {
        var bodies = CommunityData.DigestPositions(Small, """[{"UUID":"a","Size":1000000},{"UUID":"b","Size":0}]""")["stanton"];

        Assert.Equal(1_000_000, bodies["Hurston"].Radius);
        Assert.Null(bodies["Ita"].Radius);
        Assert.Null(CommunityData.DigestPositions(Small)["stanton"]["Hurston"].Radius);
    }

    [Fact]
    public void A_place_keeps_its_height_and_its_type_only_when_the_game_shows_it()
    {
        var places = CommunityData.DigestPlaces(Small, null).Places["stanton"];

        Assert.Equal(20198400000.0, places["Nyx Gateway"].Z);
        Assert.Equal("Manmade", places["Nyx Gateway"].Type);
        // Hidden in the game, or nowhere a pilot can jump: kept, never offered.
        Assert.Null(places["Onyx Facility S4C10"].Type);
        Assert.Null(places["CRU L3"].Type);
    }

    [Fact]
    public void A_dataset_kept_from_before_the_radius_still_reads()
    {
        var old = System.Text.Json.JsonSerializer.Deserialize<BodyPosition>("""{"X":1,"Y":2}""");
        var place = System.Text.Json.JsonSerializer.Deserialize<PlacePosition>("""{"X":1,"Y":2,"Z":3}""");

        Assert.Null(old!.Radius);
        Assert.Null(place!.Type);
    }
}
