using Quantumwake.Core.Controls;
using Quantumwake.Core.GameData;
using Quantumwake.Core.Logging;
using Quantumwake.Data;

namespace Quantumwake.Server;

public sealed record GamePressBody(string? Id);

/// <summary>Who the Cougar buttons go to: <c>app</c> or <c>game</c>.</summary>
public sealed record CougarsBody(string? To);

/// <summary>
/// Game actions pressed from the MFD and anything else that is not voice
/// (1.2.80): the key each would press, a free key for one that has none, and
/// the press itself.
/// </summary>
/// <remarks>
/// <para>
/// An action id is <c>actionmap/action</c>, the same id the Controls page and
/// the Stream Deck use. The key is resolved exactly as for voice - the pilot's
/// own binding, else the game's default unless it was cleared - by the voice
/// service, which stays the one part of the app that presses keys in the game,
/// and only while Star Citizen is the window in front.
/// </para>
/// <para>
/// An action with no keyboard key comes back with a free chord to offer, found
/// the way voice finds its spare keys. Nothing is bound until the pilot
/// accepts, and accepting goes through <c>/api/controls/bindings</c>, which
/// writes the profile with a backup when the game is closed and an import file
/// when it is running.
/// </para>
/// </remarks>
public static class GameActions
{
    /// <summary>
    /// The item behind a gun's name in the telemetry: the class as it is, else
    /// with a long instance number taken off the end. Six digits at least, so a
    /// class that itself ends in a short number (<c>_01</c>) is left alone.
    /// </summary>
    internal static GameItem? WeaponFact(IReadOnlyDictionary<string, GameItem> facts, string name)
    {
        if (Find(name) is { } exact) return exact;
        var cut = System.Text.RegularExpressions.Regex.Replace(name, @"_\d{6,}$", "");
        return cut != name ? Find(cut) : null;

        GameItem? Find(string key) =>
            facts.TryGetValue(key, out var item) ? item
            : facts.FirstOrDefault(f => string.Equals(f.Key, key, StringComparison.OrdinalIgnoreCase)).Value;
    }

    private static VoiceCommand? Command(string? id, LogLibrary lib)
    {
        if (string.IsNullOrWhiteSpace(id)) return null;
        var slash = id.IndexOf('/');
        if (slash <= 0 || slash == id.Length - 1) return null;
        var (map, name) = (id[..slash], id[(slash + 1)..]);
        var action = lib.GameCommodities.Controls.Catalogue.Find(map, name);
        if (action is null) return null;
        return new VoiceCommand("game:" + id, action.Label, [], action.ActionMap, action.Name, action.Label);
    }

    private static object Describe(string id, VoiceCommand command, VoiceCommandService voice, LogLibrary lib, GameRoute? route)
    {
        var plan = voice.PlanFor(command);
        var game = Offered(command, voice, lib, route);
        var onceOn = !game && OnceSwitchedOn(command, voice, lib, route);
        var spare = plan.CanPress || game ? null : voice.SpareKeysFor([command]).FirstOrDefault();
        return new
        {
            id,
            label = command.Phrase,
            key = plan.Shown,
            canPress = plan.CanPress,
            // Runs through the game's own action call (1.3.54), key or not -
            // proven on this build (1.4.21), not merely on its list.
            game,
            // On the list, not proven: the game can run it once Game
            // Telemetry Actions is on, and until then it needs a key.
            gameOnceOn = onceOn,
            why = onceOn && !plan.CanPress ? $"No key, and Star Citizen has not run a press for the app yet. Give it a key, or {GameRoute.SwitchHelp}." : plan.Why,
            fromProfile = plan.FromProfile,
            spare = spare is null ? null : new { actionMap = command.ActionMap, action = command.Action, input = spare.Input, shown = spare.Shown },
        };
    }

    /// <summary>
    /// Whether the game runs this command as it is pressed (1.3.54), so it
    /// needs no key: on the list as kept, and proven on this build (1.4.21,
    /// <see cref="GameRoute.Runs"/>).
    /// </summary>
    private static bool Offered(VoiceCommand command, VoiceCommandService voice, LogLibrary lib, GameRoute? route) =>
        route is not null && route.Runs(command.ActionMap, command.Action,
            VoiceBinding.HoldNeeded(lib.GameCommodities.Controls.Catalogue, voice.CurrentProfile(), command.ActionMap, command.Action));

    /// <summary>On the game's list but not yet proven to run (1.4.21): a key until Game Telemetry Actions shows it is on.</summary>
    private static bool OnceSwitchedOn(VoiceCommand command, VoiceCommandService voice, LogLibrary lib, GameRoute? route) =>
        route is not null && route.OnceSwitchedOn(command.ActionMap, command.Action,
            VoiceBinding.HoldNeeded(lib.GameCommodities.Controls.Catalogue, voice.CurrentProfile(), command.ActionMap, command.Action));

    /// <summary>The game actions bound to either Cougar, once each.</summary>
    private static List<VoiceCommand> CougarCommands(LogLibrary lib, ControlProfile? profile) =>
        new[] { 1, 2 }.SelectMany(c => CougarBindings.On(profile, c))
            .Select(b => Command($"{b.ActionMap}/{b.Action}", lib))
            .OfType<VoiceCommand>()
            .DistinctBy(c => c.Id)
            .ToList();

    public static void Map(WebApplication app, GameInstall? install)
    {
        app.MapGet("/api/game/actions", (string? ids, LogLibrary lib, VoiceCommandService voice, GameRoute route) =>
        {
            var list = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(64);
            return Results.Ok(list.Select(id => Command(id, lib) is { } c ? Describe(id, c, voice, lib, route) : new { id, missing = true }).ToArray());
        });

        app.MapPost("/api/game/press", async (GamePressBody body, LogLibrary lib, VoiceCommandService voice, GameRoute route) =>
        {
            if (Command(body.Id, lib) is not { } command)
                return Results.NotFound(new { message = $"This version of the game has no {body.Id} action." });
            // Through the game first (1.3.54); the key only when it cannot.
            var hold = VoiceBinding.HoldNeeded(lib.GameCommodities.Controls.Catalogue, voice.CurrentProfile(), command.ActionMap, command.Action);
            var game = await route.RunAsync(command.ActionMap, command.Action, hold);
            if (!game.UseKey)
                return Results.Ok(new { sent = game.Ran, route = "game", key = "the game", why = game.Ran ? null : game.Message, word = game.Word });
            var plan = voice.PlanFor(command);
            // No key, and the game did not run it: its own reason first, which
            // before any proof says Game Telemetry Actions is probably off
            // (1.4.21), then what would make the press work.
            if (!plan.CanPress)
                return Results.Ok(new { sent = false, needsKey = true,
                    why = OnceSwitchedOn(command, voice, lib, route) ? $"{game.Message}; it has no key either" : plan.Why,
                    actionsOff = OnceSwitchedOn(command, voice, lib, route),
                    action = Describe(body.Id!, command, voice, lib, route) });
            // Off the request thread's clock but awaited: a hold-to-fire action
            // keeps its key down for its threshold, and the page waits to say so.
            var pressed = await Task.Run(() => voice.PressPlan(plan));
            return Results.Ok(new { sent = pressed.Sent, key = plan.Shown, why = pressed.Why });
        });

        // Free keys for page actions that have none (1.2.83), found together
        // so no two are offered the same chord. Only a preview, as for the
        // Cougars: setup shows it, and the pilot's yes posts the changes to
        // /api/controls/bindings.
        // The Stream Deck page asks the same question for its unbound keys
        // (1.2.117), with source=deck so the import file and backup say so.
        app.MapGet("/api/mfd/free-keys", (string? ids, string? source, string? keep, LogLibrary lib, VoiceCommandService voice, GameRoute route) =>
        {
            var profile = voice.CurrentProfile();
            var pending = PendingImports.For(install);
            var asked = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Take(64)
                .Select(id => Command(id, lib))
                .OfType<VoiceCommand>()
                .DistinctBy(c => c.Id)
                .Where(c => !HasOwnKey(voice.PlanFor(c)))
                // One the game runs for itself needs no key (1.3.54): with the
                // game closed it is not pressed either way. Runs, not merely
                // listed (1.4.21): the list came whole with the game's actions
                // switched off, and the doors were left with neither.
                .Where(c => !Offered(c, voice, lib, route))
                .ToList();
            // A key given already, in an import file the game has not loaded,
            // is said to be waiting rather than offered again (1.2.143): the
            // deck page asked for Mining Operator Mode's key on every visit
            // while the game ran, and each yes wrote the same file again.
            var waiting = asked
                .Select(c => (Command: c, Found: PendingImports.Waiting(pending, profile, c.ActionMap, c.Action)))
                .Where(x => x.Found is not null)
                .Select(x => new { id = x.Command.Id["game:".Length..], label = x.Command.Phrase, key = KeyWords(x.Found!.Value.Input), command = x.Found!.Value.File.Command })
                .ToArray();
            var commands = asked.Where(c => !waiting.Any(w => "game:" + w.id == c.Id)).ToList();
            // Found after the Cougars' own, in one pass: the two previews hand
            // out chords from the same free list, and while the game runs
            // neither is written to the profile, so found apart they would
            // both offer RCtrl + Numpad 1.
            var cougars = CougarCommands(lib, profile).Where(c => !HasOwnKey(voice.PlanFor(c)));
            var spares = voice.SpareKeysFor(cougars.Concat(commands).DistinctBy(c => c.Id)).ToDictionary(k => k.Command.Id, k => k);
            var moves = commands.Select(c => new
            {
                id = c.Id["game:".Length..],
                label = c.Phrase,
                key = spares.TryGetValue(c.Id, out var k) ? k.Shown : null,
                also = (string?)null,
            }).ToList();
            var changes = commands.Where(c => spares.ContainsKey(c.Id))
                .Select(c => new BindingChange(c.ActionMap, c.Action, spares[c.Id].Input))
                .ToList();

            // Keys the app gave out twice (1.2.143). Of each pair, the action
            // the page holds on to keeps the key - one already printed on a
            // deck key - and the other moves to a chord of its own. Nothing is
            // offered for one whose move is already waiting in an import file.
            var kept = (keep ?? ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var taken = spares.Values.Select(s => s.Input).ToHashSet(StringComparer.OrdinalIgnoreCase);
            using var free = voice.FreeChords().Where(c => !taken.Contains($"kb1_{string.Join('+', c)}")).GetEnumerator();
            var clashes = new List<object>();
            foreach (var (_, bindings) in VoiceBinding.Clashes(profile))
            {
                var stays = bindings.FirstOrDefault(b => kept.Contains($"{b.ActionMap}/{b.Action}")) ?? bindings[0];
                var shown = KeyWords(stays.Input);
                var label = Label(lib, stays.ActionMap, stays.Action);
                foreach (var b in bindings.Where(b => b != stays))
                {
                    if (PendingImports.Waiting(pending, profile, b.ActionMap, b.Action) is not null) continue;
                    if (Command($"{b.ActionMap}/{b.Action}", lib) is not { } other) continue;
                    var spare = free.MoveNext() ? VoiceBinding.Spare(other, free.Current) : null;
                    moves.Add(new { id = $"{b.ActionMap}/{b.Action}", label = other.Phrase, key = spare?.Shown, also = (string?)$"{label}, {shown}" });
                    if (spare is not null) changes.Add(new BindingChange(b.ActionMap, b.Action, spare.Input));
                    clashes.Add(new { key = shown, keeps = label, moves = other.Phrase, to = spare?.Shown });
                }
            }
            return Results.Ok(new
            {
                moves,
                changes = changes.Select(c => new { actionMap = c.ActionMap, action = c.Action, input = c.Input }).ToArray(),
                waiting,
                clashes,
                // The game may run some of these itself once it has said
                // which (1.4.3): the page asks the pilot to start it first.
                askGameFirst = route.ListUnknown,
                name = source == "deck" ? "quantumwake-deck" : "quantumwake-mfd",
            });
        });

        // The guns the telemetry lists, by the name the game gives them
        // (1.3.14). The stream sends each gun's entity name -
        // GATS_BallisticGatling_S3_967422019700 - which is its class with the
        // ship's instance number on the end; the WEAPONS page asks once per
        // loadout rather than every frame.
        app.MapGet("/api/mfd/weapons", (string? cls, LogLibrary lib) =>
        {
            var facts = lib.GameCommodities.ItemFacts;
            var found = new Dictionary<string, object>(StringComparer.Ordinal);
            foreach (var asked in (cls ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Distinct().Take(32))
                if (WeaponFact(facts, asked) is { } item)
                    found[asked] = new { name = item.Name, size = item.Size, type = item.Type };
            return Results.Ok(found);
        });

        // Which Cougar buttons the game reads for itself, so a page action is
        // never put on one: a press there would do two things.
        app.MapGet("/api/mfd/game-buttons", (LogLibrary lib, VoiceCommandService voice) =>
        {
            var profile = voice.CurrentProfile();
            var catalogue = lib.GameCommodities.Controls.Catalogue;
            object Of(int cougar) => CougarBindings.On(profile, cougar)
                .Select(b => new { b.Button, id = $"{b.ActionMap}/{b.Action}", label = catalogue.Find(b.ActionMap, b.Action)?.Label ?? b.Action })
                .ToArray();
            return Results.Ok(new Dictionary<string, object> { ["1"] = Of(1), ["2"] = Of(2) });
        });

        // Who runs the Cougar buttons (1.2.81, a switch since 1.2.104). Star
        // Citizen runs any button it has a binding on; handing them to Quantum
        // Wake moves each of those actions to a keyboard key - the one it
        // already has, or a free chord - and keeps what was taken, so the
        // pilot can give them back. Read from the live profile, which is what
        // the game acts on: GET is only a preview, and a hand-over is a POST
        // to /api/mfd/cougars with the pilot's confirmed yes.
        app.MapGet("/api/mfd/free-cougars", (LogLibrary lib, VoiceCommandService voice, CougarHandoverStore handover) =>
        {
            var plan = CougarPlan(lib, voice);
            var profile = voice.CurrentProfile();
            var (back, unplugged) = CougarBindings.GiveBack(profile, handover.Load());
            var runs = plan.Taken.Count > 0 ? "game" : "app";
            return Results.Ok(new
            {
                // "game" while Star Citizen has a binding on either Cougar.
                runs,
                // A Confirm with the game open saves an import file, and the
                // profile - which this switch is read from - does not change
                // until the game loads it. Without saying so the switch went
                // straight back to where it was, and the click looked lost
                // (2026-12-03, with the game running).
                gameRunning = GameProcess.IsRunning(),
                pending = PendingImport(install, runs),
                plan.Moves,
                plan.Changes,
                name = "quantumwake-cougars",
                giveBack = back.Select(c => GivenBack(c, lib, profile)).ToArray(),
                unplugged = unplugged.Select(b => new { b.Cougar, b.Button, label = Label(lib, b.ActionMap, b.Action) }).ToArray(),
            });
        });

        app.MapPost("/api/mfd/cougars", (CougarsBody body, LogLibrary lib, VoiceCommandService voice, CougarHandoverStore handover, ControlsStore store) =>
        {
            if (body.To == "app")
            {
                var plan = CougarPlan(lib, voice);
                if (plan.Changes.Count == 0) return Results.Ok(new { runs = "app", changed = 0 });
                var (result, written, _) = ControlsEndpoints.WriteBindings(install, store, plan.Changes, null, "quantumwake-cougars");
                // Kept even for an import file the pilot has yet to load: the
                // list only says what can be given back, and giving back skips
                // a binding the profile still has.
                if (written) handover.Add(plan.Taken);
                return result;
            }
            if (body.To == "game")
            {
                var (back, _) = CougarBindings.GiveBack(voice.CurrentProfile(), handover.Load());
                if (back.Count == 0) return Results.Ok(new { runs = "game", changed = 0 });
                var (result, written, how) = ControlsEndpoints.WriteBindings(install, store, back, null, "quantumwake-cougars-back");
                // An import file changes nothing until it is loaded, so the
                // list stays until the profile itself has them back.
                if (written && how == "live") handover.Clear();
                return result;
            }
            return Results.BadRequest(new { message = "Say who runs the Cougars: app or game." });
        });
    }

    /// <summary>
    /// The Cougar import file waiting for the game, if any: written after the
    /// profile last was, and for the other side than the profile has now.
    /// Loading it rewrites the profile, which ends the wait either way.
    /// </summary>
    private static CougarImport? PendingImport(GameInstall? install, string runs) =>
        install is null ? null
            : PendingImport(ControlsWatchService.ProfilePath(install), ControlsWatchService.MappingsFolder(install), runs);

    internal sealed record CougarImport(string To, DateTimeOffset At, string Command);

    internal static CougarImport? PendingImport(string profile, string mappingsFolder, string runs)
    {
        var since = File.Exists(profile) ? File.GetLastWriteTimeUtc(profile) : DateTime.MinValue;
        var newest = new[] { ("app", "quantumwake-cougars"), ("game", "quantumwake-cougars-back") }
            .Select(x =>
            {
                var file = ControlsExport.MappingFileName(x.Item2);
                var path = Path.Combine(mappingsFolder, file);
                return (To: x.Item1, File: file, At: File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.MinValue);
            })
            .MaxBy(x => x.At);
        if (newest.At == DateTime.MinValue || newest.At <= since || newest.To == runs) return null;
        return new CougarImport(newest.To, new DateTimeOffset(newest.At, TimeSpan.Zero), $"pp_rebindkeys {newest.File}");
    }

    private static string Label(LogLibrary lib, string actionMap, string action) =>
        lib.GameCommodities.Controls.Catalogue.Find(actionMap, action)?.Label ?? action;

    private static object GivenBack(BindingChange c, LogLibrary lib, ControlProfile? profile)
    {
        var input = ControlInput.Parse(c.Input);
        var product = profile?.DeviceOf(input)?.Product ?? "";
        var cougar = product.StartsWith(CougarBindings.DeviceName(2), StringComparison.OrdinalIgnoreCase) ? 2 : 1;
        return new { cougar, button = input.Index, label = Label(lib, c.ActionMap, c.Action) };
    }

    /// <summary>A keyboard key, or a mouse button the pilot bound: not the game's default mouse button.</summary>
    private static bool HasOwnKey(KeyPlan plan) => plan.CanPress && !plan.OnDefaultMouse;

    /// <summary>A keyboard chord as the pages show one: RAlt + F1.</summary>
    private static string KeyWords(ControlInput input) =>
        string.Join(" + ", input.Modifiers.Select(m => m.Name).Append(input.Name).Where(k => k.Length > 0)
            .OrderBy(k => GameKeys.IsModifier(k) ? 0 : 1).Select(GameKeys.Label));

    private sealed record CougarMovePlan(List<object> Moves, List<BindingChange> Changes, IReadOnlyList<CougarHandedOver> Taken);

    /// <summary>Every game binding on the two Cougars, and where its action goes instead.</summary>
    private static CougarMovePlan CougarPlan(LogLibrary lib, VoiceCommandService voice)
    {
        var profile = voice.CurrentProfile();
        var found = new[] { 1, 2 }.SelectMany(c => CougarBindings.On(profile, c).Select(b => (Cougar: c, Binding: b))).ToList();
        var commands = CougarCommands(lib, profile);
        var keyless = commands.Where(c => !HasOwnKey(voice.PlanFor(c))).ToList();
        var spares = voice.SpareKeysFor(keyless).ToDictionary(k => k.Command.Id, k => k);

        var moves = new List<object>();
        var changes = new List<BindingChange>();
        // An action bound to two Cougar buttons gets its new key once.
        var keyed = new HashSet<string>(StringComparer.Ordinal);
        foreach (var (cougar, b) in found)
        {
            var command = commands.FirstOrDefault(c => c.Id == $"game:{b.ActionMap}/{b.Action}");
            var plan = command is null ? null : voice.PlanFor(command);
            var own = plan is not null && HasOwnKey(plan);
            var spare = command is not null && spares.TryGetValue(command.Id, out var k) ? k : null;
            changes.Add(new BindingChange(b.ActionMap, b.Action, b.Input, Remove: true));
            if (spare is not null && keyed.Add(command!.Id))
                changes.Add(new BindingChange(b.ActionMap, b.Action, spare.Input));
            moves.Add(new
            {
                cougar,
                button = b.Button,
                id = $"{b.ActionMap}/{b.Action}",
                label = command?.Phrase ?? b.Action,
                key = own ? plan!.Shown : spare?.Shown,
                newKey = spare is not null,
                // Neither: a stick-only action with no chord left to offer.
                lost = !own && spare is null,
            });
        }
        return new CougarMovePlan(moves, changes, CougarBindings.Both(profile));
    }
}
