using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// The cockpit display's saved module sets (1.4.41): kept by the app so a
/// tablet wears one ticked at the desk, and tidied so a bad post cannot break
/// the page.
/// </summary>
public sealed class DisplayLayoutStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qw-display-layouts-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private static Dictionary<string, IReadOnlyList<string>> Sets(params (string Situation, string[] Modules)[] sets) =>
        sets.ToDictionary(s => s.Situation, s => (IReadOnlyList<string>)s.Modules);

    [Fact]
    public void A_saved_layout_is_there_after_a_restart_with_only_the_situations_changed()
    {
        new DisplayLayoutStore(_dir).Save([
            new DisplayLayout("Fight desk", Sets(("fight", ["picture", "protection", "target", "guns", "alerts"]), ("foot", []))),
        ]);

        var layout = Assert.Single(new DisplayLayoutStore(_dir).Layouts);
        Assert.Equal("Fight desk", layout.Name);
        Assert.Equal(["picture", "protection", "target", "guns", "alerts"], layout.Situations!["fight"]);
        // Everything unticked on foot is a choice, and is kept as one.
        Assert.Empty(layout.Situations["foot"]);
        // A situation never changed is not written, so it follows Quantum Wake's.
        Assert.False(layout.Situations.ContainsKey("cruise"));
    }

    [Fact]
    public void Unknown_situations_and_anything_that_is_not_a_plain_id_are_dropped()
    {
        var layout = Assert.Single(DisplayLayoutStore.Tidy([
            new DisplayLayout("  Tablet  ", Sets(
                ("cruise", ["head", "head", "Flight", "<script>", "quantum", "power-2", ""]),
                ("mining", ["head"]))),
        ]));

        Assert.Equal("Tablet", layout.Name);
        Assert.Equal(["head", "quantum", "power-2"], layout.Situations!["cruise"]);
        Assert.False(layout.Situations.ContainsKey("mining"));
    }

    [Fact]
    public void The_first_of_two_with_one_name_wins_and_nameless_ones_go()
    {
        var kept = DisplayLayoutStore.Tidy([
            new DisplayLayout("Desk", Sets(("fight", ["target"]))),
            new DisplayLayout("desk", Sets(("fight", ["guns"]))),
            new DisplayLayout("   ", Sets(("fight", ["power"]))),
            null,
        ]);

        var layout = Assert.Single(kept);
        Assert.Equal(["target"], layout.Situations!["fight"]);
    }

    [Fact]
    public void Nothing_posted_is_no_layouts_and_too_many_are_cut()
    {
        Assert.Empty(new DisplayLayoutStore(_dir).Save(null));
        var many = Enumerable.Range(0, DisplayLayoutStore.MaxLayouts + 5).Select(i => new DisplayLayout($"L{i}", null));
        Assert.Equal(DisplayLayoutStore.MaxLayouts, DisplayLayoutStore.Tidy(many).Count);
    }

    [Fact]
    public void An_unreadable_file_is_no_layouts_not_a_broken_start()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "display-layouts.json"), "{ not json");
        Assert.Empty(new DisplayLayoutStore(_dir).Layouts);
    }
}
