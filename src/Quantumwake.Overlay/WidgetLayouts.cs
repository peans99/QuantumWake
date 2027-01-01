using System.Text.Json;

namespace Quantumwake.Overlay;

/// <summary>One of the cockpit display's windows, as it is saved.</summary>
internal sealed record WidgetWindow
{
    /// <summary>
    /// Its name for as long as it exists, and the page's <c>key</c>, so a page
    /// can remember a setting for this window rather than for its widget. Kept
    /// when a layout is saved under another name: the two then hold the same
    /// window in two places, and switching moves it instead of reloading it.
    /// </summary>
    public string Id { get; init; } = "";

    public string Widget { get; init; } = DisplayWidgets.Full;

    /// <summary>What a panel holds and where; null for a window of one widget, and then not in the file.</summary>
    [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public PanelCells? Cells { get; init; }

    /// <summary>The monitor it was left on, by Windows' name; empty when it has never been placed.</summary>
    public string Monitor { get; init; } = "";

    /// <summary>That monitor's size, which finds it again when Windows renames it (<see cref="MfdPanel.MonitorWidth"/>).</summary>
    public int? MonitorWidth { get; init; }

    /// <inheritdoc cref="MonitorWidth"/>
    public int? MonitorHeight { get; init; }

    /// <summary>That monitor's scale when it was saved, 1 for 100%.</summary>
    public double Scale { get; init; } = 1;

    /// <summary>In pixels from the monitor's corner, not the desktop's: a monitor moved in Windows takes its widgets along.</summary>
    public int X { get; init; }

    /// <inheritdoc cref="X"/>
    public int Y { get; init; }

    public int Width { get; init; }
    public int Height { get; init; }
    public bool SeeThrough { get; init; }

    /// <summary>How much of it shows while pinned, in percent.</summary>
    public int Opacity { get; init; } = 100;

    public bool Pinned { get; init; }

    /// <summary>Hidden while the page says it has nothing to show: no jump, no contract, no lamp.</summary>
    public bool OnlyWhenActive { get; init; }

    /// <summary>
    /// Opened with nothing moving but the readings, whatever the page's own
    /// setting is; false leaves that setting to decide. Only the ship and the
    /// whole display have any motion.
    /// </summary>
    public bool Still { get; init; }

    /// <summary>Under 20% a pinned display is a smear; over 100 means nothing.</summary>
    public static int ClampOpacity(int percent) => Math.Clamp(percent, 20, 100);
}

/// <summary>A set of windows under a name.</summary>
internal sealed record WidgetLayout(string Name, WidgetWindow[] Windows);

/// <summary>What has to happen to the windows that are open for them to be the ones that are wanted.</summary>
/// <param name="Close">Ids open now and not wanted.</param>
/// <param name="Rebuild">Wanted under the same id but as another widget or the other build: closed and made again.</param>
/// <param name="Change">The same window, placed and set as wanted.</param>
internal sealed record WidgetChanges(string[] Close, WidgetWindow[] Open, WidgetWindow[] Rebuild, WidgetWindow[] Change);

/// <summary>
/// Every layout of the cockpit display's windows, and which is worn
/// (<c>widget-layouts.json</c>).
/// </summary>
/// <remarks>
/// Its own file rather than more of <c>settings.json</c>, for the reason
/// <see cref="Settings"/> gives: this is rewritten every time a window is
/// moved. It is also what keeps an older version working on the same folder:
/// it finds the settings and the <c>display-window.json</c> it knows, still as
/// they were, and never opens this.
/// </remarks>
internal sealed record WidgetLayouts(string Current, WidgetLayout[] Layouts)
{
    /// <summary>The whole display in one window: the first layout of a pilot who comes from that version.</summary>
    public const string OneName = "One big cockpit";

    /// <summary>The same broken apart, and where a pilot who starts with widgets has them.</summary>
    public const string SeparateName = "Separate widgets";

    /// <summary>What 1.4.85 called the first, when it still was "the display".</summary>
    private const string OldName = "Cockpit display";
    public const int MaxLayouts = 24;

    /// <summary>
    /// Each window is a page of its own in a browser process of its own. More
    /// than there are widgets, so any one can be had twice; bounded, because a
    /// script gone round a loop should not be able to open two hundred.
    /// </summary>
    public const int MaxWindows = 16;
    public const int MaxName = 40;

    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    /// <summary>
    /// The layout of each kind last worn, so that going from one big cockpit
    /// to separate widgets and back is going between two arrangements and
    /// makes neither over again.
    /// </summary>
    public string? LastOne { get; init; }

    /// <inheritdoc cref="LastOne"/>
    public string? LastSeparate { get; init; }

    /// <summary>
    /// For a pilot who has never had the display on. An empty layout and no
    /// file: how it should open is asked, and a file would say it had been
    /// answered.
    /// </summary>
    public static WidgetLayouts Untouched { get; } = new(SeparateName, [new(SeparateName, [])]);

    /// <summary>Nothing has ever been put on a screen.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool Fresh => Layouts is [{ Windows: [] }];

    /// <summary>One big cockpit, by itself or with a widget beside it, rather than separate widgets.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public bool IsOne => One(Worn);

    private static bool One(WidgetLayout layout) => layout.Windows.Any(w => w.Widget == DisplayWidgets.Full);

    /// <summary>The layout worn now.</summary>
    [System.Text.Json.Serialization.JsonIgnore]
    public WidgetLayout Worn => Layouts.First(l => l.Name == Current);

    public string ToJson() => JsonSerializer.Serialize(this, JsonOptions);

    /// <summary>The saved layouts, or null when the text is none. Throws <see cref="JsonException"/> on a file that is not JSON.</summary>
    /// <remarks>
    /// Tidied rather than refused: one window a hand edit or a later version
    /// left unreadable should not cost the pilot the other nine.
    /// </remarks>
    public static WidgetLayouts? Parse(string json)
    {
        var read = JsonSerializer.Deserialize<WidgetLayouts>(json, JsonOptions);
        var layouts = new List<WidgetLayout>();
        foreach (var layout in read?.Layouts ?? [])
        {
            if (layout is null || CleanName(layout.Name) is not { } name || layouts.Any(l => Same(l.Name, name))) continue;
            var windows = new List<WidgetWindow>();
            foreach (var w in layout.Windows ?? [])
            {
                // A widget a later version added is dropped, not drawn as the
                // whole display: the page gives an unknown name the full one.
                if (w is null || DisplayWidgets.Find(w.Widget) is not { } widget || !IsId(w.Id) || windows.Any(o => o.Id == w.Id)) continue;
                var scale = double.IsFinite(w.Scale) && w.Scale is >= .5 and <= 8 ? w.Scale : 1;
                windows.Add(w with
                {
                    Cells = widget == DisplayWidgets.Panel ? w.Cells ?? PanelCells.Empty : null,
                    Monitor = w.Width > 0 && w.Height > 0 ? w.Monitor ?? "" : "",
                    Scale = scale,
                    Width = Math.Clamp(w.Width, (int)(widget.MinWidth * scale), 16384),
                    Height = Math.Clamp(w.Height, (int)(widget.MinHeight * scale), 16384),
                    X = Math.Clamp(w.X, -32768, 32768),
                    Y = Math.Clamp(w.Y, -32768, 32768),
                    Opacity = WidgetWindow.ClampOpacity(w.Opacity)
                });
                if (windows.Count == MaxWindows) break;
            }
            layouts.Add(new(name, [.. windows]));
            if (layouts.Count == MaxLayouts) break;
        }
        if (layouts.Count == 0) return null;
        string? Named(string? name) => layouts.FirstOrDefault(l => Same(l.Name, name))?.Name;
        return new(Named(read!.Current) ?? layouts[0].Name, [.. layouts]) { LastOne = Named(read.LastOne), LastSeparate = Named(read.LastSeparate) };
    }

    /// <summary>
    /// The first layout, from the one window there was up to 1.4.84: the whole
    /// display, where it was left, as see-through and as opaque as it was.
    /// </summary>
    /// <remarks>
    /// Unpinned, because that window always opened unpinned. Whether it shows
    /// at all stays <see cref="Settings.ShowDisplay"/>, so a pilot who never
    /// turned the display on still sees nothing. The old place is in WPF's
    /// units, which are the main monitor's scale.
    /// </remarks>
    /// <summary>
    /// Whether that window was ever this pilot's: it is on, it was left
    /// somewhere, or it was set to look some way. If not there is nothing to
    /// carry over, and how the cockpit opens is theirs to say.
    /// </summary>
    public static WidgetLayouts First(Settings settings, DisplayGeometry? saved, IReadOnlyList<WidgetScreen> screens) =>
        settings.ShowDisplay || saved is not null || settings.DisplaySeeThrough || settings.DisplayOpacity != 100
            ? Migrate(settings, saved, screens) : Untouched;

    public static WidgetLayouts Migrate(Settings settings, DisplayGeometry? saved, IReadOnlyList<WidgetScreen> screens)
    {
        var window = new WidgetWindow
        {
            Id = "w1", Widget = DisplayWidgets.Full,
            SeeThrough = settings.DisplaySeeThrough, Opacity = WidgetWindow.ClampOpacity(settings.DisplayOpacity)
        };
        if (saved is not null)
        {
            var scale = screens.FirstOrDefault(s => s.Primary)?.Scale ?? 1;
            var rect = new PixelRect((int)Math.Round(saved.Left * scale), (int)Math.Round(saved.Top * scale),
                (int)Math.Round(saved.Width * scale), (int)Math.Round(saved.Height * scale));
            // On a monitor unplugged since, it opened in the middle of the
            // main one, and still does.
            if (screens.Any(s => s.Bounds.Overlaps(rect))) window = WidgetPlace.Store(window, rect, screens);
        }
        return new(OneName, [new(OneName, [window])]);
    }

    /// <summary>
    /// 1.4.85 named the first layout after the thing it was a part of. By
    /// itself in its layout it takes the name it has on the page; a layout
    /// the pilot added to keeps the name they know it by.
    /// </summary>
    public WidgetLayouts Renamed()
    {
        if (Layouts.Any(l => Same(l.Name, OneName))) return this;
        if (Layouts.FirstOrDefault(l => l.Name == OldName && l.Windows is [{ Widget: DisplayWidgets.Full }]) is not { } old) return this;
        string? Now(string? name) => name == OldName ? OneName : name;
        return this with
        {
            Current = Now(Current)!, LastOne = Now(LastOne), LastSeparate = Now(LastSeparate),
            Layouts = [.. Layouts.Select(l => l == old ? l with { Name = OneName } : l)]
        };
    }

    public WidgetWindow? Find(string id) => Worn.Windows.FirstOrDefault(w => w.Id == id);

    /// <summary>An id no layout uses, so a page's settings for one window are never handed to another.</summary>
    public string NextId()
    {
        var used = Layouts.SelectMany(l => l.Windows).Select(w => w.Id).ToHashSet();
        var n = 1;
        while (used.Contains("w" + n)) n++;
        return "w" + n;
    }

    /// <summary>The worn layout with a window added, or put in place of the one with its id.</summary>
    public WidgetLayouts With(WidgetWindow window) => Wear(Worn.Windows.Any(w => w.Id == window.Id)
        ? [.. Worn.Windows.Select(w => w.Id == window.Id ? window : w)]
        : [.. Worn.Windows, window]);

    public WidgetLayouts Without(string id) => Wear([.. Worn.Windows.Where(w => w.Id != id)]);

    private WidgetLayouts Wear(WidgetWindow[] windows) =>
        this with { Layouts = [.. Layouts.Select(l => l.Name == Current ? l with { Windows = windows } : l)] };

    /// <summary>Wears another layout. Null when there is none of that name.</summary>
    public WidgetLayouts? Switch(string? name) =>
        Layouts.FirstOrDefault(l => Same(l.Name, name)) is { } layout ? Wearing(layout.Name) : null;

    /// <summary>Another layout worn, the one left remembered as the last of its kind.</summary>
    private WidgetLayouts Wearing(string name) => (this with
    {
        LastOne = One(Worn) ? Current : LastOne,
        LastSeparate = !One(Worn) && Worn.Windows.Length > 0 ? Current : LastSeparate,
        Current = name
    });

    /// <summary>
    /// The arrangement to go back to when asked for one big cockpit or for
    /// separate widgets: the last worn of that kind, if it still is one. Null
    /// when there is none and it has to be made.
    /// </summary>
    public WidgetLayouts? Back(bool one)
    {
        var name = one ? LastOne : LastSeparate;
        return Layouts.FirstOrDefault(l => l.Name == name && l.Windows.Length > 0 && One(l) == one) is { } there ? Wearing(there.Name) : null;
    }

    /// <summary>
    /// Windows made elsewhere, under a name, and worn; in place of what that
    /// name had. Null when there is no room for one more. The empty layout of
    /// a pilot with nothing yet goes: it was never theirs.
    /// </summary>
    /// <param name="windows">Given ids here, that no layout uses.</param>
    public WidgetLayouts? Put(string name, IEnumerable<WidgetWindow> windows)
    {
        var from = Fresh ? this with { Layouts = [] } : this;
        if (from.Layouts.Length >= MaxLayouts && !from.Layouts.Any(l => Same(l.Name, name))) return null;
        var used = Layouts.SelectMany(l => l.Windows).Select(w => w.Id).ToHashSet();
        var n = 1;
        var made = new WidgetLayout(name, [.. windows.Take(MaxWindows).Select(w =>
        {
            while (!used.Add("w" + n)) n++;
            return w with { Id = "w" + n };
        })]);
        WidgetLayout[] all = from.Layouts.FirstOrDefault(l => Same(l.Name, name)) is { } there
            ? [.. from.Layouts.Select(l => l == there ? made : l)]
            : [.. from.Layouts, made];
        return Fresh ? new(name, all) : Wearing(name) with { Layouts = all };
    }

    /// <summary>A name with nothing under it: "Separate widgets", then "Separate widgets 2".</summary>
    public string Free(string name)
    {
        var free = name;
        for (var n = 2; Layouts.Any(l => Same(l.Name, free) && l.Windows.Length > 0); n++) free = $"{name} {n}";
        return free;
    }

    /// <summary>
    /// The worn windows under another name, which is then the one worn: what
    /// is changed from here on is the copy. Over an existing name, that one is
    /// replaced. Null for a name that is none, or one more than there is room for.
    /// </summary>
    public WidgetLayouts? SaveAs(string? name)
    {
        if (CleanName(name) is not { } clean) return null;
        if (Layouts.FirstOrDefault(l => Same(l.Name, clean)) is { } there)
            return Wearing(there.Name) with
            {
                Layouts = [.. Layouts.Select(l => l.Name == there.Name ? l with { Windows = Worn.Windows } : l)]
            };
        return Layouts.Length >= MaxLayouts ? null : Wearing(clean) with { Layouts = [.. Layouts, new(clean, Worn.Windows)] };
    }

    /// <summary>
    /// Drops a layout; the worn one hands over to the first that is left. Null
    /// when there is none of that name, or it is the only one.
    /// </summary>
    public WidgetLayouts? Delete(string? name)
    {
        var left = Layouts.Where(l => !Same(l.Name, name)).ToArray();
        if (left.Length == Layouts.Length || left.Length == 0) return null;
        return this with { Current = left.Any(l => l.Name == Current) ? Current : left[0].Name, Layouts = left };
    }

    /// <summary>What turns the open windows into the wanted ones, reloading as few pages as possible.</summary>
    public static WidgetChanges Compare(IReadOnlyList<WidgetWindow> open, IReadOnlyList<WidgetWindow> wanted)
    {
        var there = open.ToDictionary(w => w.Id);
        // AllowsTransparency is fixed before a window is shown, and the widget
        // and its stillness are in the page's address: none can change under
        // an open window. What is in a panel is not: the page is told, so a
        // widget dragged about does not load it again at every step.
        bool Built(WidgetWindow w) => there.TryGetValue(w.Id, out var o) && o.Widget == w.Widget && o.SeeThrough == w.SeeThrough && o.Still == w.Still;
        return new(
            [.. open.Where(o => wanted.All(w => w.Id != o.Id)).Select(o => o.Id)],
            [.. wanted.Where(w => !there.ContainsKey(w.Id))],
            [.. wanted.Where(w => there.ContainsKey(w.Id) && !Built(w))],
            [.. wanted.Where(w => Built(w) && there[w.Id] != w)]);
    }

    public static string? CleanName(string? name)
    {
        var clean = (name ?? "").Trim();
        if (clean.Length == 0 || clean.Any(char.IsControl)) return null;
        return clean.Length > MaxName ? clean[..MaxName].TrimEnd() : clean;
    }

    private static bool Same(string? a, string? b) => string.Equals(a, b?.Trim(), StringComparison.OrdinalIgnoreCase);

    /// <summary>It goes into an address and back into a page's storage key, so letters and digits only.</summary>
    private static bool IsId(string? id) => id is { Length: > 0 and <= 16 } && id.All(char.IsAsciiLetterOrDigit);
}
