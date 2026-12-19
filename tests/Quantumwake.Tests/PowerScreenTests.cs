using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// The pips on the game's POWER MANAGEMENT screen, read through the pilot's
/// mark (1.3.53). The screen is painted here rather than checked in: the
/// colours and proportions are the ones measured on the two screenshots the
/// reader was built against - a lit pip about 208 bright, an empty pip's
/// outline lifting a row to about 94 over an inside of 35, a screen of 37 -
/// and laid out as the Prospector's and the Drake's were: a stack of boxes a
/// system, a grey box where a system has no power, readouts across the top.
/// </summary>
public class PowerScreenTests
{
    private static readonly (byte R, byte G, byte B) Screen = (50, 34, 18);
    private static readonly (byte R, byte G, byte B) Inside = (45, 32, 20);
    private static readonly (byte R, byte G, byte B) Outline = (110, 90, 70);
    private static readonly (byte R, byte G, byte B) Lit = (250, 200, 140);
    private static readonly (byte R, byte G, byte B) Divider = (170, 120, 70);
    private static readonly (byte R, byte G, byte B) Unpowered = (90, 85, 80);
    private static readonly (byte R, byte G, byte B) Readout = (240, 130, 70);

    /// <summary>A column: where it sits across the screen, its pips, and how many are lit.</summary>
    private sealed record Stack(double Centre, int Total, int Lit, bool Merged);

    private const double Pitch = 0.12;
    private const double Bottom = 0.70;
    private const double ColumnWidth = 0.10;

    /// <summary>
    /// The screen's colour at (u, v), each 0 to 1 across and down it. Weapons
    /// 1 of 4 in separate boxes, thrusters unpowered, shields 3 of 4 lit as
    /// one block with dividers - the two ways the game draws lit pips.
    /// </summary>
    private static (byte, byte, byte) Paint(double u, double v, IReadOnlyList<Stack>? stacks = null)
    {
        stacks ??= [new Stack(0.42, 4, 1, false), new Stack(0.74, 4, 3, true)];

        // The IR, EM and CS readouts: a band of glyphs across the top.
        if (v is > 0.03 and < 0.09 && u is > 0.3 and < 0.95 && (int)(u * 120) % 3 != 0) return Readout;
        // The unpowered system's grey box between the two stacks.
        if (u is > 0.53 and < 0.63 && v is > 0.30 and < Bottom) return Unpowered;

        foreach (var s in stacks)
        {
            var left = s.Centre - ColumnWidth / 2;
            var right = s.Centre + ColumnWidth / 2;
            if (u < left || u > right) continue;
            for (var k = 0; k < s.Total; k++)
            {
                var low = Bottom - k * Pitch;
                var high = low - Pitch;
                if (v < high || v > low) continue;
                var lit = k < s.Lit;
                if (lit && s.Merged)
                {
                    // One block: the dividers sit on the boundaries between lit pips.
                    if (k > 0 && v > low - 0.006) return Divider;
                    return Lit;
                }
                // A box of its own, with a sliver of screen between it and the next.
                if (v < high + 0.004 || v > low - 0.004) return Screen;
                if (lit) return Lit;
                var edge = v < high + 0.012 || v > low - 0.012 || u < left + 0.006 || u > right - 0.006;
                return edge ? Outline : Inside;
            }
        }
        return Screen;
    }

    /// <summary>A frame with the screen drawn inside four corners, mapped back pixel by pixel.</summary>
    private static ColourPatch Frame(double[] corners, int left = 100, int top = 50, int width = 1200, int height = 800,
        IReadOnlyList<Stack>? stacks = null)
    {
        var inverse = Invert(Forward(corners));
        var bgra = new byte[width * height * 4];
        for (var y = 0; y < height; y++)
        for (var x = 0; x < width; x++)
        {
            var fx = left + x + 0.5;
            var fy = top + y + 0.5;
            var w = inverse[6] * fx + inverse[7] * fy + inverse[8];
            var u = (inverse[0] * fx + inverse[1] * fy + inverse[2]) / w;
            var v = (inverse[3] * fx + inverse[4] * fy + inverse[5]) / w;
            var (r, g, b) = u is >= 0 and <= 1 && v is >= 0 and <= 1 ? Paint(u, v, stacks) : ((byte)5, (byte)5, (byte)8);
            var at = (y * width + x) * 4;
            bgra[at] = b;
            bgra[at + 1] = g;
            bgra[at + 2] = r;
            bgra[at + 3] = 255;
        }
        return new ColourPatch(left, top, width, height, bgra);
    }

    /// <summary>The unit square to the four corners, as a 3x3 matrix in rows.</summary>
    private static double[] Forward(double[] q)
    {
        double x0 = q[0], y0 = q[1], x1 = q[2], y1 = q[3], x2 = q[4], y2 = q[5], x3 = q[6], y3 = q[7];
        double sx = x0 - x1 + x2 - x3, sy = y0 - y1 + y2 - y3, g = 0, h = 0;
        if (Math.Abs(sx) > 1e-9 || Math.Abs(sy) > 1e-9)
        {
            double dx1 = x1 - x2, dx2 = x3 - x2, dy1 = y1 - y2, dy2 = y3 - y2;
            var den = dx1 * dy2 - dx2 * dy1;
            g = (sx * dy2 - dx2 * sy) / den;
            h = (dx1 * sy - sx * dy1) / den;
        }
        return [x1 - x0 + g * x1, x3 - x0 + h * x3, x0, y1 - y0 + g * y1, y3 - y0 + h * y3, y0, g, h, 1];
    }

    private static double[] Invert(double[] m)
    {
        double a = m[0], b = m[1], c = m[2], d = m[3], e = m[4], f = m[5], g = m[6], h = m[7], i = m[8];
        var det = a * (e * i - f * h) - b * (d * i - f * g) + c * (d * h - e * g);
        return [(e * i - f * h) / det, (c * h - b * i) / det, (b * f - c * e) / det,
            (f * g - d * i) / det, (a * i - c * g) / det, (c * d - a * f) / det,
            (d * h - e * g) / det, (b * g - a * h) / det, (a * e - b * d) / det];
    }

    private static string Read(IReadOnlyList<PowerColumn> columns) =>
        string.Join(" ", columns.Select(c => c.Lit == 0 ? $"{c.Name}:off" : $"{c.Name}:{c.Lit}/{c.Total}"));

    private static readonly double[] Square = [300, 200, 900, 200, 900, 600, 300, 600];

    [Fact]
    public void A_screen_seen_square_on_reads_each_system_its_pips_and_the_one_without_power()
    {
        var columns = PowerPips.Columns(PowerPips.Unwarp(Frame(Square), Square));

        Assert.Equal("WPN:1/4 THR:off SHD:3/4", Read(columns));
    }

    [Fact]
    public void A_screen_seen_at_an_angle_reads_the_same_once_drawn_flat()
    {
        // As the Drake's right-hand display was: leaning away, its right edge shorter.
        double[] angled = [310, 190, 880, 250, 860, 560, 300, 620];

        var columns = PowerPips.Columns(PowerPips.Unwarp(Frame(angled), angled));

        Assert.Equal("WPN:1/4 THR:off SHD:3/4", Read(columns));
    }

    [Theory]
    [InlineData(8, 0, -8, 6, 5, -7, -6, 4)]
    [InlineData(-10, -6, 9, 8, -7, 10, 10, -9)]
    [InlineData(4, 10, -10, -4, 9, 3, -5, -10)]
    public void Corners_clicked_a_few_pixels_out_still_read_the_screen(int a, int b, int c, int d, int e, int f, int g, int h)
    {
        // A pilot's clicks, not a fixture's: up to ten pixels each way on a
        // screen six hundred wide, as the sweep over the real shots did.
        double[] off = [.. Square.Zip(new double[] { a, b, c, d, e, f, g, h }, (p, o) => p + o)];

        var columns = PowerPips.Columns(PowerPips.Unwarp(Frame(Square), off));

        Assert.Equal("WPN:1/4 THR:off SHD:3/4", Read(columns));
    }

    [Fact]
    public void Separate_lit_boxes_each_count_once_and_a_full_stack_has_no_room_left()
    {
        // The Drake's weapons: five lit bars apart from one another, five empty above.
        Stack[] stacks = [new Stack(0.42, 5, 5, false), new Stack(0.74, 4, 4, true)];
        var square = Frame(Square, stacks: stacks);

        var columns = PowerPips.Columns(PowerPips.Unwarp(square, Square));

        Assert.Equal("WPN:5/5 THR:off SHD:4/4", Read(columns));
    }

    [Fact]
    public void Nothing_lit_is_no_columns_rather_than_a_guess()
    {
        var dark = new ColourPatch(0, 0, 400, 300, Enumerable.Repeat((byte)40, 400 * 300 * 4).ToArray());
        double[] corners = [10, 10, 390, 10, 390, 290, 10, 290];

        Assert.Empty(PowerPips.Columns(PowerPips.Unwarp(dark, corners)));
    }

    [Fact]
    public void The_text_says_it_is_the_power_screen_and_takes_the_output_under_its_label()
    {
        // As the engine read the Prospector's, flattened: the battery's 0 / 0
        // sits under the output's figure and is not it.
        var text = PowerPips.Text([
            new ScreenTextLine("OUTPUT", 72, 98, 14),
            new ScreenTextLine("3/15", 67, 153, 30),
            new ScreenTextLine("0/0", 127, 236, 20),
            new ScreenTextLine("OFFLINE", 88, 270, 18),
            new ScreenTextLine("POWER HANAGEMENT", 202, 394, 16),
        ]);

        Assert.True(text.Page);
        Assert.Equal((3, 15), (text.Output, text.OutputOf));
        Assert.Equal(72.0 / PowerPips.Width, text.OutputAt![0], 6);
        Assert.Equal(98.0 / PowerPips.Height, text.OutputAt[1], 6);
    }

    [Fact]
    public void Another_screen_through_the_mark_is_not_the_power_screen()
    {
        // A contract's text where the power screen was marked: a fraction,
        // but no OUTPUT and no title.
        var text = PowerPips.Text([new ScreenTextLine("Member | Stellar Medium Haul", 40, 20, 14), new ScreenTextLine("0/400", 60, 80, 14)]);

        Assert.False(text.Page);
        Assert.Null(text.OutputAt);
    }

    [Fact]
    public void A_mark_must_be_four_corners_inside_the_frame_clockwise_and_not_a_sliver()
    {
        var now = DateTimeOffset.UnixEpoch;
        Assert.True(new PowerMark("*", [0.2, 0.2, 0.4, 0.2, 0.4, 0.4, 0.2, 0.4], now).Valid());
        Assert.False(new PowerMark("*", [0.2, 0.2, 0.2, 0.4, 0.4, 0.4, 0.4, 0.2], now).Valid());   // anticlockwise
        Assert.False(new PowerMark("*", [0.2, 0.2, 0.21, 0.2, 0.21, 0.21, 0.2, 0.21], now).Valid()); // a misclick
        Assert.False(new PowerMark("*", [0.2, 0.2, 1.4, 0.2, 1.4, 0.4, 0.2, 0.4], now).Valid());    // off the frame
        Assert.False(new PowerMark("*", [0.2, 0.2, 0.4, 0.2], now).Valid());
    }

    [Fact]
    public void Marks_are_kept_a_ship_each_and_a_ship_without_one_uses_the_any_ship_mark()
    {
        var folder = Path.Combine(Path.GetTempPath(), "qw-power-" + Guid.NewGuid().ToString("N"));
        try
        {
            var store = new PowerScreenStore(folder);
            double[] corners = [0.2, 0.2, 0.4, 0.2, 0.4, 0.4, 0.2, 0.4];
            store.Save(new PowerMark("MISC_Prospector", corners, DateTimeOffset.UnixEpoch, [0.11, 0.23]));
            store.Save(new PowerMark(PowerMark.AnyShip, corners, DateTimeOffset.UnixEpoch));

            var again = new PowerScreenStore(folder);
            Assert.Equal("MISC_Prospector", again.For("MISC_Prospector")!.Ship);
            Assert.Equal([0.11, 0.23], again.For("MISC_Prospector")!.OutputAt!);
            Assert.Equal(PowerMark.AnyShip, again.For("DRAK_Cutter")!.Ship);
            Assert.Equal(PowerMark.AnyShip, again.For(null)!.Ship);

            Assert.True(again.Forget(PowerMark.AnyShip));
            Assert.Null(again.For("DRAK_Cutter"));
            Assert.False(again.Forget(PowerMark.AnyShip));
        }
        finally
        {
            if (Directory.Exists(folder)) Directory.Delete(folder, true);
        }
    }

    [Fact]
    public void The_corners_go_to_the_frames_pixels_and_their_bounds_hold_all_four()
    {
        var mark = new PowerMark("*", [0.25, 0.25, 0.75, 0.3, 0.7, 0.75, 0.2, 0.7], DateTimeOffset.UnixEpoch);
        var px = mark.InPixels(3440, 1440);

        Assert.Equal([860, 360, 2580, 432, 2408, 1080, 688, 1008], px.Select(p => Math.Round(p, 6)));
        var bounds = PowerPips.Bounds(px);
        Assert.Equal(new ScreenPatch(688, 360, 1893, 721), bounds);
    }
}
