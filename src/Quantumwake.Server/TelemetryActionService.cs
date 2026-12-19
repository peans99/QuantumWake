using System.Diagnostics;
using System.Text.Json;
using Quantumwake.Core.Logging;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>The game's list of actions it will run for us, and which build it came from.</summary>
/// <param name="Build">The game exe's version when the list was read; the list belongs to that build.</param>
/// <param name="Current">Whether <paramref name="Build"/> is the build installed now.</param>
/// <param name="Error">Why the game was not asked or did not answer, when it was wanted.</param>
public sealed record TriggerableList(string? Build, DateTimeOffset? ReadAt, IReadOnlyList<TriggerableAction> Actions, bool Current, string? Error = null);

/// <param name="Sent">Whether the request reached the game. False means it was stopped here, and <see cref="Message"/> says why.</param>
/// <param name="Bounced">Stopped here as a second press of the same action too soon after the first, which was sent (1.3.54).</param>
/// <summary>
/// The game has run an action for us on this build (1.4.3): the one proof that
/// Game Telemetry Actions is on, whichever way the pilot switched it on - the
/// game's Options set it without touching user.cfg - so a key is never taken
/// off on the strength of a list alone.
/// </summary>
public sealed record GameProof(DateTimeOffset At, int Count);

public sealed record TriggerOutcome(bool Sent, TriggerStatus? Status, string Message, bool Bounced = false)
{
    public bool Ok => Status == TriggerStatus.Ok;
}

/// <summary>
/// Star Citizen 5.0's game actions (S1, docs/plan-streamdeck.md): the list the
/// game will run for an application, kept per build, and the trigger itself.
/// </summary>
/// <remarks>
/// <para>
/// Separate from <see cref="TelemetryService"/>, which owns one long stream:
/// these are short unary calls on their own connections, and a trigger must
/// not wait behind a reconnect.
/// </para>
/// <para>
/// Every trigger comes from something the pilot did: a deck key, a spoken
/// command, a button. Nothing here runs on a timer or from a frame, which is
/// both the SDK's rule ("Send only documented commands that the player
/// deliberately initiates") and the game's rate limit.
/// </para>
/// </remarks>
public sealed class TelemetryActionService
{
    /// <summary>
    /// Our own floor between two triggers of one action. A key bounce or a
    /// double-fired event otherwise reaches the game twice, and the second
    /// answers RATE_LIMITED, which would read as a fault when it was ours.
    /// </summary>
    public static readonly TimeSpan Repeat = TimeSpan.FromMilliseconds(150);

    private readonly TelemetryStore _store;
    private readonly GameInstall? _install;
    private readonly ILogger<TelemetryActionService> _logger;
    private readonly TimeProvider _clock;
    private readonly string _path;
    private readonly Lock _gate = new();
    private readonly Dictionary<string, DateTimeOffset> _last = new(StringComparer.Ordinal);
    private Saved? _saved;

    /// <param name="ProvenBuild">The build on which the game last ran an action for us; see <see cref="GameProof"/>. Files from before 1.4.3 load without it.</param>
    private sealed record Saved(string? Build, DateTimeOffset ReadAt, List<TriggerableAction> Actions,
        string? ProvenBuild = null, DateTimeOffset? ProvenAt = null, int Proven = 0);

    public TelemetryActionService(TelemetryStore store, ILogger<TelemetryActionService> logger, GameInstall? install = null,
        TimeProvider? clock = null, string? directory = null)
    {
        _store = store;
        _install = install;
        _logger = logger;
        _clock = clock ?? TimeProvider.System;
        _path = Path.Combine(directory ?? Quantumwake.Core.AppPaths.Root, "telemetry-actions.json");
        Load();
    }

    /// <summary>The installed game exe's version, which is what a list is kept against.</summary>
    public string? Build
    {
        get
        {
            if (_install is null)
                return null;
            var exe = Path.Combine(_install.RootPath, "Bin64", "StarCitizen.exe");
            try
            {
                return File.Exists(exe) ? FileVersionInfo.GetVersionInfo(exe).ProductVersion : null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return null;
            }
        }
    }

    /// <summary>The list as last read, without asking the game.</summary>
    public TriggerableList Known()
    {
        lock (_gate)
            return _saved is { } s
                ? new TriggerableList(s.Build, s.ReadAt, s.Actions, s.Build == Build)
                : new TriggerableList(null, null, [], false);
    }

    /// <summary>When the game last ran an action for us on the build installed now, or null when it has not.</summary>
    public GameProof? Proof()
    {
        lock (_gate)
            return _saved is { ProvenAt: { } at, Proven: > 0 } s && s.ProvenBuild == Build
                ? new GameProof(at, s.Proven) : null;
    }

    /// <summary>Whether game telemetry is on in Settings: the game is asked nothing while it is off.</summary>
    public bool Enabled => _store.Current.Enabled;

    /// <summary>One action from the list as last read, or null when the game did not offer it.</summary>
    public TriggerableAction? Find(string action)
    {
        lock (_gate)
            return _saved?.Actions.FirstOrDefault(a => a.Name == action);
    }

    /// <summary>Asks the game for its list, keeps it, and falls back to the kept one when it cannot.</summary>
    public async Task<TriggerableList> RefreshAsync(CancellationToken cancel = default)
    {
        var settings = _store.Current;
        if (!settings.Enabled)
            return Known() with { Error = "Game telemetry is off in Settings." };
        try
        {
            using var client = Client(settings);
            var actions = await client.ListActionsAsync(cancel);
            var build = Build;
            var sorted = actions.OrderBy(a => a.Category, StringComparer.Ordinal).ThenBy(a => a.Name, StringComparer.Ordinal).ToList();
            lock (_gate)
            {
                // A proof outlives a fresh read of the same build's list; a new
                // build has to prove itself again.
                _saved = _saved is { Proven: > 0 } before && before.ProvenBuild == build
                    ? before with { Build = build, ReadAt = _clock.GetUtcNow(), Actions = sorted }
                    : new Saved(build, _clock.GetUtcNow(), sorted);
                Save();
            }
            return Known();
        }
        catch (TelemetryUnavailableException e)
        {
            return Known() with { Error = e.Message };
        }
        catch (FormatException e)
        {
            return Known() with { Error = $"The game's list did not decode: {e.Message}" };
        }
    }

    /// <summary>Has the game run <paramref name="action"/>, because the pilot asked for it.</summary>
    public async Task<TriggerOutcome> TriggerAsync(string action, uint? holdMs = null, CancellationToken cancel = default)
    {
        var settings = _store.Current;
        if (!settings.Enabled)
            return new TriggerOutcome(false, null, "Game telemetry is off in Settings, so the game cannot be asked.");
        var now = _clock.GetUtcNow();
        lock (_gate)
        {
            if (_last.TryGetValue(action, out var before) && now - before < Repeat)
                return new TriggerOutcome(false, null, "Pressed again too soon; the first press was sent.", Bounced: true);
            _last[action] = now;
        }
        try
        {
            using var client = Client(settings);
            var result = await client.TriggerAsync(action, holdMs, cancel);
            if (result.Ok)
                Proved();
            else
                _logger.LogInformation("Game action {Action}: {Status} {Message}", action, result.Status, result.Message);
            return new TriggerOutcome(true, result.Status, Explain(result));
        }
        catch (TelemetryUnavailableException e)
        {
            return new TriggerOutcome(false, null, e.Message);
        }
        catch (FormatException e)
        {
            return new TriggerOutcome(false, null, $"The game's answer did not decode: {e.Message}");
        }
    }

    /// <summary>The game's answer in a pilot's words, with its own message after it when it sent one.</summary>
    public static string Explain(TriggerResult result)
    {
        var words = result.Status switch
        {
            TriggerStatus.Ok => "Done.",
            TriggerStatus.UnknownAction => "The game has no action by that name.",
            TriggerStatus.MapInactive => "Not available where you are now (a ship action on foot, say).",
            TriggerStatus.RateLimited => "The game says too soon after the last one, or a hold of it is still running.",
            TriggerStatus.HoldNotAllowed => "This action cannot be held.",
            TriggerStatus.Filtered => "The game is blocking it right now (a menu, a cutscene, or you are incapacitated).",
            TriggerStatus.Failed => "The game could not run it.",
            _ => "The game answered without a status.",
        };
        return result.Message.Length > 0 && result.Status != TriggerStatus.Ok ? $"{words} ({result.Message})" : words;
    }

    private void Proved()
    {
        var build = Build;
        lock (_gate)
        {
            // Kept beside a list only: without one nothing routes through the
            // game, so there is nothing for the proof to vouch for.
            if (_saved is not { } s) return;
            _saved = s with { ProvenBuild = build, ProvenAt = _clock.GetUtcNow(), Proven = s.ProvenBuild == build ? s.Proven + 1 : 1 };
            Save();
        }
    }

    private TelemetryClient Client(TelemetrySettings settings)
    {
        // Found again for every call, as the stream does: Regenerate in the
        // game's options changes it under a running app.
        var (passphrase, _) = TelemetryPassphrase.Find(_install?.RootPath, settings.Passphrase);
        return new TelemetryClient(settings.Address, passphrase);
    }

    private void Load()
    {
        try
        {
            if (File.Exists(_path))
                _saved = JsonSerializer.Deserialize<Saved>(File.ReadAllText(_path));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException)
        {
            _saved = null;
        }
    }

    private void Save()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_path)!);
            File.WriteAllText(_path, JsonSerializer.Serialize(_saved));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }
    }
}

/// <param name="Action">The engine action id, as <c>ListTriggerableActions</c> names it.</param>
/// <param name="HoldMs">Press and release after this long; holdable actions only.</param>
public sealed record TriggerBody(string? Action, uint? HoldMs = null);

public static class TelemetryActionEndpoints
{
    public static void Map(WebApplication app, GameInstall? install)
    {
        // The list: as kept, or freshly read from the game with ?refresh=1.
        // refresh is read as text: "1" does not bind to a bool, and the page sends "1".
        app.MapGet("/api/telemetry/actions", async (string? refresh, TelemetryActionService actions, CancellationToken cancel) =>
        {
            var ask = refresh is "1" || string.Equals(refresh, "true", StringComparison.OrdinalIgnoreCase);
            var list = ask ? await actions.RefreshAsync(cancel) : actions.Known();
            return Results.Ok(new
            {
                build = list.Build,
                installed = actions.Build,
                current = list.Current,
                readAt = list.ReadAt,
                error = list.Error,
                actions = list.Actions.Select(a => new { name = a.Name, category = a.Category, holdable = a.Holdable }),
            });
        });

        // A press. POST only, and the server's guard keeps writes to pages on
        // this machine, so nothing elsewhere on the network can press a key.
        app.MapPost("/api/telemetry/trigger", async (TriggerBody body, TelemetryActionService actions, CancellationToken cancel) =>
        {
            if (string.IsNullOrWhiteSpace(body.Action) || body.Action.Length > 128)
                return Results.BadRequest(new { error = "Name one game action." });
            var outcome = await actions.TriggerAsync(body.Action.Trim(), body.HoldMs, cancel);
            return Results.Ok(new
            {
                sent = outcome.Sent,
                ok = outcome.Ok,
                status = outcome.Status?.ToString(),
                message = outcome.Message,
            });
        });

        // The Game Telemetry Actions line, on its own button: the game's
        // Options can turn it on just as well, without a restart.
        app.MapPost("/api/telemetry/user-cfg/actions", (TelemetryStore store, TelemetryService service) =>
        {
            if (!store.Available)
                return Results.Conflict(new { error = "This version of Quantum Wake does not read the game's telemetry." });
            if (install is null)
                return Results.Conflict(new { error = "No Star Citizen install was found, so there is no user.cfg to change." });
            try
            {
                TelemetryUserCfg.SwitchActionsOn(install.RootPath);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return Results.Problem($"user.cfg could not be written: {e.Message}", statusCode: 500);
            }
            return Results.Ok(service.Describe());
        });
    }
}
