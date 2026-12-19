using System.Text;
using System.Text.RegularExpressions;

namespace Quantumwake.Core.Telemetry;

/// <summary>
/// Reads the telemetry <c>.proto</c> descriptors out of an installed
/// <c>StarCitizen.exe</c> and lists where they differ from <see cref="TelemetrySchema"/>.
/// </summary>
/// <remarks>
/// <para>
/// The C++ protobuf runtime keeps each file's <c>FileDescriptorProto</c>
/// serialized in the binary so it can build its descriptor pool at start-up.
/// The bytes open with field 1, the file name: <c>0x0A</c>, its length, then
/// <c>sc/game/telemetry/v1/types.proto</c>. The name also appears elsewhere as
/// a plain string (as a dependency of <c>api.proto</c>, in error text), so a hit
/// only counts when it parses as a whole descriptor that declares something.
/// </para>
/// <para>
/// This is the check against something the decoder did not use: the table was
/// copied once, by hand, and a patch that renumbers a field would otherwise
/// show up as a gauge reading another gauge's value.
/// </para>
/// </remarks>
public static class TelemetrySchemaCheck
{
    public sealed record DescriptorField(string Name, int Number, int Type, string TypeName, bool Repeated);

    public sealed record Descriptors(
        IReadOnlyList<string> Files,
        IReadOnlyDictionary<string, DescriptorField[]> Messages,
        IReadOnlyDictionary<string, (string Name, int Number)[]> Enums,
        IReadOnlyList<string> Methods);

    private static readonly byte[] Marker = Encoding.ASCII.GetBytes("sc/game/telemetry/");

    /// <summary>The descriptors found in <paramref name="exe"/>, or null when it holds none.</summary>
    public static Descriptors? Read(byte[] exe)
    {
        var files = new List<string>();
        var messages = new Dictionary<string, DescriptorField[]>(StringComparer.Ordinal);
        var enums = new Dictionary<string, (string, int)[]>(StringComparer.Ordinal);
        var methods = new List<string>();

        var span = exe.AsSpan();
        for (var at = span.IndexOf(Marker); at >= 0;)
        {
            TryFile(exe, at, files, messages, enums, methods);
            var next = span[(at + 1)..].IndexOf(Marker);
            at = next < 0 ? -1 : at + 1 + next;
        }

        return files.Count == 0 ? null : new Descriptors(files, messages, enums, methods);
    }

    private static void TryFile(byte[] exe, int nameAt, List<string> files,
        Dictionary<string, DescriptorField[]> messages, Dictionary<string, (string, int)[]> enums, List<string> methods)
    {
        if (nameAt < 2 || exe[nameAt - 2] != 0x0A)
            return;
        var nameLength = exe[nameAt - 1];
        if (nameLength >= 0x80 || nameAt + nameLength > exe.Length)
            return;
        var name = Encoding.ASCII.GetString(exe, nameAt, nameLength);
        if (!name.EndsWith(".proto", StringComparison.Ordinal) || files.Contains(name))
            return;

        var start = nameAt - 2;
        var end = DescriptorEnd(exe, start);
        var file = new ReadOnlyMemory<byte>(exe, start, end - start);

        var found = new Dictionary<string, DescriptorField[]>(StringComparer.Ordinal);
        var foundEnums = new Dictionary<string, (string, int)[]>(StringComparer.Ordinal);
        var foundMethods = new List<string>();
        try
        {
            foreach (var f in ProtoReader.Fields(file))
            {
                if (f.Number == 4 && f.WireType == ProtoField.LengthType)
                    Message(f.Bytes, "", found, foundEnums);
                else if (f.Number == 5 && f.WireType == ProtoField.LengthType)
                    Enum(f.Bytes, "", foundEnums);
                else if (f.Number == 6 && f.WireType == ProtoField.LengthType)
                    Service(f.Bytes, foundMethods);
            }
        }
        catch (FormatException)
        {
            return;
        }

        if (found.Count == 0 && foundEnums.Count == 0 && foundMethods.Count == 0)
            return;
        files.Add(name);
        foreach (var (k, v) in found) messages[k] = v;
        foreach (var (k, v) in foundEnums) enums[k] = v;
        methods.AddRange(foundMethods);
    }

    /// <summary>
    /// Where the descriptor stops. Nothing in the binary records its length, so
    /// this walks the wire while the tags are ones a FileDescriptorProto has
    /// (fields 1-14, varint or length-delimited) and stops at the first that is not.
    /// </summary>
    /// <remarks>
    /// The runtime serializes fields in number order, so a number going down
    /// is the next thing in the binary rather than more descriptor. Without
    /// that, whatever bytes follow are read on for as long as they happen to
    /// look like tags, and one bad length then throws the whole file away.
    /// </remarks>
    private static int DescriptorEnd(byte[] exe, int start)
    {
        var at = start;
        var last = 0;
        while (at < exe.Length)
        {
            var probe = at;
            try
            {
                var tag = ProtoReader.Varint(exe, ref probe);
                int number = (int)(tag >> 3), wire = (int)(tag & 7);
                if (number is < 1 or > 14 || number < last || wire is not (0 or 2))
                    break;
                last = number;
                var value = ProtoReader.Varint(exe, ref probe);
                if (wire == 2)
                {
                    if (value > (ulong)(exe.Length - probe) || value > 1 << 20)
                        break;
                    probe += (int)value;
                }
            }
            catch (FormatException)
            {
                break;
            }
            at = probe;
        }
        return at;
    }

    private static void Message(ReadOnlyMemory<byte> bytes, string outer,
        Dictionary<string, DescriptorField[]> messages, Dictionary<string, (string, int)[]> enums)
    {
        string name = "";
        var fields = new List<DescriptorField>();
        var nested = new List<ReadOnlyMemory<byte>>();
        var nestedEnums = new List<ReadOnlyMemory<byte>>();
        var mapEntry = false;

        foreach (var f in ProtoReader.Fields(bytes))
        {
            switch (f.Number)
            {
                case 1: name = f.AsString(); break;
                case 2: fields.Add(Field(f.Bytes)); break;
                case 3: nested.Add(f.Bytes); break;
                case 4: nestedEnums.Add(f.Bytes); break;
                case 7:
                    // MessageOptions.map_entry = 7
                    mapEntry = ProtoReader.Fields(f.Bytes).Any(o => o.Number == 7 && o.Varint != 0);
                    break;
            }
        }

        var full = outer.Length == 0 ? name : $"{outer}.{name}";
        if (!mapEntry)
            messages[full] = [.. fields];
        foreach (var n in nested) Message(n, full, messages, enums);
        foreach (var e in nestedEnums) Enum(e, full, enums);
    }

    private static DescriptorField Field(ReadOnlyMemory<byte> bytes)
    {
        string name = "", typeName = "";
        int number = 0, type = 0;
        var repeated = false;
        foreach (var f in ProtoReader.Fields(bytes))
        {
            switch (f.Number)
            {
                case 1: name = f.AsString(); break;
                case 3: number = (int)f.Varint; break;
                case 4: repeated = f.Varint == 3; break;
                case 5: type = (int)f.Varint; break;
                case 6: typeName = f.AsString(); break;
            }
        }
        return new DescriptorField(name, number, type, typeName, repeated);
    }

    private static void Enum(ReadOnlyMemory<byte> bytes, string outer, Dictionary<string, (string, int)[]> enums)
    {
        string name = "";
        var values = new List<(string, int)>();
        foreach (var f in ProtoReader.Fields(bytes))
        {
            if (f.Number == 1)
                name = f.AsString();
            else if (f.Number == 2)
            {
                string vName = "";
                var vNumber = 0;
                foreach (var v in ProtoReader.Fields(f.Bytes))
                {
                    if (v.Number == 1) vName = v.AsString();
                    else if (v.Number == 2) vNumber = (int)(long)v.Varint;
                }
                values.Add((vName, vNumber));
            }
        }
        enums[outer.Length == 0 ? name : $"{outer}.{name}"] = [.. values];
    }

    private static void Service(ReadOnlyMemory<byte> bytes, List<string> methods)
    {
        var service = "";
        foreach (var f in ProtoReader.Fields(bytes))
        {
            if (f.Number == 1)
                service = f.AsString();
            else if (f.Number == 2)
            {
                string name = "", input = "", output = "";
                bool clientStream = false, serverStream = false;
                foreach (var m in ProtoReader.Fields(f.Bytes))
                {
                    switch (m.Number)
                    {
                        case 1: name = m.AsString(); break;
                        case 2: input = m.AsString(); break;
                        case 3: output = m.AsString(); break;
                        case 5: clientStream = m.Varint != 0; break;
                        case 6: serverStream = m.Varint != 0; break;
                    }
                }
                methods.Add($"{service}.{name}({(clientStream ? "stream " : "")}{Short(input)}) returns ({(serverStream ? "stream " : "")}{Short(output)})");
            }
        }
    }

    private static string Short(string typeName) =>
        typeName.StartsWith('.' + TelemetrySchema.Package + '.', StringComparison.Ordinal)
            ? typeName[(TelemetrySchema.Package.Length + 2)..]
            : typeName.TrimStart('.');

    private static readonly Dictionary<TelemetryKind, int[]> KindTypes = new()
    {
        [TelemetryKind.Bool] = [8], [TelemetryKind.Float] = [2], [TelemetryKind.Int32] = [5],
        [TelemetryKind.Int64] = [3], [TelemetryKind.UInt32] = [13], [TelemetryKind.String] = [9],
        [TelemetryKind.Enum] = [14], [TelemetryKind.Message] = [11], [TelemetryKind.Double] = [1],
        [TelemetryKind.UInt64] = [4],
    };

    /// <summary>Every way the exe's schema differs from the table. Empty means the decoder reads this build as written.</summary>
    public static List<string> Compare(Descriptors exe)
    {
        var diffs = new List<string>();

        var expected = TelemetrySchema.Calls
            .Select(c => $"{TelemetrySchema.Service}.{c.Name}({c.Request}) returns ({(c.Streams ? "stream " : "")}{c.Response})")
            .ToList();
        foreach (var m in exe.Methods.Where(m => !expected.Contains(m)))
            diffs.Add($"call not in the table: {m}");
        foreach (var m in expected.Where(m => !exe.Methods.Contains(m)))
            diffs.Add($"call missing from the exe: {m}");

        foreach (var (name, fields) in exe.Messages)
        {
            if (!TelemetrySchema.Messages.TryGetValue(name, out var ours))
            {
                diffs.Add($"message not in the table: {name} ({fields.Length} fields)");
                continue;
            }
            foreach (var f in fields)
            {
                var mine = Array.Find(ours, o => o.Number == f.Number);
                if (mine is null)
                    diffs.Add($"{name}.{f.Name} = {f.Number}: not in the table");
                else if (mine.Name != f.Name || !KindTypes[mine.Kind].Contains(f.Type) || mine.Repeated != f.Repeated
                         || (mine.Type is not null && Short(f.TypeName) != mine.Type))
                    diffs.Add($"{name} field {f.Number}: exe has {(f.Repeated ? "repeated " : "")}{(f.TypeName.Length > 0 ? Short(f.TypeName) : $"type {f.Type}")} {f.Name}, "
                              + $"table has {(mine.Repeated ? "repeated " : "")}{mine.Type ?? mine.Kind.ToString()} {mine.Name}");
            }
            foreach (var mine in ours.Where(o => fields.All(f => f.Number != o.Number)))
                diffs.Add($"{name}.{mine.Name} = {mine.Number}: gone from the exe");
        }
        foreach (var name in TelemetrySchema.Messages.Keys.Where(k => !exe.Messages.ContainsKey(k)))
            diffs.Add($"message gone from the exe: {name}");

        foreach (var (name, values) in exe.Enums)
        {
            if (!TelemetrySchema.Enums.TryGetValue(name, out var ours))
            {
                diffs.Add($"enum not in the table: {name} ({values.Length} values)");
                continue;
            }
            var prefix = Screaming(name[(name.LastIndexOf('.') + 1)..]) + "_";
            foreach (var (vName, vNumber) in values)
            {
                var bare = vName.StartsWith(prefix, StringComparison.Ordinal) ? vName[prefix.Length..] : vName;
                if (vNumber < 0 || vNumber >= ours.Length || ours[vNumber] != bare)
                    diffs.Add($"{name}: exe has {vName} = {vNumber}");
            }
            // A number the exe skips is kept in the table as its own digits, so
            // the index stays the number (ActorOperatorMode has no 10, 1.3.44).
            var named = ours.Count(o => !o.All(char.IsAsciiDigit));
            if (values.Length != named)
                diffs.Add($"{name}: exe has {values.Length} values, table has {named}");
        }
        foreach (var name in TelemetrySchema.Enums.Keys.Where(k => !exe.Enums.ContainsKey(k)))
            diffs.Add($"enum gone from the exe: {name}");

        return diffs;
    }

    private static string Screaming(string pascal) =>
        Regex.Replace(pascal, "(?<=[a-z0-9])(?=[A-Z])", "_").ToUpperInvariant();
}
