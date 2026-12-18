using System.Buffers.Binary;
using System.Globalization;
using System.Text;

namespace Quantumwake.Core.Telemetry;

/// <summary>
/// Builds a <c>TelemetryStreamResponse</c> from the same dotted paths
/// <see cref="TelemetryFrame"/> reads: the decoder's table run the other way.
/// </summary>
/// <remarks>
/// <para>
/// For standing in for the game: the mock server and the tests write frames as
/// <c>vehicle.state.flight.state.gear = DEPLOYED</c> rather than as bytes, and
/// whatever is encoded here has to come back out of the decoder unchanged,
/// which is a test of both.
/// </para>
/// <para>
/// A value at its proto3 default (false, 0, empty, the enum's 0) is left out,
/// because the game leaves it out: a mock that sent <c>is_landed = false</c>
/// would hide the very case a reader has to get right, a value that stops
/// arriving. A message named in <c>sections</c> is written even when empty.
/// </para>
/// </remarks>
public static class TelemetryEncoder
{
    private sealed class Node
    {
        public readonly Dictionary<string, object> Values = new(StringComparer.Ordinal);
        public readonly Dictionary<string, Node> Children = new(StringComparer.Ordinal);
    }

    /// <param name="values">Path to value: bool, a number, a string, or an enum's name or number.</param>
    /// <param name="sections">Messages to send even when nothing in them is set.</param>
    /// <exception cref="ArgumentException">A path the table does not have, or a value of the wrong kind.</exception>
    public static byte[] Encode(IEnumerable<KeyValuePair<string, object>> values, IEnumerable<string>? sections = null)
    {
        var root = new Node();
        foreach (var section in sections ?? [])
            Walk(root, section, create: true);
        foreach (var (path, value) in values)
        {
            var dot = path.LastIndexOf('.');
            var parent = dot < 0 ? root : Walk(root, path[..dot], create: true);
            parent.Values[dot < 0 ? path : path[(dot + 1)..]] = value;
        }

        using var output = new MemoryStream();
        Write(output, root, TelemetrySchema.Root, "");
        return output.ToArray();
    }

    private static Node Walk(Node from, string path, bool create)
    {
        var node = from;
        foreach (var part in path.Split('.'))
        {
            if (!node.Children.TryGetValue(part, out var next))
            {
                next = new Node();
                if (create) node.Children[part] = next;
            }
            node = next;
        }
        return node;
    }

    private static void Write(Stream output, Node node, string type, string at)
    {
        var fields = TelemetrySchema.Messages[type];

        foreach (var name in node.Values.Keys.Concat(node.Children.Keys).Select(Bare).Distinct())
            if (!Array.Exists(fields, f => f.Name == name))
                throw new ArgumentException($"{type} has no field '{name}' (at '{at}{name}').");

        foreach (var field in fields)
        {
            if (field.Kind == TelemetryKind.Message)
            {
                if (field.Repeated)
                {
                    var items = node.Children
                        .Where(c => Bare(c.Key) == field.Name)
                        .Select(c => (Index: Index(c.Key, at), c.Value))
                        .OrderBy(c => c.Index);
                    foreach (var (_, child) in items)
                        Nested(output, field, child, $"{at}{field.Name}[].");
                }
                else if (node.Children.TryGetValue(field.Name, out var child))
                {
                    Nested(output, field, child, $"{at}{field.Name}.");
                }
                continue;
            }

            if (field.Repeated && field.Kind == TelemetryKind.Float)
            {
                // Packed, as the game sends a repeated float (1.3.44).
                var run = node.Values.Where(v => Bare(v.Key) == field.Name)
                    .OrderBy(v => Index(v.Key, at)).Select(v => Convert.ToSingle(v.Value, CultureInfo.InvariantCulture)).ToList();
                if (run.Count == 0) continue;
                Tag(output, field.Number, ProtoField.LengthType);
                Varint(output, (ulong)(run.Count * 4));
                Span<byte> four = stackalloc byte[4];
                foreach (var item in run) { BinaryPrimitives.WriteSingleLittleEndian(four, item); output.Write(four); }
                continue;
            }
            if (node.Values.TryGetValue(field.Name, out var value))
                Scalar(output, field, value, at + field.Name);
        }
    }

    private static void Nested(Stream output, TelemetryField field, Node child, string at)
    {
        using var inner = new MemoryStream();
        Write(inner, child, field.Type!, at);
        Tag(output, field.Number, ProtoField.LengthType);
        Varint(output, (ulong)inner.Length);
        inner.Position = 0;
        inner.CopyTo(output);
    }

    private static void Scalar(Stream output, TelemetryField field, object value, string path)
    {
        try
        {
            switch (field.Kind)
            {
                case TelemetryKind.Bool:
                    if (Convert.ToBoolean(value, CultureInfo.InvariantCulture)) { Tag(output, field.Number, 0); Varint(output, 1); }
                    break;
                case TelemetryKind.Float:
                    var f = Convert.ToSingle(value, CultureInfo.InvariantCulture);
                    if (f != 0 || float.IsNegative(f))
                    {
                        Tag(output, field.Number, ProtoField.Fixed32Type);
                        Span<byte> b = stackalloc byte[4];
                        BinaryPrimitives.WriteSingleLittleEndian(b, f);
                        output.Write(b);
                    }
                    break;
                case TelemetryKind.String:
                    var text = Encoding.UTF8.GetBytes(Convert.ToString(value, CultureInfo.InvariantCulture) ?? "");
                    if (text.Length > 0) { Tag(output, field.Number, ProtoField.LengthType); Varint(output, (ulong)text.Length); output.Write(text); }
                    break;
                case TelemetryKind.Enum:
                    var number = EnumNumber(field.Type!, value, path);
                    if (number != 0) { Tag(output, field.Number, 0); Varint(output, (ulong)number); }
                    break;
                case TelemetryKind.Int32:
                case TelemetryKind.Int64:
                case TelemetryKind.UInt64:
                    var l = Convert.ToInt64(value, CultureInfo.InvariantCulture);
                    if (l != 0) { Tag(output, field.Number, 0); Varint(output, (ulong)l); }
                    break;
                case TelemetryKind.Double:
                    var d = Convert.ToDouble(value, CultureInfo.InvariantCulture);
                    if (d != 0)
                    {
                        Tag(output, field.Number, ProtoField.Fixed64Type);
                        Span<byte> eight = stackalloc byte[8];
                        BinaryPrimitives.WriteDoubleLittleEndian(eight, d);
                        output.Write(eight);
                    }
                    break;
                case TelemetryKind.UInt32:
                    var u = Convert.ToUInt32(value, CultureInfo.InvariantCulture);
                    if (u != 0) { Tag(output, field.Number, 0); Varint(output, u); }
                    break;
            }
        }
        catch (Exception e) when (e is FormatException or InvalidCastException or OverflowException)
        {
            throw new ArgumentException($"'{value}' is not a {field.Kind} for {path}.", e);
        }
    }

    private static long EnumNumber(string type, object value, string path)
    {
        if (value is string name)
        {
            var names = TelemetrySchema.Enums[type];
            var i = Array.IndexOf(names, name);
            if (i >= 0) return i;
            if (long.TryParse(name, NumberStyles.Integer, CultureInfo.InvariantCulture, out var n)) return n;
            throw new ArgumentException($"{path}: '{name}' is not one of {string.Join(", ", names)}.");
        }
        return Convert.ToInt64(value, CultureInfo.InvariantCulture);
    }

    private static string Bare(string part) => part.IndexOf('[') is var b and >= 0 ? part[..b] : part;

    private static int Index(string part, string at)
    {
        var open = part.IndexOf('[');
        return open >= 0 && part.EndsWith(']') && int.TryParse(part[(open + 1)..^1], out var i)
            ? i
            : throw new ArgumentException($"'{at}{part}' is a repeated field and needs an index, as in {part}[0].");
    }

    private static void Tag(Stream output, int number, int wire) => Varint(output, (ulong)(number << 3 | wire));

    private static void Varint(Stream output, ulong value)
    {
        while (value >= 0x80) { output.WriteByte((byte)(value | 0x80)); value >>= 7; }
        output.WriteByte((byte)value);
    }
}
