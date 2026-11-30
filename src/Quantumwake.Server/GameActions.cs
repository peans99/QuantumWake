using Quantumwake.Core.Controls;
using Quantumwake.Core.Logging;
using Quantumwake.Data;

namespace Quantumwake.Server;

public sealed record GamePressBody(string? Id);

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

    private static object Describe(string id, VoiceCommand command, VoiceCommandService voice)
    {
        var plan = voice.PlanFor(command);
        var spare = plan.CanPress ? null : voice.SpareKeysFor([command]).FirstOrDefault();
        return new
        {
            id,
            label = command.Phrase,
            key = plan.Shown,
            canPress = plan.CanPress,
            why = plan.Why,
            fromProfile = plan.FromProfile,
            spare = spare is null ? null : new { actionMap = command.ActionMap, action = command.Action, input = spare.Input, shown = spare.Shown },
        };
    }

    /// <summary>The game actions bound to either Cougar, once each.</summary>
    private static List<VoiceCommand> CougarCommands(LogLibrary lib, ControlProfile? profile) =>
        new[] { 1, 2 }.SelectMany(c => CougarBindings.On(profile, c))
            .Select(b => Command($"{b.ActionMap}/{b.Action}", lib))
            .OfType<VoiceCommand>()
            .DistinctBy(c => c.Id)
            .ToList();

    public static void Map(WebApplication app)
    {
        app.MapGet("/api/game/actions", (string? ids, LogLibrary lib, VoiceCommandService voice) =>
        {
            var list = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).Take(64);
            return Results.Ok(list.Select(id => Command(id, lib) is { } c ? Describe(id, c, voice) : new { id, missing = true }).ToArray());
        });

        app.MapPost("/api/game/press", async (GamePressBody body, LogLibrary lib, VoiceCommandService voice) =>
        {
            if (Command(body.Id, lib) is not { } command)
                return Results.NotFound(new { message = $"This version of the game has no {body.Id} action." });
            var plan = voice.PlanFor(command);
            if (!plan.CanPress)
                return Results.Ok(new { sent = false, needsKey = true, why = plan.Why, action = Describe(body.Id!, command, voice) });
            // Off the request thread's clock but awaited: a hold-to-fire action
            // keeps its key down for its threshold, and the page waits to say so.
            var pressed = await Task.Run(() => voice.PressPlan(plan));
            return Results.Ok(new { sent = pressed.Sent, key = plan.Shown, why = pressed.Why });
        });

        // Free keys for page actions that have none (1.2.83), found together
        // so no two are offered the same chord. Only a preview, as for the
        // Cougars: setup shows it, and the pilot's yes posts the changes to
        // /api/controls/bindings.
        app.MapGet("/api/mfd/free-keys", (string? ids, LogLibrary lib, VoiceCommandService voice) =>
        {
            var commands = (ids ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Take(64)
                .Select(id => Command(id, lib))
                .OfType<VoiceCommand>()
                .DistinctBy(c => c.Id)
                .Where(c => !voice.PlanFor(c).CanPress)
                .ToList();
            // Found after the Cougars' own, in one pass: the two previews hand
            // out chords from the same free list, and while the game runs
            // neither is written to the profile, so found apart they would
            // both offer RCtrl + Numpad 1.
            var cougars = CougarCommands(lib, voice.CurrentProfile()).Where(c => !voice.PlanFor(c).CanPress);
            var spares = voice.SpareKeysFor(cougars.Concat(commands).DistinctBy(c => c.Id)).ToDictionary(k => k.Command.Id, k => k);
            var moves = commands.Select(c => new
            {
                id = c.Id["game:".Length..],
                label = c.Phrase,
                key = spares.TryGetValue(c.Id, out var k) ? k.Shown : null,
            }).ToArray();
            var changes = commands.Where(c => spares.ContainsKey(c.Id))
                .Select(c => new { actionMap = c.ActionMap, action = c.Action, input = spares[c.Id].Input })
                .ToArray();
            return Results.Ok(new { moves, changes, name = "quantumwake-mfd" });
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

        // Freeing the Cougars (1.2.81): every game binding on them, and where
        // its action goes instead - the keyboard key it already has, or a free
        // chord. Only a preview: the changes are returned for setup to show
        // and, on the pilot's yes, post to /api/controls/bindings, which keeps
        // a backup and refuses to write a running game's profile.
        app.MapGet("/api/mfd/free-cougars", (LogLibrary lib, VoiceCommandService voice) =>
        {
            var profile = voice.CurrentProfile();
            var found = new[] { 1, 2 }.SelectMany(c => CougarBindings.On(profile, c).Select(b => (Cougar: c, Binding: b))).ToList();
            var commands = CougarCommands(lib, profile);
            var keyless = commands.Where(c => !voice.PlanFor(c).CanPress).ToList();
            var spares = voice.SpareKeysFor(keyless).ToDictionary(k => k.Command.Id, k => k);

            var moves = new List<object>();
            var changes = new List<object>();
            // An action bound to two Cougar buttons gets its new key once.
            var keyed = new HashSet<string>(StringComparer.Ordinal);
            foreach (var (cougar, b) in found)
            {
                var command = commands.FirstOrDefault(c => c.Id == $"game:{b.ActionMap}/{b.Action}");
                var plan = command is null ? null : voice.PlanFor(command);
                var spare = command is not null && spares.TryGetValue(command.Id, out var k) ? k : null;
                changes.Add(new { actionMap = b.ActionMap, action = b.Action, input = b.Input, remove = true });
                if (spare is not null && keyed.Add(command!.Id))
                    changes.Add(new { actionMap = b.ActionMap, action = b.Action, input = spare.Input, remove = false });
                moves.Add(new
                {
                    cougar,
                    button = b.Button,
                    id = $"{b.ActionMap}/{b.Action}",
                    label = command?.Phrase ?? b.Action,
                    key = plan?.CanPress == true ? plan.Shown : spare?.Shown,
                    newKey = spare is not null,
                    // Neither: a stick-only action with no chord left to offer.
                    lost = plan?.CanPress != true && spare is null,
                });
            }
            return Results.Ok(new { moves, changes, name = "quantumwake-cougars" });
        });
    }
}
