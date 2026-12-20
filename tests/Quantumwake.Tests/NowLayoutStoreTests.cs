using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// The Now page's saved layouts (1.4.13): kept by the app so a second screen
/// or a tablet has them, and tidied so a bad post cannot break the page.
/// </summary>
public sealed class NowLayoutStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qw-now-layouts-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    [Fact]
    public void A_saved_layout_is_there_after_a_restart()
    {
        new NowLayoutStore(_dir).Save([
            new NowLayout("Mining", ["contract", "panel", "fracture", "refinery", "feed"], ["feed"], "mining", new Dictionary<string, string> { ["panel"] = "flat" }),
        ]);

        var layout = Assert.Single(new NowLayoutStore(_dir).Layouts);
        Assert.Equal("Mining", layout.Name);
        Assert.Equal(["contract", "panel", "fracture", "refinery", "feed"], layout.Cards);
        Assert.Equal(["feed"], layout.Hidden);
        Assert.Equal("mining", layout.Use);
        Assert.Equal("flat", layout.Variants!["panel"]);
    }

    [Fact]
    public void Names_are_trimmed_and_the_first_of_two_with_one_name_wins()
    {
        var kept = NowLayoutStore.Tidy([
            new NowLayout("  Flying ", ["panel"], []),
            new NowLayout("flying", ["feed"], []),
            new NowLayout("   ", ["panel"], []),
        ]);

        var layout = Assert.Single(kept);
        Assert.Equal("Flying", layout.Name);
        Assert.Equal(["panel"], layout.Cards);
    }

    [Fact]
    public void Only_cards_named_as_the_page_names_them_and_known_situations_are_kept()
    {
        var layout = Assert.Single(NowLayoutStore.Tidy([
            new NowLayout("Odd", ["panel", "<script>", "Panel", "panel", "gauges-flight"], ["gauges-flight", "not-in-cards"], "dancing",
                new Dictionary<string, string> { ["panel"] = "3d", ["ghost"] = "flat", ["feed"] = "x y" }),
        ]));

        Assert.Equal(["panel", "gauges-flight"], layout.Cards);
        Assert.Equal(["gauges-flight"], layout.Hidden);
        Assert.Equal("", layout.Use);
        Assert.Equal(["panel"], layout.Variants!.Keys);
    }

    [Fact]
    public void Nothing_posted_is_no_layouts_and_too_many_are_cut()
    {
        Assert.Empty(new NowLayoutStore(_dir).Save(null));
        var many = Enumerable.Range(0, 40).Select(i => new NowLayout($"L{i}", ["panel"], [])).ToList();
        Assert.Equal(NowLayoutStore.MaxLayouts, NowLayoutStore.Tidy(many).Count);
    }

    [Fact]
    public void An_unreadable_file_is_no_layouts_rather_than_a_broken_start()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "now-layouts.json"), "{ not json");

        Assert.Empty(new NowLayoutStore(_dir).Layouts);
    }
}
