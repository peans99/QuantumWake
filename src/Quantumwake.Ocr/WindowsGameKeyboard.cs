using System.Runtime.InteropServices;
using Quantumwake.Data;

namespace Quantumwake.Ocr;

/// <summary>
/// Presses keys in Star Citizen for every surface that does - voice, the MFD,
/// the Actions page and the Stream Deck - the way VoiceAttack does:
/// <c>SendInput</c> with keyboard scan codes, while the game is the window in
/// front.
/// </summary>
/// <remarks>
/// <para>
/// This is the one place the app sends the game input, and it is kept to
/// what a pilot's own hand would do: one action's key, pressed for the time
/// the game's own activation rule asks, or for as long as the finger stays on
/// a deck key, once per command. Nothing
/// is chained or repeated, and nothing is pressed into any other window -
/// the foreground is checked immediately before every key goes down. The
/// one exception is typed, not pressed: <c>/showlocation</c> into chat to
/// mark a spot (1.4.63), an information command with no combat or mechanic
/// behind it - Nicolas's call, recorded in docs/precise-poi.md.
/// </para>
/// <para>
/// Scan codes, not virtual keys, because the game binds by position: its
/// <c>a</c> is the key in that place whatever the keyboard layout prints on
/// it. If the game runs as administrator and the app does not, Windows drops
/// the keys without saying so (UIPI); that cannot be detected from here, so
/// the page says it as a possible reason.
/// </para>
/// </remarks>
public sealed class WindowsGameKeyboard : IGameKeyboard
{
    /// <summary>The gap between the two presses of a double tap, inside the game's 0.25 s window.</summary>
    private const int TapGapMs = 80;

    /// <summary>The pause after a modifier goes down, so the game sees it held before the key.</summary>
    private const int ModifierLeadMs = 30;

    private readonly Lock _gate = new();

    public KeyPress Press(KeyPlan plan)
    {
        if (!plan.CanPress) return KeyPress.Not(plan.Why ?? "nothing to press");
        // One command's keys at a time: two presses interleaved would hold a
        // modifier across the other's key.
        lock (_gate)
        {
            for (var tap = 0; tap < Math.Max(1, plan.Taps); tap++)
            {
                if (tap > 0) Thread.Sleep(TapGapMs);
                if (Down(plan) is { Sent: false } not) return not;
                try { Thread.Sleep(TimeSpan.FromSeconds(Math.Clamp(plan.HoldSeconds, 0.02, 10))); }
                finally { Up(plan); }
            }
        }
        return new KeyPress(true);
    }

    /// <remarks>
    /// Outside <see cref="_gate"/> on purpose. A press holds the gate until its
    /// keys are up - seconds, for a spoken scan - and a deck key waiting behind
    /// it would go down late, or worse, come up late: a touch stretched into the
    /// action's hold. The plugin pressed its keys beside the app's for the same
    /// reason, when it pressed them itself.
    /// </remarks>
    public KeyPress Down(KeyPlan plan)
    {
        if (!plan.CanPress) return KeyPress.Not(plan.Why ?? "nothing to press");
        if (WindowsGameCapture.WhyNotInFront() is { } why) return KeyPress.Not(why);
        for (var i = 0; i < plan.Keys.Count; i++)
        {
            if (i > 0) Thread.Sleep(ModifierLeadMs);
            if (Send(plan.Keys[i], up: false, plan.Typed)) continue;
            while (--i >= 0) Send(plan.Keys[i], up: true, plan.Typed);
            return KeyPress.Not("Windows refused the key press");
        }
        return new KeyPress(true);
    }

    /// <summary>
    /// Up in reverse, always - a key left down in the game is a stuck throttle
    /// or a ship that will not stop firing.
    /// </summary>
    public void Up(KeyPlan plan)
    {
        for (var i = plan.Keys.Count - 1; i >= 0; i--) Send(plan.Keys[i], up: true, plan.Typed);
    }

    /// <summary>The pause between typed characters: a chat field fed faster than a frame can drop letters.</summary>
    private const int CharGapMs = 15;

    /// <summary>
    /// Types a chat command (1.4.63), one character at a time, as the pilot's
    /// own keyboard would.
    /// </summary>
    /// <remarks>
    /// Scan codes again, but here worked out from the game window's own
    /// keyboard layout: text, unlike a binding, is read by what the key
    /// prints, and <c>/</c> is a different key with Shift on an AZERTY board.
    /// A character the layout has no key for goes as a Unicode character
    /// instead, which a text field reads and a binding never sees.
    /// </remarks>
    public KeyPress Type(string text)
    {
        lock (_gate)
        {
            if (WindowsGameCapture.WhyNotInFront() is { } why) return KeyPress.Not(why);
            var layout = GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), out _));
            foreach (var ch in text)
            {
                if (WindowsGameCapture.WhyNotInFront() is { } gone) return KeyPress.Not(gone);
                if (!TypeOne(ch, layout)) return KeyPress.Not($"Windows refused the character '{ch}'");
                Thread.Sleep(CharGapMs);
            }
        }
        return new KeyPress(true);
    }

    private static bool TypeOne(char ch, IntPtr layout)
    {
        var mapped = VkKeyScanEx(ch, layout);
        if (mapped == -1) return SendUnicode(ch);
        var code = (ushort)MapVirtualKeyEx((uint)(mapped & 0xFF), MapvkVkToVsc, layout);
        if (code == 0) return SendUnicode(ch);

        // Shift, Ctrl and Alt as the layout asks for this character; Ctrl with
        // Alt is AltGr, which Windows also accepts as the two held together.
        var modifiers = new List<ushort>();
        if ((mapped & 0x100) != 0) modifiers.Add(ScanLShift);
        if ((mapped & 0x200) != 0) modifiers.Add(ScanLCtrl);
        if ((mapped & 0x400) != 0) modifiers.Add(ScanLAlt);
        var down = new List<ushort>();
        try
        {
            foreach (var modifier in modifiers)
            {
                if (!SendScan(modifier, up: false)) return false;
                down.Add(modifier);
            }
            if (!SendScan(code, up: false)) return false;
            return SendScan(code, up: true);
        }
        finally
        {
            for (var i = down.Count - 1; i >= 0; i--) SendScan(down[i], up: true);
        }
    }

    private static bool SendScan(ushort code, bool up)
    {
        var input = new Input { Type = InputKeyboard };
        input.Union.Keyboard = new KeyboardInput { Scan = code, Flags = KeyScanCode | (up ? KeyUp : 0) };
        return SendInput(1, [input], Marshal.SizeOf<Input>()) == 1;
    }

    private static bool SendUnicode(char ch)
    {
        foreach (var up in new[] { false, true })
        {
            var input = new Input { Type = InputKeyboard };
            input.Union.Keyboard = new KeyboardInput { Scan = ch, Flags = KeyUnicode | (up ? KeyUp : 0) };
            if (SendInput(1, [input], Marshal.SizeOf<Input>()) != 1) return false;
        }
        return true;
    }

    public bool IsDown(string key)
    {
        if (GameKeys.Code(key) is not { } code) return false;
        var vk = MapVirtualKey((uint)(code.Extended ? 0xE000 | code.Code : code.Code), MapvkVscToVkEx);
        return vk != 0 && (GetAsyncKeyState((int)vk) & 0x8000) != 0;
    }

    /// <summary>
    /// Where the game window's layout prints a letter or digit, for the plugin's
    /// "typed letter" setting; null leaves the key in the game's own place. Read
    /// when the key goes down and remembered for its way up: by then another
    /// window with another layout may be in front, and the wrong key let go is
    /// the right one left down.
    /// </summary>
    private static ushort? TypedCode(string key, bool up)
    {
        if (up) return TypedDown.TryRemove(key, out var was) ? was : null;
        if (key.Length != 1 || !char.IsAsciiLetterOrDigit(key[0])) return null;
        var layout = GetKeyboardLayout(GetWindowThreadProcessId(GetForegroundWindow(), out _));
        var mapped = VkKeyScanEx(key[0], layout);
        var code = mapped == -1 ? 0 : MapVirtualKeyEx((uint)(mapped & 0xFF), MapvkVkToVsc, layout);
        if (code == 0) return null;
        TypedDown[key] = (ushort)code;
        return (ushort)code;
    }

    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, ushort> TypedDown = new(StringComparer.OrdinalIgnoreCase);

    private static bool Send(string key, bool up, bool typed)
    {
        if (typed && TypedCode(key, up) is { } printed) return SendScan(printed, up);
        var input = new Input();
        if (GameKeys.IsWheel(key))
        {
            if (up) return true; // a notch has nothing to let go
            input.Type = InputMouse;
            input.Union.Mouse = new MouseInput { Flags = MouseWheel, MouseData = key.EndsWith("up", StringComparison.OrdinalIgnoreCase) ? 120u : unchecked((uint)-120) };
        }
        else if (GameKeys.IsMouse(key))
        {
            var (downFlag, upFlag, data) = key.ToLowerInvariant() switch
            {
                "mouse1" => (MouseLeftDown, MouseLeftUp, 0u),
                "mouse2" => (MouseRightDown, MouseRightUp, 0u),
                "mouse3" => (MouseMiddleDown, MouseMiddleUp, 0u),
                "mouse4" => (MouseXDown, MouseXUp, 1u),
                _ => (MouseXDown, MouseXUp, 2u),
            };
            input.Type = InputMouse;
            input.Union.Mouse = new MouseInput { Flags = up ? upFlag : downFlag, MouseData = data };
        }
        else if (GameKeys.Code(key) is { } code)
        {
            input.Type = InputKeyboard;
            input.Union.Keyboard = new KeyboardInput
            {
                Scan = code.Code,
                Flags = KeyScanCode | (code.Extended ? KeyExtended : 0) | (up ? KeyUp : 0),
            };
        }
        else
        {
            return false;
        }
        return SendInput(1, [input], Marshal.SizeOf<Input>()) == 1;
    }

    private const uint InputMouse = 0;
    private const uint InputKeyboard = 1;
    private const uint KeyExtended = 0x0001;
    private const uint KeyUp = 0x0002;
    private const uint KeyScanCode = 0x0008;
    private const uint KeyUnicode = 0x0004;
    private const uint MapvkVkToVsc = 0;
    private const ushort ScanLShift = 0x2A, ScanLCtrl = 0x1D, ScanLAlt = 0x38;
    private const uint MouseLeftDown = 0x0002, MouseLeftUp = 0x0004;
    private const uint MouseRightDown = 0x0008, MouseRightUp = 0x0010;
    private const uint MouseMiddleDown = 0x0020, MouseMiddleUp = 0x0040;
    private const uint MouseXDown = 0x0080, MouseXUp = 0x0100, MouseWheel = 0x0800;
    private const uint MapvkVscToVkEx = 3;

    [StructLayout(LayoutKind.Sequential)]
    private struct Input
    {
        public uint Type;
        public InputUnion Union;
    }

    // The union is sized by its largest member, the mouse input; declaring
    // only the keyboard one makes the struct too small and SendInput refuses
    // every call.
    [StructLayout(LayoutKind.Explicit)]
    private struct InputUnion
    {
        [FieldOffset(0)] public MouseInput Mouse;
        [FieldOffset(0)] public KeyboardInput Keyboard;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MouseInput
    {
        public int Dx;
        public int Dy;
        public uint MouseData;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct KeyboardInput
    {
        public ushort Vk;
        public ushort Scan;
        public uint Flags;
        public uint Time;
        public IntPtr ExtraInfo;
    }

    [DllImport("user32.dll", SetLastError = true)] private static extern uint SendInput(uint count, Input[] inputs, int size);
    [DllImport("user32.dll")] private static extern short GetAsyncKeyState(int vk);
    [DllImport("user32.dll")] private static extern uint MapVirtualKey(uint code, uint mapType);
    [DllImport("user32.dll")] private static extern uint MapVirtualKeyEx(uint code, uint mapType, IntPtr layout);
    [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern short VkKeyScanEx(char ch, IntPtr layout);
    [DllImport("user32.dll")] private static extern IntPtr GetKeyboardLayout(uint thread);
    [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
    [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
}
