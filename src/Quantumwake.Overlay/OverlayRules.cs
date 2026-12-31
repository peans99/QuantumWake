namespace Quantumwake.Overlay;

internal enum OverlayCommand { Pin, PreviousView, NextView, Fullscreen, Strip }

/// <summary>
/// What the overlay window decides without needing a window, kept apart from
/// <see cref="MainWindow"/> so the tests can ask it.
/// </summary>
internal static class OverlayRules
{
    public const int PinHotkey = 0xA11;
    public const int PreviousViewHotkey = 0xA12;
    public const int NextViewHotkey = 0xA13;
    public const int FullscreenHotkey = 0xA14;
    public const int StripHotkey = 0xA15;

    /// <summary>
    /// What a hotkey should do, or null for nothing.
    /// </summary>
    /// <remarks>
    /// Nothing while the overlay is hidden. The keys stay registered then, and
    /// acting on them changed the pin, page and size of a window nobody could
    /// see. It does not show the overlay instead: the keys are only held once
    /// the window has been on screen, so after a close or a start with the
    /// overlay off the same press could do nothing, and a key that shows the
    /// overlay on some days is worse than one that never does.
    /// </remarks>
    public static OverlayCommand? Command(int hotkey, bool shown) => !shown ? null : hotkey switch
    {
        PinHotkey => OverlayCommand.Pin,
        PreviousViewHotkey => OverlayCommand.PreviousView,
        NextViewHotkey => OverlayCommand.NextView,
        FullscreenHotkey => OverlayCommand.Fullscreen,
        StripHotkey => OverlayCommand.Strip,
        _ => null
    };

    /// <summary>The dashboard's page as the overlay shows it, off the server this copy started.</summary>
    public static Uri Page(Uri server, bool strip) => new(server, strip ? "?overlay=1&glance=1" : "?overlay=1");
}
