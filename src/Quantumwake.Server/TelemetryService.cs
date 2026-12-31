using Quantumwake.Core.Logging;
using Quantumwake.Core.State;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>Where the connection to the game's telemetry stands.</summary>
public enum TelemetryLink
{
    /// <summary>The switch is off; nothing is tried.</summary>
    Off,
    Connecting,
    /// <summary>Nothing on the port: the game is not running, or runs without the user.cfg line.</summary>
    NotListening,
    /// <summary>Connected and nothing sent yet: the game sends nothing until the player is in the world.</summary>
    Quiet,
    Streaming,
    /// <summary>Frames stopped arriving on a connection that had them (the game went back to the menu, or stalled).</summary>
    Stalled,
    Refused,
    /// <summary>Star Citizen 5.0 refused the passphrase, or the call had none.</summary>
    Unauthenticated,
    NotGrpc,
    BadFrame,
}

/// <summary>
/// Reads the game's telemetry stream while the pilot has it switched on, and
/// keeps the newest frame for whatever asks.
/// </summary>
/// <remarks>
/// <para>
/// One connection, held for as long as the game keeps it, and made again
/// whenever it ends. The game does not notice a client that has gone until it
/// next has a frame to send (measured: two menu-time probes were logged
/// disconnected only when the player spawned, a minute after they ended), so a
/// connection that looks alive may not be. Hence the watchdog: a stream that
/// had frames and goes ten seconds without one is dropped and made again.
/// A connection that has had none yet is left waiting, because that is the
/// main menu, and remaking it every ten seconds would only fill the game's
/// log with "Client connected".
/// </para>
/// <para>
/// A frame is offered as current for <see cref="Freshness.Frame"/> only. After that a
/// reader gets nothing rather than the last value, so a gear state from before
/// the game went back to the menu is never acted on.
/// </para>
/// </remarks>
public sealed class TelemetryService : BackgroundService
{
    /// <summary>Whether the frame held is still the game's state. Caller must hold the lock.</summary>
    private bool HeldIsFresh() => _frame is not null && _frameAt is { } at && Freshness.FrameIsFresh(_clock.GetUtcNow() - at);

    private readonly TimeSpan _stallAfter;
    private static readonly TimeSpan RetryNotListening = TimeSpan.FromSeconds(3);
    private static readonly TimeSpan RetryAfterError = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan RetryAfterEnd = TimeSpan.FromSeconds(1);

    private readonly TelemetryStore _store;
    private readonly TelemetryRecorder? _recorder;
    private readonly TelemetryLogbook? _logbook;
    private readonly ILogger<TelemetryService> _logger;
    private readonly GameInstall? _install;
    private readonly Func<bool> _gameRunning;
    private readonly TimeProvider _clock;
    private readonly Lock _gate = new();
    private readonly SemaphoreSlim _wake = new(0);

    private CancellationTokenSource? _connection;
    private TelemetryLink _link = TelemetryLink.Off;
    private string? _message;
    private DateTimeOffset? _linkSince;
    private TelemetryFrame? _frame;
    private TrackedContract? _contract;
    private readonly TelemetryDowned _downed = new();
    private readonly TelemetryCasualties _casualties = new();
    private readonly TelemetryQuantumLeg _quantum = new();
    private readonly TelemetryGuns _guns = new();
    private DateTimeOffset? _frameAt;
    private long _frames;
    private int _connects;
    private (DateTimeOffset At, long Frames) _rateMark;
    private double _rate;

    public TelemetryService(TelemetryStore store, ILogger<TelemetryService> logger, GameInstall? install = null,
        Func<bool>? gameRunning = null, TimeProvider? clock = null, TimeSpan? stallAfter = null,
        TelemetryRecorder? recorder = null, TelemetryLogbook? logbook = null)
    {
        _recorder = recorder;
        _logbook = logbook;
        _stallAfter = stallAfter ?? TimeSpan.FromSeconds(10);
        _store = store;
        _logger = logger;
        _install = install;
        _gameRunning = gameRunning ?? GameProcess.IsRunning;
        _clock = clock ?? TimeProvider.System;
        // The app restarted in the middle of an evening still knows its deaths.
        if (logbook is not null) _casualties.Restore(logbook.Read(_clock.GetUtcNow() - TelemetryCasualties.Keep));
        store.Changed += _ =>
        {
            // A switch turned off, or a new address: drop what is held now
            // rather than at the next frame.
            lock (_gate) _connection?.Cancel();
            _wake.Release();
        };
    }

    public TelemetryLink Link { get { lock (_gate) return _link; } }

    /// <summary>
    /// The last frame and when it came, fresh or not (1.3.55): a live deck key
    /// keeps showing it greyed as STALE rather than going blank.
    /// </summary>
    public (TelemetryFrame? Frame, DateTimeOffset? At) Latest()
    {
        lock (_gate) return (_frame, _frameAt);
    }

    /// <summary>When the pilot went down, while that stands; null otherwise.</summary>
    public DateTimeOffset? DownedSince()
    {
        lock (_gate) return _downed.Since(_clock.GetUtcNow());
    }

    /// <summary>
    /// This session's deaths and downs: the log's, with the stream's events
    /// set against them. Asked for on every snapshot, streaming or not, since
    /// a death seen before the stream dropped still happened.
    /// </summary>
    /// <param name="session">The session as the log has it.</param>
    public NowCasualties Casualties(SessionSummary session)
    {
        // Before the log's first line no event can be told to be this session's.
        var from = session.StartedAt == default ? DateTimeOffset.MaxValue : session.StartedAt;
        lock (_gate)
        {
            var (deaths, downs) = _casualties.Since(from);
            return new(Tally(TelemetryCasualties.Dead, deaths, "death", session.Deaths),
                Tally(TelemetryCasualties.Downed, downs, "incapacitated", session.Incapacitations));
        }

        NowTally Tally(string type, IReadOnlyList<DateTimeOffset> events, string kind, int logged)
        {
            var pairs = NowCasualties.Match(events, session.Timeline.Where(t => t.Kind == kind).Select(t => t.At));
            // Written down once settled: how the two agreed is what says whether
            // the events could one day be believed without the log.
            foreach (var pair in pairs)
                if (pair.Verdict(type, kind == "death" ? "death" : "incapacitation", session.EndedAt, _casualties.Streamed) is { } line && _casualties.Note(line))
                    _logbook?.Note(TelemetryLogbook.Casualty, line, _clock.GetUtcNow());
            return NowTally.Of(pairs, logged);
        }
    }

    /// <summary>The contract the pilot tracks, kept across frames (1.4.5); null without a fresh frame or a contract.</summary>
    public TrackedContract? Contract()
    {
        lock (_gate)
            return HeldIsFresh() ? _contract : null;
    }

    /// <summary>The jump in hand or the last one; null without a fresh frame.</summary>
    public TelemetryQuantumLeg.Leg? QuantumLeg()
    {
        lock (_gate)
            return HeldIsFresh() ? _quantum.Now() : null;
    }

    /// <summary>The newest frame if it is still the game's state, else null.</summary>
    public TelemetryFrame? Fresh()
    {
        lock (_gate)
            return HeldIsFresh() ? _frame : null;
    }

    protected override async Task ExecuteAsync(CancellationToken stopping)
    {
        while (!stopping.IsCancellationRequested)
        {
            var settings = _store.Current;
            if (!settings.Enabled)
            {
                Set(TelemetryLink.Off, null);
                lock (_gate) { _frame = null; _frameAt = null; _downed.Clear(); _quantum.Clear(); }
                await Wait(Timeout.InfiniteTimeSpan, stopping);
                continue;
            }

            TimeSpan pause;
            try
            {
                pause = await Connect(settings, stopping);
            }
            catch (Exception e) when (!stopping.IsCancellationRequested)
            {
                // Whatever the game's side does, the app stays up: a
                // background service that throws stops the whole host, and
                // it once did when the game crashed mid-stream (1.3.55).
                Set(TelemetryLink.Quiet, $"The link to the game failed: {e.Message}");
                _logger.LogWarning(e, "Telemetry link failed; trying again.");
                pause = RetryAfterError;
            }
            if (pause > TimeSpan.Zero)
                await Wait(pause, stopping);
        }
    }

    /// <returns>How long to wait before the next try.</returns>
    private async Task<TimeSpan> Connect(TelemetrySettings settings, CancellationToken stopping)
    {
        using var connection = CancellationTokenSource.CreateLinkedTokenSource(stopping);
        lock (_gate) { _connection = connection; _connects++; }
        Set(TelemetryLink.Connecting, null);

        // Found again for every connection: Regenerate in the game's options
        // changes it under a running app.
        var (passphrase, _) = TelemetryPassphrase.Find(_install?.RootPath, settings.Passphrase);
        using var client = new TelemetryClient(settings.Address, passphrase);
        var stalled = false;
        try
        {
            var first = true;
            // Each connection is sent the tracked contract's details afresh.
            var contracts = new ContractMemory();
            await foreach (var message in client.StreamAsync(() => Set(TelemetryLink.Quiet, null), connection.Token))
            {
                var frame = TelemetryFrame.Decode(message);
                // One time for the count and the logbook, so a restart reads back the moment that was counted.
                var at = Take(frame);
                var contract = contracts.Take(frame);
                lock (_gate) _contract = contract;
                // The message as the game sent it (1.3.81), when the pilot asked for a recording.
                // A recorder fault must never cost the stream either (1.4.52): thrown from
                // here it reads as the game dropping the connection, and the link restarts.
                try
                {
                    _recorder?.Offer(message, frame, _clock.GetUtcNow());
                }
                catch (Exception e)
                {
                    _logger.LogWarning(e, "Telemetry recorder skipped a frame.");
                }
                // What changed, kept for looking back (1.4.2). A logbook fault must never cost the stream.
                try
                {
                    _logbook?.Take(frame, at);
                }
                catch (Exception e)
                {
                    _logger.LogWarning(e, "Telemetry logbook skipped a frame.");
                }
                if (first)
                {
                    Set(TelemetryLink.Streaming, null);
                    first = false;
                }
                // The watchdog starts with the first frame and is pushed back by every one.
                connection.CancelAfter(_stallAfter);
            }
            Set(TelemetryLink.Quiet, "The game ended the stream.");
            return RetryAfterEnd;
        }
        catch (OperationCanceledException) when (!stopping.IsCancellationRequested)
        {
            // Either the switch changed (the loop reads it again at once) or
            // the watchdog fired.
            stalled = _store.Current == settings;
            if (stalled)
                Set(TelemetryLink.Stalled, $"No frame for {_stallAfter.TotalSeconds:0} s.");
            return stalled ? RetryAfterEnd : TimeSpan.Zero;
        }
        catch (OperationCanceledException)
        {
            return TimeSpan.Zero;
        }
        catch (TelemetryUnavailableException e)
        {
            Set(e.Failure switch
            {
                TelemetryFailure.NotListening => TelemetryLink.NotListening,
                TelemetryFailure.GrpcStatus => TelemetryLink.Refused,
                TelemetryFailure.Unauthenticated => TelemetryLink.Unauthenticated,
                TelemetryFailure.NotGrpc => TelemetryLink.NotGrpc,
                _ => TelemetryLink.BadFrame,
            }, e.Message);
            if (e.Failure != TelemetryFailure.NotListening)
                _logger.LogInformation("Telemetry: {Message}", e.Message);
            return e.Failure == TelemetryFailure.NotListening ? RetryNotListening : RetryAfterError;
        }
        catch (Exception e) when (e is IOException or HttpRequestException && !stopping.IsCancellationRequested)
        {
            // The connection went under a read: the game closed or crashed.
            // The connect itself is the client's to classify; this is after.
            Set(TelemetryLink.Quiet, "The connection to the game dropped.");
            return RetryAfterEnd;
        }
        catch (FormatException e)
        {
            Set(TelemetryLink.BadFrame, $"A frame did not decode: {e.Message}");
            _logger.LogWarning(e, "Telemetry frame did not decode.");
            return RetryAfterError;
        }
        finally
        {
            lock (_gate) _connection = null;
        }
    }

    // Internal for tests that need a live stream without a game (1.3.54).
    internal DateTimeOffset Take(TelemetryFrame frame)
    {
        var now = _clock.GetUtcNow();
        lock (_gate)
        {
            _frame = frame;
            _frameAt = now;
            _frames++;
            _downed.See(frame, now);
            _casualties.See(frame, now);
            _quantum.See(frame, now);
            if (now - _rateMark.At >= TimeSpan.FromSeconds(1))
            {
                if (_rateMark.At != default)
                    _rate = (_frames - _rateMark.Frames) / (now - _rateMark.At).TotalSeconds;
                _rateMark = (now, _frames);
            }
            if (_link is TelemetryLink.Stalled)
                (_link, _message, _linkSince) = (TelemetryLink.Streaming, null, now);
        }
        return now;
    }

    // Internal for the same tests as Take.
    internal void Set(TelemetryLink link, string? message)
    {
        lock (_gate)
        {
            if (_link != link)
            {
                _linkSince = _clock.GetUtcNow();
                if (link != TelemetryLink.Streaming)
                    _rate = 0;
                _rateMark = default;
            }
            _link = link;
            _message = message;
        }
    }

    private async Task Wait(TimeSpan delay, CancellationToken stopping)
    {
        try { await _wake.WaitAsync(delay, stopping); }
        catch (OperationCanceledException) { }
    }

    /// <summary>What the Settings card and the CLI show.</summary>
    /// <param name="itemName">The install's item names, for the guns (1.2.141); without it the page shows their classes.</param>
    public object Describe(Func<string, string>? itemName = null)
    {
        var settings = _store.Current;
        var cfgPath = _install is null ? null : TelemetryUserCfg.PathIn(_install.RootPath);
        bool? cfgOn = null, cfgServes = null, cfgMentions = null, cfgActions = null;
        string? cfgActionsBy = null;
        string[] cfgMissing = [];
        if (cfgPath is not null)
        {
            try
            {
                var text = File.Exists(cfgPath) ? File.ReadAllText(cfgPath) : null;
                cfgMissing = TelemetryUserCfg.Missing(text);
                cfgOn = cfgMissing.Length == 0;
                cfgServes = TelemetryUserCfg.ServesToday(text);
                cfgMentions = TelemetryUserCfg.Mentions(text);
                // The game's own option counts as much as the line (1.4.33).
                cfgActionsBy = TelemetryUserCfg.ActionsAllowedBy(_install!.RootPath);
                cfgActions = cfgActionsBy is not null;
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        }
        // Where the passphrase comes from, never the passphrase: this answer
        // is a page's to show and the pilot's to copy, not something to echo.
        var (_, passSource) = TelemetryPassphrase.Find(_install?.RootPath, settings.Passphrase);

        lock (_gate)
        {
            var now = _clock.GetUtcNow();
            var fresh = HeldIsFresh();
            return new
            {
                // Whether this build offers it at all (1.2.112): false leaves the
                // pages without a switch, a question or a word about it.
                available = _store.Available,
                enabled = settings.Enabled,
                // The start question: only where there is a game to read it from.
                ask = _store.Available && settings.NeedsAsking && _install is not null,
                endpoint = settings.Address,
                defaultEndpoint = settings.Endpoint is null,
                link = Name(_link),
                message = _message,
                since = _linkSince,
                connects = _connects,
                frames = _frames,
                rate = Math.Round(_rate, 1),
                ageMs = _frameAt is { } last ? (long?)(now - last).TotalMilliseconds : null,
                // Only a current frame's values: an old one is worse than none.
                sections = fresh ? _frame!.Sections.Where(s => !s.Contains('.')).Order(StringComparer.Ordinal).ToArray() : Array.Empty<string>(),
                values = fresh ? _frame!.Values : (IReadOnlyDictionary<string, object>)new Dictionary<string, object>(),
                unknown = fresh ? _frame!.Unknown : Array.Empty<string>(),
                // How each switch the MFD and the deck can light stands, and the
                // figures they show (1.2.83): one reading for both, so a lamp on
                // the frame and a key on the deck cannot disagree.
                lit = StreamDeckState.Read(fresh ? _frame : null),
                figures = StreamDeckState.Values(fresh ? _frame : null),
                // The guns by the names a shop would give them, keyed by class (1.2.141).
                gunNames = _guns.Names(fresh ? _frame : null, itemName),
                // Down, from the stream's ACTOR_DOWNED event held until it is over (1.2.141).
                downedAt = fresh ? _downed.Since(now) : null,
                // The jump in hand or the last one (1.4.65), for QUANTUM: where it began, which the stream never says.
                quantumLeg = fresh ? _quantum.Now() : null,
                game = new { running = SafeRunning() },
                // on: both lines; serves: the one LIVE needs; mentions: anything
                // to take out (1.2.116). The path is shown, so the pilot knows
                // which install's file the buttons change.
                userCfg = new { found = cfgPath is not null, path = cfgPath, on = cfgOn, serves = cfgServes, mentions = cfgMentions,
                    line = string.Join("\n", TelemetryUserCfg.Lines), lines = TelemetryUserCfg.Lines, missing = cfgMissing,
                    // Game Telemetry Actions (1.3.52): its own line, its own button.
                    actions = cfgActions, actionsBy = cfgActionsBy, actionsLine = TelemetryUserCfg.ActionsLine },
                // Star Citizen 5.0's passphrase (1.3.34): typed, profile, userCfg or none.
                passphrase = new
                {
                    source = PassSource(passSource),
                    typed = settings.Passphrase is not null,
                    profile = _install is null ? null : TelemetryPassphrase.ProfilePath(_install.RootPath),
                },
            };
        }
    }

    private bool SafeRunning()
    {
        try { return _gameRunning(); }
        catch (Exception e) when (e is InvalidOperationException or System.ComponentModel.Win32Exception) { return false; }
    }

    private static string PassSource(TelemetryPassphraseSource source) => source switch
    {
        TelemetryPassphraseSource.UserCfg => "userCfg",
        _ => source.ToString().ToLowerInvariant(),
    };

    public static string Name(TelemetryLink link) => link switch
    {
        TelemetryLink.NotListening => "not-listening",
        TelemetryLink.NotGrpc => "not-grpc",
        TelemetryLink.BadFrame => "bad-frame",
        _ => link.ToString().ToLowerInvariant(),
    };
}

/// <param name="Passphrase">A passphrase to send instead of the game's profile's; "" forgets it.</param>
public sealed record TelemetrySettingsBody(bool? Enabled = null, string? Endpoint = null, string? Passphrase = null);

public static class TelemetryEndpoints
{
    private static IResult NotOffered() =>
        Results.Conflict(new { error = "This version of Quantum Wake does not read the game's telemetry." });

    /// <summary>How many lines the Logbook page lists, and how many an evening may hold: 20,000 is over a hundred hours at the first real evening's 177 an hour.</summary>
    public const int LogbookListed = 1000, LogbookEvening = 20_000;

    public static void Map(WebApplication app, GameInstall? install)
    {
        app.MapGet("/api/telemetry", (TelemetryService service, LogLibrary lib) => Results.Ok(service.Describe(lib.ItemName)));

        // The recorder (1.3.81): its state, its switch, and taking a file away.
        // The folder is this PC's, with the Windows user's name in it: a
        // tablet is told the folder's own name and not the way to it (1.4.52).
        app.MapGet("/api/telemetry/recording", (TelemetryRecorder recorder, HttpContext ctx) =>
        {
            var state = recorder.State();
            return Results.Ok(TabletEndpoints.Here(ctx) ? state : state with { Folder = Path.GetFileName(state.Folder) });
        });

        // The logbook (1.4.2): what changed over the last days, newest first,
        // with where it is kept and since when.
        //
        // ?since= (Unix ms) asks for everything from a moment on, which is how
        // Tonight so far reads an evening (1.4.52). The newest 1,000 lines are
        // the Logbook page's list, but an evening is not a list: the first real
        // one wrote 577 lines in 3 h 15, so about five and a half hours of play
        // lost its start, and since a ship or a seat is written only when it
        // changes, a cut mid-flight told the rest of that flight as on foot.
        // `cut` says when lines were left out all the same, so nothing is told
        // as the whole of what was kept.
        app.MapGet("/api/telemetry/logbook", (TelemetryLogbook logbook, LogLibrary lib, HttpContext ctx, int? days, long? since) =>
        {
            var span = Math.Clamp(days ?? 1, 1, 90);
            var now = DateTimeOffset.UtcNow;
            var from = since is { } ms && ms > now.AddDays(-90).ToUnixTimeMilliseconds() && ms <= now.ToUnixTimeMilliseconds()
                ? DateTimeOffset.FromUnixTimeMilliseconds(ms)
                : now.AddDays(-span);
            var entries = logbook.Read(from);
            var (kept, bytes) = logbook.Size();
            var shown = entries.AsEnumerable().Reverse().Take(since is null ? LogbookListed : LogbookEvening).ToArray();
            return Results.Ok(new
            {
                days = span,
                count = entries.Count,
                cut = entries.Count > shown.Length,
                entries = shown,
                // The logbook keeps the class ("RSI_Constellation_Mk5_Centaurus");
                // Tonight so far (1.4.38) says the name the Reference pages use.
                ships = shown.Where(e => e.Topic == "ship" && e.Value is { Length: > 0 }).Select(e => e.Value!).Distinct()
                    .Select(c => (Class: c, Name: LiveSessionService.ShipName(lib, c))).Where(s => s.Name is not null)
                    .ToDictionary(s => s.Class, s => s.Name!),
                folder = TabletEndpoints.Here(ctx) ? logbook.Folder : Path.GetFileName(logbook.Folder),
                since = kept,
                bytes,
            });
        });
        app.MapPost("/api/telemetry/recording", (TelemetryRecordingBody body, TelemetryRecorder recorder) =>
            Results.Ok(recorder.Switch(body.On)));
        app.MapDelete("/api/telemetry/recordings/{name}", (string name, TelemetryRecorder recorder) =>
            recorder.Delete(name) ? Results.Ok(recorder.State()) : Results.NotFound(new { message = "No such recording, or it is being written or read just now." }));

        // The switch, and the address for pointing it at a mock. An address off
        // this machine is refused rather than stored.
        app.MapPost("/api/telemetry", (TelemetrySettingsBody body, TelemetryStore store, TelemetryService service) =>
        {
            if (!store.Available)
                return NotOffered();
            if (body.Endpoint is { Length: > 0 } wanted && TelemetryStore.CleanEndpoint(wanted) is null
                && wanted.Trim().TrimEnd('/') != TelemetrySchema.DefaultEndpoint)
                return Results.BadRequest(new { error = "Only an http address on this machine (127.0.0.1 or localhost) can be read." });
            if (body.Passphrase is { } typed && typed.Trim().Length > 0 && TelemetryStore.CleanPassphrase(typed) is null)
                return Results.BadRequest(new { error = $"The game's passphrase is 1 to {TelemetryPassphrase.MaxLength} characters and does not start or end with '-'." });

            store.Change(s => s with
            {
                Enabled = body.Enabled ?? s.Enabled,
                Endpoint = body.Endpoint is null ? s.Endpoint : body.Endpoint,
                Passphrase = body.Passphrase is null ? s.Passphrase : body.Passphrase,
                // Any answer to the switch, from the question or from Settings,
                // means the question has been answered.
                Asked = s.Asked || body.Enabled is not null,
            });
            return Results.Ok(service.Describe());
        });

        // The one change the app makes in the game's folder for this, and only
        // when the pilot presses the button: the line is appended, and the file
        // as it was is kept beside it the first time.
        app.MapPost("/api/telemetry/user-cfg", (TelemetryStore store, TelemetryService service) =>
        {
            // Not even the game's own file is touched for a feature this build leaves out.
            if (!store.Available)
                return NotOffered();
            if (install is null)
                return Results.Conflict(new { error = "No Star Citizen install was found, so there is no user.cfg to change." });
            try
            {
                TelemetryUserCfg.SwitchOn(install.RootPath);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return Results.Problem($"user.cfg could not be written: {e.Message}", statusCode: 500);
            }
            return Results.Ok(service.Describe());
        });

        // And back out (1.2.116): the lines are taken out again, so turning it
        // off in the game is a button too rather than a file to find and edit.
        // Not tied to the app's own switch: a pilot who turned that off first
        // still has the lines in the game's file to remove.
        app.MapDelete("/api/telemetry/user-cfg", (TelemetryStore store, TelemetryService service) =>
        {
            if (!store.Available)
                return NotOffered();
            if (install is null)
                return Results.Conflict(new { error = "No Star Citizen install was found, so there is no user.cfg to change." });
            try
            {
                TelemetryUserCfg.SwitchOff(install.RootPath);
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                return Results.Problem($"user.cfg could not be written: {e.Message}", statusCode: 500);
            }
            return Results.Ok(service.Describe());
        });
    }
}

public sealed record TelemetryRecordingBody(bool On);
