using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Overlay;

/// <summary>
/// The cockpit display's windows: which are open, where they are, and the
/// named layouts they come from.
/// </summary>
/// <remarks>
/// One place changes them, whoever asks: the tray, the dashboard over
/// <see cref="IDisplayWidgets"/>, a window's own handle. Each change is made
/// to the saved layout first and <see cref="Apply"/> then brings the windows
/// to match, so what is on the screen and what comes back after a restart
/// cannot drift apart. UI thread only, but for the interface, which crosses
/// over by itself.
/// </remarks>
internal sealed class DisplayController : IDisplayWidgets, IDisposable
{
    private const int HotkeyId = 0xA22;
    private const uint VkW = 0x57;
    private const string HotkeyName = "Ctrl+Alt+W";

    /// <summary>How near an edge has to be to pull, at 100%.</summary>
    private const int Reach = 10;

    private readonly string _url;
    private readonly Action<Exception?, bool> _failed;
    private readonly Action _changed;
    private readonly string _path = Core.AppPaths.In("widget-layouts.json");
    private readonly Dispatcher _dispatcher = Dispatcher.CurrentDispatcher;
    private readonly Dictionary<string, DisplayWindow> _windows = [];

    /// <summary>
    /// The last window, closed by hand: kept for turning the cockpit back on,
    /// but not brought back beside the widget the pilot picks instead.
    /// </summary>
    private string? _closedByHand;

    /// <summary>Windows whose page could not be kept alive: still in the layout, not opened again until the pilot asks.</summary>
    private readonly HashSet<string> _dead = [];
    private readonly DispatcherTimer _displays = new() { Interval = TimeSpan.FromSeconds(2) };
    private readonly DispatcherTimer _hover = new(DispatcherPriority.Input) { Interval = TimeSpan.FromMilliseconds(120) };
    private WidgetLayouts _layouts;
    private WidgetScreen[] _screens;
    private WidgetHandle? _handle;
    private DateTime _handleUntil;
    private HwndSource? _keys;
    private bool _keysHeld;
    private bool _telling;
    private Exception? _failure;

    /// <summary>Whether the display is on: its windows open, seen or put away.</summary>
    public bool Visible { get; private set; }

    /// <summary>Never been on: whoever is about to turn it on asks first whether it is one big window or separate widgets.</summary>
    public bool Fresh => _layouts.Fresh;

    /// <summary>The hotkey pressed while there is nothing to bring and nothing chosen.</summary>
    public event Action? ChoiceWanted;

    /// <summary>All put away for the moment. Not saved: nobody remembers across a restart that they pressed it.</summary>
    public bool PutAway { get; private set; }

    /// <summary>Every open window pinned: with one still taking clicks, "pinned" would be wrong.</summary>
    public bool AllPinned => Visible && _windows.Count > 0 && _windows.Values.All(w => w.State.Pinned);

    /// <param name="url">The display's page.</param>
    /// <param name="failed">A page that could not be started (the exception) or kept (null), and whether that was the last window.</param>
    /// <param name="changed">Anything about the windows changed: the tray, the dashboard and the settings follow.</param>
    public DisplayController(string url, Settings settings, Action<Exception?, bool> failed, Action changed)
    {
        _url = url;
        _failed = failed;
        _changed = changed;
        _screens = Screens() ?? [new("", new(0, 0, 1920, 1080), new(0, 0, 1920, 1080), true, 1)];
        _layouts = Load(settings);
        _displays.Tick += (_, _) => FollowMonitors();
        _hover.Tick += (_, _) => Hover();
        RegisterHotkey();
    }

    private WidgetLayouts Load(Settings settings)
    {
        try
        {
            if (File.Exists(_path) && WidgetLayouts.Parse(File.ReadAllText(_path)) is { } saved)
            {
                var named = saved.Renamed();
                if (named != saved) Save(named);
                return named;
            }
        }
        catch (JsonException)
        {
            // Arranging ten windows is an evening's work: kept beside, since
            // the next change writes over this one.
            LayoutFile.SetAside(_path);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }

        // Written at once, so it happens once: later the settings it is made
        // from are only what an older version would read. Not for a pilot with
        // nothing to carry over: they have not chosen yet, and the file would
        // say that they had.
        var first = WidgetLayouts.First(settings, DisplayGeometry.Load(), _screens);
        if (!first.Fresh) Save(first);
        return first;
    }

    private void Save(WidgetLayouts layouts)
    {
        _layouts = layouts;
        // Nothing chosen yet, so nothing to keep.
        if (layouts.Fresh) return;
        try
        {
            LayoutFile.Write(_path, layouts.ToJson());
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Kept for this run. Losing a place is not worth interrupting anyone over.
        }
    }

    /// <summary>
    /// Turns the whole display on or off. Off closes the windows and keeps
    /// the layout: a page nobody is looking at should not be polling.
    /// </summary>
    public void SetVisible(bool visible)
    {
        if (visible)
        {
            _dead.Clear();
            PutAway = false;
            _closedByHand = null;
            // Asked for without the question having been put, by a script or
            // over the API: separate widgets, as the page suggests.
            if (_layouts.Worn.Windows.Length == 0 && _layouts.Put(_layouts.Free(WidgetLayouts.SeparateName), Apart(null)) is { } made) Save(made);
        }
        else ReadPlaces();
        Visible = visible;
        Apply();
    }

    public void SetPinned(bool pinned)
    {
        ReadPlaces();
        foreach (var window in _layouts.Worn.Windows) _layouts = _layouts.With(window with { Pinned = pinned });
        Save(_layouts);
        Apply();
    }

    public void SetPutAway(bool away)
    {
        if (!Visible)
        {
            if (!away) SetVisible(true);
            return;
        }
        PutAway = away;
        Apply();
    }

    /// <summary>Brings the open windows to match the layout.</summary>
    private void Apply()
    {
        WidgetWindow[] wanted = Visible ? [.. _layouts.Worn.Windows.Where(w => !_dead.Contains(w.Id))] : [];
        var changes = WidgetLayouts.Compare([.. _windows.Values.Select(w => w.State)], wanted);
        foreach (var id in changes.Close) CloseWindow(id);
        // A window made again is kept, out of sight, until the one in its
        // place has its browser. Closed first, the only window there is left
        // the browser with none for a moment, and the browser that came out
        // of that refused every solid window opened afterwards (0x8007139F)
        // until the app was started again: see-through switched on for a
        // pilot's one window, then a widget added, and the widget never came.
        var leaving = new Dictionary<string, DisplayWindow>();
        foreach (var state in changes.Rebuild)
        {
            if (!_windows.Remove(state.Id, out var old)) continue;
            if (_handle?.On == old) _handle.Leave();
            if (PutAway) old.Close();
            else
            {
                old.Hide();
                leaving[state.Id] = old;
            }
        }
        foreach (var state in changes.Change)
        {
            var window = _windows[state.Id];
            var moved = !SamePlace(window.State, state);
            var (rect, displaced) = WidgetPlace.Resolve(state, _screens);
            window.Set(state, moved ? rect : null, displaced);
        }
        foreach (var state in changes.Rebuild.Concat(changes.Open))
        {
            var made = Open(state);
            if (leaving.TryGetValue(state.Id, out var old)) made.Settled += old.Close;
        }
        foreach (var window in _windows.Values) window.SetPutAway(PutAway);

        if (_handle?.On is { } on && !Handled(on)) _handle.Leave();
        _displays.IsEnabled = _windows.Count > 0;
        _hover.IsEnabled = !PutAway && _windows.Values.Any(Handled);
        _changed();
    }

    /// <summary>Moved by the handle rather than by a title bar or not at all.</summary>
    private bool Handled(DisplayWindow window) =>
        !PutAway && !window.State.Pinned && !window.Framed && _windows.TryGetValue(window.State.Id, out var known) && ReferenceEquals(known, window);

    private static bool SamePlace(WidgetWindow a, WidgetWindow b) =>
        (a.Monitor, a.MonitorWidth, a.MonitorHeight, a.Scale, a.X, a.Y, a.Width, a.Height)
        == (b.Monitor, b.MonitorWidth, b.MonitorHeight, b.Scale, b.X, b.Y, b.Width, b.Height);

    private DisplayWindow Open(WidgetWindow state)
    {
        var (rect, displaced) = WidgetPlace.Resolve(state, _screens);
        var window = new DisplayWindow(_url, state, rect, displaced);
        _windows[state.Id] = window;
        window.Snap = (at, edges) => SnapFramed(window, at, edges);
        window.Moved += () =>
        {
            if (!Known(window) || window.WindowState != WindowState.Normal || DisplayNative.Rect(window) is not { } now) return;
            Remember(window, now);
            Save(_layouts);
            _changed();
        };
        window.BrowserFailed += error => Lost(window, error);
        // While there is still a window to ask where it is.
        window.Closing += (_, _) => { if (Known(window)) ReadPlaces(); };
        window.Closed += (_, _) =>
        {
            // Ours are forgotten before they are closed, so this is its own ✕.
            if (!Known(window)) return;
            _windows.Remove(window.State.Id);
            Drop(window.State.Id);
        };
        if (!PutAway) window.Show();
        return window;
    }

    private bool Known(DisplayWindow window) => _windows.TryGetValue(window.State.Id, out var known) && ReferenceEquals(known, window);

    private void CloseWindow(string id)
    {
        if (!_windows.Remove(id, out var window)) return;
        if (_handle?.On == window) _handle.Leave();
        window.Close();
    }

    /// <summary>
    /// Takes a window out of the layout. The last one is not taken out: the
    /// display is turned off and keeps it, as closing its one window always
    /// did, so that turning it on again has something to bring back.
    /// </summary>
    private void Drop(string id)
    {
        if (_layouts.Worn.Windows.Length <= 1)
        {
            SetVisible(false);
            _closedByHand = id;
            return;
        }
        ReadPlaces();
        Save(_layouts.Without(id));
        Apply();
    }

    /// <summary>
    /// A page that could not be started or kept. The window closes itself
    /// next; the layout keeps it, and it is tried again when the display is
    /// turned on, not before: with no runtime on the PC every one would fail
    /// again at once. With none left the display is off, and saved so.
    /// </summary>
    private void Lost(DisplayWindow window, Exception? error)
    {
        if (!Known(window)) return;
        _windows.Remove(window.State.Id);
        _dead.Add(window.State.Id);
        _failure = error;
        // Told once for the lot: they share a browser, and lose it together.
        if (_telling) return;
        _telling = true;
        _dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, () =>
        {
            _telling = false;
            if (_windows.Count == 0) Visible = false;
            Apply();
            _failed(_failure, !Visible);
        });
    }

    /// <summary>
    /// Reads where the open windows are into the layout. Done before anything
    /// that would close or compare them: Win+arrow moves a window without the
    /// drag that saves it.
    /// </summary>
    private void ReadPlaces()
    {
        // Monitors came or went and Windows has moved the windows by itself:
        // where they are now is not where anybody put them.
        if (Screens() is not { } screens || !SameDesk(screens, _screens)) return;
        foreach (var window in _windows.Values)
            if (!window.Displaced && window.WindowState == WindowState.Normal && DisplayNative.Rect(window) is { } now
                && WidgetPlace.Resolve(window.State, _screens).Rect != now)
                Remember(window, now);
        Save(_layouts);
    }

    private void Remember(DisplayWindow window, PixelRect now)
    {
        if (_layouts.Find(window.State.Id) is not { } saved) return;
        var placed = WidgetPlace.Store(saved, now, _screens);
        _layouts = _layouts.With(placed);
        window.Remember(placed);
    }

    private static WidgetScreen[]? Screens() => DisplayNative.Screens() is { Length: > 0 } screens ? screens : null;

    private static bool SameDesk(WidgetScreen[] a, WidgetScreen[] b) =>
        a.Select(s => (s.Id, s.Bounds, s.Scale)).SequenceEqual(b.Select(s => (s.Id, s.Bounds, s.Scale)));

    /// <summary>
    /// Monitors looked at every two seconds, as the MFD frames do. A widget
    /// whose monitor went is moved onto one that is there, and back when it
    /// returns, because its saved place was never touched.
    /// </summary>
    private void FollowMonitors()
    {
        if (_handle?.Dragging == true || Screens() is not { } screens) return;
        var same = SameDesk(screens, _screens);
        _screens = screens;
        if (same) return;
        foreach (var window in _windows.Values)
        {
            if (window.WindowState != WindowState.Normal) continue;
            var (rect, displaced) = WidgetPlace.Resolve(window.State, _screens);
            window.Set(window.State, rect, displaced);
        }
        _changed();
    }

    private PixelRect[] Neighbours(DisplayWindow window, bool physical) =>
        [.. _windows.Values.Where(w => w != window && DisplayNative.IsOnScreen(w)).Select(w =>
        {
            var unseen = w.Framed ? DisplayNative.Unseen(w) : default;
            return DisplayNative.Rect(w, physical) is { } r ? Inside(r, unseen) : default;
        })];

    private static PixelRect Inside(PixelRect r, (int Left, int Top, int Right, int Bottom) by) =>
        new(r.X + by.Left, r.Y + by.Top, r.Width - by.Left - by.Right, r.Height - by.Top - by.Bottom);

    /// <summary>The handle's drag: where the widget goes for how far the mouse has gone.</summary>
    private PixelRect Dragged(DisplayWindow window, PixelRect start, int dx, int dy, bool sizing)
    {
        var widget = DisplayWidgets.Find(window.State.Widget)!;
        var reach = DisplayNative.AltHeld ? 0 : 1;
        var was = WidgetPlace.On(start, _screens).Scale;
        PixelRect[] areas = [.. _screens.Select(s => s.Work)];
        if (sizing)
        {
            int minWidth = (int)(widget.MinWidth * was), minHeight = (int)(widget.MinHeight * was);
            var sized = start with { Width = Math.Max(minWidth, start.Width + dx), Height = Math.Max(minHeight, start.Height + dy) };
            if (reach != 0) sized = WidgetPlace.SnapSize(sized, false, false, true, true, Neighbours(window, true), areas,
                (int)(Reach * was), minWidth, minHeight);
            return WidgetPlace.Kept(sized, widget.Aspect);
        }
        var moved = start with { X = start.X + dx, Y = start.Y + dy };
        var now = WidgetPlace.On(moved, _screens).Scale;
        // The same size to the eye on a monitor of another scale.
        if (now != was) moved = moved with { Width = (int)Math.Round(start.Width * now / was), Height = (int)Math.Round(start.Height * now / was) };
        return reach == 0 ? moved : WidgetPlace.SnapMove(moved, Neighbours(window, true), areas, (int)(Reach * now));
    }

    /// <summary>The same for the whole display's own title bar and borders, in the units its messages are in.</summary>
    private PixelRect SnapFramed(DisplayWindow window, PixelRect at, (bool Left, bool Top, bool Right, bool Bottom)? edges)
    {
        if (DisplayNative.AltHeld) return at;
        var unseen = DisplayNative.Unseen(window);
        var seen = Inside(at, unseen);
        PixelRect[] areas = [.. DisplayNative.Screens(physical: false).Select(s => s.Work)];
        var others = Neighbours(window, false);
        var snapped = edges is { } e
            ? WidgetPlace.SnapSize(seen, e.Left, e.Top, e.Right, e.Bottom, others, areas, Reach, 200, 120)
            : WidgetPlace.SnapMove(seen, others, areas, Reach);
        return Inside(snapped, (-unseen.Left, -unseen.Top, -unseen.Right, -unseen.Bottom));
    }

    /// <summary>
    /// Brings the handle to the widget under the mouse. Looked for rather than
    /// told: the browser keeps its window's mouse to itself, and the clear
    /// parts of a see-through one belong to whatever is behind.
    /// </summary>
    private void Hover()
    {
        if (_handle?.Dragging == true) return;
        var (x, y) = DisplayNative.Cursor();
        if (_handle?.Holds(x, y) == true) { Keep(); return; }
        var under = _windows.Values.Where(w => Handled(w) && DisplayNative.IsOnScreen(w) && DisplayNative.Rect(w)?.Contains(x, y) == true)
            .OrderBy(w => w == _handle?.On ? 0 : 1).ThenBy(w => DisplayNative.Rect(w) is { } r ? (long)r.Width * r.Height : 0).FirstOrDefault();
        if (under is not null)
        {
            if (under != _handle?.On) Handle().Attach(under);
            Keep();
        }
        else if (DateTime.UtcNow > _handleUntil || _handle?.On is { } on && !DisplayNative.IsOnScreen(on)) _handle?.Leave();
    }

    private void Keep()
    {
        var until = DateTime.UtcNow + TimeSpan.FromMilliseconds(400);
        if (until > _handleUntil) _handleUntil = until;
    }

    private WidgetHandle Handle()
    {
        if (_handle is not null) return _handle;
        _handle = new WidgetHandle { Dragged = Dragged };
        _handle.SeeThroughAsked += w => Update(w.State.Id, new(SeeThrough: !w.State.SeeThrough));
        _handle.PinAsked += w => Update(w.State.Id, new(Pinned: true));
        _handle.CloseAsked += w => Remove(w.State.Id);
        return _handle;
    }

    /// <summary>Shows the handle on a widget for a moment unasked: with no title bar, nothing else says it can be moved.</summary>
    private void Point(string id)
    {
        if (!_windows.TryGetValue(id, out var window) || !Handled(window)) return;
        Handle().Attach(window);
        _handleUntil = DateTime.UtcNow + TimeSpan.FromSeconds(5);
    }

    /// <summary>
    /// Ctrl+Alt+W puts every widget away and brings them back.
    /// </summary>
    /// <remarks>
    /// On a message-only window, as MFD setup's is, so it works with no window
    /// open. Another app holding the keys costs only the shortcut: the tray
    /// does the same, and shows the keys only when they are ours.
    /// </remarks>
    private void RegisterHotkey()
    {
        _keys = new HwndSource(new HwndSourceParameters("Quantum Wake widget hotkey") { ParentWindow = new IntPtr(-3) });
        _keys.AddHook((IntPtr _, int msg, IntPtr wParam, IntPtr _, ref bool handled) =>
        {
            if (msg != 0x0312 || wParam.ToInt32() != HotkeyId) return IntPtr.Zero;
            handled = true;
            if (Fresh) ChoiceWanted?.Invoke();
            else SetPutAway(Visible && !PutAway);
            return IntPtr.Zero;
        });
        _keysHeld = NativeWindowStyles.RegisterGlobalHotKey(_keys.Handle, HotkeyId, NativeWindowStyles.Modifiers.Control
            | NativeWindowStyles.Modifiers.Alt | NativeWindowStyles.Modifiers.NoRepeat, VkW);
    }

    // What the dashboard and the tray ask.

    private T Here<T>(Func<T> ask) => _dispatcher.CheckAccess() ? ask() : _dispatcher.Invoke(ask);

    public DisplayWidgetsState State() => Here(() => new DisplayWidgetsState(
        true, Visible, PutAway, _keysHeld ? HotkeyName : null, Fresh ? "" : _layouts.Current,
        [.. DisplayWidgets.All.Select(w => new DisplayWidgetKind(w.Id, w.Name, w.Width, w.Height, w.MinWidth, w.MinHeight, w.Aspect))],
        [.. _layouts.Worn.Windows.Select(Describe)],
        [.. _layouts.Layouts.Where(_ => !Fresh).Select(l => new DisplayWindowLayoutName(l.Name, l.Name == _layouts.Current, l.Windows.Length))],
        [.. _screens.OrderBy(s => WidgetPlace.Number(s, _screens)).Select(s => new DisplayScreen(
            s.Id, WidgetPlace.Number(s, _screens), s.Bounds.X, s.Bounds.Y, s.Bounds.Width, s.Bounds.Height, s.Primary, s.Scale))])
    {
        Fresh = Fresh,
        Shape = Fresh ? null : _layouts.IsOne ? "one" : "separate",
        Starters = [.. WidgetSets.Starters.Select(s => new DisplayStarter(s.Id, s.Name, s.About, WidgetSets.ScreenFor(s, _screens).Id,
            Taken(s.Name), s.SeeThrough, s.Pinned, s.OnlyWhenActive,
            [.. WidgetSets.Lay(s, Nominal).Select(p => new DisplayStarterPiece(p.Widget, p.Rect.X, p.Rect.Y, p.Rect.Width, p.Rect.Height))]))]
    });

    /// <summary>The monitor a starter is drawn small on, whatever the pilot's own are.</summary>
    private static readonly WidgetScreen Nominal = new("", new(0, 0, 1920, 1080), new(0, 0, 1920, 1032), true, 1);

    private bool Taken(string name) => _layouts.Layouts.Any(l => l.Windows.Length > 0 && string.Equals(l.Name, name, StringComparison.OrdinalIgnoreCase));

    private DisplayWidgetWindow Describe(WidgetWindow state)
    {
        var open = _windows.GetValueOrDefault(state.Id);
        var (resolved, displaced) = WidgetPlace.Resolve(state, _screens);
        var rect = open is { WindowState: WindowState.Normal } ? DisplayNative.Rect(open) ?? resolved : resolved;
        var on = WidgetPlace.On(rect, _screens);
        var showing = open is not null && DisplayNative.IsOnScreen(open);
        return new(state.Id, state.Widget, DisplayWidgets.NameOf(state), WidgetPlace.Hint(rect, _screens),
            on.Id, rect.X - on.Bounds.X, rect.Y - on.Bounds.Y, rect.Width, rect.Height,
            state.SeeThrough, state.Opacity, state.Pinned, state.OnlyWhenActive,
            open is not null, showing, open?.Active ?? true, displaced, state.Still,
            open is null ? "closed" : showing ? "showing" : !PutAway && state.OnlyWhenActive && !open.Active ? "waiting" : "put away") { Cells = state.Cells };
    }

    public DisplayWidgetRefusal? Add(DisplayWidgetChange change) => Here<DisplayWidgetRefusal?>(() =>
    {
        // Cells by themselves are a panel: there is nothing else they could be.
        if (DisplayWidgets.Find(change.Widget ?? (change.Cells is null ? null : DisplayWidgets.Panel.Id)) is not { } widget) return new("There is no widget of that name.");
        // The whole display is not one more widget but the other way to have
        // the cockpit, and has a layout of its own.
        if (widget.Id == DisplayWidgets.Full && !_layouts.IsOne) return SetShape("one");
        if (_layouts.Worn.Windows.Length >= WidgetLayouts.MaxWindows)
            return new($"A layout holds {WidgetLayouts.MaxWindows} windows, and this one is full.");
        ReadPlaces();
        if (!Visible && _closedByHand is { } closed && _layouts.Worn.Windows is [var last] && last.Id == closed) _layouts = _layouts.Without(closed);
        var state = new WidgetWindow { Id = _layouts.NextId(), Widget = widget.Id, Still = WidgetSets.Still(widget.Id) || widget == DisplayWidgets.Panel };
        if (widget == DisplayWidgets.Panel) state = state with { Cells = PanelCells.Empty };
        PixelRect[] taken = [.. _layouts.Worn.Windows.Select(w => WidgetPlace.Resolve(w, _screens).Rect)];
        // Beside the ones already out; the first goes on the second screen,
        // which is what these are for.
        var screen = change.Monitor is { } named ? _screens.FirstOrDefault(s => s.Id == named)
            : taken.Length > 0 ? WidgetPlace.On(taken[^1], _screens)
            : WidgetSets.Second(_screens);
        if (screen is null) return new("There is no monitor of that name.");
        // The room looked for is that of the size asked for, or a copy of a
        // large window would be put where a small one fits.
        var sized = widget with
        {
            Width = Math.Max(widget.MinWidth, change.Width is { } wide ? (int)(wide / screen.Scale) : widget.Width),
            Height = Math.Max(widget.MinHeight, change.Height is { } high ? (int)(high / screen.Scale) : widget.Height)
        };
        state = WidgetPlace.Store(state, WidgetPlace.Free(sized, screen, taken), _screens);
        if (Changed(state, change) is not { } made) return new("There is no monitor of that name.");
        Save(_layouts.With(made));
        // On with it, if it was off: nobody adds a widget so as not to see it.
        if (!Visible || PutAway) SetVisible(true);
        else Apply();
        Point(made.Id);
        return null;
    });

    public DisplayWidgetRefusal? Update(string id, DisplayWidgetChange change) => Here<DisplayWidgetRefusal?>(() =>
    {
        ReadPlaces();
        if (_layouts.Find(id) is not { } state) return new("That widget is not open.", Missing: true);
        if (change.Widget is { } other && other != state.Widget && !(other == DisplayWidgets.Panel.Id && change.Cells is not null)) return new("A window keeps its widget. Close it and add the other one.");
        if (Changed(state, change) is not { } made) return new("There is no monitor of that name.");
        Save(_layouts.With(made));
        Apply();
        if (state.Pinned && !made.Pinned || state.SeeThrough != made.SeeThrough) Point(id);
        return null;
    });

    /// <summary>The window as asked for, or null when the monitor asked for is not there.</summary>
    private WidgetWindow? Changed(WidgetWindow state, DisplayWidgetChange change)
    {
        var made = state with
        {
            SeeThrough = change.SeeThrough ?? state.SeeThrough,
            Opacity = WidgetWindow.ClampOpacity(change.Opacity ?? state.Opacity),
            Pinned = change.Pinned ?? state.Pinned,
            OnlyWhenActive = change.OnlyWhenActive ?? state.OnlyWhenActive,
            Still = change.Still ?? state.Still
        };
        if (change.Cells is { } cells)
        {
            // Made a panel, it opens still as every panel does; one that had
            // the ship in it already was asked, and keeps the answer.
            if (state.Cells is null && change.Still is null && state.Widget is not (DisplayWidgets.Full or "picture")) made = made with { Still = true };
            made = made with { Widget = DisplayWidgets.Panel.Id, Cells = PanelCells.Of(cells) };
        }
        if ((change.Monitor, change.X, change.Y, change.Width, change.Height) is (null, null, null, null, null)) return made;
        var rect = WidgetPlace.Resolve(state, _screens).Rect;
        var on = WidgetPlace.On(rect, _screens);
        var to = change.Monitor is { } named ? _screens.FirstOrDefault(s => s.Id == named) : on;
        if (to is null) return null;
        var widget = DisplayWidgets.Find(state.Widget)!;
        int Size(int? asked, int now, int min, int room) => Math.Clamp(asked ?? (int)Math.Round(now * to.Scale / on.Scale), Math.Min((int)(min * to.Scale), room), room);
        rect = new(
            to.Bounds.X + Math.Clamp(change.X ?? rect.X - on.Bounds.X, -16384, 16384),
            to.Bounds.Y + Math.Clamp(change.Y ?? rect.Y - on.Bounds.Y, -16384, 16384),
            Size(change.Width, rect.Width, widget.MinWidth, to.Bounds.Width), Size(change.Height, rect.Height, widget.MinHeight, to.Bounds.Height));
        // One side asked for brings the other with it.
        if ((change.Width ?? change.Height) is not null)
            rect = WidgetPlace.Kept(rect with { Width = change.Width is null && widget.Aspect is not null ? to.Bounds.Width : rect.Width, Height = change.Height is null && widget.Aspect is not null ? to.Bounds.Height : rect.Height },
                widget.Aspect, within: true);
        // Whatever was asked, all of it on the monitor asked for: a page
        // getting its sums wrong should not put a window out of reach.
        return WidgetPlace.Store(made, WidgetPlace.Within(rect, to.Bounds), _screens);
    }

    public DisplayWidgetRefusal? Remove(string id) => Here<DisplayWidgetRefusal?>(() =>
    {
        if (_layouts.Find(id) is null) return new("That widget is not open.", Missing: true);
        Drop(id);
        return null;
    });

    public DisplayWidgetRefusal? Hide(bool hidden) => Here<DisplayWidgetRefusal?>(() => { SetPutAway(hidden); return null; });

    public DisplayWidgetRefusal? SwitchLayout(string? name) => Here<DisplayWidgetRefusal?>(() =>
    {
        ReadPlaces();
        if (_layouts.Switch(name) is not { } worn) return new("There is no layout of that name.", Missing: true);
        Save(worn);
        // The windows of a layout asked for are wanted on the screen.
        SetVisible(true);
        return null;
    });

    public DisplayWidgetRefusal? SaveLayout(string? name) => Here<DisplayWidgetRefusal?>(() =>
    {
        ReadPlaces();
        if (_layouts.SaveAs(name) is not { } saved)
            return new(WidgetLayouts.CleanName(name) is null ? "A layout needs a name." : $"There is room for {WidgetLayouts.MaxLayouts} layouts. Delete one first.");
        Save(saved);
        Apply();
        return null;
    });

    public DisplayWidgetRefusal? DeleteLayout(string? name) => Here<DisplayWidgetRefusal?>(() =>
    {
        ReadPlaces();
        if (_layouts.Delete(name) is not { } left)
            return _layouts.Layouts.Length == 1 && _layouts.Switch(name) is not null
                ? new("This is the only layout there is.")
                : new("There is no layout of that name.", Missing: true);
        Save(left);
        Apply();
        return null;
    });

    /// <summary>
    /// One big cockpit, or separate widgets. The first time, the one is made
    /// of the other where it stands: the big window broken apart over its own
    /// place, or the widgets gathered into one over theirs. After that each
    /// is a layout of its own, and this goes from one to the other and finds
    /// it as it was left.
    /// </summary>
    public DisplayWidgetRefusal? SetShape(string? shape) => Here<DisplayWidgetRefusal?>(() =>
    {
        if (shape is not ("one" or "separate")) return new("The Cockpit is \"one\" big window or \"separate\" widgets.");
        var one = shape == "one";
        ReadPlaces();
        if (Fresh || _layouts.IsOne != one)
        {
            var there = _layouts.Back(one)
                ?? _layouts.Put(_layouts.Free(one ? WidgetLayouts.OneName : WidgetLayouts.SeparateName), one ? [Gathered()] : Apart(_layouts.Worn));
            if (there is null) return Full();
            Save(there);
        }
        SetVisible(true);
        return null;
    });

    private WidgetWindow Gathered()
    {
        var from = _layouts.Worn.Windows;
        return WidgetPlace.Store(new WidgetWindow
        {
            SeeThrough = from.Length > 0 && from.All(w => w.SeeThrough), Pinned = from.Length > 0 && from.All(w => w.Pinned),
            Opacity = from.Length > 0 ? from.Max(w => w.Opacity) : 100
        }, WidgetSets.Gather([.. from.Select(w => WidgetPlace.Resolve(w, _screens).Rect)], _screens), _screens);
    }

    /// <summary>
    /// The big window of a layout as separate widgets, set as it was set, and
    /// whatever stood beside it left there. None of them waits for something
    /// to show, since the big one did not: half of it gone at the first click
    /// would look like a fault.
    /// </summary>
    private IEnumerable<WidgetWindow> Apart(WidgetLayout? from)
    {
        var big = from?.Windows.FirstOrDefault(w => w.Widget == DisplayWidgets.Full);
        var rect = big is null ? WidgetSets.Whole(WidgetSets.Second(_screens)) : WidgetPlace.Resolve(big, _screens).Rect;
        var on = WidgetPlace.On(rect, _screens);
        if (big is not null && _windows.GetValueOrDefault(big.Id) is { WindowState: WindowState.Maximized }) rect = on.Work;
        var pieces = WidgetSets.Break(rect, on).Select(p => Made(p, big ?? new())).ToArray();
        return pieces.Concat(from?.Windows.Where(w => w.Widget != DisplayWidgets.Full && pieces.All(p => p.Widget != w.Widget)) ?? []);
    }

    private WidgetWindow Made((string Widget, PixelRect Rect) piece, WidgetWindow like) => WidgetPlace.Store(new WidgetWindow
    {
        Widget = piece.Widget, SeeThrough = like.SeeThrough, Opacity = like.Opacity, Pinned = like.Pinned, OnlyWhenActive = like.OnlyWhenActive,
        Still = like.Still || WidgetSets.Still(piece.Widget)
    }, piece.Rect, _screens);

    private static DisplayWidgetRefusal Full() => new($"There is room for {WidgetLayouts.MaxLayouts} layouts. Delete one first.");

    public DisplayWidgetRefusal? ApplyStarter(DisplayStarterBody asked) => Here<DisplayWidgetRefusal?>(() =>
    {
        if (WidgetSets.Starter(asked.Id) is not { } starter) return new("There is no ready-made layout of that name.", Missing: true);
        var screen = asked.Monitor is { Length: > 0 } named ? _screens.FirstOrDefault(s => s.Id == named) : WidgetSets.ScreenFor(starter, _screens);
        if (screen is null) return new("There is no monitor of that name.");
        if (!asked.Replace && Taken(starter.Name)) return new($"You have a layout called {starter.Name}. This would replace it.", Taken: true);
        ReadPlaces();
        var like = new WidgetWindow { SeeThrough = starter.SeeThrough, Opacity = starter.Opacity, Pinned = starter.Pinned, OnlyWhenActive = starter.OnlyWhenActive };
        if (_layouts.Put(starter.Name, WidgetSets.Lay(starter, screen).Select(p => Made(p, like))) is not { } made) return Full();
        Save(made);
        SetVisible(true);
        return null;
    });

    public void Dispose()
    {
        ReadPlaces();
        _displays.Stop();
        _hover.Stop();
        if (_keys is not null)
        {
            if (_keysHeld) NativeWindowStyles.UnregisterGlobalHotKey(_keys.Handle, HotkeyId);
            _keys.Dispose();
        }
        foreach (var id in _windows.Keys.ToArray()) CloseWindow(id);
        _handle?.Close();
    }
}
