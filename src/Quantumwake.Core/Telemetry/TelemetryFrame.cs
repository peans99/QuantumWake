namespace Quantumwake.Core.Telemetry;

/// <summary>
/// One <c>TelemetryStreamResponse</c>, flattened to dotted paths:
/// <c>vehicle.state.flight.instruments.speed</c>,
/// <c>weapons.weapons[2].ready_to_fire</c>.
/// </summary>
/// <remarks>
/// <para>
/// Flat on purpose. Nobody has yet seen what a real install sends, and paths
/// let the probe print every field it got, the same paths read straight
/// against the .proto, without a typed model being guessed first and then
/// reshaped once the data arrives.
/// </para>
/// <para>
/// The schema is proto3, so a field holding its default (0, false, empty) is
/// not sent at all. An absent path therefore means "zero or not sent", and
/// the two cannot be told apart for plain scalars. <see cref="Sections"/>
/// records which messages arrived, which is the part that does carry
/// presence: a frame with no <c>vehicle.state.flight</c> says the pilot is not
/// flying, not that the speed is zero.
/// </para>
/// </remarks>
public sealed class TelemetryFrame
{
    private readonly Dictionary<string, object> _values = new(StringComparer.Ordinal);
    private readonly HashSet<string> _sections = new(StringComparer.Ordinal);
    private readonly List<string> _unknown = [];

    /// <summary>Every scalar that arrived. Enums are their names, unsigned and 64-bit ints are longs.</summary>
    public IReadOnlyDictionary<string, object> Values => _values;

    /// <summary>Every message that arrived, by path, empty ones included.</summary>
    public IReadOnlySet<string> Sections => _sections;

    /// <summary>
    /// Fields this table does not know, as <c>path.#number</c>, or known fields
    /// that arrived with a different wire type. Either means the installed
    /// game's schema has moved on from <see cref="TelemetrySchema"/>.
    /// </summary>
    public IReadOnlyList<string> Unknown => _unknown;

    public static TelemetryFrame Decode(ReadOnlyMemory<byte> message)
    {
        var frame = new TelemetryFrame();
        frame.Walk(message, TelemetrySchema.Root, prefix: "");
        return frame;
    }

    public bool Has(string path) => _values.ContainsKey(path) || _sections.Contains(path);

    public float? Float(string path) => _values.TryGetValue(path, out var v) && v is float f ? f : null;
    public bool Bool(string path) => _values.TryGetValue(path, out var v) && v is true;
    public long? Long(string path) => _values.TryGetValue(path, out var v) && v is long l ? l : null;
    public string? Text(string path) => _values.TryGetValue(path, out var v) ? v as string : null;

    private void Walk(ReadOnlyMemory<byte> message, string type, string prefix)
    {
        var fields = TelemetrySchema.Messages[type];
        var counts = new Dictionary<int, int>();

        foreach (var raw in ProtoReader.Fields(message))
        {
            var field = Array.Find(fields, f => f.Number == raw.Number);
            if (field is null)
            {
                _unknown.Add($"{prefix}#{raw.Number}");
                continue;
            }

            var path = prefix + field.Name;
            // A repeated float travels packed, as proto3 sends it: one run of
            // four-byte values under one tag (5.0's shield faces, 1.3.44).
            if (field.Repeated && field.Kind == TelemetryKind.Float && raw.WireType == ProtoField.LengthType)
            {
                counts.TryGetValue(raw.Number, out var at);
                var run = raw.Bytes.Span;
                for (var i = 0; i + 4 <= run.Length; i += 4, at++)
                    _values[$"{path}[{at}]"] = System.Buffers.Binary.BinaryPrimitives.ReadSingleLittleEndian(run[i..]);
                counts[raw.Number] = at;
                continue;
            }
            if (field.Repeated)
            {
                counts.TryGetValue(raw.Number, out var index);
                counts[raw.Number] = index + 1;
                path += $"[{index}]";
            }

            if (!Read(raw, field, path))
                _unknown.Add($"{path} (wire type {raw.WireType})");
        }
    }

    private bool Read(ProtoField raw, TelemetryField field, string path)
    {
        switch (field.Kind)
        {
            case TelemetryKind.Message when raw.WireType == ProtoField.LengthType:
                _sections.Add(path);
                Walk(raw.Bytes, field.Type!, path + ".");
                return true;
            case TelemetryKind.String when raw.WireType == ProtoField.LengthType:
                _values[path] = raw.AsString();
                return true;
            case TelemetryKind.Float when raw.WireType == ProtoField.Fixed32Type:
                _values[path] = raw.AsFloat();
                return true;
            case TelemetryKind.Double when raw.WireType == ProtoField.Fixed64Type:
                _values[path] = raw.AsDouble();
                return true;
            case TelemetryKind.Bool when raw.WireType == ProtoField.VarintType:
                _values[path] = raw.Varint != 0;
                return true;
            case TelemetryKind.Enum when raw.WireType == ProtoField.VarintType:
                _values[path] = TelemetrySchema.EnumName(field.Type!, (long)raw.Varint);
                return true;
            case TelemetryKind.Int32 when raw.WireType == ProtoField.VarintType:
                // int32 negatives travel as ten-byte varints of the sign-extended value.
                _values[path] = (long)(int)raw.Varint;
                return true;
            case TelemetryKind.Int64 when raw.WireType == ProtoField.VarintType:
                _values[path] = (long)raw.Varint;
                return true;
            case TelemetryKind.UInt32 when raw.WireType == ProtoField.VarintType:
                _values[path] = (long)(uint)raw.Varint;
                return true;
            // The header's sequence: one a frame since the game started, so
            // it stays far inside a long.
            case TelemetryKind.UInt64 when raw.WireType == ProtoField.VarintType:
                _values[path] = (long)raw.Varint;
                return true;
            default:
                return false;
        }
    }
}
