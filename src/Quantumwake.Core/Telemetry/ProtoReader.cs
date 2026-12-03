namespace Quantumwake.Core.Telemetry;

/// <summary>One field off the protobuf wire: its number, wire type and raw value.</summary>
/// <remarks>
/// <see cref="Varint"/> holds varints and fixed widths (the bits as read);
/// <see cref="Bytes"/> holds length-delimited payloads.
/// </remarks>
public readonly record struct ProtoField(int Number, int WireType, ulong Varint, ReadOnlyMemory<byte> Bytes)
{
    public const int VarintType = 0;
    public const int Fixed64Type = 1;
    public const int LengthType = 2;
    public const int Fixed32Type = 5;

    public float AsFloat() => BitConverter.Int32BitsToSingle((int)(uint)Varint);
    public double AsDouble() => BitConverter.Int64BitsToDouble((long)Varint);
    public string AsString() => System.Text.Encoding.UTF8.GetString(Bytes.Span);
}

/// <summary>
/// The protobuf wire format, read field by field with no schema.
/// </summary>
/// <remarks>
/// <para>
/// Written out rather than taken from Google.Protobuf because the schema it
/// reads is not ours: it is embedded in <c>StarCitizen.exe</c>, undocumented,
/// and may change with any patch. Generated classes would have to be
/// regenerated against each build and would drop whatever they did not know
/// into an unknown-field set nobody looks at. Read this way, a field the table
/// does not know comes out by number and the probe reports it.
/// </para>
/// <para>
/// The same reader also walks the exe's own <c>FileDescriptorProto</c>s, which
/// is how the table in <see cref="TelemetrySchema"/> is checked against the
/// installed game rather than trusted.
/// </para>
/// </remarks>
public static class ProtoReader
{
    public static IEnumerable<ProtoField> Fields(ReadOnlyMemory<byte> message)
    {
        var at = 0;
        while (at < message.Length)
        {
            var tag = Varint(message.Span, ref at);
            var number = (int)(tag >> 3);
            var wire = (int)(tag & 7);
            if (number <= 0)
                throw new FormatException($"Field number {number} at byte {at}.");

            switch (wire)
            {
                case ProtoField.VarintType:
                    yield return new ProtoField(number, wire, Varint(message.Span, ref at), default);
                    break;
                case ProtoField.Fixed64Type:
                    Need(message, at, 8);
                    yield return new ProtoField(number, wire, BitConverter.ToUInt64(message.Span.Slice(at, 8)), default);
                    at += 8;
                    break;
                case ProtoField.Fixed32Type:
                    Need(message, at, 4);
                    yield return new ProtoField(number, wire, BitConverter.ToUInt32(message.Span.Slice(at, 4)), default);
                    at += 4;
                    break;
                case ProtoField.LengthType:
                    var length = Varint(message.Span, ref at);
                    if (length > (ulong)(message.Length - at))
                        throw new FormatException($"Field {number} claims {length} bytes, {message.Length - at} left.");
                    yield return new ProtoField(number, wire, 0, message.Slice(at, (int)length));
                    at += (int)length;
                    break;
                default:
                    // Groups (3, 4) are proto2 only and the telemetry schema is
                    // proto3, so anything else means the bytes are not a message.
                    throw new FormatException($"Wire type {wire} on field {number}.");
            }
        }
    }

    /// <summary>Packed repeated scalars: a length-delimited run of varints.</summary>
    public static IEnumerable<ulong> PackedVarints(ReadOnlyMemory<byte> run)
    {
        var at = 0;
        while (at < run.Length)
            yield return Varint(run.Span, ref at);
    }

    internal static ulong Varint(ReadOnlySpan<byte> bytes, ref int at)
    {
        ulong value = 0;
        for (var shift = 0; shift < 64; shift += 7)
        {
            if (at >= bytes.Length)
                throw new FormatException("Varint runs past the end.");
            var b = bytes[at++];
            value |= (ulong)(b & 0x7f) << shift;
            if (b < 0x80)
                return value;
        }
        throw new FormatException("Varint longer than ten bytes.");
    }

    private static void Need(ReadOnlyMemory<byte> message, int at, int count)
    {
        if (message.Length - at < count)
            throw new FormatException($"{count} bytes wanted at {at}, {message.Length - at} left.");
    }
}
