using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// Star Citizen 5.0's telemetry additions (1.3.44), from the PTU exe of
/// 2026-12-11: shields with their faces, hull health, master mode, quantum
/// travel, and the actor's crime stat and location. No 5.0 frame has been
/// recorded, so these are the table and the decoder against frames built to
/// the exe's own descriptor.
/// </summary>
public class Telemetry50Tests
{
    private static TelemetryFrame Frame(Dictionary<string, object> values) => TelemetryFrame.Decode(TelemetryEncoder.Encode(values));

    [Fact]
    public void Shield_faces_travel_packed_and_come_back_numbered()
    {
        var frame = Frame(new()
        {
            ["vehicle.state.class_name"] = "ANVL_Hornet_F7C_Mk2",
            ["vehicle.state.shields.level"] = 0.75f,
            ["vehicle.state.shields.faces[0]"] = 1f,
            ["vehicle.state.shields.faces[1]"] = 0.5f,
            ["vehicle.state.shields.faces[2]"] = 0.25f,
            ["vehicle.state.health"] = 0.6f,
        });

        Assert.Equal(0.75f, frame.Float("vehicle.state.shields.level"));
        Assert.Equal([1f, 0.5f, 0.25f], [frame.Float("vehicle.state.shields.faces[0]")!.Value,
            frame.Float("vehicle.state.shields.faces[1]")!.Value, frame.Float("vehicle.state.shields.faces[2]")!.Value]);
        Assert.False(frame.Has("vehicle.state.shields.faces[3]"));
        Assert.Equal(0.6f, frame.Float("vehicle.state.health"));
        Assert.Empty(frame.Unknown);
    }

    [Fact]
    public void Faces_sent_one_tag_each_read_the_same()
    {
        // proto3 packs a repeated float, but a reader must take either form.
        static byte[] Tag(int number, int wire) => [(byte)(number << 3 | wire)];
        var shields = new List<byte>();
        foreach (var f in new[] { 0.9f, 0.1f }) { shields.AddRange(Tag(2, 5)); shields.AddRange(BitConverter.GetBytes(f)); }
        var state = new List<byte>(Tag(10, 2)) { (byte)shields.Count };
        state.AddRange(shields);
        var vehicle = new List<byte>(Tag(2, 2)) { (byte)state.Count };
        vehicle.AddRange(state);
        var root = new List<byte>(Tag(3, 2)) { (byte)vehicle.Count };
        root.AddRange(vehicle);

        var frame = TelemetryFrame.Decode(root.ToArray());
        Assert.Equal(0.9f, frame.Float("vehicle.state.shields.faces[0]"));
        Assert.Equal(0.1f, frame.Float("vehicle.state.shields.faces[1]"));
    }

    [Fact]
    public void Master_mode_quantum_travel_and_the_actor_decode_by_name()
    {
        var frame = Frame(new()
        {
            ["vehicle.state.master_mode.mode"] = "SCM",
            ["vehicle.state.master_mode.spooled"] = true,
            ["vehicle.state.quantum_travel.state"] = "ALIGNING",
            ["vehicle.state.quantum_travel.spool_ratio"] = 0.8f,
            ["vehicle.state.quantum_travel.destination.display_name"] = "Crusader",
            ["vehicle.state.quantum_travel.remaining_distance_m"] = 2_104_000_000.5d,
            ["actor.state.operator_mode"] = "SALVAGE",
            ["actor.state.crime_stat"] = 2,
            ["actor.state.location.armistice_zone"] = true,
            ["actor.state.location.hierarchy[0].display_name"] = "Stanton",
            ["actor.state.location.hierarchy[1].display_name"] = "Crusader",
        });

        Assert.Equal("SCM", frame.Text("vehicle.state.master_mode.mode"));
        Assert.Equal("ALIGNING", frame.Text("vehicle.state.quantum_travel.state"));
        Assert.Equal("Crusader", frame.Text("vehicle.state.quantum_travel.destination.display_name"));
        Assert.Equal(2_104_000_000.5d, frame.Values["vehicle.state.quantum_travel.remaining_distance_m"]);
        // Operator mode skips 10 in the exe; 11 is still SALVAGE.
        Assert.Equal("SALVAGE", frame.Text("actor.state.operator_mode"));
        Assert.Equal(2L, frame.Long("actor.state.crime_stat"));
        Assert.Equal("Crusader", frame.Text("actor.state.location.hierarchy[1].display_name"));
        Assert.Empty(frame.Unknown);
    }

    [Fact]
    public void Hull_critical_is_called_once_below_a_quarter_and_never_for_a_hit_point_figure()
    {
        static TelemetryFrame Hull(float health, string name = "ANVL_Hornet_F7C_Mk2_1") => Frame(new()
        {
            ["vehicle.state.name"] = name,
            ["vehicle.state.class_name"] = "ANVL_Hornet_F7C_Mk2",
            ["vehicle.state.health"] = health,
        });
        var t0 = new DateTimeOffset(2026, 12, 12, 21, 0, 0, TimeSpan.Zero);
        var watch = new TelemetryWatch();
        string Said(TelemetryFrame f) => string.Join("|", watch.See(f, t0).Select(c => c.Kind));

        Assert.Equal("", Said(Hull(0.6f)));
        Assert.Equal("hull", Said(Hull(0.2f)));
        Assert.Equal("", Said(Hull(0.1f)));
        // Back over the re-arm, then down again: a second call.
        Assert.Equal("", Said(Hull(0.5f)));
        Assert.Equal("hull", Said(Hull(0.2f)));

        // A ship whose figure ran above 1 is counting hit points: no max, no call.
        Assert.Equal("", Said(Hull(1800f, "AEGS_Gladius_2")));
        Assert.Equal("", Said(Hull(0.2f, "AEGS_Gladius_2")));
        Assert.NotNull(Callouts.Find(TelemetryWatch.HullKind));
    }
}
