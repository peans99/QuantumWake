using System.Windows.Forms;
using Quantumwake.Server;

namespace Quantumwake.Overlay;

/// <summary>
/// The tray's part for the Cockpit: one big window, or separate widgets.
/// </summary>
/// <remarks>
/// Made afresh each time the menu opens, from the same state the dashboard is
/// given and through the same calls: ticks kept up to date by hand from two
/// directions are how a menu comes to disagree with the screen, and with ten
/// windows of five switches each there would be fifty of them. Whatever can
/// be done to a window can be done here, since a pinned one answers no click.
/// </remarks>
internal sealed class WidgetMenu
{
    private static readonly int[] Opacities = [100, 90, 75, 60, 45];

    private readonly IDisplayWidgets _widgets;

    public event Action<bool>? ShowAsked;
    public event Action<bool>? PinAllAsked;

    /// <summary>The dashboard's Cockpit page, where all of this is with pictures.</summary>
    public event Action? PageAsked;

    /// <summary>Asks the pilot for a name, given one to start from. Null for never mind.</summary>
    public Func<string, string?> AskName { get; set; } = _ => null;

    /// <summary>Something that could not be done, in words.</summary>
    public event Action<string>? Refused;

    public WidgetMenu(IDisplayWidgets widgets) => _widgets = widgets;

    /// <summary>
    /// Two items: the switch, and everything else under one name. The pin, the
    /// opacity and see-through of a cockpit of one window stood beside the
    /// switch until there could be several, and then could not say which they
    /// meant; every window has its own under "Open now".
    /// </summary>
    public ToolStripItem[] Items()
    {
        var state = _widgets.State();
        return
        [
            Tick(DesktopText.T("Show the Cockpit"), state.Visible, on => ShowAsked?.Invoke(on)),
            Menu(DesktopText.T("Cockpit"), Widgets(state))
        ];
    }

    private IEnumerable<ToolStripItem> Widgets(DisplayWidgetsState state)
    {
        yield return Item(DesktopText.T("Open the Cockpit page"), () => PageAsked?.Invoke());
        yield return new ToolStripSeparator();
        yield return Choice(DesktopText.T("One big cockpit"), state.Shape == "one", () => Ask(w => w.SetShape("one")));
        yield return Choice(DesktopText.T("Separate widgets"), state.Shape == "separate", () => Ask(w => w.SetShape("separate")));
        yield return new ToolStripSeparator();
        yield return Menu(DesktopText.T("Add widget"), state.Widgets.Where(w => w.Id != DisplayWidgets.Full).Select(w =>
            Item(DesktopText.T(w.Name), () => Ask(s => s.Add(new(w.Id))))));
        yield return Menu(DesktopText.T("Open now ({count})", ("count", state.Windows.Count)), state.Windows.Select(One));
        yield return Menu(DesktopText.T("Layouts"), Layouts(state));
        yield return new ToolStripSeparator();
        var pinnedAll = state.Windows.All(w => w.Pinned);
        yield return Item(DesktopText.T("Pin all (clicks reach the game)"), () => PinAllAsked?.Invoke(true), state.Visible && !pinnedAll);
        yield return Item(DesktopText.T("Unpin all, to move them"), () => PinAllAsked?.Invoke(false), state.Visible && state.Windows.Any(w => w.Pinned));
        var hide = Item(state.Hidden ? DesktopText.T("Bring them back") : DesktopText.T("Hide all for now"), () => Ask(w => w.Hide(!state.Hidden)), state.Visible);
        hide.ShortcutKeyDisplayString = state.Hotkey ?? "";
        yield return hide;
        yield return Item(DesktopText.T("Close all"), () => ShowAsked?.Invoke(false), state.Visible);
    }

    private ToolStripMenuItem One(DisplayWidgetWindow window)
    {
        // Why it is not where the pilot is looking for it, when it is not.
        var place = window.Status switch
        {
            "showing" => window.Place,
            "closed" => DesktopText.T("closed"),
            var status => $"{window.Place}, {DesktopText.T(status)}"
        };
        return Menu($"{DesktopText.T(window.Name)} · {place}",
        [
            Choice(DesktopText.T("Solid"), !window.SeeThrough, () => Ask(w => w.Update(window.Id, new(SeeThrough: false)))),
            Choice(DesktopText.T("See-through"), window.SeeThrough, () => Ask(w => w.Update(window.Id, new(SeeThrough: true)))),
            Opacity(window, DesktopText.T("Opacity when pinned")),
            new ToolStripSeparator(),
            Tick(DesktopText.T("Pinned (clicks reach the game)"), window.Pinned, on => Ask(w => w.Update(window.Id, new(Pinned: on)))),
            Tick(DesktopText.T("Only when it has something to show"), window.OnlyWhenActive, on => Ask(w => w.Update(window.Id, new(OnlyWhenActive: on)))),
            .. window.Widget is DisplayWidgets.Full or "picture" || window.Cells?.Any(c => c.Widget == "picture") == true
                ? new ToolStripItem[] { Tick(DesktopText.T("Still (only the readings move)"), window.Still, on => Ask(w => w.Update(window.Id, new(Still: on)))) } : [],
            new ToolStripSeparator(),
            Item(DesktopText.T("Close"), () => Ask(w => w.Remove(window.Id)))
        ]);
    }

    private ToolStripMenuItem Opacity(DisplayWidgetWindow window, string text) => Menu(text, Opacities.Select(percent =>
        Choice($"{percent}%", percent == window.Opacity, () => Ask(w => w.Update(window.Id, new(Opacity: percent))))));

    private IEnumerable<ToolStripItem> Layouts(DisplayWidgetsState state)
    {
        foreach (var layout in state.Layouts)
            yield return Choice(Plain(layout.Name), layout.Current, () => Ask(w => w.SwitchLayout(layout.Name)));
        yield return new ToolStripSeparator();
        yield return Item(DesktopText.T("Save as…"), () =>
        {
            var n = state.Layouts.Count + 1;
            while (state.Layouts.Any(l => l.Name == $"Layout {n}")) n++;
            if (AskName($"Layout {n}") is { } name) Ask(w => w.SaveLayout(name));
        });
        yield return Menu(DesktopText.T("Delete"), state.Layouts.Select(l => Item(Plain(l.Name), () => Ask(w => w.DeleteLayout(l.Name)))),
            state.Layouts.Count > 1);
    }

    private void Ask(Func<IDisplayWidgets, DisplayWidgetRefusal?> ask)
    {
        if (ask(_widgets) is { } refusal) Refused?.Invoke(refusal.Message);
    }

    /// <summary>A pilot's own words: "Guns &amp; target" is not a shortcut key.</summary>
    private static string Plain(string text) => text.Replace("&", "&&");

    private static ToolStripMenuItem Item(string text, Action act, bool enabled = true)
    {
        var item = new ToolStripMenuItem(text) { Enabled = enabled };
        item.Click += (_, _) => act();
        return item;
    }

    private static ToolStripMenuItem Tick(string text, bool on, Action<bool> act)
    {
        var item = Item(text, () => act(!on));
        item.Checked = on;
        return item;
    }

    private static ToolStripMenuItem Choice(string text, bool on, Action act)
    {
        var item = Item(text, () => { if (!on) act(); });
        item.Checked = on;
        return item;
    }

    private static ToolStripMenuItem Menu(string text, IEnumerable<ToolStripItem> items, bool enabled = true)
    {
        var menu = new ToolStripMenuItem(text);
        menu.DropDownItems.AddRange([.. items]);
        menu.Enabled = enabled && menu.DropDownItems.Count > 0;
        return menu;
    }
}
