using Quantumwake.Overlay;

namespace Quantumwake.Tests;

/// <summary>
/// Where the cockpit display's widget windows go: back on their monitor, off
/// one that is gone, into a free spot, and against each other's edges.
/// </summary>
public class WidgetPlaceTests
{
    /// <summary>The desk of <see cref="MfdScreenTests"/>, with the taskbar on two of the three.</summary>
    private static readonly WidgetScreen Main = new(@"\\.\DISPLAY1", new(0, 0, 3440, 1440), new(0, 0, 3440, 1392), true, 1);
    private static readonly WidgetScreen Side = new(@"\\.\DISPLAY3", new(3440, 374, 1920, 1080), new(3440, 374, 1920, 1032), false, 1);
    private static readonly WidgetScreen Small = new(@"\\.\DISPLAY2", new(5360, 680, 1366, 768), new(5360, 680, 1366, 768), false, 1);
    private static readonly WidgetScreen[] Desk = [Side, Main, Small];

    private static WidgetWindow Saved(PixelRect at, string widget = "head") =>
        WidgetPlace.Store(new WidgetWindow { Id = "w1", Widget = widget }, at, Desk);

    [Fact]
    public void A_window_comes_back_where_it_was_left()
    {
        var at = new PixelRect(5400, 700, 520, 120);
        var saved = Saved(at);

        Assert.Equal((Small.Id, 40, 20), (saved.Monitor, saved.X, saved.Y));
        Assert.Equal((at, false), WidgetPlace.Resolve(saved, Desk));
    }

    [Fact]
    public void Its_monitor_renumbered_and_moved_takes_it_along()
    {
        var saved = Saved(new(5400, 700, 520, 120));
        WidgetScreen[] now = [Main, Small with { Id = @"\\.\DISPLAY7", Bounds = new(-1366, 0, 1366, 768), Work = new(-1366, 0, 1366, 768) }];

        Assert.Equal((new PixelRect(-1326, 20, 520, 120), false), WidgetPlace.Resolve(saved, now));
    }

    [Fact]
    public void Its_monitor_gone_it_is_moved_whole_onto_one_that_is_there()
    {
        // The far corner of the second screen, which is further down than the
        // main one goes with its taskbar.
        var saved = Saved(new(3440 + 1500, 374 + 900, 400, 180), "quantum");
        WidgetScreen[] now = [Main with { Bounds = new(0, 0, 1280, 720), Work = new(0, 0, 1280, 672) }];

        var (rect, displaced) = WidgetPlace.Resolve(saved, now);

        Assert.True(displaced);
        Assert.Equal(new PixelRect(880, 492, 400, 180), rect);
        // And back when the monitor is, since where it was saved is untouched.
        Assert.Equal((new PixelRect(4940, 1274, 400, 180), false), WidgetPlace.Resolve(saved, Desk));
    }

    [Fact]
    public void Two_monitors_of_one_size_and_neither_by_name_is_not_a_guess()
    {
        var saved = Saved(new(5400, 700, 520, 120));
        WidgetScreen[] now = [Main, Small with { Id = "a" }, Small with { Id = "b", Bounds = new(6726, 680, 1366, 768) }];

        var (rect, displaced) = WidgetPlace.Resolve(saved, now);

        Assert.True(displaced);
        Assert.True(Main.Work.Overlaps(rect));
    }

    [Fact]
    public void A_window_across_two_monitors_stays_across_them_and_one_out_of_reach_does_not()
    {
        var across = new PixelRect(3000, 400, 1000, 600);
        Assert.Equal((across, false), WidgetPlace.Resolve(Saved(across, "full"), Desk));

        // Its top above every screen: nothing left to take hold of.
        var (rect, displaced) = WidgetPlace.Resolve(Saved(new(1000, -200, 600, 400), "full"), Desk);
        Assert.True(displaced);
        Assert.Equal(new PixelRect(1000, 0, 600, 400), rect);
    }

    [Fact]
    public void A_widget_is_the_same_size_to_the_eye_when_its_monitor_changes_scale()
    {
        var saved = Saved(new(5400, 700, 520, 120));
        var (rect, _) = WidgetPlace.Resolve(saved, [Main, Small with { Scale = 1.5 }]);

        Assert.Equal((780, 180), (rect.Width, rect.Height));
        Assert.Equal((5400, 700), (rect.X, rect.Y));
    }

    [Fact]
    public void One_never_placed_opens_at_its_size_in_the_middle_of_the_main_screen()
    {
        var (rect, displaced) = WidgetPlace.Resolve(new WidgetWindow { Id = "w1" }, Desk);

        Assert.False(displaced);
        Assert.Equal(new PixelRect(1080, 336, 1280, 720), rect);
    }

    [Fact]
    public void Widgets_added_one_after_another_never_land_on_each_other()
    {
        var taken = new List<PixelRect>();
        foreach (var widget in DisplayWidgets.All.Where(w => w.Id != DisplayWidgets.Full).Take(9))
        {
            var spot = WidgetPlace.Free(widget, Side, taken);
            Assert.DoesNotContain(taken, spot.Overlaps);
            Assert.Equal(spot, WidgetPlace.Within(spot, Side.Work));
            taken.Add(spot);
        }

        // And on a screen with no room left, still on it.
        var full = WidgetPlace.Free(DisplayWidgets.All[0], Small, [Small.Bounds]);
        Assert.Equal(full, WidgetPlace.Within(full, Small.Work));
    }

    [Theory]
    [InlineData(3450, 380, "screen 2, top left")]
    [InlineData(4300, 860, "screen 2, middle")]
    [InlineData(5000, 1300, "screen 2, bottom right")]
    [InlineData(100, 700, "screen 1, left")]
    [InlineData(6000, 690, "screen 3, top")]
    public void Its_place_is_said_in_words(int x, int y, string expected) =>
        Assert.Equal(expected, WidgetPlace.Hint(new(x, y, 200, 100), Desk));

    [Fact]
    public void With_one_screen_the_screen_is_not_said() =>
        Assert.Equal("top left", WidgetPlace.Hint(new(0, 0, 200, 100), [Main]));

    private static readonly PixelRect Neighbour = new(1000, 500, 400, 200);

    [Fact]
    public void Dragged_near_a_neighbour_it_meets_the_edge_and_lines_up()
    {
        // Seven pixels short of the right edge, four below the top.
        Assert.Equal(new PixelRect(1400, 500, 300, 120), WidgetPlace.SnapMove(new(1407, 504, 300, 120), [Neighbour], [Main.Work], 10));
        // Under it, left edges together.
        Assert.Equal(new PixelRect(1000, 700, 300, 120), WidgetPlace.SnapMove(new(994, 692, 300, 120), [Neighbour], [Main.Work], 10));
    }

    [Fact]
    public void Past_reach_or_far_down_the_screen_nothing_pulls()
    {
        var past = new PixelRect(1411, 550, 300, 120);
        Assert.Equal(past, WidgetPlace.SnapMove(past, [Neighbour], [Main.Work], 10));

        // In line with the neighbour's left edge, and half a screen below it.
        var below = new PixelRect(1004, 1100, 300, 120);
        Assert.Equal(below, WidgetPlace.SnapMove(below, [Neighbour], [Main.Work], 10));
    }

    [Fact]
    public void The_edge_of_the_work_area_pulls_and_not_the_taskbar_s_far_side()
    {
        var snapped = WidgetPlace.SnapMove(new(6, 1392 - 120 + 5, 300, 120), [], [Main.Work, Side.Work], 10);
        Assert.Equal(new PixelRect(0, 1272, 300, 120), snapped);
    }

    [Fact]
    public void Sizing_moves_only_the_edges_in_hand()
    {
        var from = new PixelRect(700, 500, 295, 196);
        Assert.Equal(new PixelRect(700, 500, 300, 200),
            WidgetPlace.SnapSize(from, false, false, true, true, [Neighbour], [Main.Work], 10, 150, 60));
        // The left edge in hand, near nothing: the right one is near and stays.
        Assert.Equal(from, WidgetPlace.SnapSize(from, true, false, false, false, [Neighbour], [Main.Work], 10, 150, 60));
    }

    [Fact]
    public void Snapping_never_sizes_one_under_its_smallest()
    {
        var at = new PixelRect(1400, 500, 158, 120);
        Assert.Equal(158, WidgetPlace.SnapSize(at, false, false, true, true, [new(1400, 300, 150, 200)], [Main.Work], 10, 158, 60).Width);
        Assert.Equal(new PixelRect(1400, 500, 158, 120),
            WidgetPlace.SnapSize(at with { X = 1404, Width = 154 }, true, false, false, false, [], [Main.Work], 10, 158, 60));
    }
}
