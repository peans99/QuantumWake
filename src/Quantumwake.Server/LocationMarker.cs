using System.Globalization;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>What one mark or one "how far" came to, for the Points page and the voice.</summary>
/// <param name="Message">A sentence for the page.</param>
/// <param name="Spoken">What the copilot says - shorter, and without a number it would mumble.</param>
/// <param name="Metres">The distance a "how far" measured, or null for a mark.</param>
/// <param name="SameSystem">False when the two sides are not known to be in one system, so the distance is between two frames.</param>
public sealed record MarkOutcome(
    DateTimeOffset At,
    bool Ok,
    string Message,
    string Spoken,
    PinnedLocation? Point = null,
    double? Metres = null,
    bool SameSystem = true);

/// <summary>
/// Marks where the pilot is in one press or one phrase (1.4.63): opens chat,
/// types <c>/showlocation</c>, waits for the game to copy the position, and
/// keeps it as a point on the Points page - or measures how far a point is.
/// </summary>
/// <remarks>
/// <para>
/// Before this a point took the command typed by hand, an alt-tab to the
/// dashboard, the reading found in the Log and pinned, then named. Too many
/// steps for the middle of a run, so nobody marked anything.
/// </para>
/// <para>
/// Typing a chat command crosses a line docs/precise-poi.md once drew, that
/// the app never sends it. Nicolas moved the line on 2026-12-29: an
/// information command, with no combat or mechanic advantage behind it.
/// Combat stays off-limits. Where the app cannot type - no keyboard, the
/// game not in front, chat with no key - it waits for the pilot to type the
/// command instead, so the press still works the old way.
/// </para>
/// <para>
/// The clipboard is read only inside the wait a press opens, and only a
/// location is kept: the same promise the clipboard watch makes, kept
/// narrower, because a press is the pilot asking.
/// </para>
/// </remarks>
public sealed class LocationMarker(
    ScreenInsightService insight,
    ScreenReadingStore readings,
    TombstoneStore deleted,
    VoiceCommandService voiceCommands,
    ILogger<LocationMarker> logger,
    IGameKeyboard? keyboard = null,
    ICalloutVoice? voice = null)
{
    /// <summary>The game copies at once; four seconds covers a loading frame.</summary>
    public static readonly TimeSpan TypedWait = TimeSpan.FromSeconds(4);

    /// <summary>When the app could not type, how long the pilot has to type it themselves.</summary>
    public static readonly TimeSpan PilotWait = TimeSpan.FromSeconds(30);

    private static readonly TimeSpan PollEvery = TimeSpan.FromMilliseconds(150);

    /// <summary>
    /// The pause between opening chat and typing into it. Not measured against
    /// the game: a first guess at one slow frame and the field's opening.
    /// </summary>
    private const int ChatOpensMs = 250;

    public const string ShowLocation = "/showlocation";

    /// <summary>The game's Chat Window Focus, Enter by default on 5.0 (measured on this install, 2026-12-29).</summary>
    private static readonly VoiceCommand ChatFocus = new("chatfocus", "", [], "ui_chat", "focus_on_chat_textinput", "");

    // Shortened by the tests, which would otherwise wait out the real timings.
    internal TimeSpan TypedWaitFor { get; set; } = TypedWait;
    internal TimeSpan PilotWaitFor { get; set; } = PilotWait;
    internal int ChatOpensFor { get; set; } = ChatOpensMs;

    /// <summary>The Chat Window Focus key; the tests give one, as their catalogue is empty.</summary>
    internal Func<KeyPlan>? ChatPlan { get; set; }

    private readonly SemaphoreSlim _one = new(1, 1);
    private volatile MarkOutcome? _last;

    /// <summary>The last mark or measure, or null since the app started.</summary>
    public MarkOutcome? Last => _last;

    /// <summary>Whether one is running now: a second press waits for nothing and is refused.</summary>
    public bool Busy => _one.CurrentCount == 0;

    /// <summary>Whether this copy can type into the game at all, or only wait for the pilot.</summary>
    public bool CanType => keyboard is not null;

    public bool CanRead => insight.CanReadClipboard;

    /// <summary>
    /// Starts a mark or a measure and returns at once: a deck press is
    /// answered in a second and a half, and the game copies after that. The
    /// outcome is said out loud and kept in <see cref="Last"/>.
    /// </summary>
    /// <returns>False when one is already running.</returns>
    public bool Start(MarkCommand mark)
    {
        if (!_one.Wait(0)) return false;
        _ = Task.Run(async () =>
        {
            try
            {
                var outcome = await RunAsync(mark);
                _last = outcome;
                voice?.Say(outcome.Spoken);
            }
            catch (Exception e)
            {
                logger.LogWarning(e, "Marking a location failed.");
                _last = new MarkOutcome(DateTimeOffset.UtcNow, false, "Marking failed: " + e.Message, "Mark failed");
            }
            finally
            {
                _one.Release();
            }
        });
        return true;
    }

    internal async Task<MarkOutcome> RunAsync(MarkCommand mark)
    {
        if (!insight.CanReadClipboard)
            return Failed("This copy of the app cannot read the clipboard - the overlay does that.", "Can't mark here");

        var (count, text) = await insight.ClipboardNowAsync();
        var whyNotTyped = TypeShowLocation();
        if (whyNotTyped is not null)
        {
            logger.LogInformation("Mark: not typed ({Why}); waiting for the pilot to copy a location.", whyNotTyped);
            voice?.Say("Type show location");
        }

        var position = await WaitForCopyAsync(count, text, whyNotTyped is null ? TypedWaitFor : PilotWaitFor);
        if (position is null)
        {
            return whyNotTyped is null
                ? Failed($"{ShowLocation} was typed, but the game copied no location within {TypedWait.TotalSeconds:0} seconds - a menu or the chat may have been in the way.", "No location copied")
                : Failed($"Could not type {ShowLocation} ({whyNotTyped}), and no location was copied within {PilotWait.TotalSeconds:0} seconds.", "No location copied");
        }

        var kept = insight.Keep(position);
        return mark.Measure ? Measure(mark, kept) : Save(mark, kept);
    }

    /// <summary>Opens chat, types the command, sends it. Null when done; else why not.</summary>
    private string? TypeShowLocation()
    {
        if (keyboard is null) return "this copy of the app cannot press keys";
        var plan = ChatPlan?.Invoke() ?? voiceCommands.PlanFor(ChatFocus);
        if (!plan.CanPress) return $"Chat Window Focus has no key to press: {plan.Why}";
        var opened = keyboard.Press(plan);
        if (!opened.Sent) return opened.Why;
        Thread.Sleep(ChatOpensFor);
        var typed = keyboard.Type(ShowLocation);
        if (!typed.Sent) return typed.Why;
        var sent = keyboard.Press(new KeyPlan(["enter"], VoiceBinding.TapSeconds, 1, "Enter", false));
        return sent.Sent ? null : sent.Why;
    }

    /// <summary>
    /// Waits for a copy made after <paramref name="count"/> / <paramref name="text"/>
    /// that reads as a location. By the change count where the platform keeps
    /// one, so marking a spot twice without moving still counts as a copy.
    /// </summary>
    private async Task<ShipPosition?> WaitForCopyAsync(long? count, string? text, TimeSpan within)
    {
        var until = DateTimeOffset.UtcNow + within;
        while (DateTimeOffset.UtcNow < until)
        {
            await Task.Delay(PollEvery);
            var (nowCount, nowText) = await insight.ClipboardNowAsync();
            var changed = count is not null && nowCount is not null ? nowCount != count : nowText != text;
            if (changed && nowText is { Length: > 0 } && ShipPosition.Parse(nowText) is { } position) return position;
        }
        return null;
    }

    private MarkOutcome Save(MarkCommand mark, ClipboardSighting kept)
    {
        // A one-of-a-kind name marked again has moved: the old spot goes, and
        // the note written on it comes along.
        var older = mark.Replace && mark.Label is not null
            ? readings.Pinned().Where(p => string.Equals(p.Label, mark.Label, StringComparison.OrdinalIgnoreCase) && p.SourceAt != kept.At).ToList()
            : [];
        var pin = readings.Pin(kept.At, mark.Label, mark.Category);
        if (pin is null) return Failed("The location was copied but could not be kept.", "Mark failed");
        if (older.Select(p => p.Note).FirstOrDefault(n => !string.IsNullOrWhiteSpace(n)) is { } note)
            pin = readings.UpdatePin(pin.SourceAt, null, null, note) ?? pin;
        foreach (var old in older)
        {
            // Remembered as removed, as the page's own delete does, so a restore
            // from an older backup asks before bringing the old spot back.
            if (readings.Unpin(old.SourceAt)) deleted.Record(TombstoneStore.Kinds.Pins, old.StampId);
        }

        var where = pin.System is { Length: > 0 } system ? $" in {system}" : " - no system known yet, set it on the card";
        var moved = older.Count > 0 ? " (moved from where it was)" : "";
        return new MarkOutcome(DateTimeOffset.UtcNow, true, $"Marked {pin.Label}{where}{moved}.", mark.Command.Reply, pin);
    }

    private MarkOutcome Measure(MarkCommand mark, ClipboardSighting here)
    {
        var target = readings.Pinned().FirstOrDefault(p => p.SourceAt != here.At
            && (mark.Label is null || string.Equals(p.Label, mark.Label, StringComparison.OrdinalIgnoreCase)));
        var name = mark.Label ?? target?.Label ?? "Last mark";
        if (target is null)
        {
            return mark.Label is null
                ? Failed("No point is marked yet.", "Nothing marked yet")
                : Failed($"No point is called {mark.Label} yet - mark it there first.", $"No {mark.Label.ToLowerInvariant()} marked");
        }

        // Coordinates are relative to the system: across two known systems a
        // distance is arithmetic on unrelated frames, and is not said.
        if (target.System is { Length: > 0 } theirs && here.System is { Length: > 0 } ours
            && !PointDistances.SameSystem(theirs, ours))
        {
            return new MarkOutcome(DateTimeOffset.UtcNow, true, $"{name} is in {theirs}, and you are in {ours}.",
                $"{name} is in {theirs}", target, null, SameSystem: false);
        }

        var metres = PointDistances.Between(here.X, here.Y, here.Z, target);
        var same = PointDistances.SameSystem(here.System, target.System);
        var unsure = same ? "" : " (if you are in the same system - the logs have not said)";
        return new MarkOutcome(DateTimeOffset.UtcNow, true, $"{name}: {Written(metres)}{unsure}.",
            $"{name}, {SpokenDistance(metres)}", target, metres, same);
    }

    private static MarkOutcome Failed(string message, string spoken) => new(DateTimeOffset.UtcNow, false, message, spoken);

    /// <summary>A distance as the copilot says it: metres up close, kilometres in flight, gigametres across a system.</summary>
    public static string SpokenDistance(double metres)
    {
        var c = CultureInfo.InvariantCulture;
        if (metres < 1_000) return $"{Math.Round(metres).ToString("0", c)} metres";
        if (metres < 100_000) return $"{(metres / 1_000).ToString("0.#", c)} kilometres";
        if (metres < 1_000_000_000) return $"{Math.Round(metres / 1_000).ToString("#,0", c)} kilometres";
        return $"{(metres / 1e9).ToString("0.##", c)} gigametres";
    }

    /// <summary>The same for the page, with the short units it uses elsewhere.</summary>
    public static string Written(double metres)
    {
        var c = CultureInfo.InvariantCulture;
        if (metres < 1_000) return $"{Math.Round(metres).ToString("0", c)} m";
        if (metres < 100_000) return $"{(metres / 1_000).ToString("0.#", c)} km";
        if (metres < 1_000_000_000) return $"{Math.Round(metres / 1_000).ToString("#,0", c)} km";
        return $"{(metres / 1e9).ToString("0.##", c)} Gm";
    }
}
