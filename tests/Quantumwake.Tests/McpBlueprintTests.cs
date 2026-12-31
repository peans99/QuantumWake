using System.Text.Json;
using System.Text.Json.Nodes;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// Blueprints for an assistant, by category (1.4.72): "the mcp need to be
/// improve around blueprint and if we can return them by categories"
/// (Nicolas, 2026-12-30).
/// </summary>
public class McpBlueprintTests
{
    private static JsonObject Bp(string name, string category, string part, string[] materials, bool owned = false,
        bool everyone = false, int size = 1, int grade = 1, int ways = 1, string? weight = null) => new()
    {
        ["output"] = name, ["outputClass"] = name.Replace(' ', '_').ToLowerInvariant(), ["kind"] = "creation",
        ["category"] = category, ["part"] = part, ["weight"] = weight, ["size"] = size, ["grade"] = grade,
        ["materials"] = new JsonArray([.. materials.Select(m => (JsonNode)JsonValue.Create(m)!)]),
        ["craftSeconds"] = 95, ["owned"] = owned, ["default"] = everyone, ["ways"] = ways,
        ["receivedAt"] = owned ? "2026-12-01T00:00:00Z" : null,
    };

    // Through text, as it arrives over the app's own API.
    private static JsonArray Catalogue() => (JsonArray)JsonNode.Parse(new JsonArray(
        Bp("Antium Helmet", "armour", "Helmet", ["Aslarite 0.02 SCU"], weight: "Heavy"),
        Bp("Antium Helmet Jet", "armour", "Helmet", ["Aslarite 0.02 SCU"], owned: true, weight: "Heavy"),
        Bp("Geist Armor Arms", "armour", "Arms", ["Iron 0.01 SCU"], ways: 0, weight: "Light"),
        Bp("S-38 Pistol", "personal-weapons", "Pistol", ["Iron 0.01 SCU"], everyone: true, ways: 0),
        Bp("HeatSink", "ship-components", "Cooler", ["Copper 0.1 SCU"], owned: true, size: 2, grade: 3),
        Bp("INK", "ship-components", "Shield", ["Agricium 0.1 SCU"], size: 1)).ToJsonString())!;

    private static JsonObject Ask(object args, bool yours = true) =>
        McpTools.BlueprintsBy(Catalogue(), JsonSerializer.SerializeToElement(args), yours);

    private static string[] Names(JsonObject answer) =>
        [.. answer["categories"]!.AsArray().SelectMany(c => c!["blueprints"]!.AsArray()).Select(b => b!["name"]!.GetValue<string>())];

    [Fact]
    public void Asked_for_nothing_it_gives_the_categories_and_not_the_blueprints()
    {
        var answer = Ask(new { });

        Assert.Equal(6, answer["found"]!.GetValue<int>());
        var armour = answer["categories"]![0]!;
        Assert.Equal("Armour", armour["title"]!.GetValue<string>());
        Assert.Equal(3, armour["found"]!.GetValue<int>());
        Assert.Equal(1, armour["held"]!.GetValue<int>());
        Assert.Equal(2, armour["kinds"]!["Helmet"]!.GetValue<int>());
        Assert.Null(armour["blueprints"]);
        // A shelf with nothing on it is not listed.
        Assert.Equal(3, answer["categories"]!.AsArray().Count);
    }

    [Fact]
    public void A_category_lists_its_own_with_the_pilots_first()
    {
        Assert.Equal(["Antium Helmet Jet", "Geist Armor Arms", "Antium Helmet"], Names(Ask(new { category = "armour" })));

        var cooler = Ask(new { category = "ship-components", kind = "cooler" })["categories"]![0]!["blueprints"]![0]!;
        Assert.Equal("C", cooler["grade"]!.GetValue<string>());
        Assert.Equal(2, cooler["size"]!.GetValue<double>());
        Assert.True(cooler["held"]!.GetValue<bool>());
    }

    [Fact]
    public void Filters_work_together_and_across_categories()
    {
        Assert.Equal(["Geist Armor Arms", "S-38 Pistol"], Names(Ask(new { material = "iron" })));
        Assert.Equal(["Antium Helmet"], Names(Ask(new { query = "helmet antium", holding = "missing" })));
        Assert.Equal(["Geist Armor Arms"], Names(Ask(new { kind = "light" })));
        Assert.Equal(["Antium Helmet Jet", "Antium Helmet", "HeatSink", "INK"], Names(Ask(new { earnable = true })));
        // What everyone starts with is held, never missing.
        Assert.Contains("S-38 Pistol", Names(Ask(new { holding = "held" })));
        Assert.DoesNotContain("S-38 Pistol", Names(Ask(new { holding = "missing" })));
    }

    [Fact]
    public void Pages_reach_every_blueprint_in_a_category()
    {
        var first = Ask(new { category = "armour", limit = 2 });
        Assert.Equal(1, first["categories"]![0]!["more"]!.GetValue<int>());
        Assert.Equal(["Antium Helmet"], Names(Ask(new { category = "armour", limit = 2, skip = 2 })));
    }

    [Fact]
    public void With_contracts_closed_nothing_says_what_the_pilot_holds()
    {
        var answer = Ask(new { category = "armour" }, yours: false);

        Assert.DoesNotContain("held", answer.ToJsonString());
        // Nor does the order: theirs came first when it could be told.
        Assert.Equal(["Geist Armor Arms", "Antium Helmet", "Antium Helmet Jet"], Names(answer));
        Assert.Throws<McpToolException>(() => Ask(new { holding = "held" }, yours: false));
    }

    [Fact]
    public void A_wrong_category_is_told_the_right_ones() =>
        Assert.Contains("ship-components", Assert.Throws<McpToolException>(() => Ask(new { category = "coolers" })).Message);

    [Fact]
    public void One_blueprint_is_found_by_id_name_or_words_and_several_are_a_question()
    {
        var all = Catalogue().OfType<JsonObject>().ToList();

        Assert.Equal("INK", McpTools.BlueprintCalled(all, "ink")["output"]!.GetValue<string>());
        Assert.Equal("Antium Helmet", McpTools.BlueprintCalled(all, "Antium Helmet")["output"]!.GetValue<string>());
        Assert.Equal("Geist Armor Arms", McpTools.BlueprintCalled(all, "geist arms")["output"]!.GetValue<string>());
        Assert.Contains("Antium Helmet Jet", Assert.Throws<McpToolException>(() => McpTools.BlueprintCalled(all, "antium")).Message);
        Assert.Throws<McpToolException>(() => McpTools.BlueprintCalled(all, "Polaris"));
    }

    [Theory]
    [InlineData("Char_Armor_Torso", "Heavy", "Antium Core", "qrt_core", "armour", "Core", "Heavy")]
    [InlineData("Char_Armor_Helmet", "Helmet", "A23 Flight Helmet", "cds_helmet", "armour", "Helmet", null)]
    [InlineData("Char_Clothing_Feet", "Light", "Spettro Shoes", "hdtc_shoes", "clothing", "Clothing", null)]
    [InlineData("WeaponPersonal", "Medium", "Zenith Laser Sniper Rifle", "volt_sniper", "personal-weapons", "Sniper rifle", null)]
    [InlineData("WeaponPersonal", "Gadget", "MaxLift Tractor Beam", "grin_tractor_01", "tractor-beams", "Hand-held", null)]
    [InlineData("SalvageHead", "", "SureGrip S3 Tractor Beam", "GRIN_TractorBeam_S3", "tractor-beams", "Ship", null)]
    [InlineData("WeaponAttachment", "Magazine", "ParaMed Refill", "crlf_medgun_vial_01", "magazines", "Magazine or refill", null)]
    [InlineData("WeaponAttachment", "IronSight", "PT1 (1x Holographic)", "behr_optics", "weapon-attachments", "Sight", null)]
    [InlineData("Container", "Cargo", "Argo Ore Pod", "Cargo_Pod", "mining", "Ore pod", null)]
    [InlineData("DockingCollar", "Fuel", "Harkin", "Fuel_Nozzle", "refuelling", "Nozzle", null)]
    [InlineData("SomethingNew", "", "Thing", "thing", "other", "Other", null)]
    public void A_recipe_goes_on_the_shelf_for_what_it_makes(
        string type, string sub, string name, string cls, string category, string part, string? weight)
    {
        Assert.Equal(new BlueprintCategory(category, part, weight), BlueprintCategory.Of(type, sub, name, cls));
        Assert.Contains(BlueprintCategory.All, c => c.Key == category);
    }

    /// <summary>Real toasts from one install, beside the recipes they used to mark by mistake.</summary>
    [Theory]
    [InlineData("HeatSink [S2C]", "HeatSink")]
    [InlineData("<EM3>Antium Helmet Jet [H*]</EM3> [H*]", "Antium Helmet Jet")]
    [InlineData("Mil/0/B Sens", "Sens")]
    [InlineData("Civ/3/A 7CA 'Nargun' [S3A] [S3A]", "7CA 'Nargun'")]
    [InlineData("Stoic Suppressor1 [*]", "Stoic Suppressor1")]
    [InlineData("Defiant", "Defiant Ballistic Repeater")]
    public void A_toast_stands_for_its_own_recipe_only(string toast, string recipe)
    {
        string[] outputs = ["HeatSink", "INK", "Antium Helmet", "Antium Helmet Jet", "Sens", "7CA 'Nargun'", "Stoic Suppressor1", "Defiant Ballistic Repeater"];

        Assert.Equal([recipe], LogLibrary.BlueprintsNamed(toast, outputs));
    }

    [Fact]
    public void Memory_is_given_back_once_a_burst_is_over_and_not_while_it_is_simply_in_use()
    {
        const long mb = 1L << 20;

        Assert.False(MemoryTidy.Due(1400 * mb, before: 900 * mb, ordinary: 500 * mb));
        Assert.True(MemoryTidy.Due(1400 * mb, before: 1400 * mb, ordinary: 500 * mb));
        Assert.False(MemoryTidy.Due(1400 * mb, before: 1400 * mb, ordinary: 1300 * mb));
    }
}
