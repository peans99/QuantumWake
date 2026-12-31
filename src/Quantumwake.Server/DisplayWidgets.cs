namespace Quantumwake.Server;

/// <summary>A widget that can be opened, and the window it is drawn for, in CSS pixels.</summary>
public sealed record DisplayWidgetKind(string Id, string Name, int Width, int Height, int MinWidth, int MinHeight);

/// <summary>
/// One window of the layout worn now. Places are in the monitor's own pixels
/// from its top left corner.
/// </summary>
/// <param name="Place">The same in words: "screen 2, top left".</param>
/// <param name="Open">False for one whose page died, or while the display is off.</param>
/// <param name="Showing">Open, and on the screen: not put away, not hidden for having nothing to show.</param>
/// <param name="Active">What the page last said about having something to show; true while it has said nothing.</param>
/// <param name="Displaced">Its monitor is gone, so it stands on another one until that is back.</param>
public sealed record DisplayWidgetWindow(
    string Id, string Widget, string Name, string Place, string Monitor, int X, int Y, int Width, int Height,
    bool SeeThrough, int Opacity, bool Pinned, bool OnlyWhenActive, bool Open, bool Showing, bool Active, bool Displaced);

public sealed record DisplayWindowLayoutName(string Name, bool Current, int Windows);

/// <param name="Number">Counted from the left, as the place in words counts them.</param>
public sealed record DisplayScreen(string Id, int Number, int X, int Y, int Width, int Height, bool Primary, double Scale);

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
}

/// <summary>Body of an add or an update. A field left out is left as it is, or at its default in a new window.</summary>
/// <param name="Widget">Only for an add; a window shows one widget for as long as it exists.</param>
/// <param name="X">Pixels from the monitor's left edge, as in <see cref="DisplayWidgetWindow"/>.</param>
public sealed record DisplayWidgetChange(
    string? Widget = null, bool? SeeThrough = null, int? Opacity = null, bool? Pinned = null, bool? OnlyWhenActive = null,
    string? Monitor = null, int? X = null, int? Y = null, int? Width = null, int? Height = null);

/// <summary>Body of the three layout routes.</summary>
public sealed record DisplayWindowLayoutBody(string? Name);

/// <summary>What the shell answers: null when it was done, or why not.</summary>
/// <param name="Missing">The window or layout named is not there, rather than the request being wrong.</param>
public sealed record DisplayWidgetRefusal(string Message, bool Missing = false);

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
}
