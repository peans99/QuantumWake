using System.Numerics;

namespace Quantumwake.Core.GameData;

/// <summary>
/// A hull's outline from straight above, traced from its own 3D model, for a
/// hull whose game files carry no picture of its own.
/// </summary>
/// <remarks>
/// <para>
/// Since 1.4.22 a vehicle icon the files borrow from another hull is dropped
/// (<see cref="GameVehicles.IconNamesThisHull"/>): the Constellation Mk V
/// Centaurus names the Cutlass's. That left 36 hulls on 5.0 drawing a generic
/// fighter, honest but nothing like a Constellation. Every one of them has a
/// model the game draws it with, and a model cannot be another hull's shape:
/// it is the shape.
/// </para>
/// <para>
/// The silhouette is assembled the way the 3D view assembles the ship: the
/// hull's packed mesh (<see cref="ModelMesh"/>, what <c>/api/models/mesh</c>
/// serves, damage and proxies already left out), and each part of the stock
/// loadout the view would draw hung on the hull's node of its port's name.
/// The triangles are then flattened onto the ground plane and filled, three
/// samples a pixel each way, so an edge is as soft as an icon's.
/// </para>
/// <para>
/// The result is what <see cref="VehicleIcons.Convert"/> makes of an icon:
/// white on transparent, cropped to the shape, nose to the right as the game
/// draws every icon. A page that masks an icon masks this the same way and
/// turns it nose-up the same way.
/// </para>
/// </remarks>
public static class HullSilhouette
{
    /// <summary>Raised when what <see cref="Draw"/> makes changes, so a cached outline is traced again.</summary>
    public const int Version = 1;

    /// <summary>Pixels along the longer side, as drawn; an icon's silhouette spans 300 to 600 of its 1024.</summary>
    internal const int LongSide = 512;

    private const int Samples = 3;

    // The scene endpoint's own limit on how deep a loadout is followed.
    private const int MaxDepth = 6;

    /// <summary>
    /// Traces <paramref name="hull"/> and the parts on it, or null when there
    /// is no mesh to trace.
    /// </summary>
    /// <param name="hull">The vehicle's catalogue entry.</param>
    /// <param name="find">The catalogue: an item's entry by class.</param>
    /// <param name="mesh">A packed mesh by model path (<c>ModelLibrary.Mesh</c>, cached on disk).</param>
    /// <param name="visible">Whether the 3D view draws a part of this type and model.</param>
    public static VehicleIcon? Draw(ModelEntity hull, Func<string, ModelEntity?> find, Func<string, byte[]?> mesh,
        Func<string?, string?, bool> visible)
    {
        if (Trace(hull, find, mesh, visible) is not { } shape) return null;
        var rgba = new byte[shape.Width * shape.Height * 4];
        for (var i = 0; i < shape.Alpha.Length; i++)
        {
            rgba[i * 4] = rgba[i * 4 + 1] = rgba[i * 4 + 2] = 255;
            rgba[i * 4 + 3] = shape.Alpha[i];
        }
        return new VehicleIcon(VehicleIcons.EncodePng(rgba, shape.Width, shape.Height), shape.Width, shape.Height);
    }

    /// <summary>The coverage, one byte a pixel, rows from the left wing to the right, nose to the right.</summary>
    internal sealed record Shape(byte[] Alpha, int Width, int Height);

    internal static Shape? Trace(ModelEntity hull, Func<string, ModelEntity?> find, Func<string, byte[]?> mesh,
        Func<string?, string?, bool> visible)
    {
        var placed = new List<Placed>();

        Placed? Place(string geometry, Matrix4x4 at)
        {
            if (mesh(geometry) is not { } bytes || ModelMesh.Unpack(bytes) is not { } unpacked) return null;
            var one = new Placed(unpacked.Header, unpacked.Positions, unpacked.Indices, at);
            placed.Add(one);
            return one;
        }

        // The scene endpoint's rule (ModelEndpoints, Part): a part is drawn
        // when its kind shows on the outside, or when something under it does.
        bool Kept(ModelLoadout entry, int depth)
        {
            var item = entry.Class is null ? null : find(entry.Class);
            var children = depth < MaxDepth && entry.Children.Any(c => Kept(c, depth + 1));
            if (item is null) return children;
            return visible(item.Type, item.Geometry) || children;
        }

        // viewer3d.js attach: the port's helper name first, then its own, on
        // the model it hangs from; an empty mount passes its children down.
        void Attach(IReadOnlyList<ModelLoadout> parts, Placed parent, IReadOnlyDictionary<string, string>? helpers, int depth)
        {
            foreach (var entry in parts)
            {
                if (!Kept(entry, depth)) continue;
                var item = entry.Class is null ? null : find(entry.Class);
                var children = depth < MaxDepth ? entry.Children : [];
                var helper = helpers?.GetValueOrDefault(entry.Port);
                var node = parent.Node(helper) ?? parent.Node(entry.Port);
                if (node is null || item?.Geometry is not { Length: > 0 } geometry)
                {
                    // An empty mount still shows its children at the parent's nodes.
                    if (item?.Geometry is not { Length: > 0 } && children.Count > 0)
                        Attach(children, parent, item?.Helpers, depth + 1);
                    continue;
                }
                var model = Place(geometry, parent.World(node.Value));
                if (model is not null && children.Count > 0) Attach(children, model, item.Helpers, depth + 1);
            }
        }

        var root = Place(hull.Geometry, Matrix4x4.Identity);
        if (root is null) return null;
        Attach(hull.Loadout, root, hull.Helpers, 0);

        // CryEngine's axes: X to starboard, Y forward, Z up. From above with
        // the nose to the right, forward is across and starboard is down.
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (var p in placed)
            p.Triangles((a, b, c) =>
            {
                foreach (var v in (ReadOnlySpan<Vector2>)[a, b, c])
                {
                    if (v.X < minX) minX = v.X;
                    if (v.X > maxX) maxX = v.X;
                    if (v.Y < minY) minY = v.Y;
                    if (v.Y > maxY) maxY = v.Y;
                }
            });
        if (minX > maxX || maxX - minX + (maxY - minY) <= 0) return null;

        var span = Math.Max(maxX - minX, maxY - minY);
        var scale = (LongSide * Samples - 1) / span;
        var w = (int)MathF.Ceiling((maxY - minY) * scale) + 1;
        var h = (int)MathF.Ceiling((maxX - minX) * scale) + 1;
        var cover = new bool[w * h];

        foreach (var p in placed)
            p.Triangles((a, b, c) => Fill(cover, w, h,
                new Vector2((a.Y - minY) * scale, (a.X - minX) * scale),
                new Vector2((b.Y - minY) * scale, (b.X - minX) * scale),
                new Vector2((c.Y - minY) * scale, (c.X - minX) * scale)));

        FillEnclosed(cover, w, h);

        // Three by three samples to a pixel, then cropped to what shows, as
        // an icon is (the same 32-of-255 threshold).
        var fw = (w + Samples - 1) / Samples;
        var fh = (h + Samples - 1) / Samples;
        var alpha = new byte[fw * fh];
        for (var y = 0; y < h; y++)
            for (var x = 0; x < w; x++)
                if (cover[y * w + x]) alpha[y / Samples * fw + x / Samples]++;
        int left = fw, top = fh, right = -1, bottom = -1;
        for (var y = 0; y < fh; y++)
            for (var x = 0; x < fw; x++)
            {
                var i = y * fw + x;
                alpha[i] = (byte)(alpha[i] * 255 / (Samples * Samples));
                if (alpha[i] < 32) continue;
                left = Math.Min(left, x); right = Math.Max(right, x);
                top = Math.Min(top, y); bottom = Math.Max(bottom, y);
            }
        if (right < 0) return null;

        var cw = right - left + 1;
        var ch = bottom - top + 1;
        var cropped = new byte[cw * ch];
        for (var y = 0; y < ch; y++)
            Buffer.BlockCopy(alpha, (top + y) * fw + left, cropped, y * cw, cw);
        return new Shape(cropped, cw, ch);
    }

    /// <summary>
    /// Fills pinholes: seen from above, a seam between two panels or a gap
    /// round a vent shows the ground through the hull (two on the Gladius,
    /// one on the Freelancer, where the game's own icons have none). A hole
    /// the outside cannot reach is filled when it is under a four-hundredth
    /// of the picture. A real opening stays: the Hornet's engine bay, closed
    /// aft by the bar between its booms, is several times that, and the
    /// game's icon shows it open too.
    /// </summary>
    private static void FillEnclosed(bool[] cover, int w, int h)
    {
        var seen = new bool[cover.Length];
        var queue = new Queue<int>();
        var region = new List<int>();
        var small = cover.Length / 400;
        for (var start = 0; start < cover.Length; start++)
        {
            if (cover[start] || seen[start]) continue;
            region.Clear();
            var edge = false;
            seen[start] = true;
            queue.Enqueue(start);
            while (queue.Count > 0)
            {
                var i = queue.Dequeue();
                region.Add(i);
                var x = i % w;
                if (x == 0 || x == w - 1 || i < w || i >= cover.Length - w) edge = true;
                foreach (var n in (ReadOnlySpan<int>)[x > 0 ? i - 1 : -1, x < w - 1 ? i + 1 : -1, i - w, i + w])
                {
                    if (n < 0 || n >= cover.Length || cover[n] || seen[n]) continue;
                    seen[n] = true;
                    queue.Enqueue(n);
                }
            }
            if (!edge && region.Count < small)
                foreach (var i in region) cover[i] = true;
        }
    }

    /// <summary>Marks every sample whose centre the triangle covers, edges included, either winding.</summary>
    private static void Fill(bool[] cover, int w, int h, Vector2 a, Vector2 b, Vector2 c)
    {
        var area = Edge(a, b, c);
        if (area == 0 || float.IsNaN(area)) return;
        var x0 = Math.Max(0, (int)MathF.Ceiling(MathF.Min(a.X, MathF.Min(b.X, c.X)) - .5f));
        var x1 = Math.Min(w - 1, (int)MathF.Floor(MathF.Max(a.X, MathF.Max(b.X, c.X)) - .5f));
        var y0 = Math.Max(0, (int)MathF.Ceiling(MathF.Min(a.Y, MathF.Min(b.Y, c.Y)) - .5f));
        var y1 = Math.Min(h - 1, (int)MathF.Floor(MathF.Max(a.Y, MathF.Max(b.Y, c.Y)) - .5f));
        for (var y = y0; y <= y1; y++)
            for (var x = x0; x <= x1; x++)
            {
                var p = new Vector2(x + .5f, y + .5f);
                var e0 = Edge(b, c, p);
                var e1 = Edge(c, a, p);
                var e2 = Edge(a, b, p);
                if (area > 0 ? e0 >= 0 && e1 >= 0 && e2 >= 0 : e0 <= 0 && e1 <= 0 && e2 <= 0)
                    cover[y * w + x] = true;
            }
    }

    private static float Edge(Vector2 a, Vector2 b, Vector2 p) => (b.X - a.X) * (p.Y - a.Y) - (b.Y - a.Y) * (p.X - a.X);

    /// <summary>One packed model where it hangs: its nodes' world transforms, found by name as the view finds them.</summary>
    private sealed class Placed
    {
        private readonly MeshHeader _header;
        private readonly float[] _positions;
        private readonly uint[] _indices;
        private readonly Matrix4x4?[] _world;
        private readonly Matrix4x4 _at;
        private readonly Dictionary<string, int> _byName = new(StringComparer.OrdinalIgnoreCase);

        public Placed(MeshHeader header, float[] positions, uint[] indices, Matrix4x4 at)
        {
            _header = header;
            _positions = positions;
            _indices = indices;
            _at = at;
            _world = new Matrix4x4?[header.Nodes.Count];
            // The view keeps the last node of a name (a Map set in order).
            for (var i = 0; i < header.Nodes.Count; i++) _byName[header.Nodes[i].Name] = i;
        }

        public int? Node(string? name) => name is not null && _byName.TryGetValue(name, out var i) ? i : null;

        /// <summary>
        /// A node's transform in the hull's space. The packed matrices are
        /// System.Numerics' row-vector form read out row by row, so they go
        /// back into a Matrix4x4 in the same order, and a child's world is its
        /// local times its parent's world.
        /// </summary>
        public Matrix4x4 World(int node) => World(node, 0);

        private Matrix4x4 World(int node, int depth)
        {
            if (_world[node] is { } known) return known;
            var n = _header.Nodes[node];
            var m = n.Matrix;
            var local = m.Length == 16
                ? new Matrix4x4(m[0], m[1], m[2], m[3], m[4], m[5], m[6], m[7], m[8], m[9], m[10], m[11], m[12], m[13], m[14], m[15])
                : Matrix4x4.Identity;
            // A parent can come after its child: the Mk V's first node,
            // geo_body, hangs from node 151. A chain longer than the table is
            // a loop, which the packer never writes, and is cut there.
            var parent = n.Parent >= 0 && n.Parent < _world.Length && n.Parent != node && depth < _world.Length
                ? World(n.Parent, depth + 1)
                : _at;
            var world = local * parent;
            _world[node] = world;
            return world;
        }

        /// <summary>Every drawn triangle, flattened to its X and Y in the hull's space.</summary>
        public void Triangles(Action<Vector2, Vector2, Vector2> each)
        {
            var vertices = _positions.Length / 3;
            foreach (var s in _header.Subsets)
            {
                var world = s.Node >= 0 && s.Node < _world.Length ? World(s.Node) : _at;
                var end = Math.Min((long)s.First + s.Count, _indices.Length);
                for (long i = s.First; i + 2 < end; i += 3)
                {
                    var i0 = _indices[i]; var i1 = _indices[i + 1]; var i2 = _indices[i + 2];
                    if (i0 >= vertices || i1 >= vertices || i2 >= vertices) continue;
                    each(Flat(i0, world), Flat(i1, world), Flat(i2, world));
                }
            }
        }

        private Vector2 Flat(uint v, Matrix4x4 world)
        {
            var p = Vector3.Transform(new Vector3(_positions[v * 3], _positions[v * 3 + 1], _positions[v * 3 + 2]), world);
            return new Vector2(p.X, p.Y);
        }
    }
}
