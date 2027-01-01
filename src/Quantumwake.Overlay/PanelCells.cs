using System.Collections;
using System.Text.Json;
using System.Text.Json.Serialization;
using Quantumwake.Server;

namespace Quantumwake.Overlay;

/// <summary>
/// What is in a panel, a window the pilot fills himself, and where each thing
/// stands in it.
/// </summary>
/// <remarks>
/// <para>
/// A cell names a telemetry widget by its plain id, or a key from the Actions
/// page by <c>key:</c> and its Stream Deck command (1.4.89). Which command
/// that is, is the page's business: the shell only has to know that a window
/// has keys in it, because such a window must take a click
/// (<see cref="HasKeys"/>). Any other id with a word in front is not a
/// mistake: it is kept with its place, and the page draws a box saying what
/// it is. What a later version put in a window is still there when the pilot
/// goes back to it.
/// </para>
/// <para>
/// On a grid that is a share of the window and not a size: sized, the window
/// takes its widgets along. The rules are the page's too
/// (<c>web/panel-core.js</c>), and a test holds the numbers equal. Every list
/// made here obeys them, since one is made from a file or from a request and
/// neither can be trusted to: what does not fit is moved inside, what cannot
/// be used is left out, and the rest stays.
/// </para>
/// <para>
/// A type of its own for its equality. <see cref="WidgetWindow"/> is compared
/// whole to tell whether a window changed, and an array is equal only to itself.
/// </para>
/// </remarks>
[JsonConverter(typeof(Converter))]
internal sealed class PanelCells : IReadOnlyList<DisplayCell>, IEquatable<PanelCells>
{
    /// <summary>Divides by two, three and four, and fine enough that a cockpit cut to it looks as it was drawn.</summary>
    public const int Columns = 24;
    public const int Rows = 24;

    /// <summary>Less than this is a speck in any window.</summary>
    public const int MinWidth = 3;
    public const int MinHeight = 2;

    /// <summary>
    /// In one window. Each thing once: two of one say the same twice, and the
    /// page keeps one map and one ship. More than the widgets there are,
    /// for the keys that are to come; the grid itself would take 96.
    /// </summary>
    public const int Most = 48;

    /// <summary>The longest id: a key's holds the name the game has for its action.</summary>
    private const int MaxId = 128;

    /// <summary>What a key's id begins with, as <c>web/panel-core.js</c> writes it.</summary>
    public const string Key = "key:";

    public static readonly PanelCells Empty = new([]);

    private readonly DisplayCell[] _cells;

    private PanelCells(DisplayCell[] cells) => _cells = cells;

    public static PanelCells Of(IEnumerable<DisplayCell?>? cells)
    {
        var kept = new List<DisplayCell>();
        foreach (var cell in cells ?? [])
        {
            if (kept.Count == Most) break;
            if (cell is null || !IsId(cell.Widget) || kept.Any(k => k.Widget == cell.Widget)) continue;
            int w = Math.Clamp(cell.W, MinWidth, Columns), h = Math.Clamp(cell.H, MinHeight, Rows);
            var put = cell with { W = w, H = h, X = Math.Clamp(cell.X, 0, Columns - w), Y = Math.Clamp(cell.Y, 0, Rows - h) };
            if (!kept.Any(k => Overlap(k, put))) kept.Add(put);
        }
        return new([.. kept]);
    }

    /// <summary>A whole window is never a thing inside one.</summary>
    private static bool IsId(string? id) =>
        id is { Length: > 0 and <= MaxId } && id != DisplayWidgets.Full && id != DisplayWidgets.Panel.Id && !id.Any(char.IsControl);

    private static bool Overlap(DisplayCell a, DisplayCell b) => a.X < b.X + b.W && b.X < a.X + a.W && a.Y < b.Y + b.H && b.Y < a.Y + a.H;

    public static bool IsKey(string? id) => id is not null && id.Length > Key.Length && id.StartsWith(Key, StringComparison.Ordinal);

    /// <summary>
    /// Something in it is there to be pressed. Pinned, a window of readings
    /// lets every click through to the game; one with keys cannot, or pinning
    /// it would switch its keys off.
    /// </summary>
    public bool HasKeys => _cells.Any(c => IsKey(c.Widget));

    public DisplayCell this[int index] => _cells[index];
    public int Count => _cells.Length;
    public IEnumerator<DisplayCell> GetEnumerator() => ((IEnumerable<DisplayCell>)_cells).GetEnumerator();
    IEnumerator IEnumerable.GetEnumerator() => _cells.GetEnumerator();

    public bool Equals(PanelCells? other) => other is not null && _cells.AsSpan().SequenceEqual(other._cells);
    public override bool Equals(object? obj) => Equals(obj as PanelCells);
    public override int GetHashCode() => _cells.Aggregate(_cells.Length, HashCode.Combine);

    /// <summary>
    /// Read by hand: a cell with a word where a number belongs would otherwise
    /// fail the whole file, and every layout in it.
    /// </summary>
    private sealed class Converter : JsonConverter<PanelCells>
    {
        public override PanelCells Read(ref Utf8JsonReader reader, Type type, JsonSerializerOptions options)
        {
            using var json = JsonDocument.ParseValue(ref reader);
            return json.RootElement.ValueKind == JsonValueKind.Array ? Of(json.RootElement.EnumerateArray().Select(One)) : Empty;
        }

        private static DisplayCell? One(JsonElement cell)
        {
            if (cell.ValueKind != JsonValueKind.Object || !cell.TryGetProperty("widget", out var widget) || widget.ValueKind != JsonValueKind.String) return null;
            int? Number(string name) => cell.TryGetProperty(name, out var n) && n.ValueKind == JsonValueKind.Number && n.TryGetInt32(out var value) ? value : null;
            return (Number("x"), Number("y"), Number("w"), Number("h")) is ({ } x, { } y, { } w, { } h) ? new(widget.GetString()!, x, y, w, h) : null;
        }

        public override void Write(Utf8JsonWriter writer, PanelCells value, JsonSerializerOptions options) =>
            JsonSerializer.Serialize(writer, value._cells, options);
    }
}
