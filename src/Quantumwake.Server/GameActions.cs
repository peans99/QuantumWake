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
    }
}
