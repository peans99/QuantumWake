using System.Buffers.Binary;
using System.Numerics;
using Quantumwake.Core.GameData;

namespace Quantumwake.Tests;

/// <summary>
/// The outline traced from a hull's own model (1.4.37), for the hulls whose
/// game files carry no picture of their own. Each mesh here is packed by
/// <see cref="ModelMesh"/>'s own writer, so the tracer reads exactly what the
/// server hands it, and the shapes are simple enough that where each one
/// lands in the picture can be said in advance.
/// </summary>
public class HullSilhouetteTests
{
    private static readonly float[] Identity = Rows(Matrix4x4.Identity);

    private static float[] Rows(Matrix4x4 m) =>
        [m.M11, m.M12, m.M13, m.M14, m.M21, m.M22, m.M23, m.M24, m.M31, m.M32, m.M33, m.M34, m.M41, m.M42, m.M43, m.M44];

    /// <summary>A packed mesh of flat triangles in one node, plus any helper nodes (name, where).</summary>
    private static byte[] Mesh(float[][] triangles, params (string Name, Vector3 At)[] helpers)
    {
        var nodes = new List<MeshNode> { new("body", -1, Identity, false) };
        nodes.AddRange(helpers.Select(h => new MeshNode(h.Name, 0, Rows(Matrix4x4.CreateTranslation(h.At)), true)));
        var positions = triangles.SelectMany(t => t).ToList();
        var vertices = positions.Count / 3;
        var indices = Enumerable.Range(0, vertices).Select(i => (uint)i).ToList();
        var header = new MeshHeader(vertices, indices.Count, [], nodes,
            vertices == 0 ? [] : [new MeshSubset(0, -1, 0, 0, indices.Count)]);
        return ModelMesh.Encode(header, positions, Enumerable.Repeat((sbyte)0, vertices * 4).ToList(),
            Enumerable.Repeat(0f, vertices * 2).ToList(), indices);
    }

    /// <summary>A rectangle from (x0, y0) to (x1, y1) on the ground plane, as two triangles.</summary>
    private static float[][] Box(float x0, float y0, float x1, float y1) =>
    [
        [x0, y0, 0, x1, y0, 0, x1, y1, 0],
        [x0, y0, 0, x1, y1, 0, x0, y1, 0],
    ];

    private static ModelEntity Hull(string geometry, params ModelLoadout[] loadout) =>
        new("TEST_Hull", geometry, null, null, null, true, [], loadout);

    private static HullSilhouette.Shape? Trace(ModelEntity hull, Dictionary<string, byte[]> meshes,
        Dictionary<string, ModelEntity>? items = null) =>
        HullSilhouette.Trace(hull, c => items?.GetValueOrDefault(c), p => meshes.GetValueOrDefault(p),
            (type, _) => type?.StartsWith("WeaponGun", StringComparison.Ordinal) == true);

    private static byte At(HullSilhouette.Shape s, double across, double down) =>
        s.Alpha[(int)(down * (s.Height - 1)) * s.Width + (int)(across * (s.Width - 1))];

    [Fact]
    public void The_nose_points_right_as_every_game_icon_does()
    {
        // An arrowhead 10 m across and 20 m long, nose forward (+Y).
        var meshes = new Dictionary<string, byte[]> { ["hull.cga"] = Mesh([[-5, 0, 0, 5, 0, 0, 0, 20, 0]]) };
        var s = Trace(Hull("hull.cga"), meshes)!;

        // The long side is the length, drawn across.
        Assert.InRange(s.Width, HullSilhouette.LongSide - 4, HullSilhouette.LongSide);
        Assert.InRange(s.Height, 250, 260);
        // Wide at the tail on the left, a point at the nose on the right.
        Assert.Equal(255, At(s, .02, .1));
        Assert.Equal(255, At(s, .02, .9));
        Assert.Equal(0, At(s, .95, .1));
        Assert.Equal(255, At(s, .98, .5));
    }

    [Fact]
    public void Starboard_is_drawn_below_and_the_tail_to_the_left()
    {
        // A 10 by 20 m body with a 10 m stub out to starboard (+X) at the tail.
        var meshes = new Dictionary<string, byte[]> { ["hull.cga"] = Mesh([.. Box(-5, 0, 5, 20), .. Box(5, 0, 15, 5)]) };
        var s = Trace(Hull("hull.cga"), meshes)!;

        Assert.Equal(s.Width, s.Height);
        Assert.Equal(255, At(s, .1, .9));   // the stub: aft, starboard
        Assert.Equal(0, At(s, .9, .9));     // nothing forward on that side
        Assert.Equal(255, At(s, .9, .25));  // the body runs the whole length
    }

    [Fact]
    public void A_part_hangs_on_the_node_its_port_names_and_hidden_kinds_stay_off()
    {
        // A 2 by 20 m body; a gun port 10 m to starboard, a power plant port 10 m to port.
        var meshes = new Dictionary<string, byte[]>
        {
            ["hull.cga"] = Mesh(Box(-1, 0, 1, 20), ("hardpoint_gun", new Vector3(10, 10, 0)), ("hardpoint_power", new Vector3(-10, 10, 0))),
            ["gun.cgf"] = Mesh(Box(-1, -1, 1, 1)),
            ["power.cgf"] = Mesh(Box(-1, -1, 1, 1)),
        };
        var items = new Dictionary<string, ModelEntity>
        {
            ["GUN"] = new("GUN", "gun.cgf", null, null, "WeaponGun/Gun", false, [], []),
            ["POWER"] = new("POWER", "power.cgf", null, null, "PowerPlant/Power", false, [], []),
        };
        var hull = Hull("hull.cga", new ModelLoadout("hardpoint_gun", "GUN", []), new ModelLoadout("hardpoint_power", "POWER", []));
        var s = Trace(hull, meshes, items)!;

        // From the body at X -1 to the gun's far edge at X 11: twelve metres
        // down, twenty across. The power plant, inside the hull in a real
        // ship, would have pushed the top out to X -11.
        Assert.InRange(s.Height / (double)s.Width, .58, .62);
        Assert.Equal(255, At(s, .5, .95));
        Assert.Equal(0, At(s, .5, .5));
    }

    [Fact]
    public void A_port_named_by_a_helper_and_an_empty_mount_pass_their_parts_down()
    {
        // The hull's helper table sends the "rack" port to the node
        // "rack_attach", 30 m forward. The "mount" port has no node and no
        // model, and the gun it carries hangs on the hull's "mount_gun", 10 m aft.
        var meshes = new Dictionary<string, byte[]>
        {
            ["hull.cga"] = Mesh(Box(-1, 0, 1, 20), ("rack_attach", new Vector3(0, 30, 0)), ("mount_gun", new Vector3(0, -10, 0))),
            ["gun.cgf"] = Mesh(Box(-1, -1, 1, 1)),
        };
        var items = new Dictionary<string, ModelEntity>
        {
            ["GUN"] = new("GUN", "gun.cgf", null, null, "WeaponGun/Gun", false, [], []),
        };
        var hull = new ModelEntity("TEST_Hull", "hull.cga", null, null, null, true, [],
            [new ModelLoadout("rack", "GUN", []), new ModelLoadout("mount", null, [new ModelLoadout("mount_gun", "GUN", [])])],
            new Dictionary<string, string> { ["rack"] = "rack_attach" });
        var s = Trace(hull, meshes, items)!;

        // 42 m from the aft gun to the forward one, 2 m across. Either gun
        // missing would leave 31 m.
        Assert.InRange(s.Width / (double)s.Height, 19, 23);
    }

    [Fact]
    public void A_pinhole_is_filled_and_a_real_opening_stays_open()
    {
        // A 20 m square with a 0.5 m gap in the middle (a seam seen from
        // above), and a 20 m square frame round a 10 m hole.
        var seam = new Dictionary<string, byte[]> { ["hull.cga"] = Mesh([.. Box(-10, 0, 10, 9.75f), .. Box(-10, 10.25f, 10, 20), .. Box(-10, 9.75f, -.25f, 10.25f), .. Box(.25f, 9.75f, 10, 10.25f)]) };
        var ring = new Dictionary<string, byte[]> { ["hull.cga"] = Mesh([.. Box(-10, 0, 10, 5), .. Box(-10, 15, 10, 20), .. Box(-10, 5, -5, 15), .. Box(5, 5, 10, 15)]) };

        Assert.Equal(255, At(Trace(Hull("hull.cga"), seam)!, .5, .5));
        Assert.Equal(0, At(Trace(Hull("hull.cga"), ring)!, .5, .5));
    }

    [Fact]
    public void Nothing_to_trace_is_null_rather_than_an_empty_picture()
    {
        Assert.Null(Trace(Hull("missing.cga"), []));
        Assert.Null(Trace(Hull("empty.cga"), new() { ["empty.cga"] = Mesh([]) }));
        Assert.Null(Trace(Hull("junk.cga"), new() { ["junk.cga"] = [1, 2, 3, 4, 5, 6, 7, 8, 9] }));
    }

    [Fact]
    public void The_picture_is_a_png_of_the_traced_size_white_where_the_hull_is()
    {
        var meshes = new Dictionary<string, byte[]> { ["hull.cga"] = Mesh(Box(-5, 0, 5, 20)) };
        var hull = Hull("hull.cga");
        var shape = Trace(hull, meshes)!;
        var icon = HullSilhouette.Draw(hull, _ => null, p => meshes.GetValueOrDefault(p), (_, _) => false)!;

        Assert.Equal(new byte[] { 0x89, 0x50, 0x4E, 0x47 }, icon.Png[..4]);
        Assert.Equal(shape.Width, BinaryPrimitives.ReadInt32BigEndian(icon.Png.AsSpan(16)));
        Assert.Equal(shape.Height, BinaryPrimitives.ReadInt32BigEndian(icon.Png.AsSpan(20)));
        Assert.Equal((shape.Width, shape.Height), (icon.Width, icon.Height));
    }

    [Fact]
    public void A_packed_mesh_unpacks_to_what_was_packed()
    {
        var bytes = Mesh(Box(0, 0, 1, 2), ("hardpoint_x", new Vector3(1, 2, 3)));
        var (header, positions, indices) = ModelMesh.Unpack(bytes)!.Value;

        Assert.Equal(6, header.Vertices);
        Assert.Equal(new[] { "body", "hardpoint_x" }, header.Nodes.Select(n => n.Name));
        Assert.Equal(new[] { 0f, 0, 0, 1, 0, 0, 1, 2, 0 }, positions[..9]);
        Assert.Equal(new uint[] { 0, 1, 2, 3, 4, 5 }, indices);
        Assert.Null(ModelMesh.Unpack(new byte[] { (byte)'Q', (byte)'W', (byte)'M', (byte)'1', 255, 255, 255, 127 }));
    }
}
