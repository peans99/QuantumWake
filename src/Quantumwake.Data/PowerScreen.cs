using System.Text.Json;
using System.Text.RegularExpressions;

namespace Quantumwake.Data;

/// <summary>Where the pilot marked a ship's power screen on the frame.</summary>
/// <param name="Ship">The ship's class name as telemetry gives it, or <see cref="PowerMark.AnyShip"/> when none was known.</param>
/// <param name="Corners">
/// Top-left, top-right, bottom-right, bottom-left, as x,y pairs in fractions
/// of the frame, so a mark survives a change of resolution that keeps the
/// aspect. Eight numbers.
/// </param>
/// <param name="MarkedAt">When it was marked.</param>
/// <param name="OutputAt">
/// Where the OUTPUT label sat on the flat picture when it was marked, so a
/// read with the screen moved can be told from a read of it; see
/// <see cref="PowerPips.Drift"/>.
/// </param>
public sealed record PowerMark(string Ship, double[] Corners, DateTimeOffset MarkedAt, double[]? OutputAt = null)
{
    /// <summary>The ship key of a mark made with no ship known: used for any ship that has no mark of its own.</summary>
    public const string AnyShip = "*";

    /// <summary>The corners in the frame's own pixels.</summary>
    public double[] InPixels(int width, int height) =>
        [.. Corners.Select((c, i) => c * (i % 2 == 0 ? width : height))];

    /// <summary>Whether the eight numbers make a quadrilateral worth reading: all inside the frame, and not folded or tiny.</summary>
    public bool Valid()
    {
        if (Corners is not { Length: 8 } || Corners.Any(c => !double.IsFinite(c) || c < 0 || c > 1)) return false;
        // Signed area of the polygon: positive for the clockwise order the
        // page asks for (y grows downward), and a sliver is a misclick.
        var area = 0.0;
        for (var i = 0; i < 4; i++)
        {
            var j = (i + 1) % 4;
            area += Corners[2 * i] * Corners[2 * j + 1] - Corners[2 * j] * Corners[2 * i + 1];
        }
        return area / 2 > 0.0005;
    }
}

/// <summary>One column of the game's power screen: one system and its pips.</summary>
/// <param name="Name">WPN, THR, SHD, then OTHER: by place, see <see cref="PowerPips"/>.</param>
/// <param name="Lit">The pips lit; 0 when the column has none, which is how the game draws a system with no power.</param>
/// <param name="Total">The pips the column has room for, or null when that could not be counted.</param>
public sealed record PowerColumn(string Name, int Lit, int? Total);

/// <summary>One read of the power screen.</summary>
/// <param name="Columns">The systems, left to right.</param>
/// <param name="Output">The OUTPUT box's first figure, "3" of "3 / 24", or null when it did not read.</param>
/// <param name="OutputOf">Its second figure.</param>
public sealed record PowerReading(IReadOnlyList<PowerColumn> Columns, int? Output, int? OutputOf);

/// <summary>
/// Reads the pips off the game's POWER MANAGEMENT screen, from the patch of
/// the frame the pilot marked.
/// </summary>
/// <remarks>
/// <para>
/// Game telemetry does not carry the pips - only whether each system is on
/// (<c>vehicle.state.power</c>) - and the game's action list cannot set them,
/// so the screen is the one place they are. Nicolas made them the MFD's one
/// figure read off the screen rather than sent by the game, on 2026-12-18.
/// </para>
/// <para>
/// The screen is a cockpit display, not part of the flat HUD: where it sits,
/// how big, and at what angle depends on the ship, the seat and the field of
/// view. So the pilot marks its four corners once per ship and the patch is
/// unwarped to a flat <see cref="Width"/> x <see cref="Height"/> picture
/// before anything is measured. Everything after that is in fractions of the
/// picture, so the same rules hold on any monitor.
/// </para>
/// <para>
/// What the rules are drawn from - two screenshots on this install, a
/// Prospector (2026-10-03, OUTPUT 3/15) and a Drake (2026-11-17, OUTPUT 3/24).
/// A column is a stack of boxes over an icon. A lit pip is a filled box,
/// brightness about 210 against a screen of about 55; an empty one is a dark
/// box whose outline lifts a row to about 80. Lit pips next to each other
/// merge into one block, split by a divider that is sometimes a clear dash
/// (the Drake's shields) and sometimes a line barely darker than the fill
/// (the Prospector's, 193 in 209). A system with no power has no stack at
/// all: a grey box with a warning triangle stands in its place.
/// </para>
/// <para>
/// Columns are named by place: weapons, thrusters, shields, in that order on
/// both ships, and anything after them is OTHER (the Prospector's fourth,
/// under an atom, was unpowered). A system without power has no lit block to
/// find, so its place is inferred from the gap it leaves between two lit
/// columns. One it leaves at either end cannot be inferred, and is not
/// listed rather than guessed.
/// </para>
/// </remarks>
public static class PowerPips
{
    /// <summary>The flat picture's size. Wider than tall, as the screens are.</summary>
    public const int Width = 640;

    /// <summary>The flat picture's height.</summary>
    public const int Height = 420;

    private static readonly string[] Names = ["WPN", "THR", "SHD"];

    /// <summary>The frame rectangle holding the four corners, to ask the reader for.</summary>
    public static ScreenPatch Bounds(double[] corners)
    {
        var xs = new[] { corners[0], corners[2], corners[4], corners[6] };
        var ys = new[] { corners[1], corners[3], corners[5], corners[7] };
        var left = Math.Floor(xs.Min());
        var top = Math.Floor(ys.Min());
        return new ScreenPatch(left, top, Math.Ceiling(xs.Max()) - left + 1, Math.Ceiling(ys.Max()) - top + 1);
    }

    /// <summary>
    /// The marked quadrilateral drawn flat, as bottom-up BGR rows the way
    /// <see cref="BmpFile"/> writes them: what the text engine reads.
    /// </summary>
    public static Flat Unwarp(ColourPatch frame, double[] corners)
    {
        var (a, b, c, d, e, f, g, h) = SquareToQuad(corners);
        var rgb = new byte[Width * Height * 3];
        for (var y = 0; y < Height; y++)
        {
            var v = (y + 0.5) / Height;
            for (var x = 0; x < Width; x++)
            {
                var u = (x + 0.5) / Width;
                var w = g * u + h * v + 1;
                var sx = (a * u + b * v + c) / w;
                var sy = (d * u + e * v + f) / w;
                var (r, gr, bl) = Sample(frame, sx, sy);
                var at = (y * Width + x) * 3;
                rgb[at] = r;
                rgb[at + 1] = gr;
                rgb[at + 2] = bl;
            }
        }
        return new Flat(rgb);
    }

    /// <summary>The flat picture: RGB rows, top-down, <see cref="Width"/> x <see cref="Height"/>.</summary>
    public sealed class Flat(byte[] rgb)
    {
        public byte[] Rgb { get; } = rgb;

        public (byte R, byte G, byte B) At(int x, int y)
        {
            var at = (Math.Clamp(y, 0, Height - 1) * Width + Math.Clamp(x, 0, Width - 1)) * 3;
            return (Rgb[at], Rgb[at + 1], Rgb[at + 2]);
        }

        /// <summary>Bottom-up BGR rows padded to BMP's stride.</summary>
        public byte[] BmpRows()
        {
            var stride = BmpFile.Stride(Width);
            var rows = new byte[stride * Height];
            for (var y = 0; y < Height; y++)
            {
                var row = (Height - 1 - y) * stride;
                for (var x = 0; x < Width; x++)
                {
                    var from = (y * Width + x) * 3;
                    rows[row + x * 3] = Rgb[from + 2];
                    rows[row + x * 3 + 1] = Rgb[from + 1];
                    rows[row + x * 3 + 2] = Rgb[from];
                }
            }
            return rows;
        }
    }

    /// <summary>
    /// Heckbert's square-to-quad projective map: (u, v) in the unit square to
    /// the frame, corners in the order top-left, top-right, bottom-right,
    /// bottom-left.
    /// </summary>
    private static (double a, double b, double c, double d, double e, double f, double g, double h) SquareToQuad(double[] q)
    {
        double x0 = q[0], y0 = q[1], x1 = q[2], y1 = q[3], x2 = q[4], y2 = q[5], x3 = q[6], y3 = q[7];
        var sx = x0 - x1 + x2 - x3;
        var sy = y0 - y1 + y2 - y3;
        double g = 0, h = 0;
        if (Math.Abs(sx) > 1e-9 || Math.Abs(sy) > 1e-9)
        {
            double dx1 = x1 - x2, dx2 = x3 - x2, dy1 = y1 - y2, dy2 = y3 - y2;
            var den = dx1 * dy2 - dx2 * dy1;
            if (Math.Abs(den) > 1e-12)
            {
                g = (sx * dy2 - dx2 * sy) / den;
                h = (dx1 * sy - sx * dy1) / den;
            }
        }
        return (x1 - x0 + g * x1, x3 - x0 + h * x3, x0, y1 - y0 + g * y1, y3 - y0 + h * y3, y0, g, h);
    }

    private static (byte, byte, byte) Sample(ColourPatch frame, double x, double y)
    {
        var x0 = (int)Math.Floor(x - 0.5);
        var y0 = (int)Math.Floor(y - 0.5);
        var fx = x - 0.5 - x0;
        var fy = y - 0.5 - y0;
        var p00 = frame.At(x0, y0);
        var p10 = frame.At(x0 + 1, y0);
        var p01 = frame.At(x0, y0 + 1);
        var p11 = frame.At(x0 + 1, y0 + 1);
        byte Mix(byte a, byte b, byte c, byte d) =>
            (byte)Math.Round(a * (1 - fx) * (1 - fy) + b * fx * (1 - fy) + c * (1 - fx) * fy + d * fx * fy);
        return (Mix(p00.R, p10.R, p01.R, p11.R), Mix(p00.G, p10.G, p01.G, p11.G), Mix(p00.B, p10.B, p01.B, p11.B));
    }

    /// <summary>A lit block: a filled run of pips.</summary>
    internal sealed record Block(int Left, int Top, int Right, int Bottom)
    {
        public int W => Right - Left + 1;
        public int H => Bottom - Top + 1;
        public double Centre => (Left + Right) / 2.0;
    }

    /// <summary>The columns on the flat picture, left to right, or empty when nothing on it looks lit.</summary>
    public static IReadOnlyList<PowerColumn> Columns(Flat flat) => Measure(flat).Columns;

    /// <summary>What <see cref="Columns"/> found, with the blocks behind it for the check tool.</summary>
    internal static (IReadOnlyList<PowerColumn> Columns, IReadOnlyList<List<Block>> Stacks) Measure(Flat flat)
    {
        var lum = new float[Width * Height];
        for (var i = 0; i < lum.Length; i++)
            lum[i] = 0.3f * flat.Rgb[3 * i] + 0.59f * flat.Rgb[3 * i + 1] + 0.11f * flat.Rgb[3 * i + 2];

        var sorted = (float[])lum.Clone();
        Array.Sort(sorted);
        var bg = sorted[sorted.Length / 2];
        var hi = sorted[(int)(sorted.Length * 0.995)];
        // A screen with nothing lit on it - another page, the dark, a miss.
        if (hi - bg < 60) return ([], []);
        var litLevel = bg + 0.6f * (hi - bg);

        var stacks = Stack(Blocks(lum, litLevel));
        if (stacks.Count == 0) return ([], []);

        var read = stacks.Select(s => Column(lum, s, bg, hi)).ToList();
        var columns = new List<(double Centre, int Lit, int? Total)>();
        // Pitch between neighbours, as a multiple of a column's width: 1.5 on
        // the Drake, 1.6 on the Prospector.
        var width = stacks.Select(s => s.Max(b => b.W)).Order().ElementAt(stacks.Count / 2);
        for (var i = 0; i < stacks.Count; i++)
        {
            if (i > 0)
            {
                var gap = stacks[i].Average(b => b.Centre) - stacks[i - 1].Average(b => b.Centre);
                var missing = (int)Math.Round(gap / (1.55 * width)) - 1;
                for (var m = 0; m < missing; m++) columns.Add((0, 0, null));
            }
            columns.Add((stacks[i].Average(b => b.Centre), read[i].Lit, read[i].Total));
        }
        return ([.. columns.Select((c, i) => new PowerColumn(i < Names.Length ? Names[i] : "OTHER", c.Lit, c.Total))], stacks);
    }

    /// <summary>Filled rectangles of lit pixels the size of a pip or a run of them.</summary>
    private static List<Block> Blocks(float[] lum, float litLevel)
    {
        var seen = new bool[lum.Length];
        var blocks = new List<Block>();
        var queue = new Queue<int>();
        for (var start = 0; start < lum.Length; start++)
        {
            if (seen[start] || lum[start] < litLevel) continue;
            int left = Width, top = Height, right = -1, bottom = -1, area = 0;
            seen[start] = true;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var p = queue.Dequeue();
                int x = p % Width, y = p / Width;
                area++;
                left = Math.Min(left, x); right = Math.Max(right, x);
                top = Math.Min(top, y); bottom = Math.Max(bottom, y);
                foreach (var n in (ReadOnlySpan<int>)[x > 0 ? p - 1 : -1, x < Width - 1 ? p + 1 : -1, y > 0 ? p - Width : -1, y < Height - 1 ? p + Width : -1])
                {
                    if (n < 0 || seen[n] || lum[n] < litLevel) continue;
                    seen[n] = true;
                    queue.Enqueue(n);
                }
            }
            var block = new Block(left, top, right, bottom);
            // A pip is a filled box a tenth of the screen wide: the text, the
            // thermometers beside the stacks (a sixtieth) and the title and
            // progress bars (a third and more, and flat) all fail one test.
            if (block.W < 0.07 * Width || block.W > 0.3 * Width || block.H < 0.02 * Height) continue;
            if (block.W > 10.0 * block.H) continue;
            if (area < 0.6 * block.W * block.H) continue;
            blocks.Add(block);
        }
        // Every system's pips are drawn the same width, within the angle the
        // screen is seen at; the OUTPUT box's lit badge, a little under half
        // that, is the one thing that otherwise passes for a pip.
        if (blocks.Count < 2) return blocks;
        var usual = blocks.Select(b => b.W).Order().ElementAt(blocks.Count / 2);
        return [.. blocks.Where(b => b.W >= 0.6 * usual && b.W <= 1.6 * usual)];
    }

    /// <summary>Blocks over one another are one column.</summary>
    private static List<List<Block>> Stack(List<Block> blocks)
    {
        var stacks = new List<List<Block>>();
        foreach (var block in blocks.OrderBy(b => b.Centre))
        {
            var into = stacks.FirstOrDefault(s => s.Any(o =>
                Math.Min(o.Right, block.Right) - Math.Max(o.Left, block.Left) >= 0.5 * Math.Min(o.W, block.W)));
            if (into is null) stacks.Add([block]);
            else into.Add(block);
        }
        foreach (var s in stacks) s.Sort((p, q) => p.Top.CompareTo(q.Top));
        return [.. stacks.OrderBy(s => s.Average(b => b.Centre))];
    }

    /// <summary>One column's lit pips and its room, from its blocks and the outlines above them.</summary>
    private static (int Lit, int? Total) Column(float[] lum, List<Block> stack, float bg, float hi)
    {
        var left = (int)stack.Average(b => b.Left);
        var right = (int)stack.Average(b => b.Right);
        var inset = (right - left) / 5;
        int x0 = left + inset, x1 = right - inset;
        float Row(int y)
        {
            var sum = 0f;
            for (var x = x0; x <= x1; x++) sum += lum[y * Width + x];
            return sum / (x1 - x0 + 1);
        }

        // Lit pips: each block, and each divider inside one. A divider is a
        // run of rows under the block's own level with lit rows on both
        // sides of it: unwarped, the Prospector's line falls from 208 to 145
        // and the Drake's dashes to about 162 of 182. The fade at a block's
        // own top and bottom has lit rows on one side only, which is what
        // keeps the Drake's five separate bars from reading as fourteen.
        var lit = 0;
        var usualBar = stack.Select(b => b.H).Order().ElementAt(stack.Count / 2);
        foreach (var block in stack)
        {
            var rows = Enumerable.Range(block.Top, block.H).Select(Row).ToArray();
            var level = rows.Order().ElementAt(rows.Length / 2);
            // Against the screen's own contrast, not a fixed share: the
            // Drake's dashes are 6 to 8% under its fill, the bars' rows flat
            // to a level or two.
            var drop = Math.Max(5f, 0.05f * (level - bg));
            var recover = Math.Max(3f, 0.02f * (level - bg));
            var dividers = 0;
            var seenLit = false;
            var inDip = false;
            for (var i = 0; i < rows.Length; i++)
            {
                if (rows[i] >= level - recover)
                {
                    if (inDip) dividers++;
                    seenLit = true;
                    inDip = false;
                }
                else if (rows[i] < level - drop && seenLit) inDip = true;
            }
            // A bar no taller than the stack's usual bar is one pip, whatever
            // its rows did: with the corners a few pixels out the Drake's
            // bars bleed into each other and a fade looks like a divider.
            var most = stack.Count > 1 ? Math.Max(1, (int)Math.Round(block.H / (double)usualBar)) : int.MaxValue;
            lit += Math.Min(dividers + 1, most);
        }

        var litTop = stack.Min(b => b.Top);
        var litBottom = stack.Max(b => b.Bottom);
        var pitch = (litBottom - litTop + 1.0) / lit;

        // Empty pips above: each one's outline lifts a row over the dark of
        // its inside. Walked up from the lit top, one pip's pitch at a time,
        // until the outlines stop.
        var floor = (int)Math.Max(0, litTop - 0.8 * Height);
        var above = Enumerable.Range(floor, litTop - floor).Select(Row).ToArray();
        if (above.Length < 4) return (lit, lit);
        var dark = above.Order().ElementAt(above.Length / 4);
        var rise = Math.Max(6f, 0.06f * (hi - bg));
        // Each boundary as the run of rows that rose: an outline is a few
        // rows, two boxes with a gap between them draw two lines close
        // together, and text above the stack - the IR, EM and CS readouts -
        // is a band twenty rows thick, which ends the walk below.
        var outlines = new List<(int Top, int Bottom)>();
        for (var i = 0; i < above.Length; i++)
        {
            if (above[i] < dark + rise) continue;
            var y = floor + i;
            if (outlines.Count > 0 && y - outlines[^1].Bottom <= 0.015 * Height) outlines[^1] = (outlines[^1].Top, y);
            else outlines.Add((y, y));
        }
        outlines.Reverse();   // nearest the lit top first

        var empty = 0;
        var from = (double)litTop;
        var step = pitch;
        foreach (var (top, bottom) in outlines)
        {
            var gap = from - bottom;
            if (gap < 0.35 * step) continue;            // the lit top's own edge
            if (gap > 1.5 * step) break;                // the stack ended
            if (bottom - top > 0.03 * Height) break;    // text, not an outline
            if (top < 0.03 * Height) break;             // cut by the mark's top edge: the readouts, half seen
            empty++;
            // The empties set the pitch from here on: a lit block measured
            // across merged pips is the less certain of the two.
            if (empty == 1 && gap > 0.6 * step) step = gap;
            from = bottom;
        }
        return (lit, lit + empty);
    }

    private static readonly Regex Fraction = new(@"(\d{1,3})\s*[/|l]\s*(\d{1,3})", RegexOptions.Compiled);

    /// <summary>
    /// Whether the text on the flat picture is the power screen's, the
    /// OUTPUT box's figures when they read, and where its label sits.
    /// </summary>
    /// <remarks>
    /// The title is spaced out on screen, P O W E R  M A N A G E M E N T, so
    /// spaces are dropped before it is looked for, and either word is
    /// enough: on the Prospector it is dark letters on a lit bar, and on the
    /// Drake it ran off the bottom of the mark. Read on 2026-12-18 from both
    /// screenshots as "POWER HANAGEMENT" and "POWE".
    /// </remarks>
    public static PowerText Text(IReadOnlyList<ScreenTextLine> lines)
    {
        var squashed = lines.Select(l => (Line: l, Text: Regex.Replace(l.Text.ToUpperInvariant(), @"\s+", ""))).ToList();
        var label = squashed.FirstOrDefault(l => l.Text.Contains("OUTPUT", StringComparison.Ordinal)).Line;
        var page = label is not null
            || squashed.Any(l => l.Text.Contains("POWER", StringComparison.Ordinal) || l.Text.Contains("MANAGEMENT", StringComparison.Ordinal));
        var at = label is null ? null : new[] { label.Left / Width, label.Top / Height };

        var figures = lines
            .Select(l => (Line: l, Match: Fraction.Match(l.Text)))
            .Where(l => l.Match.Success && l.Line.Left < 0.45 * Width)
            .ToList();
        // The first figure under OUTPUT; the battery's "0 / 0" sits further down.
        var pick = label is null
            ? figures.OrderBy(f => f.Line.Top).FirstOrDefault()
            : figures.Where(f => f.Line.Top > label.Top).OrderBy(f => f.Line.Top).FirstOrDefault();
        return pick.Match is null
            ? new PowerText(page, null, null, at)
            : new PowerText(page, int.Parse(pick.Match.Groups[1].Value), int.Parse(pick.Match.Groups[2].Value), at);
    }

    /// <summary>
    /// How far the OUTPUT label may sit from where it was when the screen was
    /// marked, in fractions of the flat picture, before the read is put down
    /// to the pilot's head having moved: at 16:01:49 on 2026-10-03 the
    /// Prospector's screen had slid a fifth of its width, blurred, and a
    /// read through the mark found pips that were not there.
    /// </summary>
    public const double Drift = 0.04;
}

/// <summary>One look at the power screen through a mark: a reading, or why there is none.</summary>
/// <param name="Reading">The pips and the OUTPUT figures; null when the look failed.</param>
/// <param name="Why">Why it failed, in a sentence the page can show.</param>
/// <param name="Text">What the text said, kept with a mark so later looks can be checked against it.</param>
public sealed record PowerLook(PowerReading? Reading, string? Why, PowerText? Text)
{
    public static PowerLook Not(string why, PowerText? text = null) => new(null, why, text);
}

/// <summary>What the text on the flat picture said.</summary>
/// <param name="Page">Whether it is the POWER MANAGEMENT screen.</param>
/// <param name="Output">The OUTPUT box's first figure.</param>
/// <param name="OutputOf">Its second.</param>
/// <param name="OutputAt">Where the OUTPUT label's top-left sits, x and y in fractions of the flat picture; null when it did not read.</param>
public sealed record PowerText(bool Page, int? Output, int? OutputOf, double[]? OutputAt);

/// <summary>
/// The marked power screens, one a ship, in <c>power-screens.json</c> in the
/// data folder.
/// </summary>
public sealed class PowerScreenStore
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web) { WriteIndented = true };
    private readonly string _path;
    private readonly Lock _gate = new();
    private Dictionary<string, PowerMark> _marks;

    public PowerScreenStore(string? folder = null)
    {
        _path = Path.Combine(folder ?? Core.AppPaths.Root, "power-screens.json");
        _marks = Load(_path);
    }

    private static Dictionary<string, PowerMark> Load(string path)
    {
        try
        {
            if (!File.Exists(path)) return [];
            var list = JsonSerializer.Deserialize<List<PowerMark>>(File.ReadAllText(path), Json) ?? [];
            return list.Where(m => m.Valid()).ToDictionary(m => m.Ship, StringComparer.OrdinalIgnoreCase);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            // A file that will not read is as good as no marks; marking again writes a good one.
            return [];
        }
    }

    /// <summary>Every mark, ship by ship.</summary>
    public IReadOnlyList<PowerMark> All
    {
        get { lock (_gate) return [.. _marks.Values.OrderBy(m => m.Ship, StringComparer.OrdinalIgnoreCase)]; }
    }

    /// <summary>The mark for this ship, else the one made with no ship known, else null.</summary>
    public PowerMark? For(string? ship)
    {
        lock (_gate)
        {
            if (ship is not null && _marks.TryGetValue(ship, out var own)) return own;
            return _marks.GetValueOrDefault(PowerMark.AnyShip);
        }
    }

    public void Save(PowerMark mark)
    {
        lock (_gate)
        {
            _marks[mark.Ship] = mark;
            Write();
        }
    }

    public bool Forget(string ship)
    {
        lock (_gate)
        {
            if (!_marks.Remove(ship)) return false;
            Write();
            return true;
        }
    }

    private void Write()
    {
        Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
        var temp = _path + ".part";
        File.WriteAllText(temp, JsonSerializer.Serialize(_marks.Values.ToList(), Json));
        File.Move(temp, _path, overwrite: true);
    }
}
