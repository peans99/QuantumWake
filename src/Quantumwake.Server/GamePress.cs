using Quantumwake.Core.Controls;
using Quantumwake.Core.Logging;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>What came of one press.</summary>
public enum PressEnd
{
    /// <summary>The game ran it through its own action call.</summary>
    Ran,

    /// <summary>The game said no, for a reason its key would not get round.</summary>
    Refused,

    /// <summary>The game is already as asked: nothing was pressed.</summary>
    Already,

    /// <summary>Its key was pressed, or is down now under a finger.</summary>
    Pressed,

    /// <summary>The game did not run it, and there is no key the app can press.</summary>
    NoKey,

    /// <summary>The game did not run it, and this copy of the app has no keyboard: the bare server.</summary>
    NoKeyboard,

    /// <summary>There is a key, and it was not pressed: mostly, Star Citizen was not in front.</summary>
    NotSent,

    /// <summary>The game did not run it, and an older Stream Deck plugin presses the key itself.</summary>
    LeftToPlugin,
}

/// <param name="Command">The command as pressed: the pilot's situation may have changed its action map.</param>
/// <param name="Why">The reason in a sentence's words, without the full stop; null when it needs none.</param>
/// <param name="Word">The same in a word or two, for the band a press leaves on a deck key or an MFD button.</param>
/// <param name="GameWhy">Why the game did not run it, when the key came next.</param>
/// <param name="Via">Said after "Pressed ..." when a toggle stood in for the command's own action.</param>
public sealed record PressResult(PressEnd End, VoiceCommand Command, KeyPlan? Plan = null, string? Why = null,
    string? Word = null, string? GameWhy = null, string Via = "")
{
    /// <summary>The game answered: it ran it, or it said no.</summary>
    public bool ByGame => End is PressEnd.Ran or PressEnd.Refused;
    public bool Sent => End is PressEnd.Ran or PressEnd.Pressed;
}

/// <summary>What one surface asks of the pipeline beyond the press itself.</summary>
/// <remarks>
/// Only voice looks before it presses. A phrase names a result - "gear down" -
/// so pressing with the gear down already would be wrong; a button names a
/// switch, and a pilot who presses a switch twice means it twice.
/// </remarks>
public sealed record PressAs
{
    /// <summary>An MFD soft key or a button on the Actions page: the action named, the key pressed for as long as it asks.</summary>
    public static readonly PressAs Button = new();

    /// <summary>A spoken command.</summary>
    public static readonly PressAs Voice = new() { FollowsSituation = true, ChecksState = true };

    /// <summary>
    /// The on-foot or driving map's action where the pilot is (1.4.61): the
    /// game's route is asked by map, and the seat's mobiGlas is not one it runs
    /// for a pilot standing in a hangar.
    /// </summary>
    public bool FollowsSituation { get; init; }

    /// <summary>
    /// A command whose result telemetry reports checks it first (1.2.72):
    /// already there presses nothing, and the other way may use the toggle when
    /// its own action has no key.
    /// </summary>
    public bool ChecksState { get; init; }

    /// <summary>
    /// The hold to ask the game for, given the one the action needs, or null to
    /// go straight to the key. A deck key has its own (<see cref="StreamDeckProfiles.DeckHold"/>).
    /// </summary>
    public Func<double, double?> GameHold { get; init; } = needed => needed;

    /// <summary>A notch of the mouse wheel counts as this action's key: a deck key only (<see cref="VoiceBinding.Plan"/>).</summary>
    public bool Wheel { get; init; }

    /// <summary>The key when it is not the one <see cref="GamePress.PlanFor"/> finds; null for that one.</summary>
    public Func<KeyPlan, KeyPlan>? Key { get; init; }

    /// <summary>How the key goes down, when not pressed and let go in one: a deck key under a finger.</summary>
    public Func<KeyPlan, KeyPress>? Send { get; init; }

    /// <summary>False for a Stream Deck plugin before 1.2.13.0, which presses the key itself.</summary>
    public bool AppPressesKey { get; init; } = true;
}

/// <summary>
/// The one way a press reaches Star Citizen: voice, the MFD, the Actions page
/// and the Stream Deck all come through here. In order: where the pilot is,
/// what the game says it is already doing, the game's own action call, and
/// then the pilot's key.
/// </summary>
/// <remarks>
/// Before 1.4.79 the last two steps were written out once per surface, and the
/// deck's a second time in its plugin, with a key resolved when the profile was
/// built: rebind the action and the MFD pressed the new key while the deck
/// pressed the old one.
/// </remarks>
public sealed class GamePress(
    LogLibrary library,
    GameInstall? install = null,
    IGameKeyboard? keyboard = null,
    TelemetryService? telemetry = null,
    GameRoute? route = null)
{
    // The same three things said the same way everywhere: a sentence for the
    // pages, and a word or two for a key.
    public const string NoKeyboardWhy = "this copy of the app cannot press keys";
    public const string NoKeyWord = "no key", NoKeyboardWord = "app can't press", NotInFrontWord = "game not in front";

    private readonly Lock _gate = new();
    private (DateTime Written, ControlProfile? Profile)? _profile;

    /// <summary>Whether this copy can press a key at all; only the desktop app brings a keyboard.</summary>
    public bool HasKeyboard => keyboard is not null;

    private ControlCatalogue Catalogue => library.GameCommodities.Controls.Catalogue;

    /// <summary>The plan for a command against the profile as it is on disk now.</summary>
    public KeyPlan PlanFor(VoiceCommand command) => PlanFor(command, false);

    private KeyPlan PlanFor(VoiceCommand command, bool wheel) =>
        VoiceBinding.Plan(command, Catalogue, Profile(), wheel) with { Action = $"{command.ActionMap}/{command.Action}" };

    /// <summary>The live keybinding profile, read again only when the game has rewritten it.</summary>
    public ControlProfile? Profile()
    {
        if (install is null) return null;
        var path = ControlsWatchService.ProfilePath(install);
        try
        {
            var info = new FileInfo(path);
            if (!info.Exists) return null;
            lock (_gate)
            {
                if (_profile is { } kept && kept.Written == info.LastWriteTimeUtc) return kept.Profile;
            }
            var profile = ControlProfile.Parse(File.ReadAllBytes(path));
            lock (_gate) _profile = (info.LastWriteTimeUtc, profile);
            return profile;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Xml.XmlException)
        {
            // Mid-write, or unreadable: the last one read is a better guess than
            // the game's defaults, which may be on something else by now.
            lock (_gate) return _profile?.Profile;
        }
    }

    /// <summary>
    /// Runs one press to its end. Returns once the key is up again, or, where
    /// the surface sends its own way, once it is down.
    /// </summary>
    /// <param name="cancel">
    /// The press is no longer wanted. Checked between the game and the key, so
    /// a plugin that gave up waiting does not get its key pressed late.
    /// </param>
    public async Task<PressResult> RunAsync(VoiceCommand command, PressAs how, CancellationToken cancel = default)
    {
        var frame = telemetry?.Fresh();
        if (how.FollowsSituation) command = command.In(StreamDeckSituation.Of(frame));

        var chosen = how.ChecksState
            ? VoiceStateGuards.Choose(command, frame, PlanFor)
            : new GuardedPlan(new GuardCheck(GuardState.Unknown, null, null), PlanFor(command, how.Wheel), "");
        if (chosen.Plan is not { } plan)
            return new PressResult(PressEnd.Already, command, Why: chosen.Check.Guard!.AlreadyLine);

        // Through the game first (1.3.54): it needs no key and no focus. The
        // action is the plan's, since a guard may have put the toggle in.
        string? gameWhy = null;
        if (route is not null && Split(plan.Action) is { } action)
        {
            var needed = VoiceBinding.HoldNeeded(Catalogue, Profile(), action.Map, action.Name, command.HoldSeconds);
            if (how.GameHold(needed) is { } hold)
            {
                var game = await route.RunAsync(action.Map, action.Name, hold, cancel);
                if (!game.UseKey)
                    return new PressResult(game.Ran ? PressEnd.Ran : PressEnd.Refused, command, plan, game.Message, game.Word, Via: chosen.Via);
                gameWhy = game.Message;
            }
            else gameWhy = "the game's route cannot press it the way this key does";
        }

        if (!how.AppPressesKey) return new PressResult(PressEnd.LeftToPlugin, command, plan, gameWhy, GameWhy: gameWhy);
        if (how.Key is { } key) plan = key(plan);
        return await KeyAsync(command, plan, how.Send, gameWhy, chosen.Via, cancel);
    }

    /// <summary>A press with no game action behind it: a deck key that carries only a key.</summary>
    public Task<PressResult> RunKeyAsync(string label, KeyPlan plan, Func<KeyPlan, KeyPress> send, CancellationToken cancel = default) =>
        KeyAsync(new VoiceCommand("key:" + label, label, [], "", "", label), plan, send, null, "", cancel);

    private async Task<PressResult> KeyAsync(VoiceCommand command, KeyPlan plan, Func<KeyPlan, KeyPress>? send, string? gameWhy, string via, CancellationToken cancel)
    {
        if (!plan.CanPress) return new PressResult(PressEnd.NoKey, command, plan, plan.Why, NoKeyWord, gameWhy);
        if (keyboard is null) return new PressResult(PressEnd.NoKeyboard, command, plan, NoKeyboardWhy, NoKeyboardWord, gameWhy);
        if (cancel.IsCancellationRequested) return new PressResult(PressEnd.NotSent, command, plan, "the press was given up on", "too late", gameWhy);
        // Off the caller's thread: a scan holds its key for seconds.
        var pressed = await Task.Run(() => (send ?? keyboard.Press)(plan), CancellationToken.None);
        return pressed.Sent
            ? new PressResult(PressEnd.Pressed, command, plan, GameWhy: gameWhy, Via: via)
            : new PressResult(PressEnd.NotSent, command, plan, pressed.Why, NotInFrontWord, gameWhy);
    }

    /// <summary><c>actionmap/action</c> in its two parts, or null when it is not one.</summary>
    public static (string Map, string Name)? Split(string? id)
    {
        var slash = id?.IndexOf('/') ?? -1;
        return slash > 0 && slash < id!.Length - 1 ? (id[..slash], id[(slash + 1)..]) : null;
    }
}
