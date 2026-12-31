using System.Text.Json;
using Quantumwake.Overlay;

namespace Quantumwake.Tests;

/// <summary>
/// The cockpit display's named sets of windows: the file, the one window
/// carried over from 1.4.84, and what switching from one to another opens,
/// closes and moves.
/// </summary>
public class WidgetLayoutsTests
{
    private static readonly WidgetScreen Main = new("main", new(0, 0, 3440, 1440), new(0, 0, 3440, 1392), true, 1);
    private static readonly WidgetScreen Side = new("side", new(3440, 374, 1920, 1080), new(3440, 374, 1920, 1032), false, 1);
    private static readonly WidgetScreen[] Desk = [Main, Side];

    private static WidgetWindow Window(string id, string widget, int x = 0, bool seeThrough = false) => new()
    {
        Id = id, Widget = widget, Monitor = "main", MonitorWidth = 3440, MonitorHeight = 1440, X = x, Y = 20, Width = 400, Height = 260, SeeThrough = seeThrough
    };

    private static WidgetLayouts Two() => new("Over the game",
    [
        new("Second screen", [Window("w1", "full"), Window("w2", "map", 500)]),
        new("Over the game", [Window("w2", "map", 900), Window("w3", "quantum", seeThrough: true) with { Pinned = true, OnlyWhenActive = true, Opacity = 75 }]),
    ]);

    [Fact]
    public void Everything_about_every_window_survives_the_file()
    {
        var saved = Two();
        var read = WidgetLayouts.Parse(saved.ToJson())!;

        Assert.Equal("Over the game", read.Current);
        Assert.Equal(saved.Layouts.Select(l => l.Name), read.Layouts.Select(l => l.Name));
        Assert.Equal(saved.Layouts.SelectMany(l => l.Windows), read.Layouts.SelectMany(l => l.Windows));
    }

    // Migration from the one window of 1.4.18 to 1.4.84.

    [Fact]
    public void The_one_display_of_before_becomes_one_window_where_it_was_and_as_it_was()
    {
        var settings = JsonSerializer.Deserialize<Settings>(
            """{ "ShowOverlay": false, "ShowDisplay": true, "DisplayOpacity": 75, "DisplaySeeThrough": true }""")!;
        var layouts = WidgetLayouts.Migrate(settings, new DisplayGeometry(3540, 474, 1000, 600), Desk);

        Assert.Equal("Cockpit display", layouts.Current);
        var window = Assert.Single(Assert.Single(layouts.Layouts).Windows);
        Assert.Equal(("full", true, 75, false, false), (window.Widget, window.SeeThrough, window.Opacity, window.Pinned, window.OnlyWhenActive));
        Assert.Equal((new PixelRect(3540, 474, 1000, 600), false), WidgetPlace.Resolve(window, Desk));
        Assert.True(settings.ShowDisplay);
    }

    [Fact]
    public void A_place_in_the_old_units_is_turned_into_pixels()
    {
        WidgetScreen[] desk = [Main with { Scale = 1.5 }];
        var window = WidgetLayouts.Migrate(new Settings(), new DisplayGeometry(100, 200, 800, 450), desk).Worn.Windows[0];

        Assert.Equal((150, 300, 1200, 675, 1.5), (window.X, window.Y, window.Width, window.Height, window.Scale));
        Assert.Equal(new PixelRect(150, 300, 1200, 675), WidgetPlace.Resolve(window, desk).Rect);
    }

    [Fact]
    public void Never_shown_or_left_on_a_monitor_since_gone_it_opens_in_the_middle_as_it_did()
    {
        foreach (var geometry in new[] { null, new DisplayGeometry(9000, 0, 1000, 600) })
        {
            var window = WidgetLayouts.Migrate(new Settings(), geometry, Desk).Worn.Windows[0];
            Assert.Equal("", window.Monitor);
            Assert.Equal(new PixelRect(1080, 336, 1280, 720), WidgetPlace.Resolve(window, Desk).Rect);
        }
    }

    [Fact]
    public void An_older_version_finds_the_settings_it_knows()
    {
        // What it deserialises by default: properties by exact name, unknown
        // ones passed over.
        var json = JsonSerializer.Serialize(new Settings { ShowDisplay = true, DisplayOpacity = 60, DisplaySeeThrough = true });
        var old = JsonDocument.Parse(json).RootElement;

        Assert.Equal((true, 60, true), (old.GetProperty("ShowDisplay").GetBoolean(), old.GetProperty("DisplayOpacity").GetInt32(), old.GetProperty("DisplaySeeThrough").GetBoolean()));
        Assert.Equal(4, old.EnumerateObject().Count());
        Assert.Equal(new Settings(), JsonSerializer.Deserialize<Settings>("""{ "Widgets": [1, 2] }"""));
    }

    // The file as it may be found.

    [Fact]
    public void One_window_nobody_can_read_does_not_cost_the_others()
    {
        var read = WidgetLayouts.Parse("""
            { "current": "gone", "layouts": [
              { "name": " Desk ", "windows": [
                { "id": "w1", "widget": "warp-core", "monitor": "main", "width": 300, "height": 200 },
                { "id": "../x", "widget": "head", "monitor": "main", "width": 300, "height": 200 },
                { "id": "w2", "widget": "head", "monitor": "main", "width": 5, "height": 5, "opacity": 900, "scale": 0, "later": true },
                { "id": "w2", "widget": "map" },
                null ] },
              { "name": "desk", "windows": [] },
              { "name": "", "windows": [] },
              { "name": "Bare" } ] }
            """)!;

        Assert.Equal(["Desk", "Bare"], read.Layouts.Select(l => l.Name));
        Assert.Equal("Desk", read.Current);
        var window = Assert.Single(read.Worn.Windows);
        Assert.Equal(("w2", "head", 200, 60, 100, 1.0), (window.Id, window.Widget, window.Width, window.Height, window.Opacity, window.Scale));
        Assert.Empty(read.Layouts[1].Windows);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("{}")]
    [InlineData("""{ "layouts": [] }""")]
    public void A_file_with_no_layout_in_it_is_none(string json) => Assert.Null(WidgetLayouts.Parse(json));

    [Fact]
    public void Half_a_file_is_said_to_be_one_so_it_can_be_kept_beside() =>
        Assert.Throws<JsonException>(() => WidgetLayouts.Parse(Two().ToJson()[..80]));

    // Changing them.

    [Fact]
    public void Saving_under_a_new_name_copies_the_windows_and_wears_the_copy()
    {
        var saved = Two().SaveAs("  Mining ")!;
        Assert.Equal("Mining", saved.Current);
        Assert.Equal(3, saved.Layouts.Length);

        // From here a change is the copy's.
        var changed = saved.Without("w3");
        Assert.Single(changed.Worn.Windows);
        Assert.Equal(2, changed.Switch("over the GAME")!.Worn.Windows.Length);
        Assert.Null(changed.Switch("nowhere"));
    }

    [Fact]
    public void Saving_over_a_name_there_is_replaces_that_one()
    {
        var saved = Two().SaveAs("second screen")!;
        Assert.Equal("Second screen", saved.Current);
        Assert.Equal(2, saved.Layouts.Length);
        Assert.Equal(["w2", "w3"], saved.Worn.Windows.Select(w => w.Id));
        Assert.Null(Two().SaveAs("   "));
    }

    [Fact]
    public void Deleting_the_worn_layout_hands_over_and_the_only_one_stays()
    {
        var left = Two().Delete("Over the game")!;
        Assert.Equal("Second screen", left.Current);
        Assert.Null(left.Delete("Second screen"));
        Assert.Equal("Over the game", Two().Delete("Second screen")!.Current);
        Assert.Null(Two().Delete("nowhere"));
    }

    [Fact]
    public void A_new_window_never_takes_an_id_another_layout_uses() => Assert.Equal("w4", Two().NextId());

    // From one set of windows to another.

    [Fact]
    public void Switching_closes_opens_and_moves_only_what_differs()
    {
        var layouts = Two();
        var changes = WidgetLayouts.Compare(layouts.Layouts[0].Windows, layouts.Layouts[1].Windows);

        Assert.Equal(["w1"], changes.Close);
        Assert.Equal(["w3"], changes.Open.Select(w => w.Id));
        // The same map in both: moved, its page left running.
        Assert.Equal([("w2", 900)], changes.Change.Select(w => (w.Id, w.X)));
        Assert.Empty(changes.Rebuild);
    }

    [Fact]
    public void Only_the_build_and_the_widget_make_a_window_over_again()
    {
        var open = new[] { Window("w1", "head"), Window("w2", "head"), Window("w3", "head"), Window("w4", "head") };
        var changes = WidgetLayouts.Compare(open,
            [open[0] with { SeeThrough = true }, open[1] with { Pinned = true }, open[2] with { Widget = "map" }, open[3]]);

        Assert.Equal(["w1", "w3"], changes.Rebuild.Select(w => w.Id));
        Assert.Equal(["w2"], changes.Change.Select(w => w.Id));
        Assert.Empty(changes.Open);
        Assert.Empty(changes.Close);
    }

    // The table of widgets.

    [Fact]
    public void Every_widget_has_its_own_id_a_name_and_a_size_it_can_be_sized_down_from()
    {
        Assert.Equal(["full", "head", "contract", "flight", "quantum", "picture", "protection", "body", "suit", "gauges", "alerts", "target", "guns", "power", "map"],
            DisplayWidgets.All.Select(w => w.Id));
        Assert.All(DisplayWidgets.All, w =>
        {
            Assert.False(string.IsNullOrWhiteSpace(w.Name));
            Assert.InRange(w.MinWidth, 100, w.Width - 1);
            Assert.InRange(w.MinHeight, 40, w.Height - 1);
        });
        Assert.Null(DisplayWidgets.Find("warp-core"));
    }

    /// <summary>
    /// The shell needs a widget's name and size before its page has loaded, so
    /// it keeps a copy of the page's table. Two copies drift: the page was
    /// retuned from its renders (suit 100 high, lamps 360 by 104) while the
    /// shell still held the first guesses, and a window opened at a size its
    /// page was never drawn for.
    /// </summary>
    [Fact]
    public void The_shells_table_is_the_pages_table()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        var page = File.ReadAllText(Path.Combine(dir!.FullName, "web", "display-core.js"));
        var rows = System.Text.RegularExpressions.Regex.Matches(page,
            @"\{ id: '(\w+)', name: '([^']+)', about: '[^\n]*?', w: (\d+), h: (\d+), minW: (\d+), minH: (\d+), aspect:");
        Assert.Equal(DisplayWidgets.All.Select(w => $"{w.Id}|{w.Name}|{w.Width}|{w.Height}|{w.MinWidth}|{w.MinHeight}"),
            rows.Select(m => string.Join("|", Enumerable.Range(1, 6).Select(i => m.Groups[i].Value))));
    }
}
