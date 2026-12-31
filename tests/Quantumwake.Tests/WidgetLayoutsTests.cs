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

        Assert.Equal("One big cockpit", layouts.Current);
        Assert.True(layouts.IsOne);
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

    /// <summary>
    /// Whether the pilot is asked how the Cockpit should open, or keeps the
    /// window they have. Turning it on used to open the one big window
    /// whoever it was.
    /// </summary>
    [Fact]
    public void Only_a_pilot_who_never_had_the_display_is_asked_how_it_should_open()
    {
        var fresh = WidgetLayouts.First(new Settings { ShowOverlay = true }, null, Desk);
        Assert.True(fresh.Fresh);
        Assert.Empty(fresh.Worn.Windows);

        foreach (var (settings, place) in new (Settings, DisplayGeometry?)[]
                 {
                     (new() { ShowDisplay = true }, null), (new(), new(10, 10, 800, 500)),
                     (new() { DisplaySeeThrough = true }, null), (new() { DisplayOpacity = 60 }, null)
                 })
        {
            var kept = WidgetLayouts.First(settings, place, Desk);
            Assert.False(kept.Fresh);
            Assert.Equal("full", Assert.Single(kept.Worn.Windows).Widget);
        }
    }

    [Fact]
    public void The_first_widget_of_a_new_pilot_is_a_layout_of_separate_widgets()
    {
        var first = WidgetLayouts.Untouched.With(Window("w1", "flight"));
        Assert.False(first.Fresh);
        Assert.False(first.IsOne);
        Assert.Equal("Separate widgets", first.Current);

        // Something made for them takes the empty one's place.
        var put = WidgetLayouts.Untouched.Put("Flight deck", [Window("", "flight"), Window("", "alerts")])!;
        Assert.Equal(["Flight deck"], put.Layouts.Select(l => l.Name));
        Assert.Equal(["w1", "w2"], put.Worn.Windows.Select(w => w.Id));
    }

    [Fact]
    public void One_big_cockpit_and_separate_widgets_each_stay_as_they_were_left()
    {
        var one = WidgetLayouts.First(new Settings { ShowDisplay = true }, new(100, 100, 900, 506), Desk);
        Assert.Null(one.Back(false));
        var apart = one.Put(one.Free(WidgetLayouts.SeparateName), [Window("", "head"), Window("", "map", 500)])!;
        // Moved, one closed, one added: the pilot's own arrangement by now.
        apart = apart.With(apart.Worn.Windows[1] with { X = 1700 }).Without(apart.Worn.Windows[0].Id).With(Window("w9", "suit", 40));

        var back = apart.Back(true)!;
        Assert.Equal(one.Worn.Windows, back.Worn.Windows);
        var moved = back.With(back.Worn.Windows[0] with { X = 7 });
        // Through the file: the choice outlives a restart.
        var again = WidgetLayouts.Parse(moved.ToJson())!.Back(false)!;
        Assert.Equal(apart.Worn.Windows, again.Worn.Windows);
        Assert.Equal(7, again.Back(true)!.Worn.Windows[0].X);
        Assert.Equal(2, again.Layouts.Length);
    }

    [Fact]
    public void Going_back_finds_the_set_last_worn_of_that_kind_and_only_while_it_is_one()
    {
        var layouts = WidgetLayouts.First(new Settings { ShowDisplay = true }, null, Desk)
            .Put("Mining", [Window("", "map")])!.Put("Fight", [Window("", "guns")])!;
        var one = layouts.Back(true)!;
        Assert.Equal("Fight", one.Back(false)!.Current);
        Assert.Null(one.Delete("Fight")!.Back(false));
        // The big window closed out of its layout leaves no big cockpit to go to.
        var emptied = one.With(Window("w7", "suit")).Without(one.Worn.Windows[0].Id);
        Assert.Null(emptied.Switch("Mining")!.Back(true));
        Assert.Equal("One big cockpit 2", emptied.Free("One big cockpit"));
    }

    [Fact]
    public void The_name_1_4_85_gave_the_big_window_is_brought_up_to_date_and_a_pilots_own_is_not()
    {
        WidgetLayouts Named(params WidgetWindow[] windows) => new("Cockpit display", [new("Cockpit display", windows), new("Mine", [Window("w5", "map")])]);
        var renamed = Named(Window("w1", "full")).Renamed();
        Assert.Equal("One big cockpit", renamed.Current);
        Assert.Equal(["One big cockpit", "Mine"], renamed.Layouts.Select(l => l.Name));

        var added = Named(Window("w1", "full"), Window("w2", "map"));
        Assert.Same(added, added.Renamed());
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
    public void Only_what_is_in_the_build_or_the_address_makes_a_window_over_again()
    {
        var open = new[] { Window("w1", "head"), Window("w2", "head"), Window("w3", "head"), Window("w4", "head") };
        var changes = WidgetLayouts.Compare(open,
            [open[0] with { SeeThrough = true }, open[1] with { Pinned = true }, open[2] with { Widget = "map" }, open[3] with { Still = true }]);

        Assert.Equal(["w1", "w3", "w4"], changes.Rebuild.Select(w => w.Id));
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
            @"\{ id: '(\w+)', name: '([^']+)', about: '[^\n]*?', w: (\d+), h: (\d+), minW: (\d+), minH: (\d+), aspect: (null|[\d.]+),");
        Assert.Equal(DisplayWidgets.All.Select(w => $"{w.Id}|{w.Name}|{w.Width}|{w.Height}|{w.MinWidth}|{w.MinHeight}|{w.Aspect?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "null"}"),
            rows.Select(m => string.Join("|", Enumerable.Range(1, 7).Select(i => m.Groups[i].Value))));
    }
}
