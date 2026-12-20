using System.IO.Compression;
using System.Text.Json;
using Quantumwake.Core.Controls;
using Quantumwake.Core.Telemetry;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>Follow Me (1.3.71): keys that change with what the pilot is doing.</summary>
public class StreamDeckSituationTests
{
    private static TelemetryFrame Frame(Dictionary<string, object> values) =>
        TelemetryFrame.Decode(TelemetryEncoder.Encode(values, ["actor.state"]));

    public static TheoryData<string?, string, string?, string?, string?> Situations => new()
    {
        { "foot", "ON_FOOT", null, null, null },
        { "foot", "EVA", null, null, null },
        // On foot wins over a ship the stream still describes.
        { "foot", "ON_FOOT", "MINING", null, "SPACESHIP" },
        { "mining", "SEATED", "MINING", "PILOT", "SPACESHIP" },
        { "salvage", "SEATED", "SALVAGE", "PILOT", "SPACESHIP" },
        { "scan", "SEATED", "SCANNING", "PILOT", "SPACESHIP" },
        { "combat", "SEATED", "COMBAT", "PILOT", "SPACESHIP" },
        { "combat", "SEATED", "MISSILE", "PILOT", "SPACESHIP" },
        { "combat", "SEATED", "TURRET", "GUNNER", "SPACESHIP" },
        { "combat", "SEATED", null, "GUNNER", "SPACESHIP" },
        { "ground", "SEATED", "FLIGHT", "PILOT", "GROUND" },
        { "flight", "SEATED", "FLIGHT", "PILOT", "SPACESHIP" },
        { "flight", "SEATED", "QUANTUM_NAVIGATION", "PILOT", "SPACESHIP" },
        { "flight", "SEATED", null, null, null },
    };

    [Theory, MemberData(nameof(Situations))]
    public void The_situation_is_read_from_locomotion_then_the_seat_s_job_then_the_vehicle(
        string? expected, string locomotion, string? mode, string? role, string? vehicle)
    {
        var values = new Dictionary<string, object> { ["actor.state.locomotion"] = locomotion };
        if (mode is not null) values["actor.state.operator_mode"] = mode;
        if (role is not null) values["actor.state.crew_role"] = role;
        if (vehicle is not null) values["vehicle.state.type"] = vehicle;
        Assert.Equal(expected, StreamDeckSituation.Of(Frame(values)));
    }

    [Fact]
    public void No_frame_or_one_that_describes_nobody_is_no_situation_so_the_keys_show_flying()
    {
        Assert.Null(StreamDeckSituation.Of(null));
        Assert.Null(StreamDeckSituation.Of(Frame(new() { ["actor.state.player_name"] = "Pilot" })));
        Assert.Equal("flight", StreamDeckSituation.Fallback);
    }

    [Fact]
    public void Every_situation_starts_from_keys_that_exist()
    {
        var presets = StreamDeckProfiles.Commands(new ControlCatalogue([], []), null).Where(c => c.Preset).Select(c => c.Id).ToHashSet();
        foreach (var situation in StreamDeckSituation.All)
        {
            Assert.All(situation.Folders, folder => Assert.Contains(presets, id => id.StartsWith("preset/" + folder + "/", StringComparison.Ordinal)));
            Assert.All(situation.Commands.Where(id => id.StartsWith("preset/", StringComparison.Ordinal)), id => Assert.Contains(id, presets));
            Assert.True(situation.Folders.Length + situation.Commands.Length > 0, situation.Id);
        }
        Assert.Equal(StreamDeckSituation.All.Length, StreamDeckSituation.All.Select(s => s.Tag).Distinct().Count());
    }

    private static DeckCommand Key(string id, string? problem = null) => new(id, "Ship", id, problem is null ? "n" : "", "", problem);

    [Fact]
    public void A_pilot_s_choice_keeps_its_places_and_an_unusable_key_leaves_a_gap()
    {
        var commands = new[] { Key("ship/a"), Key("ship/b"), Key("ship/unbound", "No key") };
        var row = StreamDeckSituation.Row(new Dictionary<string, string?[]> { ["mining"] = ["ship/a", null, "ship/unbound", "ship/b", "ship/gone"], ["nowhere"] = ["ship/a"] },
            commands, 6);
        Assert.Equal(["ship/a", null, null, "ship/b", null, null], row["mining"].Select(c => c?.Id));
        Assert.False(row.ContainsKey("nowhere"));
        Assert.Equal(StreamDeckSituation.All.Select(s => s.Id), row.Keys);
    }

    [Fact]
    public void Defaults_close_up_over_a_key_with_no_binding()
    {
        var catalogue = new ControlCatalogue([], [
            new("player", "mobiglas", "mobiGlas", "", "f1", "", "", "", "", ""),
            new("player", "v_starmap", "Map", "", "", "", "", "", "", ""),
            new("player", "toggle_flashlight", "Flashlight", "", "t", "", "", "", "", ""),
        ]);
        var commands = StreamDeckProfiles.Commands(catalogue, null);
        var foot = StreamDeckSituation.Row(null, commands, 14)["foot"];
        Assert.Equal(["player/mobiglas", "player/toggle_flashlight"], foot.Where(c => c is not null).Select(c => c!.Id));
        Assert.Equal("player/toggle_flashlight", foot[1]?.Id);
    }

    [Theory] [InlineData("15", 5, 14)] [InlineData("xl", 8, 31)]
    public void Follow_me_leads_the_first_page_and_holds_a_situation_key_in_every_cell_but_back(string model, int columns, int slots)
    {
        var commands = new List<DeckCommand> { Key("ship/a"), Key("ship/b") };
        var follow = StreamDeckSituation.Row(new Dictionary<string, string?[]> { ["flight"] = ["ship/a"], ["mining"] = [null, "ship/b"] }, commands, slots);
        using var zip = new ZipArchive(new MemoryStream(StreamDeckProfiles.Build(model, commands, null, null, null,
            "http://127.0.0.1:1/api/streamdeck/press", "http://127.0.0.1:1/api/streamdeck/state", follow)));
        var pages = zip.Entries.Where(e => e.FullName.Contains("/Profiles/") && e.FullName.EndsWith("/manifest.json"))
            .Select(e => { using var doc = JsonDocument.Parse(e.Open()); return doc.RootElement.Clone(); }).ToList();
        var home = pages.Single(p => p.GetProperty("Name").GetString() == "Star Citizen");
        var first = home.GetProperty("Controllers")[0].GetProperty("Actions").GetProperty("0,0");
        Assert.Equal(StreamDeckProfiles.FollowFolder, first.GetProperty("Name").GetString());
        var page = pages.Single(p => p.GetProperty("Name").GetString() == StreamDeckProfiles.FollowFolder);
        var actions = page.GetProperty("Controllers")[0].GetProperty("Actions").EnumerateObject().ToList();
        Assert.Equal(slots + 1, actions.Count);
        Assert.Equal("com.elgato.streamdeck.profile.backtoparent", actions.Single(a => a.Name == "0,0").Value.GetProperty("UUID").GetString());
        var keys = actions.Where(a => a.Name != "0,0").ToList();
        Assert.All(keys, a => Assert.Equal("com.nlebel.starcitizen.situation", a.Value.GetProperty("UUID").GetString()));
        var firstKey = actions.Single(a => a.Name == "1,0").Value.GetProperty("Settings");
        Assert.Equal("http://127.0.0.1:1/api/streamdeck/state", firstKey.GetProperty("stateUrl").GetString());
        Assert.Equal("flight", firstKey.GetProperty("fallback").GetString());
        Assert.Equal("ship/a", firstKey.GetProperty("situations").GetProperty("flight").GetProperty("label").GetString());
        Assert.Equal(JsonValueKind.Null, firstKey.GetProperty("situations").GetProperty("mining").ValueKind);
        var second = actions.Single(a => a.Name == "2,0").Value.GetProperty("Settings").GetProperty("situations");
        Assert.Equal("ship/b", second.GetProperty("mining").GetProperty("label").GetString());
        Assert.Equal("MINE", actions.Single(a => a.Name == "2,0").Value.GetProperty("Settings").GetProperty("tags").GetProperty("mining").GetString());
        Assert.Equal(columns - 1, keys.Count(a => a.Name.EndsWith(",0", StringComparison.Ordinal)));
    }

    [Fact]
    public void Without_a_follow_row_the_deck_has_no_follow_me_folder()
    {
        var commands = new List<DeckCommand> { Key("ship/a") };
        using var zip = new ZipArchive(new MemoryStream(StreamDeckProfiles.Build("15", commands, null)));
        Assert.DoesNotContain(zip.Entries, e => e.FullName.EndsWith("/manifest.json") && new StreamReader(e.Open()).ReadToEnd().Contains(StreamDeckProfiles.FollowFolder));
    }
}
