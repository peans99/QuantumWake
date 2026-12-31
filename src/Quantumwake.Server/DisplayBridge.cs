namespace Quantumwake.Server;

/// <summary>
/// Lets the dashboard show and hide the cockpit display's desktop windows
/// (1.4.18), the way <see cref="OverlayBridge"/> does the overlay.
/// </summary>
/// <remarks>
/// A bridge of its own rather than a second flag on the overlay's: the two
/// are separate windows that can be on together, apart or not at all, and a
/// shared switch is how the dashboard would end up saying one while the tray
/// says the other. Under the bare server nothing attaches, and the page still
/// offers <c>/display.html</c> in the browser, which needs no window.
/// </remarks>
public sealed class DisplayBridge
{
    private readonly Lock _lock = new();
    private Action<bool>? _apply;

    public bool Available { get; private set; }
    public bool Visible { get; private set; }

    /// <summary>Called once by the desktop shell when it can open the window.</summary>
    public void Attach(bool initiallyVisible, Action<bool> apply)
    {
        lock (_lock)
        {
            _apply = apply;
            Available = true;
            Visible = initiallyVisible;
        }
    }

    /// <summary>The shell reporting a change it made itself: the tray, or the window closed.</summary>
    public void Report(bool visible)
    {
        lock (_lock)
            Visible = visible;
    }

    /// <summary>
    /// The windows one by one and their layouts, once the shell has given
    /// them; null under the bare server. The switch and the pin here are the
    /// whole display's, whatever number of windows it is made of.
    /// </summary>
    public IDisplayWidgets? Widgets { get; set; }

    private Action<bool>? _pin;

    /// <summary>Pinned: on top, borderless, clicks passing through it.</summary>
    public bool Pinned { get; private set; }

    /// <summary>
    /// Called once by the shell: the dashboard's way to pin and unpin, beside
    /// the tray. A pinned window cannot be clicked, so a second way back to it
    /// is worth having, and Settings is where the pilot already is.
    /// </summary>
    public void AttachPin(Action<bool> pin)
    {
        lock (_lock) _pin = pin;
    }

    /// <summary>The shell reporting a pin it made itself, or the window closing (never pinned when shut).</summary>
    public void ReportPinned(bool pinned)
    {
        lock (_lock) Pinned = pinned;
    }

    /// <summary>Pins or unpins the window. False when there is no window open to pin.</summary>
    public bool TryPin(bool pinned)
    {
        Action<bool>? pin;
        lock (_lock)
        {
            if (_pin is null || !Visible) return false;
            pin = _pin;
            Pinned = pinned;
        }
        pin(pinned);
        return true;
    }

    /// <summary>Shows or hides the window. False when nothing is attached.</summary>
    public bool TrySet(bool visible)
    {
        Action<bool>? apply;

        lock (_lock)
        {
            if (_apply is null)
                return false;

            apply = _apply;
            Visible = visible;
        }

        apply(visible);
        return true;
    }
}
