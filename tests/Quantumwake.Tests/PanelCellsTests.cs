using System.Text.Json;
using System.Text.RegularExpressions;
using Quantumwake.Overlay;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// A Cockpit window of several widgets, as the shell saves it: the rules of
/// the grid, the file there and back, the file as 1.4.87 left it, and that
/// what is in a window can change without the window being made again.
/// </summary>
public class PanelCellsTests
{
    private static readonly DisplayCell Flight = new("flight", 0, 0, 12, 24), Map = new("map", 12, 0, 12, 24);

    private static WidgetWindow Panel(string id, params DisplayCell[] cells) => new()
    {
        Id = id, Widget = "panel", Cells = PanelCells.Of(cells), Monitor = "main", MonitorWidth = 1920, MonitorHeight = 1080, X = 10, Y = 20, Width = 960, Height = 540
    };

    private static WidgetLayouts One(params WidgetWindow[] windows) => new("Mine", [new("Mine", windows)]);

    [Fact]
    public void A_list_is_tidied_rather_than_refused()
    {
        // The list CockpitBuilderTests gives the page, and its answer.
        var tidy = PanelCells.Of([
            new("flight", -4, 0, 8, 12), new("flight", 12, 0, 8, 8), new("warp-core", 20, 0, 4, 4), new("full", 0, 0, 24, 24),
            new("map", 20, 20, 10, 10), new("head", 6, 6, 6, 6), new("guns", 0, 20, 0, 0), null]);
        Assert.Equal([new("flight", 0, 0, 8, 12), new("warp-core", 20, 0, 4, 4), new("map", 14, 14, 10, 10), new("guns", 0, 20, 3, 2)], tidy);
        Assert.Empty(PanelCells.Of(null));
        Assert.Empty(PanelCells.Of([new("panel", 0, 0, 24, 24)]));
    }

    [Fact]
    public void The_grid_is_the_pages_grid()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        var page = File.ReadAllText(Path.Combine(dir!.FullName, "web", "panel-core.js"));
        var grid = Regex.Match(page, @"GRID = \{ columns: (\d+), rows: (\d+), minW: (\d+), minH: (\d+) \}");
        Assert.Equal(new[] { PanelCells.Columns, PanelCells.Rows, PanelCells.MinWidth, PanelCells.MinHeight }, Enumerable.Range(1, 4).Select(i => int.Parse(grid.Groups[i].Value)));
        Assert.Equal(PanelCells.Most, int.Parse(Regex.Match(page, @"MOST = (\d+)").Groups[1].Value));
    }

    [Fact]
    public void What_a_window_holds_survives_the_file_and_compares_by_what_it_is()
    {
        var saved = One(Panel("w1", Flight, Map), Panel("w2"));
        var read = WidgetLayouts.Parse(saved.ToJson())!;
        Assert.Equal(saved.Worn.Windows, read.Worn.Windows);
        Assert.Equal([Flight, Map], read.Worn.Windows[0].Cells!);
        Assert.Empty(read.Worn.Windows[1].Cells!);
        Assert.NotEqual(Panel("w1", Flight), Panel("w1", Map));
        Assert.Equal(Panel("w1", Flight, Map).GetHashCode(), Panel("w1", Flight, Map).GetHashCode());
    }

    [Fact]
    public void A_file_from_before_there_were_panels_loads_as_it_was_and_says_nothing_of_them()
    {
        // As 1.4.87 writes one.
        const string old = """
            { "current": "Second screen", "lastSeparate": "Second screen", "layouts": [ { "name": "Second screen", "windows": [
              { "id": "w3", "widget": "quantum", "monitor": "main", "monitorWidth": 1920, "monitorHeight": 1080, "scale": 1, "x": 1000, "y": 120, "width": 420, "height": 180,
                "seeThrough": true, "opacity": 90, "pinned": true, "onlyWhenActive": true, "still": false },
              { "id": "w4", "widget": "full", "monitor": "main", "monitorWidth": 1920, "monitorHeight": 1080, "scale": 1, "x": 0, "y": 0, "width": 1280, "height": 720,
                "seeThrough": false, "opacity": 100, "pinned": false, "onlyWhenActive": false, "still": true } ] } ] }
            """;
        var read = WidgetLayouts.Parse(old)!;
        Assert.Equal([("w3", "quantum", 1000, 90, true), ("w4", "full", 0, 100, false)], read.Worn.Windows.Select(w => (w.Id, w.Widget, w.X, w.Opacity, w.Pinned)));
        Assert.All(read.Worn.Windows, w => Assert.Null(w.Cells));
        Assert.DoesNotContain("cells", read.ToJson());
    }

    [Fact]
    public void A_cell_nobody_can_read_does_not_cost_the_others()
    {
        var read = WidgetLayouts.Parse("""
            { "current": "Mine", "layouts": [ { "name": "Mine", "windows": [
              { "id": "w1", "widget": "panel", "width": 960, "height": 540, "cells": [
                { "widget": "flight", "x": 0, "y": 0, "w": 12, "h": 24 }, { "widget": "map", "x": "left", "y": 0, "w": 12, "h": 24 }, 7, null,
                { "widget": 5 }, { "widget": "guns", "x": 1.5, "y": 0, "w": 4, "h": 4 }, { "widget": "target", "x": 12, "y": 0, "w": 12, "h": 12 } ] },
              { "id": "w2", "widget": "panel", "width": 960, "height": 540, "cells": "none" },
              { "id": "w3", "widget": "panel", "width": 10, "height": 10 },
              { "id": "w4", "widget": "head", "width": 520, "height": 120, "cells": [ { "widget": "map", "x": 0, "y": 0, "w": 12, "h": 24 } ] } ] } ] }
            """)!;
        Assert.Equal(["flight", "target"], read.Worn.Windows[0].Cells!.Select(c => c.Widget));
        Assert.Empty(read.Worn.Windows[1].Cells!);
        // A panel always has a list, and its least size; a window of one widget never has one.
        Assert.Equal((0, 160, 60), (read.Worn.Windows[2].Cells!.Count, read.Worn.Windows[2].Width, read.Worn.Windows[2].Height));
        Assert.Null(read.Worn.Windows[3].Cells);
    }

    /// <summary>
    /// Keys are to stand beside the readings. A file the version with keys
    /// wrote, loaded and saved by this one, still has them.
    /// </summary>
    [Fact]
    public void What_a_later_version_put_in_a_window_is_still_there_after_this_one()
    {
        DisplayCell key = new("key:spaceship_power/v_power_toggle", 12, 0, 6, 6), folder = new("section:My guns", 18, 0, 6, 6);
        var window = WidgetLayouts.Parse(One(Panel("w1", key, Flight, folder)).ToJson())!.Worn.Windows[0];
        Assert.Equal([key, Flight, folder], window.Cells!);
        Assert.Equal("Flight and 2 more", DisplayWidgets.NameOf(window));
        Assert.Equal("Something newer", DisplayWidgets.NameOf(Panel("w2", folder)));
        Assert.Empty(PanelCells.Of([new("", 0, 0, 4, 4), new("a\nb", 0, 0, 4, 4), new(new string('k', 129), 0, 0, 4, 4)]));
    }

    /// <summary>
    /// A window of keys (1.4.89) is counted rather than named, and is the one
    /// kind that must go on taking clicks when it is pinned.
    /// </summary>
    [Fact]
    public void A_window_with_keys_in_it_says_so()
    {
        // Beside the flight widget, which has the left half: what overlaps is left out.
        DisplayCell gear = new("key:preset/Flight/gear", 12, 0, 4, 6), lights = new("key:preset/Flight/lights", 16, 0, 4, 6), later = new("section:My guns", 20, 0, 4, 6);
        Assert.True(Panel("w1", Flight, gear).Cells!.HasKeys);
        Assert.False(Panel("w1", Flight, later).Cells!.HasKeys);
        Assert.False(PanelCells.Empty.HasKeys);
        // The word alone names no key.
        Assert.False(PanelCells.IsKey("key:"));
        Assert.Equal(["1 key", "2 keys", "2 keys and 1 more", "Flight and 2 more"],
            new[] { Panel("w1", gear), Panel("w2", gear, lights), Panel("w3", gear, later, lights), Panel("w4", gear, Flight, lights) }.Select(DisplayWidgets.NameOf));
    }

    [Fact]
    public void Only_what_is_in_it_changing_never_makes_the_window_again()
    {
        var open = new[] { Panel("w1", Flight, Map), Panel("w2", Flight), new WidgetWindow { Id = "w3", Widget = "flight" } };
        var changes = WidgetLayouts.Compare(open, [Panel("w1", Map), Panel("w2", Flight), Panel("w3", Flight, Map)]);
        Assert.Equal(["w1"], changes.Change.Select(w => w.Id));
        // A window of one widget is another page, so the first time it is.
        Assert.Equal(["w3"], changes.Rebuild.Select(w => w.Id));
        Assert.Empty(changes.Open);
        Assert.Empty(changes.Close);
    }

    [Fact]
    public void A_window_is_called_by_what_was_put_in_it_first()
    {
        Assert.Equal(["Flight and 1 more", "3D map", "Empty window", "Headline"],
            new[] { Panel("w1", Flight, Map), Panel("w2", Map), Panel("w3"), new WidgetWindow { Widget = "head" } }.Select(DisplayWidgets.NameOf));
    }

    [Fact]
    public void The_page_is_sent_cells_by_the_names_it_reads()
    {
        Assert.Equal("""{"type":"qw-cells","cells":[{"widget":"flight","x":0,"y":0,"w":12,"h":24}]}""",
            JsonSerializer.Serialize(new { type = "qw-cells", cells = PanelCells.Of([Flight]) }, JsonSerializerOptions.Web));
        Assert.Equal([Flight], JsonSerializer.Deserialize<DisplayWidgetChange>("""{ "cells": [{ "widget": "flight", "x": 0, "y": 0, "w": 12, "h": 24 }] }""", JsonSerializerOptions.Web)!.Cells!);
    }
}
