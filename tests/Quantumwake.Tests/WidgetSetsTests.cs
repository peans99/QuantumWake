using Quantumwake.Overlay;

namespace Quantumwake.Tests;

/// <summary>
/// The arrangements the app makes by itself: the ready-made layouts on any
/// monitor, and the one big cockpit broken apart and gathered again.
/// </summary>
public class WidgetSetsTests
{
    /// <summary>A monitor off the desktop's corner, with a taskbar, in its own pixels.</summary>
    private static WidgetScreen Monitor(int width, int height, double scale, bool primary = false) =>
        new($"{width}x{height}@{scale}", new(-300, 200, width, height), new(-300, 200, width, height - (int)(40 * scale)), primary, scale);

    public static TheoryData<int, int, double> Monitors => new()
    {
        { 1366, 768, 1 }, { 1366, 768, 1.5 }, { 1920, 1080, 1 }, { 1920, 1080, 1.5 }, { 2560, 1440, 1.25 },
        { 3440, 1440, 1 }, { 3440, 1440, 1.5 }, { 3840, 2160, 1.5 }, { 1080, 1920, 1 }, { 1024, 600, 1 }
    };

    private static void Sound((string Widget, PixelRect Rect)[] set, WidgetScreen screen)
    {
        foreach (var (widget, rect) in set)
        {
            var kind = DisplayWidgets.Find(widget)!;
            Assert.True(WidgetPlace.Within(rect, screen.Work) == rect, $"{widget} at {rect} is not inside {screen.Work}");
            // Under its smallest, the file would make it larger at the next
            // start and it would then cover its neighbour. A pixel is rounding.
            Assert.True(rect.Width + 1 >= (int)(kind.MinWidth * screen.Scale) && rect.Height + 1 >= (int)(kind.MinHeight * screen.Scale), $"{widget} at {rect} is under its smallest on {screen.Id}");
            if (kind.Aspect is { } aspect) Assert.InRange(rect.Width - rect.Height * aspect, -1, 1);
        }
        for (var i = 0; i < set.Length; i++)
            for (var j = i + 1; j < set.Length; j++)
                Assert.False(set[i].Rect.Overlaps(set[j].Rect), $"{set[i]} and {set[j]} overlap on {screen.Id}");
        Assert.Equal(set.Length, set.Select(p => p.Widget).Distinct().Count());
    }

    [Theory, MemberData(nameof(Monitors))]
    public void Every_ready_made_layout_lands_whole_and_clear_of_itself_on_any_monitor(int width, int height, double scale)
    {
        var screen = Monitor(width, height, scale);
        Assert.All(WidgetSets.Starters, s => Sound(WidgetSets.Lay(s, screen), screen));
    }

    [Fact]
    public void The_ready_made_ones_are_what_their_names_say()
    {
        Assert.Equal(["Flight deck", "Navigation", "Over the game", "Second screen"], WidgetSets.Starters.Select(s => s.Name));
        var game = WidgetSets.Starter("game")!;
        Assert.True(game is { SeeThrough: true, Pinned: true, OnlyWhenActive: true, OverGame: true });
        // The one widget that costs something while the game runs is not over it.
        Assert.DoesNotContain(game.Arrangement.Pieces, p => p.Widget is "picture" or "full");
        Assert.True(WidgetSets.Still("picture"));
        Assert.False(WidgetSets.Still("map"));

        // Sizes as drawn where there is room, and larger only on the big one.
        var wide = Monitor(3440, 1440, 1);
        Assert.Contains(("picture", 360), WidgetSets.Lay(WidgetSets.Starter("deck")!, wide).Select(p => (p.Widget, p.Rect.Width)));
        Assert.True(WidgetSets.Lay(WidgetSets.Starter("second")!, wide).First(p => p.Widget == "picture").Rect.Width > 800);
    }

    [Fact]
    public void Over_the_game_the_middle_of_the_screen_is_left_to_the_game()
    {
        var screen = Monitor(3440, 1440, 1);
        var middle = new PixelRect(screen.Work.X + 860, screen.Work.Y + 350, 1720, 700);
        Assert.All(WidgetSets.Lay(WidgetSets.Starter("game")!, screen), p => Assert.False(p.Rect.Overlaps(middle)));
    }

    [Fact]
    public void They_go_on_the_largest_monitor_beside_the_games_and_over_the_game_on_its_own()
    {
        // His desk has a small panel behind the MFD frames between the two.
        WidgetScreen game = Monitor(3440, 1440, 1, true), panel = Monitor(1024, 600, 1), side = Monitor(1920, 1080, 1);
        WidgetScreen[] desk = [panel, game, side];
        Assert.Equal(side, WidgetSets.ScreenFor(WidgetSets.Starter("deck")!, desk));
        Assert.Equal(game, WidgetSets.ScreenFor(WidgetSets.Starter("game")!, desk));
        Assert.Equal(game, WidgetSets.Second([game]));
    }

    // Broken apart, and gathered.

    [Theory, MemberData(nameof(Monitors))]
    public void The_big_cockpit_breaks_into_widgets_that_fit_wherever_it_stood(int width, int height, double scale)
    {
        var screen = Monitor(width, height, scale);
        var work = screen.Work;
        foreach (var big in new PixelRect[]
                 {
                     WidgetSets.Whole(screen), work, screen.Bounds,
                     new(work.X + 60, work.Y + 40, (int)(900 * scale), (int)(506 * scale)),   // where one was on 2026-12-31
                     new(work.X, work.Y, (int)(320 * scale), (int)(180 * scale)),             // as small as it goes, in a corner
                     new(work.Right - 400, work.Bottom - 700, 400, 700),                      // tall
                     new(work.X, work.Bottom - 300, work.Width, 300),                         // a strip
                     new(work.Right - 200, work.Y - 50, 900, 506)                             // hanging over the edge
                 })
        {
            var set = WidgetSets.Break(big, screen);
            Sound(set, screen);
            Assert.Equal(["alerts", "contract", "flight", "gauges", "head", "picture", "protection", "quantum"], set.Select(p => p.Widget).Order());
        }
    }

    [Fact]
    public void Each_piece_comes_out_about_where_the_big_one_drew_it()
    {
        var screen = Monitor(1920, 1080, 1);
        var big = new PixelRect(screen.Work.X + 200, screen.Work.Y + 100, 1280, 720);
        var set = WidgetSets.Break(big, screen).ToDictionary(p => p.Widget, p => p.Rect);

        // All of it covered and nothing else.
        Assert.Equal(big.Width * big.Height, set.Values.Sum(r => r.Width * r.Height));
        Assert.All(set.Values, r => Assert.Equal(r, WidgetPlace.Within(r, big)));
        Assert.Equal((big.X, big.Y), (set["head"].X, set["head"].Y));
        Assert.Equal((big.Right, big.Y), (set["contract"].Right, set["contract"].Y));
        Assert.True(set["flight"].Right == set["picture"].X && set["picture"].Right == set["protection"].X);
        Assert.Equal(set["picture"].Bottom, set["gauges"].Y);
        Assert.Equal(big.Bottom, set["alerts"].Bottom);

        // And gathered again, one window over the same place.
        Assert.Equal(big, WidgetSets.Gather([.. set.Values], [screen]));
    }

    [Theory, MemberData(nameof(Monitors))]
    public void Gathered_the_one_window_is_inside_the_monitor_with_most_of_them(int width, int height, double scale)
    {
        var screen = Monitor(width, height, scale);
        var other = new WidgetScreen("other", new(screen.Bounds.Right, 0, 1920, 1080), new(screen.Bounds.Right, 0, 1920, 1040), true, 1);
        PixelRect[] pieces = [.. WidgetSets.Lay(WidgetSets.Starter("deck")!, screen).Select(p => p.Rect), new(other.Bounds.X + 20, 20, 200, 60)];
        var one = WidgetSets.Gather(pieces, [other, screen]);
        Assert.Equal(one, WidgetPlace.Within(one, screen.Work));
        Assert.All(pieces[..^1], p => Assert.Equal(p, WidgetPlace.Within(p, one)));

        // One small widget still makes a window that can be read.
        var small = WidgetSets.Gather([new(screen.Work.X + 5, screen.Work.Y + 5, 110, 60)], [screen]);
        Assert.True(small.Width >= 320 * scale - 1 && small.Height >= 180 * scale - 1);
    }

    [Fact]
    public void A_square_widget_stays_square_whichever_side_is_pulled()
    {
        Assert.Equal((400, 400), Size(WidgetPlace.Kept(new(0, 0, 400, 310), 1)));
        Assert.Equal((420, 420), Size(WidgetPlace.Kept(new(0, 0, 360, 420), 1)));
        Assert.Equal((360, 360), Size(WidgetPlace.Kept(new(0, 0, 360, 1080), 1, within: true)));
        Assert.Equal((360, 90), Size(WidgetPlace.Kept(new(0, 0, 360, 90), null)));
        static (int, int) Size(PixelRect r) => (r.Width, r.Height);
    }
}
