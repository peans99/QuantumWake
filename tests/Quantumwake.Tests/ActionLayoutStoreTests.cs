using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// The Actions page's saved grids (1.4.26): kept by the app so a tablet wears
/// one built at the desk, and tidied so a bad post cannot break the page.
/// </summary>
public sealed class ActionLayoutStoreTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qw-action-layouts-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (DirectoryNotFoundException) { }
    }

    private static Dictionary<string, ActionGrid> Decks(string deck, ActionGrid grid) => new() { [deck] = grid };

    [Fact]
    public void A_saved_grid_is_there_after_a_restart_gaps_and_all()
    {
        new ActionLayoutStore(_dir).Save([
            new ActionLayout("Desk", Decks("Ship Systems", new ActionGrid(3,
                ["preset/Flight/gear", "", "preset/Ship Systems/power", "", "lights/v_lights", ""],
                ["preset/Flight/gear", "preset/Ship Systems/power", "preset/Doors/open"]))),
        ]);

        var layout = Assert.Single(new ActionLayoutStore(_dir).Layouts);
        Assert.Equal("Desk", layout.Name);
        var grid = layout.Decks!["Ship Systems"];
        Assert.Equal(3, grid.Columns);
        Assert.Equal(["preset/Flight/gear", "", "preset/Ship Systems/power", "", "lights/v_lights", ""], grid.Cells);
        Assert.Equal(["preset/Flight/gear", "preset/Ship Systems/power", "preset/Doors/open"], grid.Seen);
    }

    /// <summary>
    /// A crash part-way through a save used to leave half a file, the next
    /// start read it as no layouts, and the first save after that wrote the
    /// empty list over it (1.4.54). The half is now kept beside, and a save
    /// is the whole file or the old one.
    /// </summary>
    [Fact]
    public void A_file_cut_short_is_set_aside_before_anything_writes_over_it()
    {
        new ActionLayoutStore(_dir).Save([new ActionLayout("Desk", Decks("Flight", new ActionGrid(2, ["a", "b"])))]);
        var path = Assert.Single(Directory.GetFiles(_dir));
        var whole = File.ReadAllText(path);
        File.WriteAllText(path, whole[..(whole.Length / 2)]);

        var store = new ActionLayoutStore(_dir);
        Assert.Empty(store.Layouts);
        store.Save([new ActionLayout("Phone", Decks("Flight", new ActionGrid(2, ["b", "a"])))]);

        Assert.Equal(whole[..(whole.Length / 2)], File.ReadAllText(path + ".unreadable"));
        Assert.Equal("Phone", Assert.Single(new ActionLayoutStore(_dir).Layouts).Name);
        // Written beside and moved over: nothing of the writing is left behind.
        Assert.False(File.Exists(path + ".tmp"));
    }

    [Fact]
    public void Empty_rows_at_the_end_go_but_a_gap_inside_stays()
    {
        var grid = Assert.Single(ActionLayoutStore.Tidy([
            new ActionLayout("Phone", Decks("Flight", new ActionGrid(2, ["a", "", "", "b", "", "", "", ""]))),
        ])).Decks!["Flight"];

        Assert.Equal(["a", "", "", "b"], grid.Cells);
    }

    [Fact]
    public void A_key_stands_once_and_the_width_stays_drawable()
    {
        var grid = Assert.Single(ActionLayoutStore.Tidy([
            new ActionLayout("Odd", Decks("Flight", new ActionGrid(40, ["a", "a", "b\nc", "c"]))),
        ])).Decks!["Flight"];

        Assert.Equal(ActionLayoutStore.MaxColumns, grid.Columns);
        Assert.Equal(["a", "", "", "c"], grid.Cells.Take(4));
        Assert.Equal(ActionLayoutStore.MinColumns, Assert.Single(ActionLayoutStore.Tidy([new ActionLayout("Thin", Decks("x", new ActionGrid(1, ["a"])))])).Decks!["x"].Columns);
    }

    [Fact]
    public void Names_are_trimmed_and_the_first_of_two_with_one_name_wins()
    {
        var kept = ActionLayoutStore.Tidy([
            new ActionLayout("  Tablet ", Decks("Flight", new ActionGrid(3, ["a"]))),
            new ActionLayout("tablet", Decks("Combat", new ActionGrid(3, ["b"]))),
            new ActionLayout("   ", null),
        ]);

        var layout = Assert.Single(kept);
        Assert.Equal("Tablet", layout.Name);
        Assert.Equal(["Flight"], layout.Decks!.Keys);
    }

    [Fact]
    public void Nothing_posted_is_no_layouts_and_too_many_are_cut()
    {
        Assert.Empty(new ActionLayoutStore(_dir).Save(null));
        var many = Enumerable.Range(0, 40).Select(i => new ActionLayout($"L{i}", null)).ToList();
        Assert.Equal(ActionLayoutStore.MaxLayouts, ActionLayoutStore.Tidy(many).Count);
    }

    [Fact]
    public void An_unreadable_file_is_no_layouts_rather_than_a_broken_start()
    {
        Directory.CreateDirectory(_dir);
        File.WriteAllText(Path.Combine(_dir, "action-layouts.json"), "{ not json");

        Assert.Empty(new ActionLayoutStore(_dir).Layouts);
    }

    /// <summary>
    /// Folders of his own (1.4.39) go with the grids, so a tablet wearing the
    /// layout sees them too; a suggestion's copy remembers which of the app's
    /// folders it keeps, and an older layout keeps them all.
    /// </summary>
    [Fact]
    public void Folders_of_his_own_and_the_folders_kept_beside_them_are_there_after_a_restart()
    {
        new ActionLayoutStore(_dir).Save([
            new ActionLayout("My dogfight", Decks("section:Fight", new ActionGrid(4, ["preset/Combat/decoy"])),
                [new DeckSection("Fight", "combat", "", ["preset/Combat/decoy", "live/decoys"], ["combat"]),
                 new DeckSection("Fight", "flight", "", ["preset/Flight/gear"]),
                 new DeckSection("Spares", "nonsense", "Fight", ["preset/Combat/decoy", "preset/Combat/noise"])],
                ["Power", "Shields", "Power"], "fight"),
            new ActionLayout("Old", null),
        ]);

        var layouts = new ActionLayoutStore(_dir).Layouts;
        var mine = layouts[0];
        Assert.Equal(["Fight", "Spares"], mine.Sections!.Select(s => s.Name));
        Assert.Equal(["combat"], mine.Sections![0].Follow);
        // A key stands in one folder; a picture not on the list is the plain one.
        Assert.Equal(["preset/Combat/noise"], mine.Sections![1].Keys);
        Assert.Equal("command", mine.Sections![1].Look);
        Assert.Equal("Fight", mine.Sections![1].Parent);
        Assert.Equal(["Power", "Shields"], mine.Keep);
        Assert.Equal("fight", mine.From);
        Assert.Null(layouts[1].Keep);
        Assert.Empty(layouts[1].Sections!);
    }

    /// <summary>
    /// A folder's category (1.4.46) is kept with the layout; one saved before
    /// categories, or with one not on the list, belongs to its picture's.
    /// </summary>
    [Fact]
    public void A_folders_category_is_kept_and_one_saved_without_takes_its_pictures()
    {
        new ActionLayoutStore(_dir).Save([
            new ActionLayout("Rocks", null, [
                new DeckSection("Scanning", "scan", "", ["preset/Scan/ping"], Category: "mining"),
                new DeckSection("Older", "shield", "", ["preset/Flight/power_shields"]),
                new DeckSection("Chatter", "radio", "", [], Category: "comms")]),
        ]);

        var sections = new ActionLayoutStore(_dir).Layouts[0].Sections!;
        Assert.Equal(["mining", "systems", "flying"], sections.Select(s => s.Category));
        Assert.Equal(["scan", "shield", "radio"], sections.Select(s => s.Look));
    }
}
