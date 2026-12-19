using Quantumwake.Core.Controls;
using Quantumwake.Core.Logging;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>One key the app gave that the game now runs without (1.4.3).</summary>
public sealed record SpareKeyHeld(string ActionMap, string Action, string Input, string? ActivationMode);

/// <summary>
/// Keys the game no longer needs (1.4.3). Until 5.0 every deck button,
/// spoken command and MFD button pressed a key, so the app handed out free
/// chords - 44 of them on one install - for commands that had none. Since
/// 1.3.54 every press asks the game first (<see cref="GameRoute"/>) and the
/// key is only the fallback, so a chord the app gave an action the game runs
/// is a second way of doing one thing, and a chord the pool no longer has for
/// the commands the game cannot run. This finds them and takes them off on the
/// pilot's word, keeping each so it can be put back.
/// </summary>
/// <remarks>
/// <para>
/// Only chords from the app's own pool (<see cref="VoiceBinding.OnSpareChord"/>):
/// a key the pilot chose, or the game's default, is theirs whatever runs it.
/// Only actions pressed with a tap: one that waits for a held key keeps it,
/// because a deck key with no fixed hold mirrors the finger on the keyboard
/// (docs/stream-deck.md) - for self destruct that is the safety catch.
/// </para>
/// <para>
/// Nothing is offered until the game has run an action for the app on the
/// installed build (<see cref="TelemetryActionService.Proof"/>). The list
/// alone does not show Game Telemetry Actions is on, and a key taken off on
/// the strength of the list would leave a button with nothing to press.
/// </para>
/// </remarks>
public static class GameRunsKeys
{
    public const string ImportName = "quantumwake-game-runs";
    public const string BackName = "quantumwake-game-runs-back";

    /// <summary>The app's chords on actions the game's list runs with a tap.</summary>
    public static IReadOnlyList<SpareKeyHeld> Find(ControlProfile? profile, ControlCatalogue catalogue, TriggerableList known) =>
        (profile?.Bindings ?? [])
            .Where(VoiceBinding.OnSpareChord)
            .Where(b => catalogue.Find(b.ActionMap, b.Action) is { } info && !SameChord(info.Keyboard, b.Input))
            .Where(b => VoiceBinding.HoldNeeded(catalogue, profile, b.ActionMap, b.Action) <= 0)
            .Where(b => GameRoute.Choose(true, known, b.ActionMap, b.Action, 0).Game)
            .Select(b => new SpareKeyHeld(b.ActionMap, b.Action, b.Input.Raw, b.ActivationMode))
            .DistinctBy(k => (k.ActionMap, k.Action, k.Input.ToLowerInvariant()))
            .ToList();

    /// <summary>
    /// Why keys cannot be handed to the game yet, in the order a pilot fixes
    /// them, or null when they can.
    /// </summary>
    public static string? NotYet(bool enabled, TriggerableList known, GameProof? proof, bool? actionsLine)
    {
        if (!enabled)
            return "Game telemetry is off in Settings, so every button presses its key.";
        if (known.Actions.Count == 0)
            return actionsLine == false
                ? "Star Citizen has not been asked which actions it runs, and its user.cfg does not let it run any. Add the actions line, then start the game: the app asks as soon as telemetry arrives."
                : "Star Citizen has not said which actions it runs yet. Start the game with telemetry on: the app asks as soon as the stream arrives.";
        if (!known.Current)
            return $"The game's list is from build {known.Build ?? "unknown"}, not the one installed. It is read again once the patched game streams.";
        if (proof is null)
            return actionsLine == false
                ? "The game has not run a press for the app on this build, and its user.cfg does not let it. Add the actions line (or turn on Game Telemetry Actions in the game's Comms options), then press any deck key once in game."
                : "The game has not run a press for the app on this build yet. Press any deck key or button once in game: the first one the game runs shows Game Telemetry Actions is on.";
        return null;
    }

    private static bool SameChord(string keyboardDefault, ControlInput bound)
    {
        if (string.IsNullOrWhiteSpace(keyboardDefault)) return false;
        var given = ControlInput.Parse(keyboardDefault.StartsWith("kb", StringComparison.OrdinalIgnoreCase) ? keyboardDefault : "kb1_" + keyboardDefault);
        return string.Equals(given.Raw, bound.Raw, StringComparison.OrdinalIgnoreCase);
    }

    private static bool Holds(ControlProfile? profile, string actionMap, string action, string input) =>
        (profile?.Bindings ?? []).Any(b => b.ActionMap == actionMap && b.Action == action && string.Equals(b.Input.Raw, input, StringComparison.OrdinalIgnoreCase));

    public sealed record Body(string? To, string[]? Ids);

    public static void Map(WebApplication app, GameInstall? install)
    {
        string Label(LogLibrary lib, string map, string action) =>
            lib.GameCommodities.Controls.Catalogue.Find(map, action)?.Label ?? action;
        string Shown(string input)
        {
            var i = ControlInput.Parse(input);
            return string.Join(" + ", i.Modifiers.Select(m => m.Name).Append(i.Name).Where(k => k.Length > 0)
                .OrderBy(k => GameKeys.IsModifier(k) ? 0 : 1).Select(GameKeys.Label));
        }
        bool? ActionsLine()
        {
            if (install is null) return null;
            try
            {
                var path = TelemetryUserCfg.PathIn(install.RootPath);
                return File.Exists(path) ? TelemetryUserCfg.ActionsOn(File.ReadAllText(path)) : false;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }
        }
        // The newest of the two import files when the game has not loaded it
        // yet: the profile changes only once it does, and until then the page
        // shows the console command instead of offering the same change again.
        object? Pending()
        {
            if (install is null) return null;
            var profile = ControlsWatchService.ProfilePath(install);
            var since = File.Exists(profile) ? File.GetLastWriteTimeUtc(profile) : DateTime.MinValue;
            var newest = new[] { ("game", ImportName), ("keys", BackName) }
                .Select(x => (To: x.Item1, File: ControlsExport.MappingFileName(x.Item2)))
                .Select(x => (x.To, x.File, At: File.Exists(Path.Combine(ControlsWatchService.MappingsFolder(install), x.File))
                    ? File.GetLastWriteTimeUtc(Path.Combine(ControlsWatchService.MappingsFolder(install), x.File)) : DateTime.MinValue))
                .MaxBy(x => x.At);
            return newest.At > since ? new { to = newest.To, command = $"pp_rebindkeys {newest.File}" } : null;
        }

        app.MapGet("/api/controls/game-runs", (LogLibrary lib, VoiceCommandService voice, TelemetryActionService actions, GameRunsKeysStore store) =>
        {
            var catalogue = lib.GameCommodities.Controls.Catalogue;
            var profile = voice.CurrentProfile();
            var known = actions.Known();
            var proof = actions.Proof();
            var line = ActionsLine();
            var pending = Pending();
            var taken = store.Load();
            // Back in the profile with nothing waiting: given back, or loaded
            // from the file that gave them back.
            if (pending is null && taken.Where(k => Holds(profile, k.ActionMap, k.Action, k.Input)).ToList() is { Count: > 0 } returned)
            {
                store.Forget(returned);
                taken = store.Load();
            }
            var why = NotYet(actions.Enabled, known, proof, line);
            var keys = why is null ? Find(profile, catalogue, known) : [];
            return Results.Ok(new
            {
                ready = why is null,
                why,
                actionsLine = line,
                line = TelemetryUserCfg.ActionsLine,
                list = new { count = known.Actions.Count, build = known.Build, current = known.Current, readAt = known.ReadAt },
                proof = proof is null ? null : new { at = proof.At, count = proof.Count },
                keys = keys.Select(k => new { id = $"{k.ActionMap}/{k.Action}", label = Label(lib, k.ActionMap, k.Action), key = Shown(k.Input) }),
                back = taken.Where(k => !Holds(profile, k.ActionMap, k.Action, k.Input))
                    .Select(k => new { id = $"{k.ActionMap}/{k.Action}", label = Label(lib, k.ActionMap, k.Action), key = Shown(k.Input) }),
                pending,
                gameRunning = GameProcess.IsRunning(),
            });
        });

        // The pilot's yes, either way: "game" takes the keys off, "keys" puts
        // back what was taken. Written as every binding change is, into the
        // profile with a backup while the game is closed and as an import file
        // while it runs.
        app.MapPost("/api/controls/game-runs", (Body body, LogLibrary lib, VoiceCommandService voice, TelemetryActionService actions,
            GameRunsKeysStore store, ControlsStore controls) =>
        {
            var catalogue = lib.GameCommodities.Controls.Catalogue;
            var profile = voice.CurrentProfile();
            var only = body.Ids is { Length: > 0 } ids ? ids.ToHashSet(StringComparer.OrdinalIgnoreCase) : null;
            bool Picked(string map, string action) => only is null || only.Contains($"{map}/{action}");
            if (body.To == "game")
            {
                var known = actions.Known();
                if (NotYet(actions.Enabled, known, actions.Proof(), ActionsLine()) is { } why)
                    return Results.Conflict(new { message = why });
                var off = Find(profile, catalogue, known).Where(k => Picked(k.ActionMap, k.Action)).ToList();
                if (off.Count == 0) return Results.Ok(new { changed = 0 });
                var (result, written, _) = ControlsEndpoints.WriteBindings(install, controls,
                    off.Select(k => new BindingChange(k.ActionMap, k.Action, k.Input, Remove: true)).ToList(), null, ImportName);
                // Kept even while the import waits: the list is what can be
                // put back, and putting back skips a key the profile still has.
                if (written) store.Add(off.Select(k => new KeyTakenOff(k.ActionMap, k.Action, k.Input, k.ActivationMode, DateTimeOffset.UtcNow)));
                return result;
            }
            if (body.To == "keys")
            {
                var back = store.Load().Where(k => Picked(k.ActionMap, k.Action) && !Holds(profile, k.ActionMap, k.Action, k.Input)).ToList();
                if (back.Count == 0) return Results.Ok(new { changed = 0 });
                // Alongside: a key the pilot gave the action since stays too.
                var (result, written, how) = ControlsEndpoints.WriteBindings(install, controls,
                    back.Select(k => new BindingChange(k.ActionMap, k.Action, k.Input, ActivationMode: k.ActivationMode, Alongside: true)).ToList(), null, BackName);
                if (written && how == "live") store.Forget(back);
                return result;
            }
            return Results.BadRequest(new { message = "Say which way: game or keys." });
        });
    }
}
