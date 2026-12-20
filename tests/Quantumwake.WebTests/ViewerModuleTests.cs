namespace Quantumwake.WebTests;

/// <summary>
/// The 3D viewer's own module: the formats it unpacks and the rule it sorts
/// a hull's inside from its outside by.
/// </summary>
/// <remarks>
/// Each buffer here is built the way the server writes it (<c>ModelMesh.cs</c>
/// for the mesh, a DDS header as Microsoft lays it out for the textures), so
/// a change on either side that the other does not follow shows up as a
/// number, not as a ship drawn blank.
/// </remarks>
public sealed class ViewerModuleTests
{
    private readonly Viewer _viewer = new();

    /// <summary>
    /// Builders for the two byte formats, kept in the page so a test reads as
    /// a spec: so many vertices, this fourCC, these mips.
    /// </summary>
    private const string Builders = """
        /* QWM1: magic, 32-bit header length, JSON header padded to four bytes,
           then positions (3 floats), normals (4 bytes), uvs (2 floats), 32-bit
           indices - the layout ModelMesh.cs documents. */
        globalThis.qwm = (header, positions, uvs, indices) => {
          const json = JSON.stringify(header);
          const bytes = Array.from(json, c => c.charCodeAt(0));
          const padded = bytes.length + (4 - bytes.length % 4) % 4;
          const n = header.vertices;
          const buf = new ArrayBuffer(8 + padded + n * 12 + n * 4 + n * 8 + indices.length * 4);
          const view = new DataView(buf);
          [0x51, 0x57, 0x4d, 0x31].forEach((b, i) => view.setUint8(i, b));
          view.setUint32(4, padded, true);
          bytes.forEach((b, i) => view.setUint8(8 + i, b));
          let at = 8 + padded;
          positions.forEach((v, i) => view.setFloat32(at + i * 4, v, true)); at += n * 12;
          at += n * 4;
          uvs.forEach((v, i) => view.setFloat32(at + i * 4, v, true)); at += n * 8;
          indices.forEach((v, i) => view.setUint32(at + i * 4, v, true));
          return buf;
        };

        /* A DDS: 'DDS ' magic, height at 12, width at 16, mip count at 28, the
           pixel format's fourCC at 84; a DX10 header adds the DXGI format at
           128 and the data starts at 148. The payload is zeros of the size
           the block format says. */
        globalThis.dds = ({ width, height, mips = 1, fourCC, dxgi = null, block = 8, bytes = null }) => {
          const headerLength = dxgi === null ? 128 : 148;
          let size = 0, w = width, h = height;
          for (let i = 0; i < mips; i++) {
            size += Math.max(1, (w + 3) >> 2) * Math.max(1, (h + 3) >> 2) * block;
            w = Math.max(1, w >> 1); h = Math.max(1, h >> 1);
          }
          const buf = new ArrayBuffer(headerLength + (bytes === null ? size : bytes));
          const view = new DataView(buf);
          view.setUint32(0, 0x20534444, true);
          view.setUint32(12, height, true);
          view.setUint32(16, width, true);
          view.setUint32(28, mips, true);
          Array.from(fourCC, (c, i) => view.setUint8(84 + i, c.charCodeAt(0)));
          if (dxgi !== null) view.setUint32(128, dxgi, true);
          return buf;
        };
        """;

    public ViewerModuleTests() => _viewer.Do(Builders);

    [Fact]
    public void The_module_announces_itself_the_way_the_dashboard_waits_for()
    {
        // app.js adds the script tag and resolves on qw3d-ready, then calls
        // window.QW3D.openModel: both halves have to be there.
        Assert.Equal("function", _viewer.Text("typeof window.QW3D.openModel"));
        Assert.Equal("function", _viewer.Text("typeof window.QW3D.closeModel"));
        Assert.Contains("qw3d-ready", (object[])_viewer.Eval("__events")!);
    }

    [Fact]
    public void A_packed_mesh_unpacks_to_its_header_and_four_buffers()
    {
        _viewer.Do("""
            const header = { vertices: 2, indices: 3, materials: ['objects/a.mtl'], nodes: [{ n: 'root', p: -1, m: [], h: false }], subsets: [] };
            globalThis.mesh = __viewer.parseMesh(qwm(header, [1, 2, 3, 4, 5, 6], [0.5, 0.25, 0.75, 1], [0, 1, 0]));
            """);

        Assert.Equal(2, _viewer.Number("mesh.header.vertices"));
        Assert.Equal("objects/a.mtl", _viewer.Text("mesh.header.materials[0]"));
        Assert.Equal("root", _viewer.Text("mesh.header.nodes[0].n"));

        // The second vertex's x, the second uv's u, and the index run.
        Assert.Equal(4, _viewer.Number("mesh.positions[3]"));
        Assert.Equal(6, _viewer.Number("mesh.positions.length"));
        Assert.Equal(8, _viewer.Number("mesh.normals.length"));
        Assert.Equal(0.75, _viewer.Number("mesh.uvs[2]"));
        Assert.Equal(3, _viewer.Number("mesh.indices.length"));
        Assert.Equal(1, _viewer.Number("mesh.indices[1]"));
    }

    [Fact]
    public void A_buffer_that_is_not_a_packed_mesh_is_refused_not_misread()
    {
        _viewer.Do("""
            const wrong = qwm({ vertices: 1, indices: 0, materials: [], nodes: [], subsets: [] }, [0, 0, 0], [0, 0], []);
            new DataView(wrong).setUint8(3, 0x32); // QWM2
            globalThis.refused = __viewer.parseMesh(wrong);
            """);

        Assert.True(_viewer.Truth("refused === null"));
    }

    [Fact]
    public void A_legacy_DXT1_texture_reads_its_mip_chain()
    {
        // 8 × 8 with two mips: a 2 × 2 block level of 32 bytes, then one block of 8.
        _viewer.Do("globalThis.tex = __viewer.parseDds(dds({ width: 8, height: 8, mips: 2, fourCC: 'DXT1', block: 8 }), { s3tc: true });");

        Assert.Equal("dxt1", _viewer.Text("tex.kind"));
        Assert.Equal(33777, _viewer.Number("tex.format"));
        Assert.False(_viewer.Truth("tex.srgb"));
        Assert.Equal(2, _viewer.Number("tex.mipmaps.length"));
        Assert.Equal(32, _viewer.Number("tex.mipmaps[0].data.length"));
        Assert.Equal(8, _viewer.Number("tex.mipmaps[0].width"));
        Assert.Equal(4, _viewer.Number("tex.mipmaps[1].width"));
        Assert.Equal(8, _viewer.Number("tex.mipmaps[1].data.length"));
    }

    [Fact]
    public void A_DX10_BC7_texture_reads_as_sRGB_from_the_DXGI_format()
    {
        _viewer.Do("globalThis.bc7 = __viewer.parseDds(dds({ width: 4, height: 4, fourCC: 'DX10', dxgi: 99, block: 16 }), { bptc: true });");

        Assert.Equal("bc7", _viewer.Text("bc7.kind"));
        Assert.Equal(36492, _viewer.Number("bc7.format"));
        Assert.True(_viewer.Truth("bc7.srgb"));
        Assert.Equal(16, _viewer.Number("bc7.mipmaps[0].data.length"));
    }

    [Fact]
    public void A_signed_BC5_normal_map_is_told_from_the_unsigned_one()
    {
        _viewer.Do("""
            globalThis.signed = __viewer.parseDds(dds({ width: 4, height: 4, fourCC: 'DX10', dxgi: 84, block: 16 }), { rgtc: true });
            globalThis.unsigned = __viewer.parseDds(dds({ width: 4, height: 4, fourCC: 'ATI2', block: 16 }), { rgtc: true });
            """);

        Assert.Equal("bc5", _viewer.Text("signed.kind"));
        Assert.True(_viewer.Truth("signed.signed"));
        Assert.Equal(36286, _viewer.Number("signed.format"));
        Assert.Equal("bc5", _viewer.Text("unsigned.kind"));
        Assert.False(_viewer.Truth("unsigned.signed"));
        Assert.Equal(36285, _viewer.Number("unsigned.format"));
    }

    [Fact]
    public void A_texture_the_GPU_cannot_take_is_null_rather_than_uploaded()
    {
        _viewer.Do("""
            globalThis.noCaps = __viewer.parseDds(dds({ width: 4, height: 4, fourCC: 'DXT1', block: 8 }), { s3tc: false });
            globalThis.unknownDxgi = __viewer.parseDds(dds({ width: 4, height: 4, fourCC: 'DX10', dxgi: 28, block: 16 }), { s3tc: true, rgtc: true, bptc: true });
            globalThis.notDds = __viewer.parseDds(new ArrayBuffer(256), { s3tc: true });
            """);

        Assert.True(_viewer.Truth("noCaps === null"));
        Assert.True(_viewer.Truth("unknownDxgi === null"));
        Assert.True(_viewer.Truth("notDds === null"));
    }

    [Fact]
    public void A_truncated_texture_keeps_the_mips_it_has()
    {
        // Two mips declared, bytes for one: the chain stops rather than reading past the end.
        _viewer.Do("globalThis.cut = __viewer.parseDds(dds({ width: 8, height: 8, mips: 2, fourCC: 'DXT5', block: 16, bytes: 64 }), { s3tc: true });");

        Assert.Equal("dxt5", _viewer.Text("cut.kind"));
        Assert.Equal(1, _viewer.Number("cut.mipmaps.length"));
    }

    [Theory]
    [InlineData("int_metal_c", true)]
    [InlineData("Int_Decal_POM_A", true)]
    [InlineData("Paint_DarkGrey_INT", true)]
    [InlineData("Glass_INT", true)]
    [InlineData("internal_frame_a", true)]
    [InlineData("Damage_Internals_Piping", true)]
    [InlineData("Hull_Interior_Trim", true)]
    [InlineData("Paint_Hull_A", false)]
    [InlineData("Glass_Ext", false)]
    [InlineData("Paint_Integral", false)]
    [InlineData("Printed_Metal", false)]
    [InlineData("", false)]
    public void The_inside_of_a_hull_is_known_by_each_studios_naming(string subMaterial, bool inside)
    {
        // The Interior box switches these; matching Int_ alone left it with
        // nothing to switch on an Avenger or a Cutlass.
        Assert.Equal(inside, _viewer.Truth($"__viewer.interiorSub({System.Text.Json.JsonSerializer.Serialize(subMaterial)})"));
    }

    [Fact]
    public void A_missing_sub_material_name_is_outside()
    {
        Assert.False(_viewer.Truth("__viewer.interiorSub(null)"));
        Assert.False(_viewer.Truth("__viewer.interiorSub(undefined)"));
    }
    /// <summary>
    /// A box's corners, and the widest any of them reaches across the frame
    /// over a whole turn at a given distance, worked out here by plain
    /// projection rather than with the function under test.
    /// </summary>
    private const string Framing = """
        globalThis.hull = (l, w, h) => {
          const pts = [];
          for (const x of [-w / 2, w / 2]) for (const y of [-h / 2, h / 2]) for (const z of [-l / 2, l / 2]) pts.push([x, y, z]);
          return pts;
        };
        globalThis.dir = [-0.72, 0.42, -0.95];
        /* The largest share of the half-frame any corner reaches, over a turn
           sampled finer than the function samples it. Over 1 is off the glass. */
        globalThis.reach = (pts, d, fov, aspect) => {
          const n = Math.hypot(...dir), u = dir.map(v => v / n);
          const rl = Math.hypot(u[2], u[0]), r = [u[2] / rl, 0, -u[0] / rl];
          const v = [u[1] * r[2] - u[2] * r[1], u[2] * r[0] - u[0] * r[2], u[0] * r[1] - u[1] * r[0]];
          const tv = Math.tan(fov * Math.PI / 360), th = tv * aspect;
          let most = 0;
          for (let s = 0; s < 720; s++) {
            const a = s * Math.PI / 360, c = Math.cos(a), sn = Math.sin(a);
            for (const [x, y, z] of pts) {
              const q = [x * c + z * sn, y, z * c - x * sn];
              const depth = d - (q[0] * u[0] + q[1] * u[1] + q[2] * u[2]);
              const across = Math.abs(q[0] * r[0] + q[2] * r[2]) / (depth * th);
              const upward = Math.abs(q[0] * v[0] + q[1] * v[1] + q[2] * v[2]) / (depth * tv);
              most = Math.max(most, across, upward);
            }
          }
          return most;
        };
        """;

    [Fact]
    public void A_long_hull_stays_on_the_target_frame_for_a_whole_turn()
    {
        // The Marauder's complaint: a hull ten times as long as it is wide, on
        // the Target frame's 1.9 shape with the viewer's 35-degree lens.
        _viewer.Do(Framing);
        _viewer.Do("globalThis.long = hull(80, 8, 10); globalThis.d = __viewer.turntableDistance(long, [0,0,0], dir, 35, 1.9);");

        Assert.InRange(_viewer.Number("reach(long, d, 35, 1.9)"), 0.85, 1.0);
        // And it is the closest that works, not merely a safe one.
        Assert.True(_viewer.Number("reach(long, d * 0.9, 35, 1.9)") > 1.0);
    }

    [Fact]
    public void The_old_half_distance_ran_a_long_hull_off_the_frame()
    {
        // What 1.2.31 to 1.2.113 did: the viewer's framing, halved.
        _viewer.Do(Framing);
        _viewer.Do("""
            globalThis.long = hull(80, 8, 10);
            const radius = 80 * 0.62;
            globalThis.old = radius / Math.sin(35 * Math.PI / 360) * 0.95 * 0.5;
            """);

        Assert.True(_viewer.Number("reach(long, old, 35, 1.9)") > 1.0);
    }

    [Fact]
    public void A_narrower_frame_stands_further_back_and_a_bigger_hull_in_proportion()
    {
        _viewer.Do(Framing);
        _viewer.Do("globalThis.long = hull(80, 8, 10);");

        var wide = _viewer.Number("__viewer.turntableDistance(long, [0,0,0], dir, 35, 1.9)");
        var square = _viewer.Number("__viewer.turntableDistance(long, [0,0,0], dir, 35, 1)");
        var twice = _viewer.Number("__viewer.turntableDistance(hull(160, 16, 20), [0,0,0], dir, 35, 1.9)");
        var moved = _viewer.Number("__viewer.turntableDistance(long.map(([x,y,z]) => [x+5, y-3, z+100]), [5,-3,100], dir, 35, 1.9)");

        Assert.True(square > wide);
        Assert.Equal(wide * 2, twice, 6);
        Assert.Equal(wide, moved, 6);
    }
    /// <summary>
    /// A mounted view (the Now panel's, the cockpit display's, the MFD's
    /// Target and LOADOUT pages) sizes its canvas from its stage. Left to the
    /// page, the stage was a block as tall as the canvas, which starts at 300
    /// by 150: the cockpit display (1.4.17-1.4.31) drew the Hornet in the top
    /// half of its ring at about half size, and the LOADOUT page's station
    /// lines pointed at wings that were not there. The stage now fills the
    /// host whatever the page's stylesheet says, and both mounts use it.
    /// </summary>
    [Fact]
    public void A_mounted_view_fills_its_host_whatever_the_page_styles()
    {
        var stage = _viewer.Text("__viewer.MOUNT_STAGE");
        Assert.Matches(@"class=""v3d-stage"" style=""[^""]*position:absolute;inset:0", stage);
        Assert.Matches(@"<canvas style=""[^""]*display:block;width:100%;height:100%", stage);
        Assert.Equal(stage, _viewer.Text("window.QW3D.MOUNT_STAGE"));

        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "viewer3d.js"));
        var mounts = System.Text.RegularExpressions.Regex.Matches(source, @"export async function mount\w+\(host[^)]*\) \{\s*host\.innerHTML = (\w+);");
        Assert.Equal(2, mounts.Count);
        Assert.All(mounts, m => Assert.Equal("MOUNT_STAGE", m.Groups[1].Value));
    }
}
