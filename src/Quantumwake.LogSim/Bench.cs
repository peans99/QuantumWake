using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Quantumwake.Core.GameData;
using Quantumwake.Core.Telemetry;
using Quantumwake.Core.Logging;

namespace Quantumwake.LogSim;

/// <summary>What <c>--bench</c> was asked for.</summary>
public sealed record BenchOptions
{
    public string Root { get; init; } = Path.Combine(Path.GetTempPath(), "QuantumwakeBench");
    public bool Fresh { get; init; }
    public bool MyData { get; init; }
    /// <summary>
    /// A data folder whose MFD, overlay and voice settings are copied in on
    /// every start (1.2.121, <c>--my-mfd</c>), or null to leave the bench's own.
    /// </summary>
    public string? MyMfdFrom { get; init; }
    /// <summary>A channel folder holding Data.p4k, "none", or null to use the installed game if there is one.</summary>
    public string? GameFiles { get; init; }
    public int AppPort { get; init; } = 31338;
    public int BenchPort { get; init; } = 31339;
    /// <summary>Not the game's 2942, so the bench runs while Star Citizen does.</summary>
    public int TelemetryPort { get; init; } = 2952;
    public string? ServerExe { get; init; }
    public bool NoApp { get; init; }
    public string Story { get; init; } = "all";
    public int Backups { get; init; } = 10;
}

/// <summary>
/// A whole pretend evening in one process: a fake install whose Game.log can
/// be written to on demand, the telemetry mock, a second copy of the app
/// reading both from a data folder of its own, and a page to drive them.
/// </summary>
/// <remarks>
/// <para>
/// The pieces existed separately (LogSim installs, <c>--telemetry-mock</c>, a
/// second server on a copied data folder) and each needed the others set up
/// by hand: the endpoint written into telemetry.json, the setup wizard
/// dismissed, the right <c>--path</c>, a port that is not 31337. Testing a
/// change meant an evening in the game because the harness was more work than
/// the flight.
/// </para>
/// <para>
/// Nothing here writes outside <see cref="BenchOptions.Root"/>. The pilot's
/// data folder is copied, never pointed at, and the game's own archive is only
/// read. A folder is deleted by <c>--fresh</c> only when it carries the bench's
/// marker file, so a mistyped <c>--dir</c> cannot take something else with it.
/// </para>
/// <para>
/// Story lines are written so that the last one lands now. Every story is a
/// pure function of its start, so it is written once to a scratch file to find
/// how long it runs and then again, shifted, onto the end of Game.log. A story
/// started now would put minutes of lines in the future, and the app's clock
/// for "now" is the newest line.
/// </para>
/// </remarks>
public sealed class Bench : IAsyncDisposable
{
    private const string Marker = ".quantumwake-bench";
    private static readonly JsonSerializerOptions Indented = new() { WriteIndented = true };

    private readonly BenchOptions _options;
    private readonly Lock _logGate = new();
    private readonly GameBuild _build = GameBuild.Default;
    private readonly string _handle = "testpilot";
    private readonly string _geid = "100000000042";

    private TelemetryMock? _mock;
    private BenchRuns? _runs;
    private WebApplication? _page;
    private Process? _app;
    private string? _appProblem;
    private string? _gameFiles;
    private BenchState _state = new();

    public Bench(BenchOptions options) => _options = options;

    public string Root => _options.Root;
    public string Install => Path.Combine(Root, "install", "LIVE");
    public string Data => Path.Combine(Root, "data");
    public string GameLog => Path.Combine(Install, "Game.log");
    public string AppUrl => $"http://127.0.0.1:{_options.AppPort}/";
    /// <summary>The page's address; the port actually taken, so a test can ask for port 0.</summary>
    public string PageUrl { get; private set; } = "";
    public string TelemetryEndpoint => _mock?.Endpoint ?? $"http://127.0.0.1:{_options.TelemetryPort}";
    private string StatePath => Path.Combine(Root, "bench.json");
    private string AppLog => Path.Combine(Root, "app.log");

    /// <summary>Numbering carried between stories and between runs of the bench.</summary>
    private sealed record BenchState
    {
        public int Notifications { get; init; } = 5000;
        public int Flights { get; init; } = 100;
        public string Here { get; init; } = "microTech LEO";
        public int? AppPid { get; init; }
        public DateTime? AppStarted { get; init; }
    }

    // ---------------- setting up ----------------

    public async Task StartAsync()
    {
        // The mock first, so telemetry.json is written with the port it took.
        _mock = new TelemetryMock(new TelemetryFlight());
        await _mock.StartAsync(_options.TelemetryPort, 0);
        _runs = new BenchRuns(this, _mock);
        Prepare();
        await StartPageAsync();
        if (!_options.NoApp)
            StartApp();
    }

    private void Prepare()
    {
        var marker = Path.Combine(Root, Marker);
        if (_options.Fresh && Directory.Exists(Root))
        {
            if (!File.Exists(marker))
                throw new InvalidOperationException(
                    $"{Root} exists but is not a bench folder (no {Marker} in it), so --fresh will not delete it.");
            StopOrphanApp();
            Directory.Delete(Root, recursive: true);
        }

        var isNew = !File.Exists(marker);
        Directory.CreateDirectory(Root);
        File.WriteAllText(marker, "Made by Quantum Wake's test bench (LogSim --bench). Safe to delete.");
        _state = ReadState();
        StopOrphanApp();

        _gameFiles = ResolveGameFiles();
        if (isNew)
        {
            if (_options.MyData)
                CopyMyData();
            WriteBackups();
            Inject(c =>
            {
                c.Begin();
                if (_options.Story.Equals("all", StringComparison.OrdinalIgnoreCase))
                    foreach (var name in ScenarioRunner.FocusedScenarioNames)
                        ScenarioRunner.RunBody(name, c);
                else if (!_options.Story.Equals("none", StringComparison.OrdinalIgnoreCase))
                    ScenarioRunner.RunBody(_options.Story, c);
                ScenarioRunner.Settle(c);
            }, append: false);
            _state = _state with { Here = "Port Tressler" };
            CopyBindings();
        }

        // Every start, not only the first: the ports may have changed, and the
        // point of the bench is that telemetry is already on when the app opens.
        Directory.CreateDirectory(Data);
        if (_options.MyMfdFrom is { } mine)
            CopyMyMfd(mine);
        File.WriteAllText(Path.Combine(Data, "telemetry.json"),
            JsonSerializer.Serialize(new { Enabled = true, Endpoint = TelemetryEndpoint }));
        if (!File.Exists(Path.Combine(Data, "setup-done")))
            File.WriteAllText(Path.Combine(Data, "setup-done"), DateTimeOffset.UtcNow.ToString("O"));
        SaveState();
    }

    private string? ResolveGameFiles()
    {
        if (string.Equals(_options.GameFiles, "none", StringComparison.OrdinalIgnoreCase))
            return null;
        if (_options.GameFiles is { } named)
            return File.Exists(Path.Combine(named, "Data.p4k")) ? named
                : throw new InvalidOperationException($"No Data.p4k in {named}.");
        var installed = GameInstallLocator.Discover()
            .FirstOrDefault(i => i.Channel.Equals("LIVE", StringComparison.OrdinalIgnoreCase) && File.Exists(Path.Combine(i.RootPath, "Data.p4k")))
            ?? GameInstallLocator.Discover().FirstOrDefault(i => File.Exists(Path.Combine(i.RootPath, "Data.p4k")));
        return installed?.RootPath;
    }

    /// <summary>The pilot's own bindings, so FLIGHT/POWER, the deck and voice show his keys rather than none.</summary>
    private void CopyBindings()
    {
        if (_gameFiles is null) return;
        var profile = Path.Combine("user", "client", "0", "Profiles", "default", "actionmaps.xml");
        var from = Path.Combine(_gameFiles, profile);
        if (File.Exists(from))
        {
            Directory.CreateDirectory(Path.GetDirectoryName(Path.Combine(Install, profile))!);
            File.Copy(from, Path.Combine(Install, profile), overwrite: true);
        }
        var mappings = Path.Combine(_gameFiles, "user", "client", "0", "controls", "mappings");
        if (Directory.Exists(mappings))
            CopyTree(mappings, Path.Combine(Install, "user", "client", "0", "controls", "mappings"), _ => true);
    }

    /// <summary>
    /// The pilot's data folder, minus what is the app's own machinery or would
    /// be rebuilt anyway: the session databases (keyed by install, so the fake
    /// one gets its own), the desktop shell's browser profile, and the text
    /// overlay's backups.
    /// </summary>
    private void CopyMyData()
    {
        var real = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Quantumwake");
        if (!Directory.Exists(real)) return;
        CopyTree(real, Data, relative =>
        {
            var top = relative.Split(Path.DirectorySeparatorChar)[0];
            return top is not ("WebView2" or "text-overlay-backup")
                && !(top.StartsWith("sessions", StringComparison.OrdinalIgnoreCase) && top.Contains(".db", StringComparison.OrdinalIgnoreCase));
        });
    }

    /// <summary>
    /// The pilot's own screens on the bench (1.2.121): "I want you to use my
    /// mfd data so I can see it". Which monitor each MFD panel sits on and
    /// where, its Cougar, the overlay's place and tabs, voice and the screen
    /// reader's switches, and the Cougar hand-over - settings only, so the
    /// bench's pretend evening shows on the pilot's real MFDs. Copied on every
    /// start, unlike <c>--my-data</c>, so a panel moved in the real app is
    /// where the bench puts it next time. Never <c>telemetry.json</c> (the
    /// bench's own endpoint) and never sessions.
    /// </summary>
    internal static readonly string[] MfdSetup =
    [
        "mfd.json", "overlay-layout.json", "overlay.json", "voice-commands.json", "live-screen.json",
        Path.Combine("controls", "cougars-handed-over.json"), Path.Combine("controls", "templates.json"),
    ];

    private void CopyMyMfd(string from)
    {
        if (!Directory.Exists(from)) return;
        foreach (var name in MfdSetup)
        {
            var source = Path.Combine(from, name);
            if (!File.Exists(source)) continue;
            var target = Path.Combine(Data, name);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            try { File.Copy(source, target, overwrite: true); }
            catch (IOException) { /* the app holds it; last start's copy stays */ }
        }
        var templates = Path.Combine(from, "controls", "templates");
        if (Directory.Exists(templates))
            CopyTree(templates, Path.Combine(Data, "controls", "templates"), _ => true);
    }

    private static void CopyTree(string from, string to, Func<string, bool> keep)
    {
        foreach (var file in Directory.EnumerateFiles(from, "*", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(from, file);
            if (!keep(relative)) continue;
            var target = Path.Combine(to, relative);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            try { File.Copy(file, target, overwrite: true); }
            catch (IOException) { /* a file the running app holds; it will be rebuilt */ }
        }
    }

    private void WriteBackups()
    {
        if (_options.Backups <= 0) return;
        var backups = Path.Combine(Install, "logbackups");
        Directory.CreateDirectory(backups);
        var options = new SimOptions { Handle = _handle, Geid = _geid, Build = _build };
        var calendar = new Random(1337);
        var day = DateTimeOffset.Now.Date.AddDays(-1);
        for (var i = 0; i < _options.Backups; i++)
        {
            var start = new DateTimeOffset(day, TimeSpan.Zero).AddHours(20).AddMinutes(calendar.Next(0, 90));
            var path = Path.Combine(backups, BackupName(start));
            using (var writer = new LogWriter(path))
                new Simulation(writer, options, start, 1337 + i).Run();
            File.SetLastWriteTime(path, start.LocalDateTime.AddHours(2));
            day = day.AddDays(-calendar.Next(1, 4));
        }
    }

    private string BackupName(DateTimeOffset start) =>
        $"Game Build({_build.Number}) {start.ToString("dd MMM yy", CultureInfo.InvariantCulture)} ({start:HH mm ss}).log";

    // ---------------- Game.log ----------------

    /// <summary>Writes a story so its clock ends now: once to time it, once for real.</summary>
    /// <returns>The lines written.</returns>
    internal int Inject(Action<ScenarioRunner.ScenarioContext> story, bool append = true)
    {
        lock (_logGate)
        {
            var probe = Path.Combine(Root, "timing.log");
            var origin = new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero);
            TimeSpan length;
            using (var writer = new LogWriter(probe))
            {
                var c = Context(writer, origin);
                story(c);
                length = c.Now - origin;
            }
            File.Delete(probe);

            var before = append && File.Exists(GameLog) ? CountLines(GameLog) : 0;
            using (var writer = new LogWriter(GameLog, append))
            {
                var c = Context(writer, DateTimeOffset.UtcNow - length);
                story(c);
                _state = _state with { Notifications = c.NotificationsSoFar, Flights = c.FlightsSoFar };
            }
            SaveState();
            return CountLines(GameLog) - before;
        }
    }

    private ScenarioRunner.ScenarioContext Context(LogWriter writer, DateTimeOffset start) =>
        new(writer, start, _handle, _geid, _build, _state.Notifications, _state.Flights);

    /// <summary>What the game does at launch: the old log goes to logbackups under its start time, and a new one begins.</summary>
    public void NewSession()
    {
        lock (_logGate)
        {
            if (File.Exists(GameLog))
            {
                var started = FirstStamp(GameLog) ?? File.GetCreationTimeUtc(GameLog);
                var target = Path.Combine(Install, "logbackups", BackupName(started));
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                File.Move(GameLog, target, overwrite: true);
            }
        }
        Inject(c => c.Begin(), append: false);
        _state = _state with { Here = "microTech LEO" };
        SaveState();
    }

    public string Here => _state.Here;

    public void Arrived(string name)
    {
        _state = _state with { Here = name };
        SaveState();
    }

    private static DateTimeOffset? FirstStamp(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        for (var i = 0; i < 50 && reader.ReadLine() is { } line; i++)
            if (line.StartsWith('<') && line.IndexOf('>') is > 1 and var end
                && DateTimeOffset.TryParse(line[1..end], CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out var at))
                return at;
        return null;
    }

    private static int CountLines(string path)
    {
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        var n = 0;
        while (reader.ReadLine() is not null) n++;
        return n;
    }

    public IReadOnlyList<string> Tail(string path, int lines)
    {
        if (!File.Exists(path)) return [];
        var keep = new Queue<string>();
        using var reader = new StreamReader(new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete));
        while (reader.ReadLine() is { } line)
        {
            keep.Enqueue(line);
            if (keep.Count > lines) keep.Dequeue();
        }
        return [.. keep];
    }

    // ---------------- the app ----------------

    /// <summary>
    /// The server build next to this one in the repository: Release, then
    /// Debug. The bench runs the server rather than hosting it so a rebuild
    /// only needs a restart of the app, not of the bench and its open page.
    /// </summary>
    private string? FindServer()
    {
        if (_options.ServerExe is { } named)
            return File.Exists(named) ? named : null;
        var exe = OperatingSystem.IsWindows() ? "Quantumwake.Server.exe" : "Quantumwake.Server";
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir is not null; dir = dir.Parent)
            foreach (var config in new[] { "Release", "Debug" })
            {
                var candidate = Path.Combine(dir.FullName, "src", "Quantumwake.Server", "bin", config, "net10.0", exe);
                if (File.Exists(candidate)) return candidate;
            }
        return null;
    }

    public void StartApp()
    {
        StopApp();
        _appProblem = null;
        if (FindServer() is not { } exe)
        {
            _appProblem = "No server build found. Run: dotnet build src\\Quantumwake.Server -c Release";
            return;
        }
        if (Answers(_options.AppPort))
        {
            _appProblem = $"Something already answers on {_options.AppPort}. Start the bench with --app-port <another>.";
            return;
        }

        var info = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            WorkingDirectory = Path.GetDirectoryName(exe)!,
        };
        info.ArgumentList.Add("--path");
        info.ArgumentList.Add(Install);
        info.ArgumentList.Add("--Port");
        info.ArgumentList.Add(_options.AppPort.ToString(CultureInfo.InvariantCulture));
        info.Environment["QUANTUMWAKE_DATA"] = Data;
        if (_gameFiles is not null)
            info.Environment["QUANTUMWAKE_GAME_FILES"] = _gameFiles;
        // The bench stands in for the game (1.2.108): the app counts it as
        // running and sends its key presses here, never to a window.
        info.Environment["QUANTUMWAKE_BENCH_GAME"] = PageUrl;
        // The bench feeds telemetry from its mock, so its app offers it even
        // when the build ships without (1.2.112).
        info.Environment[Quantumwake.Core.Telemetry.TelemetryFeature.EnvironmentVariable] = "on";

        File.WriteAllText(AppLog, $"{DateTimeOffset.Now:O} starting {exe}{Environment.NewLine}");
        var process = new Process { StartInfo = info, EnableRaisingEvents = true };
        var gate = new Lock();
        void Write(string? line)
        {
            if (line is null) return;
            lock (gate)
                try { File.AppendAllText(AppLog, line + Environment.NewLine); } catch (IOException) { }
        }
        process.OutputDataReceived += (_, e) => Write(e.Data);
        process.ErrorDataReceived += (_, e) => Write(e.Data);
        process.Start();
        process.BeginOutputReadLine();
        process.BeginErrorReadLine();
        _app = process;
        _state = _state with { AppPid = process.Id, AppStarted = process.StartTime.ToUniversalTime() };
        SaveState();
    }

    public void StopApp()
    {
        if (_app is { HasExited: false } running)
        {
            try { running.Kill(entireProcessTree: true); running.WaitForExit(5000); } catch (InvalidOperationException) { }
        }
        _app = null;
        _state = _state with { AppPid = null, AppStarted = null };
        SaveState();
    }

    /// <summary>
    /// A server an earlier bench left behind when it was closed hard. Only the
    /// one it recorded, by id and start time together, so a pid reused by
    /// anything else - the pilot's own copy included - is never touched.
    /// </summary>
    private void StopOrphanApp()
    {
        if (_state.AppPid is not { } pid || _state.AppStarted is not { } started) return;
        try
        {
            using var process = Process.GetProcessById(pid);
            if (process.ProcessName.StartsWith("Quantumwake.Server", StringComparison.OrdinalIgnoreCase)
                && Math.Abs((process.StartTime.ToUniversalTime() - started).TotalSeconds) < 2)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit(5000);
            }
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException or System.ComponentModel.Win32Exception) { }
        _state = _state with { AppPid = null, AppStarted = null };
    }

    private static bool Answers(int port)
    {
        try
        {
            using var probe = new TcpClient();
            return probe.ConnectAsync("127.0.0.1", port).Wait(TimeSpan.FromMilliseconds(300)) && probe.Connected;
        }
        catch { return false; }
    }

    private object AppStatus() => new
    {
        url = AppUrl,
        state = _appProblem is not null ? "problem"
            : _app is null ? "off"
            : _app.HasExited ? "exited"
            : Answers(_options.AppPort) ? "running" : "starting",
        problem = _appProblem,
        exitCode = _app is { HasExited: true } gone ? gone.ExitCode : (int?)null,
        log = Tail(AppLog, 12),
    };

    // ---------------- state file ----------------

    private BenchState ReadState()
    {
        try { return File.Exists(StatePath) ? JsonSerializer.Deserialize<BenchState>(File.ReadAllText(StatePath)) ?? new() : new(); }
        catch (JsonException) { return new(); }
    }

    private void SaveState() => File.WriteAllText(StatePath, JsonSerializer.Serialize(_state, Indented));

    // ---------------- the page and its endpoints ----------------

    private async Task StartPageAsync()
    {
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(k => k.Listen(IPAddress.Loopback, _options.BenchPort));
        var app = builder.Build();
        var mock = _mock!;
        var runs = _runs!;
        var presses = new BenchPresses(mock);
        // The game's action calls (1.3.57): offer every action the bench can
        // show, and let an OK move the ship exactly as the same key would.
        mock.Sdk.Know(BenchPresses.Modelled.Select(a => a.Split('/')).Select(p => new TriggerableAction(p[1], p[0], false)));
        mock.Sdk.Effect = (action, holdMs) => presses.Apply(new BenchPress(action, null, "through the game", (holdMs ?? 0) / 1000.0));

        app.MapGet("/", () => Results.Content(PageHtml(), "text/html; charset=utf-8"));
        app.MapGet("/status", () => Results.Ok(new
        {
            root = Root,
            install = Install,
            data = Data,
            gameFiles = _gameFiles,
            here = Here,
            app = AppStatus(),
            telemetry = new { endpoint = TelemetryEndpoint, frame = mock.Snapshot() },
            log = new { path = GameLog, lines = Tail(GameLog, 25) },
            run = runs.State(),
            presses = presses.Recent(),
        }));
        app.MapGet("/sdk", () => Results.Ok(mock.Sdk.Snapshot()));
        app.MapPost("/sdk", (SdkSetup setup) =>
        {
            if (setup.Force is { } f && f != GameSdk.NoAnswer && !Enum.TryParse<TriggerStatus>(f, out _))
                return Results.BadRequest(new { error = $"{f} is not an answer the game gives" });
            mock.Sdk.Setup = setup with { DelayMs = Math.Clamp(setup.DelayMs, 0, 10_000), DebounceMs = Math.Clamp(setup.DebounceMs, 0, 10_000) };
            return Results.Ok(mock.Sdk.Snapshot());
        });
        app.MapPost("/sdk/offer", (string action, bool on) =>
            mock.Sdk.Withdraw(action, !on) ? Results.Ok(mock.Sdk.Snapshot()) : Results.NotFound(new { error = $"{action} is not an action the bench knows" }));
        // Key presses from the app, which the bench takes in the game's place.
        app.MapPost("/game/press", (BenchPress press) => Results.Ok(new { effect = presses.Apply(press) }));
        app.MapGet("/catalogue", () => Results.Ok(new
        {
            scenarios = ScenarioCatalogue.All.Select(s => new { s.Name, s.Description, s.ExpectedFacts }),
            places = Fixtures.Locations.Select(l => new { id = l.Id, name = l.Name }),
            events = Quantumwake.Core.Telemetry.TelemetrySchema.Enums["GameEvent.GameEventType"].Skip(1),
        }));

        // Telemetry: the mock's own controls, reachable from this one page.
        app.MapPost("/tm/set", async (HttpRequest request) =>
        {
            var values = await JsonSerializer.DeserializeAsync<Dictionary<string, JsonElement>>(request.Body) ?? [];
            var nulls = values.Where(kv => kv.Value.ValueKind == JsonValueKind.Null).Select(kv => kv.Key).ToList();
            try
            {
                mock.Release(nulls);
                mock.Hold(values.Where(kv => kv.Value.ValueKind != JsonValueKind.Null).ToDictionary(kv => kv.Key, kv => Plain(kv.Value)));
            }
            catch (ArgumentException e) { return Results.BadRequest(new { error = e.Message }); }
            return Results.Ok(mock.Snapshot());
        });
        app.MapPost("/tm/clear", () => { mock.Clear(); return Results.Ok(mock.Snapshot()); });
        app.MapPost("/tm/event", (string type) => { mock.Event(type); return Results.Ok(mock.Snapshot()); });
        app.MapPost("/tm/world", (bool? inWorld) => { mock.World(inWorld); return Results.Ok(mock.Snapshot()); });
        app.MapPost("/tm/pause", () => { mock.Pause(true); return Results.Ok(mock.Snapshot()); });
        app.MapPost("/tm/resume", () => { mock.Pause(false); return Results.Ok(mock.Snapshot()); });
        app.MapPost("/tm/seek", (double seconds) => { mock.Seek(seconds); return Results.Ok(mock.Snapshot()); });
        app.MapPost("/tm/script", (string? replay) =>
        {
            try
            {
                mock.Script = string.IsNullOrWhiteSpace(replay) ? new TelemetryFlight() : new TelemetryReplay(replay.Trim('"'));
            }
            catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
            {
                return Results.BadRequest(new { error = e.Message });
            }
            return Results.Ok(mock.Snapshot());
        });

        // Game.log: each answers with how many lines went in.
        IResult Wrote(int lines) => Results.Ok(new { lines, tail = Tail(GameLog, 25) });
        app.MapPost("/log/scenario", (string name) =>
            ScenarioCatalogue.Find(name) is null ? Results.BadRequest(new { error = $"No scenario {name}." })
            : Wrote(Inject(c =>
            {
                if (name.Equals("all", StringComparison.OrdinalIgnoreCase))
                    foreach (var each in ScenarioRunner.FocusedScenarioNames) ScenarioRunner.RunBody(each, c);
                else ScenarioRunner.RunBody(name, c);
            })));
        app.MapPost("/log/location", (string id) =>
        {
            var lines = Inject(c => c.Location(id));
            Arrived(Fixtures.Locations.FirstOrDefault(l => l.Id == id).Name ?? id);
            return Wrote(lines);
        });
        app.MapPost("/log/jump", (string id) =>
        {
            var from = Here;
            var lines = Inject(c => c.Flight(id, id, from));
            Arrived(Fixtures.Locations.FirstOrDefault(l => l.Id == id).Name ?? id);
            return Wrote(lines);
        });
        app.MapPost("/log/notify", (string text) => Wrote(Inject(c => c.Notify(text))));
        app.MapPost("/log/leave", () => Wrote(Inject(c => c.End())));
        app.MapPost("/log/session", () => { NewSession(); return Wrote(CountLines(GameLog)); });
        app.MapPost("/log/raw", async (HttpRequest request) =>
        {
            using var reader = new StreamReader(request.Body);
            var text = await reader.ReadToEndAsync();
            var lines = text.Split('\n').Select(l => l.TrimEnd('\r')).Where(l => l.Length > 0).ToList();
            return Wrote(Inject(c =>
            {
                // A line with its own <stamp> goes in as it is; anything else is stamped now.
                foreach (var line in lines)
                    if (line.StartsWith('<')) c.Log.Raw(line); else c.Log.Line(c.Now, line);
            }));
        });

        // Scenario runs (1.2.89): a story played live, log and telemetry together.
        app.MapGet("/runs", () => Results.Ok(BenchRuns.All.Select(r => new
        {
            r.Name, r.Title, r.Description, r.Length,
            steps = r.Steps.Select(s => new { s.At, s.Title }),
        })));
        app.MapPost("/run/start", (string name, double? speed, bool? loop) =>
        {
            if (BenchRuns.Find(name) is not { } run)
                return Results.BadRequest(new { error = $"No run {name}." });
            runs.Start(run, speed ?? 1, loop ?? false);
            return Results.Ok(runs.State());
        });
        app.MapPost("/run/loop", (bool on) => { runs.Repeat(on); return Results.Ok(runs.State()); });
        app.MapPost("/run/pause", () => { runs.Pause(true); return Results.Ok(runs.State()); });
        app.MapPost("/run/resume", () => { runs.Pause(false); return Results.Ok(runs.State()); });
        app.MapPost("/run/speed", (double speed) => { runs.Speed(speed); return Results.Ok(runs.State()); });
        app.MapPost("/run/stop", () => { runs.Stop(); return Results.Ok(runs.State()); });

        app.MapPost("/app/restart", () => { StartApp(); return Results.Ok(AppStatus()); });
        app.MapPost("/app/stop", () => { StopApp(); return Results.Ok(AppStatus()); });

        await app.StartAsync();
        _page = app;
        PageUrl = app.Urls.First().Replace("localhost", "127.0.0.1").TrimEnd('/') + "/";
    }

    /// <summary>
    /// Read from beside the exe on every request, so editing bench.html in the
    /// build output shows on a reload. The copy compiled into nothing else.
    /// </summary>
    private static string PageHtml()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "bench.html");
        return File.Exists(path) ? File.ReadAllText(path) : "<p>bench.html is missing from the LogSim build output.</p>";
    }

    private static object Plain(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.True => true,
        JsonValueKind.False => false,
        JsonValueKind.Number => e.TryGetInt64(out var l) ? l : e.GetDouble(),
        _ => e.ToString(),
    };

    public async ValueTask DisposeAsync()
    {
        if (_runs is not null) await _runs.DisposeAsync();
        StopApp();
        if (_page is not null) await _page.DisposeAsync();
        if (_mock is not null) await _mock.DisposeAsync();
    }
}

/// <summary><c>--bench</c>: parses its options, starts a <see cref="Bench"/>, waits for Ctrl+C.</summary>
internal static class BenchCommand
{
    public static async Task<int> Run(string[] args)
    {
        string? Option(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }
        int Port(string name, int fallback) =>
            int.TryParse(Option(name), CultureInfo.InvariantCulture, out var p) ? p : fallback;

        if (args.Contains("--help") || args.Contains("-h"))
        {
            Console.WriteLine(Help);
            return 0;
        }

        var defaults = new BenchOptions();
        var options = new BenchOptions
        {
            Root = Option("--dir") is { } dir ? Path.GetFullPath(dir) : defaults.Root,
            Fresh = args.Contains("--fresh"),
            MyData = args.Contains("--my-data"),
            MyMfdFrom = args.Contains("--my-mfd")
                ? Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Quantumwake")
                : null,
            GameFiles = Option("--game-files"),
            AppPort = Port("--app-port", defaults.AppPort),
            BenchPort = Port("--bench-port", defaults.BenchPort),
            TelemetryPort = Port("--telemetry-port", defaults.TelemetryPort),
            ServerExe = Option("--server"),
            NoApp = args.Contains("--no-app"),
            Story = Option("--story") ?? defaults.Story,
            Backups = Port("--backups", defaults.Backups),
        };
        if (options.MyData && !options.Fresh && File.Exists(Path.Combine(options.Root, ".quantumwake-bench")))
            Console.WriteLine("Note: --my-data copies only into a new bench. Add --fresh to start over with your data.");

        await using var bench = new Bench(options);
        try
        {
            Console.WriteLine("Setting up the bench…");
            await bench.StartAsync();
        }
        catch (Exception e) when (e is InvalidOperationException or IOException)
        {
            Console.Error.WriteLine(e.Message);
            return 1;
        }

        Console.WriteLine($"""

            Quantum Wake test bench
              bench page  {bench.PageUrl}   <- open this
              app         {bench.AppUrl}   (sandboxed copy, its own data)
              telemetry   {bench.TelemetryEndpoint}   (stand-in for the game's 2942)
              folder      {bench.Root}

            Your own install and data are not touched. Ctrl+C stops the bench and its app.
            """);

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
        try { await Task.Delay(Timeout.Infinite, stop.Token); }
        catch (OperationCanceledException) { }
        Console.WriteLine("Stopping…");
        return 0;
    }

    private const string Help = """
        Quantum Wake test bench - the app against a pretend game, driven from a web page.

          --fresh             Start over: delete the bench folder (only if the bench made it)
          --my-data           Copy your data folder (jobs, settings, caches) into a new bench
          --my-mfd            Copy your MFD, overlay and voice settings in on every start, so
                              the bench shows on your own MFD screens (sessions never)
          --game-files <dir>  Channel folder whose Data.p4k gives real names (default: your
                              installed game, read only); "none" for raw ids
          --story <name>      What the first session holds (default: all; none; or a scenario)
          --backups <n>       Earlier sessions to generate (default: 10)
          --dir <folder>      Where the bench lives (default: %TEMP%\QuantumwakeBench)
          --app-port <n>      The sandboxed app (default: 31338)
          --bench-port <n>    This page (default: 31339)
          --telemetry-port <n> The telemetry stand-in (default: 2952, so the game can run too)
          --server <exe>      A specific Quantumwake.Server build (default: the repo's newest)
          --no-app            Fake game only; start the app yourself

        Everything the page does is plain HTTP, so it can be scripted too:
          curl -X POST "http://127.0.0.1:31339/log/scenario?name=contract-complete"
          curl -X POST "http://127.0.0.1:31339/run/start?name=combat-sortie&speed=10"
          curl -X POST "http://127.0.0.1:31339/run/start?name=busy-evening&speed=4&loop=true"
          curl -X POST http://127.0.0.1:31339/tm/set -d "{\"vehicle.state.flight.state.gear\":\"RETRACTED\"}"
        """;
}
