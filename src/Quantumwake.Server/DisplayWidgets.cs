namespace Quantumwake.Server;

/// <summary>A widget that can be opened, and the window it is drawn for, in CSS pixels.</summary>
/// <param name="Aspect">Width over height it keeps while sized; null for one that takes any shape.</param>
public sealed record DisplayWidgetKind(string Id, string Name, int Width, int Height, int MinWidth, int MinHeight, double? Aspect = null);

/// <summary>
/// One window of the layout worn now. Places are in the monitor's own pixels
/// from its top left corner.
/// </summary>
/// <param name="Place">The same in words: "screen 2, top left".</param>
/// <param name="Open">False for one whose page died, or while the display is off.</param>
/// <param name="Showing">Open, and on the screen: not put away, not hidden for having nothing to show.</param>
/// <param name="Active">What the page last said about having something to show; true while it has said nothing.</param>
/// <param name="Displaced">Its monitor is gone, so it stands on another one until that is back.</param>
/// <param name="Still">Opened with nothing moving but the readings.</param>
/// <param name="Status">
/// One word for where it is, worked out once so that the tray and the page
/// cannot use two: "showing", "waiting" for something to show, "put away" with
/// all the others, or "closed".
/// </param>
public sealed record DisplayWidgetWindow(
    string Id, string Widget, string Name, string Place, string Monitor, int X, int Y, int Width, int Height,
    bool SeeThrough, int Opacity, bool Pinned, bool OnlyWhenActive, bool Open, bool Showing, bool Active, bool Displaced,
    bool Still = false, string Status = "showing")
{
    /// <summary>What a panel holds, empty for one with nothing in it yet; null for a window of one widget.</summary>
    public IReadOnlyList<DisplayCell>? Cells { get; init; }
}

/// <summary>
/// One thing in a panel, and its place on a grid of 24 by 24 laid over the
/// whole window, whatever size that has.
/// </summary>
/// <param name="Widget">A telemetry widget's id, or one with a word in front (<c>key:</c>) for what is no telemetry; one not known is kept.</param>
public sealed record DisplayCell(string Widget, int X, int Y, int W, int H);

public sealed record DisplayWindowLayoutName(string Name, bool Current, int Windows);

/// <param name="Number">Counted from the left, as the place in words counts them.</param>
public sealed record DisplayScreen(string Id, int Number, int X, int Y, int Width, int Height, bool Primary, double Scale);

/// <summary>One widget of a ready-made layout, on a monitor of 1920 by 1080 with a taskbar, to draw it small.</summary>
public sealed record DisplayStarterPiece(string Widget, int X, int Y, int Width, int Height);

/// <summary>A ready-made layout.</summary>
/// <param name="Name">Also the name it is saved under.</param>
/// <param name="Screen">The monitor it goes on when none is asked for.</param>
/// <param name="Taken">The pilot has a layout of that name already, which it would replace.</param>
public sealed record DisplayStarter(
    string Id, string Name, string About, string Screen, bool Taken,
    bool SeeThrough, bool Pinned, bool OnlyWhenActive, IReadOnlyList<DisplayStarterPiece> Pieces);

/// <summary>Everything a page needs to draw the widgets and their switches.</summary>
/// <param name="Hidden">All put away for the moment, by the hotkey or the tray; still on.</param>
/// <param name="Hotkey">The keys that put them away and bring them back, or null when another app has them.</param>
public sealed record DisplayWidgetsState(
    bool Available, bool Visible, bool Hidden, string? Hotkey, string Layout,
    IReadOnlyList<DisplayWidgetKind> Widgets, IReadOnlyList<DisplayWidgetWindow> Windows,
    IReadOnlyList<DisplayWindowLayoutName> Layouts, IReadOnlyList<DisplayScreen> Screens)
{
    /// <summary>The bare server's answer: no windows here, and nothing to list.</summary>
    public static readonly DisplayWidgetsState None = new(false, false, false, null, "", [], [], [], []);

    /// <summary>
    /// "one" for the one big cockpit, "separate" for widgets on their own,
    /// null while it has not been chosen (<see cref="Fresh"/>).
    /// </summary>
    public string? Shape { get; init; }

    /// <summary>The cockpit has never been on, so how it should open is still to be asked.</summary>
    public bool Fresh { get; init; }

    public IReadOnlyList<DisplayStarter> Starters { get; init; } = [];
}

/// <summary>Body of an add or an update. A field left out is left as it is, or at its default in a new window.</summary>
/// <param name="Widget">Only for an add: a window shows one widget for as long as it exists, or "panel".</param>
/// <param name="X">Pixels from the monitor's left edge, as in <see cref="DisplayWidgetWindow"/>.</param>
public sealed record DisplayWidgetChange(
    string? Widget = null, bool? SeeThrough = null, int? Opacity = null, bool? Pinned = null, bool? OnlyWhenActive = null,
    string? Monitor = null, int? X = null, int? Y = null, int? Width = null, int? Height = null,
    bool? Still = null)
{
    /// <summary>
    /// The whole arrangement of a panel, never a part of one. Given to a
    /// window of one widget, it makes that window a panel.
    /// </summary>
    public IReadOnlyList<DisplayCell?>? Cells { get; init; }
}

/// <summary>Body of the three layout routes.</summary>
public sealed record DisplayWindowLayoutBody(string? Name);

/// <summary>Body of the switch between one big cockpit ("one") and separate widgets ("separate").</summary>
public sealed record DisplayShapeBody(string? Shape);

/// <summary>Body of putting a ready-made layout on.</summary>
/// <param name="Monitor">A screen's id, or none for the one it is meant for.</param>
/// <param name="Replace">Said yes to when the pilot has a layout of that name.</param>
public sealed record DisplayStarterBody(string? Id, string? Monitor = null, bool Replace = false);

/// <summary>What the shell answers: null when it was done, or why not.</summary>
/// <param name="Missing">The window or layout named is not there, rather than the request being wrong.</param>
/// <param name="Taken">It would write over something of the pilot's, and was not told that it may.</param>
public sealed record DisplayWidgetRefusal(string Message, bool Missing = false, bool Taken = false);

/// <summary>
/// The desktop shell's side of the widgets: it has the monitors, the windows
/// and the file, so it holds the answers and the server only asks.
/// </summary>
/// <remarks>
/// An interface where <see cref="DisplayBridge"/> has callbacks, because there
/// are ten things to ask rather than two. Called on a request thread; the
/// shell crosses to its own.
/// </remarks>
public interface IDisplayWidgets
{
    DisplayWidgetsState State();
    DisplayWidgetRefusal? Add(DisplayWidgetChange change);
    DisplayWidgetRefusal? Update(string id, DisplayWidgetChange change);
    DisplayWidgetRefusal? Remove(string id);
    DisplayWidgetRefusal? Hide(bool hidden);
    DisplayWidgetRefusal? SwitchLayout(string? name);
    DisplayWidgetRefusal? SaveLayout(string? name);
    DisplayWidgetRefusal? DeleteLayout(string? name);
    DisplayWidgetRefusal? SetShape(string? shape);
    DisplayWidgetRefusal? ApplyStarter(DisplayStarterBody starter);
}
