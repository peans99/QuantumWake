using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.StaticFiles;
using Microsoft.Extensions.FileProviders;
using Quantumwake.Core.GameData;
using Quantumwake.Core.Logging;
using Quantumwake.Core.State;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>
/// Builds the Quantum Wake web server.
/// </summary>
/// <remarks>
/// Separated from the entry point so the same server can be started two ways:
/// as its own process, and in-process by the overlay shell, which is what lets
/// the whole application ship as a single executable rather than one binary
/// launching another.
/// </remarks>
public static partial class ServerHost
{
    /// <summary>Streamed hours before the balance's rate leads over trading alone (1.3.83).</summary>
    private const double BalanceLeads = 0.5;

    /// <summary>
    /// Configures the server without starting it. Call <c>Run</c> to block, or
    /// <c>StartAsync</c> to run it alongside a UI.
    /// </summary>
    /// <param name="screen">
    /// How to read a screenshot, and what the pilot last copied. Supplied by
    /// the overlay, which is a desktop app and can do both; null when the
    /// server is run on its own, and the screen endpoints then say so rather
    /// than failing.
    /// </param>
    /// <param name="capture">
    /// How to copy the game window for live reading. Supplied by the overlay on
    /// Windows; null otherwise, and the live switch then says it is unavailable.
    /// </param>
    /// <param name="voice">Speaks combat callouts; supplied by the overlay on Windows, null otherwise.</param>
    /// <param name="listener">Hears voice commands; supplied by the overlay on Windows, null otherwise.</param>
    /// <param name="keyboard">Presses a voice command's key in the game; supplied by the overlay on Windows, null otherwise.</param>
    public static WebApplication Build(
        string[] args,
        IScreenReader? screen = null,
        IClipboardReader? clipboard = null,
        IJoystickReader? joysticks = null,
        IGameScreenCapture? capture = null,
        ICalloutVoice? voice = null,
        ISpeechListener? listener = null,
        IGameKeyboard? keyboard = null)
    {

        // Quantumwake server.
        //
        // Serves one web UI to three consumers: a browser on a second screen, the
        // WebView2 control inside the overlay shell, and (later) remote clients in
        // server mode. REST answers historical queries; SignalR pushes the live view.

        // Before anything reads a path: --data moves every cache, digest, job
        // and setting somewhere else, which is what makes a genuinely fresh
        // first run testable without disturbing the real one.
        Core.AppPaths.UseFromArguments(args);
        DiagnosticTrace.Start("server host");

        // Whether this data folder was in use before this process touched it,
        // decided here because everything below starts writing to it - the
        // database appears within seconds of the first scan, so asking later
        // would call every install established, new ones included.
        var establishedInstall =
            Directory.Exists(Core.AppPaths.Root)
            && Directory.EnumerateFileSystemEntries(Core.AppPaths.Root).Any();

        // The content root is the executable's folder, not the working directory.
        // The default configuration watches appsettings*.json for changes, and on
        // Linux that watch is an inotify walk of the whole content root: started
        // from `/` on the Fedora test machine it registered 49,829 watches (the
        // account's limit is 103,570), and a home folder with a Steam library
        // under it can run out. The folder beside the binary holds a handful of
        // files, so the walk is nothing, and that is where appsettings.json is
        // copied to by a development build anyway.
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions
        {
            Args = args,
            ContentRootPath = AppContext.BaseDirectory,
        });

        var install = ResolveInstall(args, builder.Configuration);

        // A folder named on the command line or in the settings file beats the
        // remembered one, so switching channel from the page cannot take.
        var installPinned = Array.IndexOf(args, "--path") >= 0
            || !string.IsNullOrWhiteSpace(builder.Configuration["InstallPath"]);
        DiagnosticTrace.Mark("server", install is null ? "No game install resolved." : "Game install resolved.");

        // Scope the cache to the install, so a PTU channel or a simulated install never
        // blends its sessions into the LIVE totals.
        var database = builder.Configuration["Database"]
            ?? SessionStore.DatabasePathFor(install?.RootPath);

        var library = new LogLibrary(database);

        builder.Services.AddSingleton(library);

        // The wipe is read before anything asks the library a question, so no
        // page can render pre-wipe totals in the moment before it is applied.
        var wipes = new WipeStore();
        builder.Services.AddSingleton(wipes);
        library.Wipe = wipes.Current;


        // Only when there is one. Registering a null instance throws
        // "Value cannot be null. (Parameter 'implementationInstance')" out of
        // the container - which is how a missing install used to take the
        // whole dashboard down instead of showing the page that explains it.
        if (install is not null)
            builder.Services.AddSingleton(install);
        builder.Services.AddSignalR();
        builder.Services.AddSingleton(new ModelLibrary(install));
        builder.Services.AddSingleton<ScanStatus>();
        builder.Services.AddSingleton<ActivityBoard>();
        // Ship classes the log says streamed in lately: a clue the combat
        // watch weighs an UNKNOWN target with. Memory only.
        builder.Services.AddSingleton<NearbyHulls>();
        builder.Services.AddSingleton<LiveSessionService>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<LiveSessionService>());

        // Every outbound request in the application shares this client: the
        // opt-in community-dataset download, the update check, and the
        // StarStrings release check and download. All of them happen on a
        // click, none of them carry an identifier.
        builder.Services.AddHttpClient("community", client =>
        {
            client.Timeout = TimeSpan.FromSeconds(30);
            client.DefaultRequestHeaders.UserAgent.ParseAdd("QuantumWake");
        });

        // The overlay shell attaches to this after startup; under the bare
        // server it stays unattached and the endpoints report unavailable.
        builder.Services.AddSingleton<OverlayBridge>();
        // The cockpit display's window (1.4.18), the same way and separately.
        builder.Services.AddSingleton<DisplayBridge>();

        // UEX price integration, opt-in in both directions.
        builder.Services.AddSingleton<UexData>();
        builder.Services.AddSingleton<UexFeeds>();
        builder.Services.AddSingleton<JobStore>();
        builder.Services.AddSingleton<ChecklistStore>();
        builder.Services.AddSingleton<TripStore>();
        builder.Services.AddSingleton<ReconStore>();
        builder.Services.AddSingleton<TradeRunStore>();
        builder.Services.AddSingleton<MapNoteStore>();
        builder.Services.AddSingleton<ShardNoteStore>();
        builder.Services.AddSingleton<BuildStore>();
        builder.Services.AddSingleton<PartPictures>();
        builder.Services.AddSingleton<TombstoneStore>();
        builder.Services.AddSingleton<BackupBuilder>();
        builder.Services.AddSingleton<RestoreService>();
        builder.Services.AddSingleton<RunSettingsStore>();
        builder.Services.AddSingleton<CrewStore>();
        builder.Services.AddSingleton<SetupStore>();
        builder.Services.AddSingleton<LanguageStore>();
        builder.Services.AddSingleton<EventTrackStore>();
        builder.Services.AddSingleton<ScreenSettingsStore>();
        builder.Services.AddSingleton<ScreenReadingStore>();

        // A host that brought no screen reader gets the one that runs anywhere:
        // the Linux server, and a Windows machine whose OCR has no English.
        // Its models are fetched on first use, which the screen settings say.
        screen ??= new Quantumwake.Ocr.Onnx.OnnxScreenReader();

        // The same for the clipboard, where Linux has a command for it.
        if (clipboard is null && LinuxClipboardReader.Available)
            clipboard = new LinuxClipboardReader();

        // The target panel reads with ONNX when its models are already on
        // disk, whichever engine reads everything else. On the 2026-11-05
        // recording Windows' engine read the boxed HUD's labels on no frame
        // and named a Vanduul fighter on two of sixty; ONNX found the panel
        // on 109 of 137 frames. Only when present: this never starts the
        // 14 MB download, which stays the screen settings' business.
        var panelOnnx = screen as Quantumwake.Ocr.Onnx.OnnxScreenReader ?? new Quantumwake.Ocr.Onnx.OnnxScreenReader();

        // Built by hand rather than resolved, because the two readers come from
        // the host and may not exist at all.
        builder.Services.AddSingleton(sp =>
            new ScreenInsightService(
                sp.GetRequiredService<LogLibrary>(),
                sp.GetRequiredService<ScreenReadingStore>(),
                screen, clipboard,
                () => panelOnnx.Ready ? panelOnnx : null,
                sp.GetRequiredService<TelemetryService>().Fresh,
                sp.GetRequiredService<TelemetryWalletStore>()));

        // Reads each screenshot as it lands, while the pilot has asked for that.
        // Idle otherwise: it checks the setting, not the folder.
        builder.Services.AddHostedService<ScreenWatchService>();

        // Reads the game's screen while the pilot said yes when asked. Its own
        // answer, so screenshot reading being on never turns this on.
        builder.Services.AddSingleton<LiveScreenStore>();
        // A demo: recorded frames stand in for the game window, on purpose
        // only - a command-line switch or an environment variable, never a
        // setting. The live answer still has to be yes.
        if (ReplayGameCapture.From(builder.Configuration["Replay"] ?? Environment.GetEnvironmentVariable("QUANTUMWAKE_REPLAY")) is { } replay)
        {
            capture = replay;
            Console.WriteLine($"Replaying {replay.Count} recorded frames in place of the game window.");
        }
        if (capture is not null) builder.Services.AddSingleton(capture);
        // Every line goes through HeardVoice so the MFD can show what was said.
        // Registered as the voice only when there is one: a copy without
        // speech must still say CanSpeak false.
        var heard = voice as HeardVoice ?? new HeardVoice(voice);
        builder.Services.AddSingleton(heard);
        if (voice is not null) builder.Services.AddSingleton<ICalloutVoice>(heard);
        builder.Services.AddSingleton(new CombatLog(Core.AppPaths.In("combat")));
        builder.Services.AddSingleton(new RockLog(Core.AppPaths.In("rocks")));
        builder.Services.AddSingleton(_ => new PowerScreenStore());
        builder.Services.AddSingleton<LiveScreenService>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<LiveScreenService>());

        // Voice commands: its own switch, off until turned on, and the only
        // part of the app that presses keys in the game.
        builder.Services.AddSingleton<VoiceCommandStore>();
        builder.Services.AddSingleton<McpSettingsStore>();
        builder.Services.AddSingleton<McpCallLog>();
        if (listener is not null) builder.Services.AddSingleton(listener);
        // Under the test bench no key goes to Windows, whoever supplied a
        // keyboard: the press goes to the bench as an action (1.2.108).
        if (BenchGame.Url is { } bench)
        {
            keyboard = new BenchGameKeyboard(bench);
            Console.WriteLine($"The test bench at {bench} stands in for the game: key presses go to it, never to a window.");
        }
        if (keyboard is not null) builder.Services.AddSingleton(keyboard);
        // The one way a press reaches the game, whatever it was pressed on.
        builder.Services.AddSingleton<GamePress>();
        builder.Services.AddSingleton<HeldKeys>();
        builder.Services.AddSingleton<VoiceCommandService>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<VoiceCommandService>());
        // Marking a spot in one press (1.4.63): types /showlocation through the
        // same keyboard, so the same rule - only while the game is in front.
        builder.Services.AddSingleton<LocationMarker>();
        // The game's telemetry stream (1.2.71): its own switch, off until turned
        // on, reading only from this machine. docs/telemetry.md.
        builder.Services.AddSingleton<TelemetryStore>();
        builder.Services.AddSingleton(_ => new TelemetryRecorder());
        builder.Services.AddSingleton(_ => new TelemetryLogbook());
        builder.Services.AddSingleton<TelemetryService>();
        builder.Services.AddHostedService(sp => sp.GetRequiredService<TelemetryService>());
        // 5.0's game actions (1.3.52): the list the game will run for us and
        // the trigger, on short calls of their own. docs/plan-streamdeck.md.
        builder.Services.AddSingleton<TelemetryActionService>();
        builder.Services.AddSingleton<GameRoute>();
        builder.Services.AddHostedService<GameListWatch>();
        builder.Services.AddHostedService<MemoryTidy>();
        builder.Services.AddSingleton<StreamDeckLive>();
        builder.Services.AddHostedService<TelemetryCalloutService>();
        builder.Services.AddSingleton<TelemetryWalletStore>();
        builder.Services.AddHostedService<TelemetryWalletService>();

        // The keybinding profile, kept whenever the game rewrites it, and the
        // stick pictures the Controls page draws bindings on.
        // Per channel: PTU's profile is its own, and kept in LIVE's history it
        // would read as a change every time the other one was played.
        var channelFolder = Core.AppPaths.ForChannel(install?.RootPath);
        builder.Services.AddSingleton(new ControlsStore(Path.Combine(channelFolder, "controls", "backups")));
        // The Cougar bindings handed to the app, so they can be given back.
        builder.Services.AddSingleton(new CougarHandoverStore(Path.Combine(channelFolder, "controls", "cougars-handed-over.json")));
        builder.Services.AddSingleton(new GameRunsKeysStore(Path.Combine(channelFolder, "controls", "game-runs-keys.json")));
        // What Follow the action did (1.2.141): one pilot's frames, whichever channel.
        builder.Services.AddSingleton(new MfdFollowLog(Core.AppPaths.In("mfd-follow.jsonl")));
        // The sticks as Windows sees them, from the host; the bare server has none.
        builder.Services.AddSingleton<IJoystickReader>(joysticks ?? new NoJoysticks());
        builder.Services.AddSingleton<JoystickTemplates>();
        builder.Services.AddSingleton<ControlsDismissals>();
        builder.Services.AddHostedService<ControlsWatchService>();
        builder.Services.AddSingleton<KitStore>();
        builder.Services.AddSingleton<ExportBuilder>();
        builder.Services.AddSingleton<ImportStore>();
        builder.Services.AddSingleton<UpdateStore>();
        builder.Services.AddSingleton<UpdateCheck>();
        builder.Services.AddSingleton<ShellBridge>();
        builder.Services.AddSingleton<SelfUpdate>();

        // Prices are the one dataset here with a shelf life, so they are the one
        // thing allowed to refetch themselves - and only once asked.
        builder.Services.AddSingleton<TradeDataStore>();
        builder.Services.AddHostedService<TradeDataRefresh>();

        // MrKraken's StarStrings, installed on request. The only thing in the
        // app that writes outside its own data folder.
        builder.Services.AddSingleton<StarStringsStore>();
        builder.Services.AddSingleton<StarStrings>();
        // Per channel, because the record is what knows how to take the marks
        // out again: installing on PTU over LIVE's record would strand LIVE's.
        builder.Services.AddSingleton(new TextOverlayStore(channelFolder));
        builder.Services.AddSingleton<ItemLabelStore>();
        builder.Services.AddSingleton<GoalStore>();
        builder.Services.AddSingleton<MiningLogStore>();
        builder.Services.AddSingleton<RefineryCollectedStore>();
        builder.Services.AddSingleton<GameDataStatus>();
        builder.Services.AddSingleton<TextOverlayService>();



        builder.Services.AddSingleton<OverlayLayoutStore>();
        builder.Services.AddSingleton<NowLayoutStore>();
        builder.Services.AddSingleton<ActionLayoutStore>();
        builder.Services.AddSingleton<DisplayLayoutStore>();

        builder.Services.ConfigureHttpJsonOptions(options =>
        {
            options.SerializerOptions.PropertyNamingPolicy = JsonNamingPolicy.CamelCase;
            options.SerializerOptions.DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull;
            options.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
        });

        // Bind to loopback unless explicitly opened up. Standalone mode is local-only;
        // exposing the dashboard to the LAN (for a tablet as second screen) is opt-in.
        var port = builder.Configuration.GetValue("Port", 31337);
        // Or the pilot's own switch on the Actions page (1.3.77): the desktop
        // app had no -Lan, so a tablet had nothing to connect to.
        var tablets = new TabletPairingStore();
        builder.Services.AddSingleton(tablets);
        var lan = builder.Configuration.GetValue<bool>("Lan") || tablets.Current.Network;
        builder.WebHost.UseUrls($"http://{(lan ? "0.0.0.0" : "127.0.0.1")}:{port}");

        var app = builder.Build();
        // The browser on this machine will lend its loopback address to any
        // page it is showing, so a request arriving over loopback still has to
        // prove it was made *for* this app: a Host naming another site is DNS
        // rebinding, and a write declaring a foreign Origin is another page's
        // form. Requests from other machines fall through to the LAN guard
        // below, whose read-only rule already says everything there is to say.
        app.Use(async (context, next) =>
        {
            var remote = context.Connection.RemoteIpAddress;
            var here = remote is null || IPAddress.IsLoopback(remote);

            string? origin = context.Request.Headers.Origin;
            string? fetchSite = context.Request.Headers["Sec-Fetch-Site"];

            if (!OriginGuard.HeavyForAnotherSite(context.Request.Path.Value ?? "/", fetchSite)
                && (!here || OriginGuard.Allows(context.Request.Method, context.Request.Host.Host, origin)))
            {
                await next();
                return;
            }

            context.Response.StatusCode = StatusCodes.Status403Forbidden;
            await context.Response.WriteAsJsonAsync(new { message = OriginGuard.Refusal });
        });


        // Opening the dashboard to the LAN opens the API with it, and neither
        // has a login - so from off this machine it is read-only.
        //
        // The point of -Lan is a tablet showing the dashboard, which needs reads
        // and the live feed and nothing else. Everything that changes something
        // is a POST: storing UEX credentials, installing StarStrings into the
        // game directory, moving the wipe line, forcing a rescan. None of that
        // should be reachable by anyone who joins the same wifi.
        //
        // GET, HEAD and OPTIONS pass, as does the SignalR hub - LiveHub declares
        // no callable methods, so it only ever broadcasts outwards. Requests
        // from this machine are untouched, so the app itself is unaffected.
        if (lan)
        {
            app.Use(async (context, next) =>
            {
                var remote = context.Connection.RemoteIpAddress;
                var here = remote is null || IPAddress.IsLoopback(remote);

                if (!here && !LanGuard.NamesThisMachine(context.Request.Host.Host, Environment.MachineName))
                {
                    context.Response.StatusCode = StatusCodes.Status403Forbidden;
                    await context.Response.WriteAsJsonAsync(new { message = LanGuard.WrongName });
                    return;
                }

                if (here || TabletEndpoints.AllowsFromElsewhere(context, tablets))
                {
                    await next();
                    return;
                }

                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await context.Response.WriteAsJsonAsync(new { message = LanGuard.Refusal });
            });

            app.Logger.LogWarning(
                "Listening on every interface (-Lan). Anyone on this network can read your "
                + "history; changing anything still requires this machine.");
        }

        // The web UI lives outside the project so the overlay and the browser load the
        // exact same files.
        var webRoot = ResolveWebRoot();
        if (webRoot is not null)
        {
            var files = new PhysicalFileProvider(webRoot);
            app.UseDefaultFiles(new DefaultFilesOptions { FileProvider = files });

            app.UseStaticFiles(new StaticFileOptions
            {
                FileProvider = files,
                OnPrepareResponse = MustRevalidate,
            });
        }
        else if (EmbeddedWeb.HasFiles)
        {
            // Single-file build: no directory sits beside the executable, so the
            // UI is served out of the assembly instead.
            EmbeddedWeb.Map(app);
        }

        app.MapHub<LiveHub>("/hub/live");

        // Without this the browser applies its own guess at how long a file
        // stays fresh, and an update arrives half-applied: the version number
        // comes from the API and reads new, while the page around it is the old
        // stylesheet and the old script. Reported as "I updated and the map has
        // not changed", and the only cure was knowing to press Ctrl+F5.
        //
        // no-cache does not mean "do not cache" - it means "ask first". The tag
        // is still sent, the answer is still 304, and the whole conversation is
        // a loopback round trip. Correctness is worth a millisecond.
        static void MustRevalidate(StaticFileResponseContext context) =>
            context.Context.Response.Headers.CacheControl = "no-cache";

        app.MapGet("/api/install", (LogLibrary lib) => install is null
            ? Results.NotFound(new { message = "No Star Citizen install found." })
            : Results.Ok(new
            {
                channel = install.Channel,
                root = install.RootPath,
                hasGameLog = install.HasGameLog,
                backups = install.BackupLogs().Count,
                names = new
                {
                    loaded = lib.Names.IsLoaded,
                    items = lib.Names.ItemCount,
                    vehicles = lib.Names.VehicleCount,
                    places = lib.Names.PlaceCount
                }
            }));

        // Pointing the app at a folder by hand, for when no amount of
        // scanning finds one. Takes effect on the next start, because the
        // install is resolved once and everything downstream holds it.
        app.MapGet("/api/install/path", () => new
        {
            saved = InstallPathStore.Load(),
            detected = GameInstallLocator.Discover().Select(i => new { i.Channel, i.RootPath }),
            fromLauncher = GameInstallLocator.FromLauncherLog().Select(i => new { i.Channel, i.RootPath }),

            // What was searched, so the page can say so instead of claiming
            // every drive was: on Linux there are no drives, only prefixes.
            windows = OperatingSystem.IsWindows(),
            prefixes = OperatingSystem.IsWindows() ? [] : GameInstallLocator.WinePrefixes()
        });

        app.MapPost("/api/install/path", (InstallPathRequest body) =>
        {
            if (string.IsNullOrWhiteSpace(body.Path))
            {
                InstallPathStore.Save(null);
                return Results.Ok(new { cleared = true });
            }

            var resolved = InstallPathStore.Save(body.Path);

            return resolved is null
                ? Results.BadRequest(new
                {
                    // Two whole sentences rather than a shared stem, so each
                    // stays one catalogue key the dashboard can translate.
                    message = OperatingSystem.IsWindows()
                        ? "No Star Citizen logs there. Pick the folder holding Game.log "
                            + "or its parent - usually ...\\StarCitizen\\LIVE."
                        : "No Star Citizen logs there. Pick the folder holding Game.log, its parent, "
                            + "or the Wine prefix itself - usually something ending in StarCitizen/LIVE under drive_c."
                })
                : Results.Ok(new { resolved.Channel, resolved.RootPath, restartNeeded = true });
        });

        // First-run marker: the dashboard shows its setup screen until this
        // file exists. A file rather than a database row so wiping the cache
        // to rescan does not resurrect the wizard.
        var setupPath = Core.AppPaths.In("setup-done");

        app.MapGet("/api/setup", () =>
        {
            if (File.Exists(setupPath))
                return new { done = true };

            // A folder that was already in use is not a first flight. The
            // marker arrived with the wizard, so without this every existing
            // user is greeted by "reading your logs for the first time" over a
            // dashboard full of their own history. Writing the marker settles
            // it rather than re-deciding on every start.
            if (!establishedInstall)
                return new { done = false };

            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(setupPath)!);
                File.WriteAllText(setupPath, DateTimeOffset.UtcNow.ToString("O"));
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException)
            {
                // Failing to write it only costs one more check next time.
            }

            return new { done = true };
        });

        app.MapPost("/api/setup/done", () =>
        {
            Directory.CreateDirectory(Path.GetDirectoryName(setupPath)!);
            File.WriteAllText(setupPath, DateTimeOffset.UtcNow.ToString("O"));
            return Results.Ok(new { done = true });
        });

        // The community dataset: commodity names for the resource ids the game
        // logs but never explains. Enabling it performs the application's one
        // and only outbound request - a single file, fetched on the user's
        // explicit click, cached locally. See CommunityData for the reasoning.
        app.MapGet("/api/community", (LogLibrary lib) =>
        {
            // The dump the files came from against the build the logs are on.
            // Both numbers are already to hand - scunpacked stamps its commit,
            // the log header names its build - so the page can say the dataset
            // predates the patch without asking the network anything.
            // The number only: a log's build tag carries the file's own date and
            // time as well, which is noise in a sentence about versions.
            var playing = CommunityData.BuildIn(PlayedBuild(lib));
            var dumped = lib.Community.DumpBuild;

            return new
            {
                enabled = lib.Community.IsEnabled,
                commodities = lib.Community.Count,
                fetchedAt = lib.Community.FetchedAt,
                dump = lib.Community.Dump,
                playing,
                behind = lib.Community.IsEnabled
                         && playing is not null
                         && dumped is not null
                         && !playing.Equals(dumped, StringComparison.Ordinal),
                source = CommunityData.CommoditiesUrl
            };
        });

        app.MapPost("/api/community/enable", async (LogLibrary lib, IHttpClientFactory httpFactory, ActivityBoard board) =>
        {
            using var job = board.Track("community");
            try
            {
                var count = await lib.Community.EnableAsync(httpFactory.CreateClient("community"));
                return Results.Ok(new { enabled = true, commodities = count });
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidDataException)
            {
                return Results.Problem(
                    title: "The community dataset could not be fetched.",
                    detail: e.Message,
                    statusCode: 502);
            }
        });

        app.MapPost("/api/community/disable", (LogLibrary lib) =>
        {
            lib.Community.Disable();
            return Results.Ok(new { enabled = false });
        });

        // The in-game overlay, controllable from the dashboard when the server
        // is hosted inside QuantumWake.exe. The bare server has no window, so
        // these report unavailable rather than pretending.
        app.MapGet("/api/overlay", (OverlayBridge overlay) => new
        {
            available = overlay.Available,
            visible = overlay.Visible
        });

        app.MapPost("/api/overlay", (OverlayBridge overlay, bool visible) =>
            overlay.TrySet(visible)
                ? Results.Ok(new { available = true, visible })
                : Results.Conflict(new
                {
                    message = "No overlay in this process - the dashboard is running under the bare server."
                }));

        // The cockpit's desktop windows (1.4.18). The page itself is
        // /display.html and needs none of this; these only open and close the
        // app's own window round it, and say whether there is one to open.
        app.MapGet("/api/display", (DisplayBridge display) => new
        {
            available = display.Available,
            visible = display.Visible,
            pinned = display.Pinned,
            // Never on yet: Settings sends the pilot to the page that asks how.
            fresh = display.Widgets?.State().Fresh ?? false,
            page = "/display.html"
        });

        app.MapPost("/api/display/pin", (DisplayBridge display, bool pinned) =>
            display.TryPin(pinned)
                ? Results.Ok(new { pinned })
                : Results.Conflict(new { message = "The Cockpit is not on, so there is nothing to pin." }));

        app.MapPost("/api/display", (DisplayBridge display, bool visible) =>
            display.TrySet(visible)
                ? Results.Ok(new { available = true, visible })
                : Results.Conflict(new
                {
                    message = "No display window in this process - the dashboard is running under the bare server. /display.html still opens in a browser."
                }));

        // The display's windows one by one, and the named sets of them. Every
        // change answers with the whole state, so a page never has to work out
        // what the shell made of it. "window-layouts", because
        // /api/display/layouts was already the modules inside the page.
        IResult Widgets(DisplayBridge display, Func<IDisplayWidgets, DisplayWidgetRefusal?> ask)
        {
            if (display.Widgets is not { } shell)
                return Results.Conflict(new { message = "No display windows in this process - the dashboard is running under the bare server." });
            return ask(shell) switch
            {
                null => Results.Ok(shell.State()),
                { Missing: true } gone => Results.NotFound(new { message = gone.Message }),
                { Taken: true } taken => Results.Conflict(new { message = taken.Message, taken = true }),
                var refused => Results.BadRequest(new { message = refused.Message })
            };
        }

        app.MapGet("/api/display/widgets", (DisplayBridge display) => display.Widgets?.State() ?? DisplayWidgetsState.None);

        app.MapPost("/api/display/widgets", (DisplayBridge display, DisplayWidgetChange? body) =>
            Widgets(display, shell => shell.Add(body ?? new())));

        app.MapPost("/api/display/widgets/{id}", (DisplayBridge display, string id, DisplayWidgetChange? body) =>
            Widgets(display, shell => shell.Update(id, body ?? new())));

        app.MapDelete("/api/display/widgets/{id}", (DisplayBridge display, string id) =>
            Widgets(display, shell => shell.Remove(id)));

        app.MapPost("/api/display/hide", (DisplayBridge display, bool hidden) =>
            Widgets(display, shell => shell.Hide(hidden)));

        app.MapPost("/api/display/window-layouts/switch", (DisplayBridge display, DisplayWindowLayoutBody? body) =>
            Widgets(display, shell => shell.SwitchLayout(body?.Name)));

        app.MapPost("/api/display/window-layouts/save", (DisplayBridge display, DisplayWindowLayoutBody? body) =>
            Widgets(display, shell => shell.SaveLayout(body?.Name)));

        app.MapPost("/api/display/window-layouts/delete", (DisplayBridge display, DisplayWindowLayoutBody? body) =>
            Widgets(display, shell => shell.DeleteLayout(body?.Name)));

        app.MapPost("/api/display/window-layouts/starter", (DisplayBridge display, DisplayStarterBody? body) =>
            Widgets(display, shell => shell.ApplyStarter(body ?? new(null))));

        // One big cockpit, or the same broken apart into separate widgets.
        app.MapPost("/api/display/shape", (DisplayBridge display, DisplayShapeBody? body) =>
            Widgets(display, shell => shell.SetShape(body?.Shape)));

        // MFD setup lives in the tray app, which alone can see the monitors and
        // the USB frames; the dashboard can only ask it to open. The bare
        // server has no tray, and says so.
        app.MapPost("/api/mfd/setup", (ShellBridge shell) =>
            shell.TryOpenMfdSetup()
                ? Results.Ok(new { opened = true })
                : Results.Conflict(new
                {
                    message = "MFD setup opens from the Quantum Wake app, and the dashboard is running under the bare server."
                }));

        // Follow the action's own record (1.2.141): each frame posts what it
        // did, and MFD setup shows the last week and month beside the ticks
        // that change it. Nothing leaves the machine.
        app.MapPost("/api/mfd/follow-log", (MfdFollowBody body, MfdFollowLog log) =>
            log.Add(new MfdFollowEntry(DateTimeOffset.UtcNow, body.Frame ?? "", body.Kind ?? "", body.Reason, body.Page, body.Read))
                ? Results.Ok(new { kept = true })
                : Results.BadRequest(new { error = "Not a follow entry this version keeps." }));
        app.MapGet("/api/mfd/follow-log", (MfdFollowLog log) =>
        {
            var all = log.Read();
            var now = DateTimeOffset.UtcNow;
            return Results.Ok(new { week = MfdFollowLog.Summarise(all, now, 7), month = MfdFollowLog.Summarise(all, now, 30) });
        });

        // What the widget shows. Read by the overlay itself on every load, so
        // a change made in the dashboard reaches the other window.
        app.MapGet("/api/overlay/layout", (OverlayLayoutStore layout) => new
        {
            current = layout.Current,
            tabs = OverlayLayout.SelectableTabs,
            cards = OverlayLayout.SelectableCards,
            reloadToken = layout.ReloadToken
        });

        app.MapPost("/api/overlay/layout", (OverlayLayoutStore store, OverlayLayout body) =>
            Results.Ok(store.Save(body)));

        // The Now page's saved layouts (1.4.13): kept here so one made at the
        // desk is there on a second screen or a tablet. The page posts the
        // whole list; which one a screen shows stays in that screen's browser.
        app.MapGet("/api/now/layouts", (NowLayoutStore store) => new { layouts = store.Layouts, situations = NowLayoutStore.Situations });

        app.MapPost("/api/now/layouts", (NowLayoutStore store, NowLayoutsBody? body) =>
            Results.Ok(new { layouts = store.Save(body?.Layouts) }));

        // The Actions page's own grids (1.4.26), kept for the same reason as the
        // Now layouts. A tablet reads them; LanGuard refuses its writes, and the
        // page then keeps that tablet's grid in its own browser.
        app.MapGet("/api/actions/layouts", (ActionLayoutStore store) => new { layouts = store.Layouts });

        app.MapPost("/api/actions/layouts", (ActionLayoutStore store, ActionLayoutsBody? body) =>
            Results.Ok(new { layouts = store.Save(body?.Layouts) }));

        // The cockpit display's module sets (1.4.41), kept for the same reason:
        // a set ticked at the desk is the tablet's too. A tablet reads them;
        // LanGuard refuses its writes, and the page keeps its own instead.
        app.MapGet("/api/display/layouts", (DisplayLayoutStore store) => new { layouts = store.Layouts });

        app.MapPost("/api/display/layouts", (DisplayLayoutStore store, DisplayLayoutsBody? body) =>
            Results.Ok(new { layouts = store.Save(body?.Layouts) }));

        app.MapPost("/api/overlay/reload", (OverlayLayoutStore store) =>
            Results.Ok(new { reloadToken = store.RequestReload() }));

        // Display names come out of the game's own localisation table, so they go stale
        // when Star Citizen patches. The cache is stamped with Data.p4k's write time and
        // rebuilds itself, but this forces it.
        app.MapPost("/api/names/refresh", (LogLibrary lib) =>
        {
            if (install is null)
                return Results.NotFound(new { message = "No install." });

            lib.LoadNames(install.RootPath);

            return Results.Ok(new
            {
                loaded = lib.Names.IsLoaded,
                items = lib.Names.ItemCount,
                vehicles = lib.Names.VehicleCount,
                places = lib.Names.PlaceCount
            });
        });

        // Shown on the About page and in the footer. Reflection rather than a
        // constant so it can never disagree with the assembly actually running.
        // The build string is the informational version, which a CI build stamps
        // with the commit ("0.2.0+abc1234") and a source build leaves plain.
        app.MapGet("/api/version", () =>
        {
            var assembly = typeof(ServerHost).Assembly;

            return new
            {
                version = assembly.GetName().Version?.ToString(3) ?? "0.0.0",
                build = assembly
                    .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                    .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
                    .FirstOrDefault()?.InformationalVersion
            };
        });

        // ---- update checks: asked for once, never on a timer ----

        // Local state only. Answering this question costs no network, so the
        // page can decide whether to ask without connecting to anything.
        app.MapGet("/api/updates", (UpdateStore updates) =>
        {
            var preference = updates.Current;

            return new
            {
                preference.Asked,
                preference.Automatic,
                preference.LastCheckedAt,
                preference.LastSeenVersion,
                releases = UpdateCheck.ReleasesPage
            };
        });

        app.MapPost("/api/updates/answer", (bool automatic, UpdateStore updates) =>
            Results.Ok(updates.Answer(automatic)));

        // The one call that reaches the internet, and only from a click or from
        // a startup the player has already agreed to.
        /*
         * StarStrings: what is installed, what is available, and the two
         * buttons that change it.
         *
         * Read is free and offline; the release check costs one request and is
         * only made when asked, in keeping with everything else here.
         */
        app.MapGet("/api/starstrings", async (StarStringsStore store, StarStrings mod, bool? check) =>
        {
            var installed = store.Current;
            var present = store.StillPresent();
            var latest = check == true ? await mod.LatestAsync() : null;

            return new
            {
                repository = StarStrings.Repository,
                gameRoot = install?.RootPath,
                gameLanguage = GameLanguage.Read(install?.RootPath),

                // "Installed" means the files are still there. A game patch can
                // put the original localisation back without telling anyone.
                installed = present,
                displaced = installed is not null && !present,
                release = installed?.Release,
                installedAt = installed?.InstalledAt,
                publishedAt = installed?.PublishedAt,
                files = installed?.Files.Select(f => f.Path) ?? [],
                latest = latest is null ? null : new
                {
                    latest.Name,
                    latest.PublishedAt,
                    latest.Url
                },
                newer = StarStrings.IsNewer(installed, latest)
            };
        });

        app.MapPost("/api/starstrings/install",
            async (StarStrings mod, TextOverlayService overlay, TextOverlayStore labels) =>
        {
            if (install is not { } game)
                return Results.BadRequest(new { problem = "No Star Citizen install was found to write into." });

            // Both mods write one file and each backs up what it finds, so our
            // marks come off before StarStrings goes on and back on afterwards.
            // Installing over them makes StarStrings record the marked file as
            // the original, and removing both then leaves the game marked for
            // ever with nothing left that knows how to undo it.
            StarStringsInstall? done = null;

            var (problem, relabelled) = await overlay.WhileLiftedAsync(game, async () =>
            {
                var (installed, trouble) = await mod.InstallAsync(game);
                done = installed;
                return trouble;
            });

            if (problem is not null || done is null)
                return Results.BadRequest(new { problem = problem ?? "The install did not finish." });

            return Results.Ok(new { done.Release, done.InstalledAt, files = done.Files.Count, relabelled });
        });

        app.MapPost("/api/starstrings/remove",
            async (StarStrings mod, TextOverlayService overlay) =>
        {
            // The same ordering, for the same reason: StarStrings restores the
            // file it backed up, which would wipe marks laid over it while the
            // label store still believed they were installed.
            var removed = false;

            var (problem, relabelled) = await overlay.WhileLiftedAsync(install, () =>
            {
                removed = mod.Remove();
                return Task.FromResult<string?>(null);
            });

            return problem is null
                ? Results.Ok(new { removed, relabelled })
                : Results.BadRequest(new { problem });
        });

        // Asking what would change writes nothing. Installing is a separate
        // call because the file lands in the player's game folder.
        app.MapGet("/api/labels", (TextOverlayService overlay) =>
            overlay.Status(install) with { GameLanguage = GameLanguage.Read(install?.RootPath) });

        // Whether the loose text file the game reads has fallen behind the game's
        // own - after a patch, every new string is missing from it. Asked on every
        // load for the notice; cached on both files' write times.
        app.MapGet("/api/labels/freshness", (TextOverlayService overlay) => overlay.Freshness(install));

        app.MapPost("/api/labels/install", (TextOverlayService overlay) =>
        {
            var (done, problem) = overlay.Install(install);

            return problem is null
                ? Results.Ok(new { done!.InstalledAt, done.Marked, done.Layered })
                : Results.BadRequest(new { problem });
        });

        app.MapPost("/api/labels/remove", (TextOverlayService overlay) =>
            overlay.Remove()
                ? Results.Ok(new { removed = true })
                : Results.BadRequest(new
                {
                    problem = "The file this replaced could not be put back - the game may be "
                        + "running, or the folder read-only. Nothing was forgotten, so this can "
                        + "be tried again."
                }));

        // The marks are a preference rather than part of an install, so they are
        // stored and read back whether or not anything is installed. Changing
        // them does not rewrite the game's file: the page says to reinstall,
        // because writing into somebody's game folder on a checkbox is not a
        // thing to do quietly.
        app.MapPost("/api/labels/options", (ItemLabelStore store, TextOverlayOptions body) =>
            Results.Ok(store.Save(body)));

        app.MapPost("/api/updates/check", async (UpdateStore updates, UpdateCheck check, SelfUpdate selfUpdate) =>

        {
            var assembly = typeof(ServerHost).Assembly;
            var current = assembly.GetName().Version?.ToString(3) ?? "0.0.0";

            var result = await check.LookAsync(current);
            updates.Checked(result.Latest);

            // The page needs to know whether to offer one click or a trip to the
            // browser, and only the server can tell: it depends on how this copy
            // was started, not on what the release carries.
            return Results.Ok(new
            {
                result.Newer, result.Current, result.Latest, result.Url,
                result.Notes, result.PublishedAt,
                canInstall = selfUpdate.Possible && result.Asset is not null,

                // A Store copy is updated by the Store, which offers a release
                // only once it has passed certification - a day or more after
                // GitHub has it - so the page says where it will come from.
                store = Core.StoreInstall.Is,

                // Ninety megabytes is worth knowing before agreeing to it, not
                // after: a metered connection is somebody's actual money.
                downloadBytes = result.Asset?.Size,
            });
        });

        // The whole of the update, from one click: fetch the published file,
        // check it against the hash GitHub published for it, move the running
        // executable aside, put the new one in its place, and restart.
        //
        // A POST, so the LAN rule refuses it from another machine without
        // anything here having to say so - replacing somebody's application over
        // the wifi is exactly the kind of thing that rule exists for.
        app.MapPost("/api/updates/install", async (UpdateStore updates, UpdateCheck check, SelfUpdate selfUpdate) =>
        {
            var assembly = typeof(ServerHost).Assembly;
            var current = assembly.GetName().Version?.ToString(3) ?? "0.0.0";

            // Looked up again rather than taken from the page: what gets
            // installed is decided here, from the feed, not from whatever a
            // request body claims is the newest version.
            var result = await check.LookAsync(current);
            updates.Checked(result.Latest);

            var (installed, refused) = await selfUpdate.InstallAsync(result);

            return refused is not null
                ? Results.Json(new { message = refused.Message }, statusCode: refused.Status)
                : Results.Ok(installed);
        });

        app.MapGet("/api/scan/status", (ScanStatus status) => status.Snapshot());

        // Everything the app is busy with, in one answer, so the page can say so
        // whichever tab it is on. Before this the scan had a bar, the game-file
        // read a line in Settings and the downloads a word beside their switch:
        // a page left empty by any of them looked broken from anywhere else.
        // scanWaiting is the startup scan queued behind the game files - not
        // running, never run, and every log page empty meanwhile.
        app.MapGet("/api/activity", (ScanStatus scan, GameDataStatus gameData, ActivityBoard board) => new
        {
            scan = scan.Snapshot(),
            scanWaiting = install is not null && !scan.HasStarted,
            gameData = gameData.Snapshot(),
            jobs = board.Snapshot()
        });

        // What the scans have read: each log file the install has, whether the
        // copy on disk is the one summarised, and the runs themselves. The Log
        // page's answer to "did it actually read my logs, and which ones".
        app.MapGet("/api/scan/history", (LogLibrary lib) => ScanHistory.Build(install, lib.Store));

        // Folders of old logs to read besides the install's own: a copy kept
        // through a Windows reinstall, an old drive's logbackups. Listing one
        // does not read it; the page asks for a scan straight after.
        app.MapGet("/api/logs/folders", (LogLibrary lib) => lib.Store.LogFolders().Select(path => new
        {
            path,
            exists = Directory.Exists(path),
            logs = LogLibrary.GameLogsIn(path).Count,
        }));

        app.MapPost("/api/logs/folders", (LogLibrary lib, LogFolderRequest body) =>
        {
            // "Copy as path" in Explorer wraps the path in quotes.
            var raw = body.Path?.Trim().Trim('"').Trim();
            if (string.IsNullOrEmpty(raw))
                return Results.BadRequest(new { message = "Name a folder." });

            string path;
            try { path = Path.TrimEndingDirectorySeparator(Path.GetFullPath(raw)); }
            catch (Exception e) when (e is ArgumentException or NotSupportedException or PathTooLongException)
            {
                return Results.BadRequest(new { message = "That is not a folder path." });
            }

            if (!Directory.Exists(path))
                return Results.BadRequest(new { message = "No folder by that name." });

            var logs = LogLibrary.GameLogsIn(path).Count;
            if (logs == 0)
                return Results.BadRequest(new { message = "No Star Citizen logs in that folder, or in the three below it." });

            // Logs the install already has are read from there, so a folder of
            // nothing else adds nothing - worth saying, rather than a silence
            // that looks like the scan failed.
            var added = install is null ? logs
                : LogLibrary.LogFiles(install, [path]).Count - LogLibrary.LogFiles(install).Count;

            lib.Store.AddLogFolder(path, DateTimeOffset.UtcNow);
            return Results.Ok(new { path, logs, added });
        });

        app.MapDelete("/api/logs/folders", (LogLibrary lib, string path) =>
            lib.Store.RemoveLogFolder(path) ? Results.Ok(new { removed = path }) : Results.NotFound(new { message = "That folder is not listed." }));

        ControlsEndpoints.Map(app, install);
        VoiceCommandEndpoints.Map(app);
        TelemetryEndpoints.Map(app, install);
        TelemetryActionEndpoints.Map(app, install);
        GameActions.Map(app, install);
        GameRunsKeys.Map(app, install);
        TabletEndpoints.Map(app, lan, port);
        AppKeys.Map(app);
        McpEndpoints.Map(app);
        StreamDeckProfiles.Map(app, install);
        MapDataRead(app, install);
        MapModels(app, install);
        MapChannels(app, install, installPinned);

        app.MapGet("/api/now", (LiveSessionService live) => live.Current);
        app.MapGet("/api/now/evening", (LiveSessionService live) => new { startedAt = live.Current.SessionStarted, entries = live.Evening() });

        // The Now page is a briefing, not another report to go hunting through:
        // one request joins the live place to the player's plan, shopping lists,
        // stash, and opt-in market feeds. The game never writes a cargo manifest,
        // so trade rows are deliberately "buy here, sell there" leads rather than
        // pretending the player is carrying a commodity it cannot see.
        // focus overrules what the retrieved ship implies. It is a query rather
        // than a page-side filter because the extras below are built only for
        // the focus that asks for them: an override the server never heard
        // about would open a section with nothing in it.
        app.MapGet("/api/briefing", (
            LiveSessionService live, TripStore trips, JobStore jobs,
            LogLibrary lib, UexData uex, UexFeeds feeds, string? focus) =>
            BuildBriefing(live.Current, trips, jobs, lib, uex, feeds, focus));

        // One description of a thing, whichever surface it was clicked on. The
        // panels this replaces each knew a different subset and offered a
        // different set of actions; see EntityCards.
        /*
         * One box across everything. Grouped by source rather than interleaved
         * by score: a query crosses a catalogue from the game files, sightings
         * from the reader's own logs and their own written work, and a single
         * ranked list would be the one place this app stopped saying which is
         * which.
         */
        app.MapGet("/api/search", (string? q, LogLibrary lib, JobStore jobs,
            ChecklistStore checklists, TripStore trips, KitStore kits, MapNoteStore notes) =>
            Search.Run(q, lib, jobs, checklists, trips, kits, notes));

        app.MapGet("/api/entity", (string? kind, string? id, LogLibrary lib, UexData uex, UexFeeds feeds) =>
            EntityCards.Build(kind, id, lib, uex, feeds) is { } card
                ? Results.Ok(card)
                : Results.NotFound(new { problem = "Nothing is known about that." }));

        // The map reads the same deliberately limited service evidence as the
        // briefing. It receives map ids, not UEX's terminal names, so its
        // filtering and detail card use exactly the resolver the trade views do.
        app.MapGet("/api/map/services", (LogLibrary lib, UexData uex, UexFeeds feeds) =>
            BuildMapServices(lib, uex, feeds));

        // Server-Sent Events feed for the browser UI.
        //
        // The SignalR hub above stays mapped as the seam for Phase 6 multi-client work,
        // but the dashboard uses SSE instead: EventSource is built into the browser, so
        // the page needs no bundled client library and no CDN - which matters because
        // standalone mode makes no outbound network calls at all.
        app.MapGet("/api/stream", async (HttpContext context, LiveSessionService live, CancellationToken token) =>
        {
            context.Response.Headers.ContentType = "text/event-stream";
            context.Response.Headers.CacheControl = "no-cache";
            context.Response.Headers["X-Accel-Buffering"] = "no";

            var options = new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
            };

            try
            {
                while (!token.IsCancellationRequested)
                {
                    var payload = JsonSerializer.Serialize(live.Current, options);
                    await context.Response.WriteAsync($"data: {payload}\n\n", token);
                    await context.Response.Body.FlushAsync(token);
                    await Task.Delay(TimeSpan.FromSeconds(1), token);
                }
            }
            catch (OperationCanceledException)
            {
                // Client navigated away.
            }
        });

        // days=0 (or absent) means all time; the views each pick their own window.
        app.MapGet("/api/stats", (LogLibrary lib, int? days) => lib.Stats(days ?? 0));

        app.MapGet("/api/sessions", (LogLibrary lib) => lib.Sessions().Select(s => new
        {
            s.Id,
            s.StartedAt,
            s.EndedAt,
            duration = s.Duration.TotalSeconds,
            inGame = s.InGameDuration.TotalSeconds,
            menu = s.MenuDuration.TotalSeconds,
            s.Handle,
            s.GameVersion,
            s.PrimaryShip,
            s.LastLocation,
            // The last shard, by the name the game uses - the id is the name, there
            // is no friendlier one in the log - and how many the session saw.
            shard = s.Shards.Count > 0 ? s.Shards[^1].Shard : null,
            shards = s.Shards.Count,
            // Every shard by name, and everyone the party notes name other than
            // the pilot: what Servers and Crew search Sessions by, so a row on
            // either page can land on the sessions it counted.
            shardNames = s.Shards.Select(x => x.Shard).Distinct(StringComparer.OrdinalIgnoreCase).ToArray(),
            crew = s.PartyNotes
                .Where(n => n.Handle is not null && !string.Equals(n.Handle, s.Handle, StringComparison.OrdinalIgnoreCase))
                .Select(n => n.Handle!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            ships = s.Ships.Count,
            locations = s.Locations.Count,
            jumps = s.Jumps.Count,
            contracts = s.Contracts.Count,
            s.Incapacitations,
            s.Deaths,
            s.Disconnects
        }));

        // Destroyed ships named as the feed names them (1.2.91), at serving,
        // so a stored session gets the name without being read again.
        app.MapGet("/api/sessions/{id}", (string id, LogLibrary lib) =>
            lib.Session(id) is { } session
                ? Results.Ok(session with { Timeline = [.. session.Timeline.Select(e => LiveSessionService.VehicleNamed(e, c => LiveSessionService.ShipName(lib, c)))],
                    Contracts = [.. session.Contracts.Select(lib.Issued)] })
                : Results.NotFound());

        // The logbook proper: the latest things the pilot did, one merged
        // timeline from every dated record the library keeps - sessions,
        // trades and purchases, first-seen pickups.
        app.MapGet("/api/logbook", (LogLibrary lib, int? days, int? limit) =>
        {
            var cutoff = (days ?? 0) > 0 ? DateTimeOffset.UtcNow.AddDays(-days!.Value) : DateTimeOffset.MinValue;
            var entries = new List<LogbookLine>();

            foreach (var s in lib.Sessions())
            {
                if (s.StartedAt < cutoff)
                    continue;

                var detail = $"{(int)s.Duration.TotalHours}h {s.Duration.Minutes:D2}m"
                    + $" · {s.Jumps.Count} jump{(s.Jumps.Count == 1 ? "" : "s")}"
                    + (s.Deaths > 0 ? $" · {s.Deaths} death{(s.Deaths == 1 ? "" : "s")}" : "");

                entries.Add(new LogbookLine(
                    s.StartedAt, "session",
                    s.PrimaryShip is { Length: > 0 } ship ? $"Session aboard {ship}" : "Session on foot",
                    s.LastLocation ?? "", detail, null));
            }

            foreach (var l in lib.Ledger(days ?? 0))
            {
                // The kiosk logs one line per order, and the order can be for
                // several: "quantity[2] client_price[168000]" is two drives at
                // 84,000, not one at 168,000. Without the count on the line,
                // buying two of something twice reads as two purchases of one,
                // and the price looks doubled rather than the order being.
                // Cargo already carries its SCU in the text.
                var what = l.Kind == "Item bought" && l.Quantity > 1
                    ? $"{l.What} ×{l.Quantity}"
                    : l.What;

                entries.Add(new LogbookLine(
                    l.At,
                    l.Amount > 0 ? "sold" : "bought",
                    what, l.Where, l.Shop, l.Amount, l.Item));
            }

            foreach (var p in lib.Pickups(days ?? 0))
                entries.Add(new LogbookLine(p.At, "loot", p.Item, p.Place, "first seen", null, p.ItemClass));

            return entries
                .OrderByDescending(e => e.At)
                .Take(Math.Clamp(limit ?? 150, 1, 500));
        });

        // Rescan on demand: unchanged backups are skipped by fingerprint, so this is
        // cheap after the first run.
        app.MapPost("/api/scan", (LogLibrary lib, bool? force) =>
        {
            if (install is null)
                return Results.NotFound(new { message = "No install." });

            var status = app.Services.GetRequiredService<ScanStatus>();
            status.Begin();

            try
            {
                var parsed = lib.Scan(install, Progress(status), force ?? false);
                return Results.Ok(new { parsed, sessions = lib.Store.Count() });
            }
            finally
            {
                status.Finish();
            }
        });

        // The hangar: every ship the logs say was flown, with the size the
        // install gives it and whether the install has a silhouette for it,
        // so the page can draw the fleet to one scale. A ship the install does
        // not describe is still listed - the log flew it - with no size, and
        // the page says so rather than drawing a guess.
        app.MapGet("/api/fleet/hangar", (LogLibrary lib, ScreenReadingStore readings) =>
        {
            var game = lib.GameCommodities;
            var photographedHolds = readings.LatestKioskCargoHolds();
            var ships = lib.Stats().Ships.Select(ship =>
            {
                var vehicle = game.Vehicle(ship.ClassName);
                var photographed = photographedHolds.FirstOrDefault(hold =>
                    string.Equals(hold.Ship, ship.Name, StringComparison.OrdinalIgnoreCase));
                return new
                {
                    ship.Name,
                    ship.ClassName,
                    ship.Sorties,
                    ship.LastFlown,
                    hours = Math.Round(ship.EstimatedTime.TotalHours, 1),
                    beam = vehicle?.Beam,
                    length = vehicle?.Length,
                    height = vehicle?.Height,
                    icon = vehicle?.Icon is not null,
                    kind = vehicle?.Kind,
                    cargoScu = photographed?.CapacityScu,
                    cargoSource = photographed is null ? null : "screenshot",
                    cargoReadAt = photographed?.ShotAt,
                };
            });

            return Results.Ok(new { available = game.Vehicles.Count > 0, ships });
        });

        // A picture out of the archive as a PNG, converted once and kept beside
        // the other caches: BC3 decodes in milliseconds, but the page asks for
        // twenty at a time and the archive walk to find each one is the slow
        // part. The same route serves a ship's silhouette and a paint render.
        IResult ArchivePicture(string entry, string cacheFolder)
        {
            if (install is null) return Results.NotFound();

            var cacheDir = Path.Combine(Core.AppPaths.ForChannel(install.RootPath), cacheFolder);
            var cached = Path.Combine(cacheDir, Path.GetFileNameWithoutExtension(entry) + ".png");

            if (!File.Exists(cached))
            {
                var p4k = new P4kArchive(P4kArchive.PathFor(install.RootPath));
                var dds = p4k.TryRead(entry);

                // A split mip chain: the .dds is a 464-byte header with the
                // smallest levels, and the full-size level sits alone in the
                // highest-numbered .dds.N beside it. Nine of the maker logos
                // ship that way (Chimera, WillsOp, Blue Triangle); glued back
                // behind the header they decode like the rest.
                if (dds is { Length: >= 128 and < 1024 })
                {
                    for (var n = 9; n >= 1; n--)
                    {
                        if (p4k.TryRead($"{entry}.{n}") is not { } top) continue;
                        dds = [.. dds.AsSpan(0, 128), .. top];
                        break;
                    }
                }

                if (dds is null || VehicleIcons.Convert(dds) is not { } picture)
                    return Results.NotFound();

                try
                {
                    Directory.CreateDirectory(cacheDir);
                    File.WriteAllBytes(cached, picture.Png);
                }
                catch (Exception e) when (e is IOException or UnauthorizedAccessException)
                {
                    // Losing the cache only costs the next request the decode.
                    return Results.File(picture.Png, "image/png");
                }
            }

            return Results.File(cached, "image/png");
        }

        // A ship's silhouette, from the game's own vehicle icon, cropped to the shape.
        app.MapGet("/api/fleet/icons/{vehicleClass}", (string vehicleClass, LogLibrary lib) =>
            lib.GameCommodities.Vehicle(vehicleClass)?.Icon is { } entry
                ? ArchivePicture(entry, "vehicle-icons")
                : Results.NotFound());

        // The outline the instruments draw a hull by (1.4.37): its own icon,
        // else the outline traced from its own model (ModelLibrary.Outline),
        // else a 404 and the page's drawn fighter. Never another hull's: a
        // borrowed icon is dropped from the digest (GameVehicles.IconNamesThisHull),
        // and a model is the shape the game draws that hull with. Both come
        // nose to the right, white on clear, cropped, so a page masks either
        // the same way. The header says which one it is. ?from=model skips
        // the icon, which no page asks for; it is there so a trace can be
        // checked against the game's own picture of the same hull. It is
        // honoured only at this machine and not for another site's page
        // (1.4.52): without it only the few dozen hulls with no picture are
        // ever traced, with it a tablet or an <img> on any web page could have
        // every hull in the game traced, 50 MB of meshes each, while the pilot flies.
        app.MapGet("/api/fleet/outline/{vehicleClass}", async (string vehicleClass, string? from, LogLibrary lib, ModelLibrary models, HttpContext ctx) =>
        {
            var check = from == "model" && TabletEndpoints.Here(ctx)
                && ctx.Request.Headers["Sec-Fetch-Site"].ToString() is "" or "same-origin" or "none";
            if (!check && lib.GameCommodities.Vehicle(vehicleClass)?.Icon is { } entry)
            {
                ctx.Response.Headers["X-Outline-From"] = "icon";
                return ArchivePicture(entry, "vehicle-icons");
            }
            if (await models.Outline(vehicleClass) is not { } traced) return Results.NotFound();
            ctx.Response.Headers["X-Outline-From"] = "model";
            return Results.File(traced, "image/png");
        });

        // The paints the game pictures for a hull, for the pilot to pick from.
        // The app never guesses: which paint a ship wears is not in the logs.
        // A loadout screenshot names it, though - the Liveries row - and that
        // one comes first, dated, so the card can wear it until the pilot
        // says otherwise.
        app.MapGet("/api/fleet/paints/{vehicleClass}", (string vehicleClass, LogLibrary lib, ScreenReadingStore readings) =>
        {
            var name = lib.GameCommodities.Vehicle(vehicleClass)?.Name
                ?? (lib.Community.Ships.TryGetValue(vehicleClass, out var info) ? info.Name : null);
            var worn = name is null ? null : readings.LastPaint(name);

            return Results.Ok(GamePaints.ForHull(lib.GameCommodities.Paints, vehicleClass)
                .Select(p => new
                {
                    p.Item, p.Name, p.Stock,
                    photographed = worn is not null && string.Equals(worn.Item, p.Item, StringComparison.OrdinalIgnoreCase)
                        ? new { worn.Shot, worn.ShotAt } : null,
                })
                .OrderByDescending(p => p.photographed is not null)
                .ToList());
        });

        // The game's own picture of a hull in one paint: the paint item's logo.
        app.MapGet("/api/fleet/paints/{paintItem}/render", (string paintItem, LogLibrary lib) =>
            lib.GameCommodities.Paints.FirstOrDefault(p =>
                string.Equals(p.Item, paintItem, StringComparison.OrdinalIgnoreCase)) is { } paint
                ? ArchivePicture(paint.Render, "paint-renders")
                : Results.NotFound());

        app.MapGet("/api/fleet", (LogLibrary lib) =>
        {
            var stats = lib.Stats();
            return Results.Ok(new
            {
                owned = stats.FleetSize,
                history = stats.FleetHistory,
                flown = stats.Ships
            });
        });

        // What trading is making per in-game hour, and how far that leaves the
        // thing being saved for. Two windows, because a lifetime average goes
        // stale and a recent one is thin - and the page shows which is which.
        // Since 1.3.83 the game's balance makes a second, wider rate: every
        // aUEC over the hours the telemetry streamed, contracts and fines
        // included. It leads once there is half an hour of it, and the goal
        // counts down from the balance itself rather than from zero.
        app.MapGet("/api/earnings", (LogLibrary lib, GoalStore goals, TelemetryWalletStore game, int? days) =>
        {
            var window = lib.Earnings(days ?? 30);
            var lifetime = lib.Earnings();
            var goal = goals.Current;

            // The rate to plan with is the recent one where there is enough of
            // it to mean anything, and the lifetime one otherwise.
            var rate = window.PerHour > 0 ? window : lifetime;

            var now = DateTimeOffset.UtcNow;
            var points = game.Points;
            var spans = game.Spans;
            var balanceWindow = BalanceRates.Over(points, spans, now, days ?? 30);
            var balanceLifetime = BalanceRates.Over(points, spans, now);
            var balanceRate = balanceWindow.Hours >= BalanceLeads ? balanceWindow : balanceLifetime.Hours >= BalanceLeads ? balanceLifetime : null;
            var have = game.Last?.Point.Balance;
            var toGo = goal is null ? (decimal?)null : have is { } h ? Math.Max(goal.Target - h, 0m) : goal.Target;
            var planRate = balanceRate?.PerHour ?? rate.PerHour;

            return Results.Ok(new
            {
                window,
                lifetime,
                balance = new { window = balanceWindow, lifetime = balanceLifetime, leads = balanceRate is not null, have },
                goal,
                toGo,
                hoursToGoal = toGo is > 0 && planRate > 0
                    ? (double?)decimal.ToDouble(toGo.Value / planRate)
                    : null,
                basis = balanceRate is not null ? (balanceRate.Days == 0 ? "balance-lifetime" : "balance") : rate.Days == 0 ? "lifetime" : "recent",
            });
        });

        // Refinery orders: what the terminal's screenshots said, and the game's
        // log saying each one finished. The live session is asked as well as
        // the store because the completion that matters most is the one that
        // landed a minute ago, before any scan has stored it.
        RefineryPicture Refinery(LogLibrary lib, LiveSessionService live, ScreenReadingStore readings, RefineryCollectedStore collected)
        {
            var completions = lib.RefineryCompletions()
                .Concat(live.LiveSummary.RefineryCompletions)
                .DistinctBy(c => (c.At, c.Station))
                .ToList();

            return RefineryOrders.Build(readings.All(), completions, collected.All());
        }

        static object Shaped(RefineryPicture picture) => new
        {
            picture.Orders,
            picture.Unmatched,
            picture.Measured,
            graceSeconds = (int)RefineryOrders.Grace.TotalSeconds,
            now = DateTimeOffset.UtcNow,
        };

        app.MapGet("/api/mining/refinery", (LogLibrary lib, LiveSessionService live, ScreenReadingStore readings, RefineryCollectedStore collected) =>
            Shaped(Refinery(lib, live, readings, collected)));

        // The pilot saying an order has been picked up, or taking that back.
        // Only an order the server can see is accepted: a mark on an id that
        // matches nothing would sit in the file for ever, meaning nothing.
        app.MapPost("/api/mining/refinery/collected", (
            string? id, bool? undo,
            LogLibrary lib, LiveSessionService live, ScreenReadingStore readings, RefineryCollectedStore collected) =>
        {
            var picture = Refinery(lib, live, readings, collected);
            var known = picture.Orders.Select(o => o.Id).Concat(picture.Unmatched.Select(d => d.Id));

            if (string.IsNullOrWhiteSpace(id) || !known.Contains(id, StringComparer.Ordinal))
                return Results.NotFound(new { trouble = "no such refinery order" });

            collected.Set(id, undo == true ? null : DateTimeOffset.UtcNow);
            return Results.Ok(Shaped(Refinery(lib, live, readings, collected)));
        });

        // Ore sold that was never bought. The logs record almost no mining - no
        // extraction, no scan, only a refinery order finishing - so this is the only trace that
        // somebody dug it up rather than hauled it, and it is an inference
        // rather than an observation. Worded that way on the page.
        app.MapGet("/api/mining/mine", (LogLibrary lib, UexData uex) =>
        {
            // Only what the game's deposit tables say comes out of a rock. Sold
            // and never bought is also how a mission reward or a found trinket
            // leaves the hold - a Year of the Rat Envelope was listed as ore on
            // this install - so the inference is kept to the minerals.
            var mineable = SpawnMerge.Merge(lib.GameCommodities.Spawns, lib.Community.ResourceSpawns)
                .Select(s => s.Resource)
                .Concat(lib.GameCommodities.Mining.Minerals.Select(m => m.Name))
                .Concat(lib.GameCommodities.Mining.Minerals.Select(m => m.Name
                    .Replace(" (Raw)", "", StringComparison.OrdinalIgnoreCase).Replace("Raw ", "", StringComparison.OrdinalIgnoreCase)
                    .Replace(" (Ore)", "", StringComparison.OrdinalIgnoreCase).Replace("Ore ", "", StringComparison.OrdinalIgnoreCase).Trim()))
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            return lib.Market(uex)
                .Where(e => e.MyScuSold > 0 && e.MyScuBought == 0)
                .Where(e => mineable.Count == 0 || mineable.Contains(e.Name))
                .Select(e => new { e.Name, scu = e.MyScuSold, revenue = e.MyRevenue, trips = e.MyTrades })
                .OrderByDescending(e => e.revenue);
        });

        // Where to go, rather than what to shoot. Ranked in MiningPlaces, which
        // the Now page's mining focus asks the same question of.
        app.MapGet("/api/mining/places", (LogLibrary lib, UexData uex) => MiningPlaces(lib, uex));

        // The mining model as the install has it - lasers, modules, gadgets,
        // minerals, the game's constants - and the ships that carry a mining
        // head, with how many and what size. Nothing here is from the logs,
        // which record no mining; it is all read from the game files, and the
        // page says so. Ready is false until the install has been read.
        app.MapGet("/api/mining/model", (LogLibrary lib, UexData uex, UexFeeds feeds) =>
        {
            var mining = lib.GameCommodities.Mining;
            var flown = lib.Stats().Ships.Select(s => s.ClassName).Where(c => c is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var minerals = mining.Minerals.ToDictionary(m => m.Class, StringComparer.OrdinalIgnoreCase);

            // What a SCU of each mineral sells for, refined, as the places
            // table values rock: UEX names the refined commodity ("Quantainium")
            // and the element names the raw ("Quantainium (Raw)", "Ore Iron").
            static string Refined(string name) => name
                .Replace(" (Raw)", "", StringComparison.OrdinalIgnoreCase).Replace("Raw ", "", StringComparison.OrdinalIgnoreCase)
                .Replace(" (Ore)", "", StringComparison.OrdinalIgnoreCase).Replace("Ore ", "", StringComparison.OrdinalIgnoreCase).Trim();
            decimal? SellPerScu(string elementClass) =>
                minerals.TryGetValue(elementClass, out var m) && uex.Best(Refined(m.Name))?.BestSell is { } best && best > 0 ? best : null;

            // The raw price and the best refinery yield, joined the way the
            // deposit table joins them: raw ore is listed as "Quartz (Raw)",
            // yields as "Quartz (Ore)" or the bare name. Both are optional feeds
            // and come out null when the pilot has not switched them on.
            var rawPrices = feeds.RawOrePrices
                .GroupBy(r => r.Commodity, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.MaxBy(r => r.Sell)!, StringComparer.OrdinalIgnoreCase);
            var yields = feeds.RefineryYields
                .GroupBy(r => r.Commodity, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.MaxBy(r => r.Yield)!, StringComparer.OrdinalIgnoreCase);
            // The feeds list ore under the element's own name - "Copper (Ore)",
            // "Laranite (Raw)" - so that is tried first, the decorated forms after.
            decimal? RawPerScu(string elementClass) =>
                minerals.TryGetValue(elementClass, out var m)
                    && (rawPrices.GetValueOrDefault(m.Name) ?? rawPrices.GetValueOrDefault($"{Refined(m.Name)} (Raw)") ?? rawPrices.GetValueOrDefault(Refined(m.Name))) is { } row && row.Sell > 0
                    ? row.Sell : null;
            UexRefinery? BestYield(string elementClass) =>
                minerals.TryGetValue(elementClass, out var m)
                    ? yields.GetValueOrDefault(m.Name) ?? yields.GetValueOrDefault($"{Refined(m.Name)} (Ore)") ?? yields.GetValueOrDefault(Refined(m.Name))
                    : null;

            // Ship deposits only: every element in the mix is a ship mineral.
            var compositions = mining.Compositions
                .Where(c => c.Parts.All(pt => minerals.TryGetValue(pt.Element, out var m) && m.Method == "Ship"))
                .Select(c => new
                {
                    c.Class, c.Name, c.MinimumDistinctElements,
                    parts = c.Parts.Select(pt => new
                    {
                        pt.Element, name = minerals[pt.Element].Name, pt.MinPercent, pt.MaxPercent, pt.Probability,
                        sellPerScu = SellPerScu(pt.Element),
                        rawPerScu = RawPerScu(pt.Element),
                        yield = BestYield(pt.Element)?.Yield,
                        yieldAt = BestYield(pt.Element)?.Terminal,
                    }).ToList(),
                })
                .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase).ThenBy(c => c.Class, StringComparer.OrdinalIgnoreCase)
                .ToList();

            // What each head, module and gadget costs and where, the way the
            // Garage's bench prices a part: UEX's item prices by the game's own
            // id for the class. Null price is "no terminal recorded", not free.
            object Priced(string cls)
            {
                var uuid = lib.GameCommodities.ItemUuid(cls);
                return new
                {
                    price = uex.ItemPrice(uuid),
                    shops = uex.ItemMarket(uuid)
                        .GroupBy(r => r.Terminal, StringComparer.OrdinalIgnoreCase)
                        .Select(g => g.MinBy(r => r.Buy)!)
                        .OrderBy(r => r.Buy)
                        .Take(3)
                        .Select(r =>
                        {
                            var place = lib.Terminals.Resolve(r.Terminal);
                            return new { terminal = r.Terminal, place = place?.Name, system = place?.System, price = r.Buy };
                        })
                        .ToList(),
                };
            }

            return Results.Ok(new
            {
                ready = mining.Lasers.Count > 0,
                mining.Constants,
                // Ship heads only: the S0 heads are the ROC's and the hand tool's,
                // and the MPUV arm reuses the Arbor's name for a weaker beam.
                lasers = mining.Lasers.Where(l => l.Size >= 1 && !l.Class.Contains("MPUV", StringComparison.OrdinalIgnoreCase))
                    .Select(l => new { l.Class, l.Name, l.Size, l.Power, l.ExtractionPower, l.FilterModifier, l.ThrottleMinimum, l.Modifiers, l.Manufacturer, l.Slots, golemOnly = IndustrialFit.IsGolemOnly(l.Class), market = Priced(l.Class) }),
                modules = mining.Modules.Select(m => new { m.Class, m.Name, m.Active, m.Lifetime, m.Charges, m.PowerMultiplier, m.ExtractionMultiplier, m.FilterModifier, m.Modifiers, m.Manufacturer, market = Priced(m.Class) }),
                gadgets = mining.Gadgets.Select(g => new { g.Class, g.Name, g.Modifiers, g.Manufacturer, market = Priced(g.Class) }),
                minerals = mining.Minerals.Where(m => m.Method == "Ship"),
                compositions,
                pricesKnown = compositions.Any(c => c.parts.Any(pt => pt.sellPerScu is not null)),
                itemPricesKnown = uex.IsEnabled,
                // UEX's ratings of the nine methods, 1 to 3, when that feed is on; the
                // percentages behind them are the server's and in no file or feed.
                methods = feeds.RefineryMethods,
                methodsKnown = feeds.IsEnabled(UexFeeds.Methods),
                // Ship heads only, as above: the ROC and the ATLS mine under the
                // ground-vehicle constants, which this does not model.
                ships = MiningShips(lib.Community).Where(s => s.Heads.Any(h => h.Size >= 1))
                    .Select(s => new { s.Class, s.Name, s.Heads, flown = flown.Contains(s.Class) }),
                rule = new
                {
                    RockCracking.RequiredWattsPerKg, RockCracking.SoloRatio, RockCracking.GadgetRatio,
                    source = "scminer.rocks, 2026-09-15 - the community's line, not the game's",
                },
            });
        });

        // What each rock reads on the mining radar, from the install. The
        // matching of a ping against these is the page's: it is arithmetic on
        // 36 rows, and a reply per keystroke would be slower than doing it.
        // Ready is false until the install has been read, or when the cache
        // predates the signatures; unplaced counts what was left out.
        app.MapGet("/api/mining/signatures", (LogLibrary lib) =>
        {
            var rocks = lib.GameCommodities.Mining.Signatures ?? [];
            var rows = GameRockSignatures.Radar(rocks);
            return Results.Ok(new
            {
                ready = rows.Count > 0,
                rows,
                read = rocks.Count,
                unplaced = rocks.Count(r => !r.Placed),
            });
        });

        // A rock as scanned against a fit: the verdict, and the same rock on
        // every head of that size so the pilot sees what a different head
        // would do without refitting.
        // Salvage as the install has it - the scraper modules with their
        // speed, radius and efficiency, the heads, each salvage hull's
        // controller - priced by UEX, with what a full hold of what each hull
        // makes fetches at UEX's best sell. Not what a hull is worth scraped:
        // that needs its surface area and volume, which are geometry the
        // DataCore does not hold, and the response says so in words.
        app.MapGet("/api/salvage/model", (LogLibrary lib, UexData uex) =>
        {
            var salvage = lib.GameCommodities.Salvage;
            var terminals = lib.Terminals;
            var flown = lib.Stats().Ships.Select(s => s.ClassName).Where(c => c is not null).ToHashSet(StringComparer.OrdinalIgnoreCase);

            object Market(string cls)
            {
                var uuid = lib.GameCommodities.ItemUuid(cls);
                return new
                {
                    price = uex.ItemPrice(uuid),
                    shops = uex.ItemMarket(uuid)
                        .GroupBy(r => r.Terminal, StringComparer.OrdinalIgnoreCase)
                        .Select(g => g.MinBy(r => r.Buy)!)
                        .OrderBy(r => r.Buy)
                        .Take(3)
                        .Select(r => { var place = terminals.Resolve(r.Terminal); return new { terminal = r.Terminal, place = place?.Name, system = place?.System, price = r.Buy }; })
                        .ToList(),
                };
            }

            // UEX prices what the kiosk takes: the game's three construction
            // resources are sold as Construction Materials, and says so.
            static string Sold(string? resource) =>
                resource is not null && resource.StartsWith("Construction", StringComparison.OrdinalIgnoreCase) ? "Construction Materials" : resource ?? "";
            (string Commodity, decimal PerScu, string? At)? Price(string? resource)
            {
                var name = Sold(resource);
                var best = name.Length > 0 ? uex.Best(name) : null;
                return best is null || best.BestSell <= 0 ? null : (name, best.BestSell, best.BestSellTerminal);
            }

            var ships = salvage.Ships.Select(s =>
            {
                var hull = lib.Community.GarageShip(s.Ship);
                var hold = hull?.CargoScu ?? 0;
                var scrape = Price(s.ScrapesTo);
                var pieces = Price(s.DisintegratesTo);
                return new
                {
                    s.Ship, name = hull?.Name ?? lib.GameCommodities.Vehicle(s.Ship)?.Name ?? s.Ship.Replace('_', ' '),
                    s.ScrapesTo, s.ScuPerCubicMetre, s.DisintegratesTo, s.Heads, s.BoxSecondsPerScu,
                    hold, flown = flown.Contains(s.Ship),
                    scrape = scrape is { } sc ? new { commodity = sc.Commodity, perScu = sc.PerScu, at = sc.At } : null,
                    pieces = pieces is { } pc ? new { commodity = pc.Commodity, perScu = pc.PerScu, at = pc.At } : null,
                    // A full hold of what the hull makes, at UEX's best sell: a
                    // ceiling on a trip, before the fuel and before the finding.
                    fullHoldOfScrape = scrape is { } s1 && hold > 0 ? (decimal)hold * s1.PerScu : (decimal?)null,
                    fullHoldOfPieces = pieces is { } p1 && hold > 0 ? (decimal)hold * p1.PerScu : (decimal?)null,
                };
            }).OrderByDescending(s => s.flown).ThenBy(s => s.hold).ToList();

            return Results.Ok(new
            {
                ready = salvage.Modules.Count > 0,
                salvage.Constants,
                modules = salvage.Modules.Select(m => new { m.Class, m.Name, m.Speed, m.Radius, m.Efficiency, m.Manufacturer, market = Market(m.Class) }),
                heads = salvage.Heads.Select(h => new { h.Class, h.Name, h.Slots, h.Manufacturer, market = Market(h.Class) }),
                ships,
                itemPricesKnown = uex.IsEnabled,
                holdsKnown = lib.Community.HasGarage,
                perHull = "What a given hull is worth scraped is not in the game files: the rule is there and the hull's area and volume it would apply to are not, nor in UEX, nor in the logs.",
            });
        });

        app.MapPost("/api/mining/crack", (MiningCrackRequest request, LogLibrary lib) =>
        {
            var mining = lib.GameCommodities.Mining;
            if (mining.Lasers.Count == 0)
                return Results.BadRequest(new { message = "The game data has not been read yet; Settings says when it is ready." });

            var lasers = mining.Lasers.ToDictionary(l => l.Class, StringComparer.OrdinalIgnoreCase);
            var modules = mining.Modules.ToDictionary(m => m.Class, StringComparer.OrdinalIgnoreCase);
            var gadget = request.Gadget is { Length: > 0 } g ? mining.Gadgets.FirstOrDefault(x => x.Class.Equals(g, StringComparison.OrdinalIgnoreCase)) : null;

            var hull = request.Ship is { Length: > 0 }
                ? MiningShips(lib.Community).FirstOrDefault(s => s.Class.Equals(request.Ship, StringComparison.OrdinalIgnoreCase)) : null;
            if (request.Ship is { Length: > 0 } && hull is null)
                return Results.BadRequest(new { message = "The reference does not know this mining ship." });
            if (hull is not null && (request.Heads?.Count != hull.Heads.Count
                || request.Heads.Where((h, i) => !lasers.TryGetValue(h.Laser, out var laser)
                    || !IndustrialFit.Allows(hull.Heads[i].Stock, hull.Heads[i].Editable, hull.Heads[i].Size, laser.Class, laser.Size)).Any()))
                return Results.BadRequest(new { message = "This head does not fit the ship. Fixed heads must keep their stock laser." });

            var heads = (request.Heads ?? [])
                .Where(h => h.Laser is { Length: > 0 } && lasers.ContainsKey(h.Laser))
                .Select(h => new LaserFit(lasers[h.Laser],
                    (h.Modules ?? []).Where(modules.ContainsKey).Select(m => modules[m]).ToList()))
                .ToList();

            var rock = new RockScan(Math.Max(0, request.MassKg), Math.Clamp(request.Resistance, 0, 100), Math.Clamp(request.Instability, 0, 100));
            var verdict = RockCracking.Assess(mining.Constants, rock, heads, gadget);

            // The matrix keeps the head count and each head's modules and
            // swaps only the laser, size for size.
            var size = heads.FirstOrDefault()?.Laser.Size ?? 1;
            var matrix = mining.Lasers
                .Where(l => l.Size == size && !l.Class.Contains("MPUV", StringComparison.OrdinalIgnoreCase))
                .Where(l => hull is not null
                    ? hull.Heads.All(h => IndustrialFit.Allows(h.Stock, h.Editable, h.Size, l.Class, l.Size))
                    : !IndustrialFit.IsGolemOnly(l.Class) || heads.Any(h => h.Laser.Class.Equals(l.Class, StringComparison.OrdinalIgnoreCase)))
                .Select(l =>
                {
                    var swapped = heads.Count == 0
                        ? [new LaserFit(l, [])]
                        : heads.Select(h => new LaserFit(l, h.Modules)).ToList();
                    var v = RockCracking.Assess(mining.Constants, rock, swapped, gadget);
                    return new { laser = l.Class, l.Name, l.Power, v.PowerDelivered, v.Ratio, v.Verdict, v.MaxCrackableMassKg, v.EffectiveResistancePercent };
                })
                .OrderByDescending(r => r.Ratio);

            return Results.Ok(new { verdict, matrix });
        });

        // The personal armoury as the install has it: every gun with its
        // damage, rate, magazine and fire modes, every piece of armour with
        // the figures that differ between pieces, and UEX's price for each.
        // Nothing here is from the logs, which name the pilot's gear only as
        // it is attached; it is all read from the game files, and the page
        // says so. Ready is false until the install has been read.
        app.MapGet("/api/armoury", (LogLibrary lib, UexData uex) =>
        {
            var armoury = lib.GameCommodities.Armoury;
            // Taken once: the resolver is rebuilt from the atlas on every read of
            // the property, and three thousand pieces each asking for it took
            // thirty seconds.
            var terminals = lib.Terminals;

            // UEX's cheapest terminal for a class, the way the Mining page
            // prices a head. Null is "no terminal recorded", not free.
            // Three terminals is what a row needs; an opened row lists every
            // one, since "where else" is the question a detail is for. Armour
            // stays at three: 2,349 pieces each carrying every terminal would
            // be most of the payload for a list nobody opens piece by piece.
            (decimal? Price, List<object> Shops) Priced(string cls)
            {
                var uuid = lib.GameCommodities.ItemUuid(cls);
                return (uex.ItemPrice(uuid), uex.ItemMarket(uuid)
                    .GroupBy(r => r.Terminal, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.MinBy(r => r.Buy)!)
                    .OrderBy(r => r.Buy)
                    .Take(3)
                    .Select(r =>
                    {
                        var place = terminals.Resolve(r.Terminal);
                        return (object)new { terminal = r.Terminal, place = place?.Name, system = place?.System, price = r.Buy };
                    })
                    .ToList());
            }
            object Market(string cls) { var (price, shops) = Priced(cls); return new { price, shops }; }

            // Every terminal selling any class the game gives this name - the
            // plain item and the finishes UEX files under the same name -
            // one row per terminal at its cheapest, cheapest first.
            object EveryShop(IEnumerable<string> classes)
            {
                var best = classes
                    .SelectMany(cls => uex.ItemMarket(lib.GameCommodities.ItemUuid(cls)))
                    .GroupBy(r => r.Terminal, StringComparer.OrdinalIgnoreCase)
                    .Select(g => g.MinBy(r => r.Buy)!)
                    .OrderBy(r => r.Buy)
                    .ToList();
                var rows = best.Select(r =>
                {
                    var place = terminals.Resolve(r.Terminal);
                    return (object)new { terminal = r.Terminal, place = place?.Name, system = place?.System, price = r.Buy };
                }).ToList();
                return new { price = best.Count > 0 ? (decimal?)best[0].Buy : null, shops = rows };
            }

            // UEX files a gun under whichever of its classes it met first - its
            // P4-AR is behr_rifle_ballistic_01_contestedzonereward, not the
            // plain class - so the plain gun's price is the cheapest across
            // every class the game gives the same name.
            var finishesOf = armoury.Weapons.Where(w => w.BaseClass is not null)
                .GroupBy(w => w.BaseClass!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);
            object WeaponMarket(PersonalWeapon w) =>
                EveryShop(new[] { w }.Concat(finishesOf.GetValueOrDefault(w.Class) ?? []).Where(x => x.Name == w.Name).Select(x => x.Class));

            var weapons = armoury.Weapons.Where(w => w.BaseClass is null).Select(w => new
            {
                w.Class, uuid = lib.GameCommodities.ItemUuid(w.Class), w.Name, w.Kind, w.Weight, w.Size, w.Manufacturer, w.Damage, w.ProjectileSpeed, w.ProjectileLifetime,
                w.DropStart, w.DropPerMetre, w.DropFloor, floorAt = Armoury.FloorAt(w), w.Magazine, w.MagazineClass, w.Mass, w.Explosion,
                modes = ArmouryModeRows(w),
                ports = ArmouryPorts(w, armoury.Attachments),
                market = WeaponMarket(w),
                finishes = (finishesOf.GetValueOrDefault(w.Class) ?? [])
                    .OrderBy(f => f.Name, StringComparer.OrdinalIgnoreCase)
                    .Select(f => new { f.Class, uuid = lib.GameCommodities.ItemUuid(f.Class), f.Name, market = Market(f.Class) }),
            });

            // Colours of one set share every figure, so the page gets a row per
            // set-and-figures with the pieces under it; a set whose figures
            // changed between two editions is two rows, which is the truth.
            var armour = armoury.Armour
                .GroupBy(a => (a.Family, a.Slot, a.Weight, Macro: a.Resistances?.Macro ?? "", a.TemperatureMin, a.TemperatureMax,
                    a.RadiationCapacity, a.RadiationDissipation, a.GForceResistance, a.CapacityMicroScu, a.EmSignature, a.IrSignature, a.MotionPenalty, a.ViewPenalty, a.Mass))
                .Select(g =>
                {
                    var first = g.OrderBy(a => a.Name.Length).ThenBy(a => a.Name, StringComparer.OrdinalIgnoreCase).First();
                    var priced = g.OrderBy(a => a.Name, StringComparer.OrdinalIgnoreCase).Select(a => (a.Class, a.Name, Market: Priced(a.Class))).ToList();
                    var cheapest = priced.Where(p => p.Market.Price is not null).OrderBy(p => p.Market.Price).FirstOrDefault();
                    return new
                    {
                        first.Family, first.Slot, first.Weight, first.Kind, first.Manufacturer, first.Resistances, first.Protects,
                        first.TemperatureMin, first.TemperatureMax, first.RadiationCapacity, first.RadiationDissipation, first.GForceResistance,
                        first.CapacityMicroScu, first.EmSignature, first.IrSignature, first.MotionPenalty, first.ViewPenalty, first.Mass,
                        movementRecord = g.Select(a => a.MovementRecord).FirstOrDefault(m => m is not null),
                        name = first.Name,
                        pieces = priced.Select(p => new { @class = p.Class, uuid = lib.GameCommodities.ItemUuid(p.Class), name = p.Name, market = new { price = p.Market.Price, shops = p.Market.Shops } }).ToList(),
                        market = new { price = cheapest.Market.Price, shops = cheapest.Market.Shops ?? [] },
                    };
                })
                .OrderBy(r => r.Slot, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Weight, StringComparer.OrdinalIgnoreCase).ThenBy(r => r.Family, StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Knives, grenades and attachments: the same finish rule as guns,
            // the plain item priced at the cheapest of its finishes that UEX
            // files under the same name.
            (object Market, List<object> Finishes) Family<T>(string cls, string name, IEnumerable<T> all, Func<T, string> classOf, Func<T, string> nameOf, Func<T, string?> baseOf)
            {
                var finishes = all.Where(x => baseOf(x) == cls).OrderBy(nameOf, StringComparer.OrdinalIgnoreCase).ToList();
                var market = EveryShop(new[] { cls }.Concat(finishes.Where(f => nameOf(f) == name).Select(classOf)));
                return (market, finishes.Select(f => (object)new { @class = classOf(f), uuid = lib.GameCommodities.ItemUuid(classOf(f)), name = nameOf(f), pictured = f is WeaponAttachment { Icon: not null }, market = Market(classOf(f)) }).ToList());
            }

            var melee = armoury.Melee.Where(k => k.BaseClass is null).Select(k =>
            {
                var (market, finishes) = Family(k.Class, k.Name, armoury.Melee, x => x.Class, x => x.Name, x => x.BaseClass);
                return new { k.Class, uuid = lib.GameCommodities.ItemUuid(k.Class), k.Name, k.Manufacturer, k.Mass, k.Slash, k.Stab, k.Impulse, k.Config, market, finishes };
            }).ToList();

            var throwables = armoury.Throwables.Where(g => g.BaseClass is null).Select(g =>
            {
                var (market, finishes) = Family(g.Class, g.Name, armoury.Throwables, x => x.Class, x => x.Name, x => x.BaseClass);
                return new { g.Class, uuid = lib.GameCommodities.ItemUuid(g.Class), g.Name, g.Manufacturer, g.Mass, g.Trigger, g.FuseSeconds, g.Blast, g.Pressure, g.Hazard, market, finishes };
            }).ToList();

            var attachments = armoury.Attachments.Where(a => a.BaseClass is null).Select(a =>
            {
                var (market, finishes) = Family(a.Class, a.Name, armoury.Attachments, x => x.Class, x => x.Name, x => x.BaseClass);
                return new { a.Class, uuid = lib.GameCommodities.ItemUuid(a.Class), a.Name, a.Kind, a.Family, a.Size, a.Manufacturer, a.Mass, a.Effect, unchanged = a.Effect.IsNone, pictured = a.Icon is not null, market, finishes };
            }).ToList();

            return Results.Ok(new
            {
                ready = armoury.Weapons.Count > 0 || armoury.Armour.Count > 0,
                weapons,
                armour,
                melee,
                throwables,
                attachments,
                // One melee config shared by every knife is the finding the
                // page states above the table; more than one means it cannot.
                meleeConfigs = armoury.Melee.Where(k => k.BaseClass is null).Select(k => k.Config).Distinct().Count(),
                // Each body's baseline, for "which suit copes here". The page
                // does the matching: it already holds every set's range.
                climate = armoury.Climate is { } climate
                    ? new
                    {
                        bodies = climate.Bodies.Select(b => new { b.Id, b.Name, b.System, b.Parent, b.Celsius, b.Pressure, b.Humidity, b.NightCooling }),
                        climate.BodyMin, climate.BodyMax, climate.VisorFrost,
                    }
                    : null,
                // The player's G-force profiles and standing speeds, for the
                // suit calculator. Null until the archive has been read again.
                body = armoury.Body,
                itemPricesKnown = uex.IsEnabled,
                // Pictures come from the wiki, and the wiki is asked only once the
                // community dataset is on - the app's consent to talk to the network.
                picturesKnown = lib.Community.IsEnabled,
                counts = new
                {
                    weapons = armoury.Weapons.Count, plain = weapons.Count(), armour = armoury.Armour.Count, sets = armour.Count,
                    melee = armoury.Melee.Count, throwables = armoury.Throwables.Count, attachments = armoury.Attachments.Count,
                },
            });
        });

        // Does a load of crates fit a hull? The grids are the community dump's
        // - one entry per grid the hull places, metres and the largest box
        // each takes - the crates are the install's, and the packing is this
        // app's, on the game's 1.25 m lattice, largest crate first. "Fits" is
        // a packing found; "does not fit" is none found, which for a load
        // within the volume is not proof, and the answer says which.
        app.MapGet("/api/cargo/{className}", (string className, LogLibrary lib) =>
        {
            var ship = CargoHull(lib, className);
            if (ship is null) return Results.NotFound(new { message = "No such ship in the reference." });
            return Results.Ok(new
            {
                ship.Class, ship.Name, ship.CargoScu,
                gridsKnown = ship.Source is not null,
                gridsFrom = ship.Source,
                grids = ship.Grids,
                crates = Crates(lib),
                cratesFromInstall = lib.GameCommodities.Crates.Count > 0,
            });
        });

        app.MapPost("/api/cargo/fit", (CargoFitRequest request, LogLibrary lib) =>
        {
            var hulls = CargoHulls(lib);
            if (hulls.Count == 0)
                return Results.BadRequest(new { message = "No hull's cargo grids are known yet: the install has not been read." });

            var load = new CargoLoad((request.Crates ?? new Dictionary<int, int>()).Where(c => c.Value > 0).ToDictionary(c => c.Key, c => c.Value));
            var crates = Crates(lib);

            // The asked ship in full, with every crate's place.
            object? ship = null;
            if (request.Ship is { Length: > 0 } && CargoHull(lib, request.Ship) is { } asked)
            {
                var fit = CargoFit.Pack(asked.Grids, load, crates);
                ship = new
                {
                    asked.Class, asked.Name, asked.CargoScu,
                    fit.Fits, fit.Left, fit.Reasons, fit.CapacityScu, fit.LoadScu, fit.PlacedScu,
                    grids = fit.Grids.Select(g => new { g.Grid, cells = new { w = g.Cells.W, l = g.Cells.L, h = g.Cells.H }, g.Placed, g.UsedScu, g.RuleIgnored }),
                };
            }

            // Every other hull, in one line each: yours first, then the smallest
            // in the reference that takes it, so "what would carry this" has an
            // answer without opening each ship.
            var flown = lib.Stats().Ships
                .Where(s => s.ClassName is not null)
                .ToDictionary(s => s.ClassName!, s => s, StringComparer.OrdinalIgnoreCase);
            var others = hulls
                .Where(s => s.Grids.Count > 0 && s.Spaceship)
                .Select(s =>
                {
                    var fit = CargoFit.Pack(s.Grids, load, crates);
                    flown.TryGetValue(s.Class, out var mine);
                    return new
                    {
                        s.Class, s.Name, s.CargoScu, fit.Fits, fit.PlacedScu, fit.CapacityScu,
                        flown = mine is not null, hours = mine is not null ? Math.Round(mine.EstimatedTime.TotalHours, 1) : 0,
                    };
                })
                .OrderByDescending(s => s.flown).ThenByDescending(s => s.Fits).ThenBy(s => s.CargoScu).ThenBy(s => s.Name, StringComparer.OrdinalIgnoreCase)
                .ToList();

            return Results.Ok(new
            {
                ship,
                load = new { crates = load.Crates, scu = load.TotalScu, count = load.Count },
                yours = others.Where(s => s.flown).ToList(),
                // The smallest hulls that take it, and no more than a dozen.
                smallest = others.Where(s => !s.flown && s.Fits).Take(12).ToList(),
                cratesFromInstall = lib.GameCommodities.Crates.Count > 0,
            });
        });

        // A gun with attachments on it: the same figures /api/armoury derives
        // for the bare gun, with the pieces' multipliers applied (Armoury.Fitted),
        // and the handling the figures do not show - spread, recoil, sound,
        // zoom - as one combined block. Every piece has to fit the gun by the
        // files' rule and take a slot of its own, so the page cannot ask for a
        // rifle with two suppressors and get a number back.
        app.MapGet("/api/armoury/fit", (string gun, string? with, LogLibrary lib) =>
        {
            var armoury = lib.GameCommodities.Armoury;
            var weapon = armoury.Weapons.FirstOrDefault(w => w.BaseClass is null && w.Class.Equals(gun, StringComparison.OrdinalIgnoreCase));
            if (weapon is null) return Results.NotFound(new { problem = "No such gun in the install." });

            var chosen = new List<(WeaponPort Port, WeaponAttachment Piece)>();
            foreach (var cls in Keys(with))
            {
                var piece = armoury.Attachments.FirstOrDefault(a => a.Class.Equals(cls, StringComparison.OrdinalIgnoreCase));
                if (piece is null) return Results.BadRequest(new { problem = $"No attachment {cls} in the install." });
                if (!weapon.Ports.Any(p => Armoury.Fits(p, piece)))
                    return Results.BadRequest(new { problem = $"{piece.Name} does not fit the {weapon.Name}." });
                var port = weapon.Ports.FirstOrDefault(p => Armoury.Fits(p, piece) && chosen.All(c => c.Port != p));
                if (port is null) return Results.BadRequest(new { problem = $"The {weapon.Name} has one {piece.Kind.ToLowerInvariant()} slot, and {piece.Name} is a second piece for it." });
                chosen.Add((port, piece));
            }

            var effect = Armoury.Combine(chosen.Select(c => c.Piece.Effect));
            var fitted = Armoury.Fitted(weapon, effect);
            return Results.Ok(new
            {
                gun = weapon.Class,
                pieces = chosen.Select(c => new { c.Piece.Class, c.Piece.Name, c.Piece.Kind, slot = c.Port.Slot }),
                effect,
                damage = fitted.Damage,
                projectileSpeed = fitted.ProjectileSpeed,
                modes = ArmouryModeRows(fitted),
            });
        });

        // A picture of a gun or a piece of armour, by the game's uuid: the
        // game files hold only a 64-pixel loadout glyph for a gun and one
        // generic icon per armour class, so the picture is the wiki's, fetched
        // once and kept as the Garage keeps a cooler's. Only an item the
        // Armoury lists is asked for, so the endpoint cannot be used to look
        // up arbitrary ids, and only once the community dataset is on.
        app.MapGet("/api/armoury/picture/{uuid}", async (string uuid, LogLibrary lib, PartPictures pictures, IHttpClientFactory httpFactory, HttpContext ctx) =>
        {
            var armoury = lib.GameCommodities.Armoury;
            bool Is(string cls) => string.Equals(lib.GameCommodities.ItemUuid(cls), uuid, StringComparison.OrdinalIgnoreCase);

            // The install's own picture first: 40 attachments have one, and it
            // needs no network and no consent. Everything else is the wiki's,
            // which is asked only once the community dataset is on.
            if (armoury.Attachments.FirstOrDefault(a => a.Icon is not null && Is(a.Class)) is { Icon: { } icon })
                return ArchivePicture(icon, "attachment-icons");

            if (!lib.Community.IsEnabled) return Results.NotFound();

            var name = armoury.Weapons.Select(w => (w.Class, w.Name))
                .Concat(armoury.Armour.Select(a => (a.Class, a.Name)))
                .Concat(armoury.Melee.Select(k => (k.Class, k.Name)))
                .Concat(armoury.Throwables.Select(g => (g.Class, g.Name)))
                .Concat(armoury.Attachments.Select(a => (a.Class, a.Name)))
                .Where(i => Is(i.Class))
                .Select(i => i.Name)
                .FirstOrDefault();
            if (name is null) return Results.NotFound();

            var picture = await pictures.GetItemAsync(httpFactory.CreateClient("community"), uuid, name, ctx.RequestAborted);
            if (picture is null) return Results.NotFound();

            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.File(picture.Bytes, picture.ContentType);
        });

        // What the game says each place has. Separate from the service badges,
        // which are UEX's account of where you can actually trade: this is the
        // star map's own list, and the two disagree usefully often.
        // Whether the install has been read yet. Every page backed by it is
        // empty until this says ready, and several of them used to suggest
        // downloading 110 MB to fix what was a thirty-second wait.
        app.MapGet("/api/gamedata", (GameDataStatus status) => status.Snapshot());

        app.MapGet("/api/map/amenities", (LogLibrary lib) =>
            lib.GameCommodities.Places
                .Where(p => p.Value.Amenities.Count > 0)
                .Select(p => new { place = p.Key, amenities = p.Value.Amenities })
                .OrderBy(p => p.place, StringComparer.OrdinalIgnoreCase));

        /*
         * Stage is worked out from the record rather than stored, so it has to
         * be projected here - the raw record does not carry it, and a page
         * reading run.stage off the bare list would silently get nothing.
         */
        app.MapGet("/api/mining/log", (MiningLogStore runs) =>
        {
            var now = DateTimeOffset.UtcNow;

            return runs.All().Select(run => new
            {
                run.Id, run.At, run.Place, run.Resource, run.Scu, run.Quality,
                run.Revenue, run.Note, run.Refinery, run.SoldAt,
                Stage = run.StageAt(now),
                run.Lost,
            });
        });

        app.MapPost("/api/mining/log", (MiningLogStore runs, MiningRunEntry body) =>
            runs.Add(body.Place, body.Resource, body.Scu, body.Quality, body.Revenue, body.Note)
                is { } added
                ? Results.Ok(added)
                : Results.BadRequest(new { problem = "A run needs a resource and some SCU." }));

        /*
         * Deletes note a tombstone as well as removing the record. A restore
         * otherwise cannot tell "you never had this" from "you threw this
         * away", and the quiet answer - hand it back - is the wrong one.
         * Recorded here rather than in the stores because this is where the
         * pilot's intent to delete is actually expressed.
         */
        /*
         * A haul from the rock to the money. Every stage is typed, because the
         * game logs no extraction, no refinery order placed and no collection - so this
         * is the pilot writing down what they did, and it stays on its own side
         * of the wall from anything observed.
         */
        app.MapPost("/api/mining/log/{id}/submit",
            (MiningLogStore runs, string id, RefineryRequest body) =>
            runs.Submit(id, body.Place, body.Method, body.Cost, body.ExpectedAt, DateTimeOffset.UtcNow)
                ? Results.Ok(new { id })
                : Results.BadRequest(new { problem = "That haul is not waiting to be refined." }));

        app.MapPost("/api/mining/log/{id}/collect", (MiningLogStore runs, string id, double? yield) =>
            runs.Collect(id, yield, DateTimeOffset.UtcNow)
                ? Results.Ok(new { id })
                : Results.BadRequest(new { problem = "That haul is not at a refinery." }));

        app.MapPost("/api/mining/log/{id}/sell", (MiningLogStore runs, string id, decimal? revenue) =>
            runs.Sell(id, revenue, DateTimeOffset.UtcNow)
                ? Results.Ok(new { id })
                : Results.BadRequest(new { problem = "That haul has not been collected yet." }));

        // What is owed to you right now, soonest first.
        // What a run waiting on a refinery might come back as, in aUEC: the
        // SCU that went in at UEX's best refined price, then the station's
        // bonus on top when the yields feed reports one for that ore there.
        // Before the method's own yield, which nobody publishes - the feed
        // rates a method 1 to 3 and the install names it and no more - and
        // before whatever the refinery charged, so it is called a ceiling.
        app.MapGet("/api/mining/pending", (MiningLogStore runs, UexData uex, UexFeeds feeds) =>
            runs.Pending(DateTimeOffset.UtcNow).Select(run =>
            {
                var method = run.Refinery?.Method is { Length: > 0 } m
                    ? feeds.RefineryMethods.FirstOrDefault(x => x.Name.Contains(m, StringComparison.OrdinalIgnoreCase) || m.Contains(x.Name, StringComparison.OrdinalIgnoreCase) || x.Code.Equals(m.Trim(), StringComparison.OrdinalIgnoreCase))
                    : null;
                return new
                {
                    run.Id,
                    run.Place,
                    run.Resource,
                    run.Scu,
                    Stage = run.StageAt(DateTimeOffset.UtcNow),
                    run.Refinery,
                    Estimate = RefineryEstimate(run, uex, feeds),
                    Method = method,

                    // Said rather than computed on the page, so one build cannot
                    // word this differently from another.
                    Caveat = "The game logs a refinery order only when it finishes, so this is the time you told us to expect. "
                        + "A screenshot of the terminal puts the order under Refinery orders on the game's own clock.",
                };
            }));

        app.MapDelete("/api/mining/log/{id}", (MiningLogStore runs, TombstoneStore deleted, string id) =>
        {
            var removed = runs.Remove(id);
            if (removed) deleted.Record(TombstoneStore.Kinds.Mining, id);

            return Results.Ok(new { removed });
        });

        app.MapPost("/api/goal", (GoalStore goals, Goal? body) =>
            Results.Ok(new { goal = goals.Save(body) }));

        app.MapGet("/api/spending", (LogLibrary lib) =>
        {
            var stats = lib.Stats();
            return Results.Ok(new
            {
                total = stats.Spend,
                count = stats.PurchaseCount,
                shops = stats.Shops,
                items = stats.Items
            });
        });

        app.MapGet("/api/ledger", (LogLibrary lib, int? days) => lib.Ledger(days ?? 0));

        // The balance, which the ledger alone can never state: the last figure a
        // screenshot showed, carried forward by the movements logged since. An
        // object either way, so the page can tell "nothing read yet" from a
        // request that failed.
        // Since 1.2.75 the game's telemetry is the newer word when it has one,
        // and every change it reported is set against the ledger: the moves no
        // log line explains come back as "unlogged", newest first.
        app.MapGet("/api/ledger/wallet", (LogLibrary lib, ScreenReadingStore readings, TelemetryWalletStore game) =>
        {
            var points = game.Points;
            var spans = game.Spans;
            var unlogged = points.Count > 1
                ? WalletMoves.Unlogged(points, lib.Ledger()).Reverse().Take(20).ToArray()
                : [];
            return Results.Ok(new
            {
                read = WalletStandings.Now(readings, lib, game),
                unlogged,
                gameSince = points.Count > 0 ? points[0].At : (DateTimeOffset?)null,
                // Money by day from the balance (1.3.83): the trend the ledger's own lines cannot draw.
                days = BalanceRates.ByDay(points, spans, TimeZoneInfo.Local).Take(30).ToArray(),
                spansSince = spans.Count > 0 ? spans[0].From : (DateTimeOffset?)null,
            });
        });

        // The Ledger's money section (1.4.1): the balance over the period, where
        // it came from and went by ledger kind, best and worst days, weeks and
        // sessions. The same period as the table; 0 is all of it.
        app.MapGet("/api/ledger/money", (LogLibrary lib, TelemetryWalletStore game, int? days) =>
            MoneyStats.For(game.Points, game.Spans, lib.Ledger(), TimeZoneInfo.Local, DateTimeOffset.UtcNow, days ?? 0));

        /*
         * Why a number is what it is: the rule that made it, the records behind
         * it, and what was left out.
         *
         * A figure nobody has taught this to explain is absent rather than
         * empty. Answering with a blank explanation would say "there is nothing
         * behind this number", which is a far stronger claim than "no one has
         * written that down yet".
         */
        app.MapGet("/api/explain", (string? figure, int? days, LogLibrary lib) =>
            Explanations.For(figure, lib, days ?? 0) is { } explained
                ? Results.Ok(explained)
                : Results.NotFound(new
                {
                    problem = "Nothing here knows how to explain that figure yet.",
                    known = Explanations.Known,
                }));

        // Trades with the UEX comparison joined on: what the best sell was, so
        // the page can say what a sale left on the table.
        app.MapGet("/api/commodities", (LogLibrary lib, UexData uex, int? days) =>
            lib.Trades(days ?? 0).Select(t => new
            {
                t.At,
                t.IsSell,
                t.Place,
                t.PlaceId,
                t.Scu,
                t.Amount,
                t.UnitPrice,
                t.Mode,
                t.Commodity,
                uexBestSell = t.IsSell && t.Commodity is not null
                    ? uex.Best(t.Commodity)?.BestSell
                    : null
            }));

        // Trading opportunities from wherever the player is: what this place's
        // terminal sells cheap, and where it fetches the most. Empty terminal
        // means the place matched nothing on UEX and the card says so.
        app.MapGet("/api/trade/advice", (UexData uex, string place) => new
        {
            place,
            terminal = uex.TerminalFor(place),
            opportunities = uex.Opportunities(place)
        });

        // What the pilot owns, priced: fleet at in-game purchase prices, kit
        // and stash at item prices, plus what dying costs. Every number here is
        // an estimate built on community prices and says so in the UI.
        app.MapGet("/api/assets", (LogLibrary lib, UexData uex, UexFeeds feeds, ScreenReadingStore readings) =>
        {
            var stats = lib.Stats();

            var fleet = stats.Ships.Select(s => new
            {
                s.Name,
                price = uex.VehiclePrice(s.Reference?.Name ?? s.Name),

                // A ship you can rent is a ship that might be a rental; the
                // page says so rather than deciding for the player.
                rental = feeds.CheapestRental(s.Reference?.Name ?? s.Name)
            }).ToList();

            // A ship known only from a photographed loadout has a card on the
            // Fleet page and is counted in its roster, but only the flown ones
            // were priced here (1.4.59): it added nothing to the fleet's value
            // and its card said "not sold in game" of a ship nobody had looked up.
            fleet.AddRange(FleetAssets.PhotographedOnly(stats.Ships.Select(s => s.Name), readings.LatestLoadouts().Select(s => s.Loadout?.Ship))
                .Select(name => new { Name = name, price = uex.VehiclePrice(name), rental = feeds.CheapestRental(name) }));

            var loadout = stats.Loadout
                .SelectMany(slot => slot.Items)
                .Select(i => new { i.Name, price = uex.ItemPrice(i.Reference?.Uuid) })
                .ToList();

            var stash = stats.Stash
                .Select(s =>
                {
                    var items = s.Groups.SelectMany(g => g.Items).ToList();
                    var priced = items
                        .Select(i => uex.ItemPrice(lib.ItemUuid(i.ItemClass)))
                        .Where(p => p is not null)
                        .Select(p => p!.Value)
                        .ToList();

                    return new
                    {
                        location = s.Name,
                        value = priced.Sum(),
                        priced = priced.Count,
                        items = s.ItemCount
                    };
                })
                .ToList();

            // Claim exposure: deaths per session times the expedite fee of the
            // ships flown that session. The log never says which ship died, so
            // this is labelled an estimate and computed conservatively from the
            // session average.
            decimal claimExposure = 0;
            foreach (var session in lib.Sessions())
            {
                if (session.Deaths == 0)
                    continue;

                var fees = session.Ships
                    .Select(ship => lib.Community.Ship($"{ship.Manufacturer}_{ship.Model}")?.ExpeditedCost)
                    .Where(f => f > 0)
                    .Select(f => f!.Value)
                    .ToList();

                if (fees.Count > 0)
                    claimExposure += session.Deaths * (decimal)fees.Average();
            }

            return Results.Ok(new
            {
                fleet,
                fleetValue = fleet.Sum(f => f.price?.Price ?? 0),
                fleetPriced = fleet.Count(f => f.price is not null),
                loadoutValue = loadout.Sum(l => l.price ?? 0),
                loadoutPriced = loadout.Count(l => l.price is not null),
                loadoutItems = loadout.Count,
                stash,
                stashValue = stash.Sum(s => s.value),
                claimExposure,
                priced = uex.IsEnabled && lib.Community.IsEnabled
            });
        });

        // Items observed entering the player's inventories - the Loot page.
        // Priced at the endpoint rather than in the library, the same join the
        // stash uses: the item class names a community entry, which carries the
        // uuid UEX prices against.
        //
        // Two sources, in confidence order. A receipt is this install's own -
        // the game charged for it, so it settles both the price and the fact
        // that the thing is sold at all. UEX is broader but crowd-sourced, and
        // misses 29 of the 106 items these logs prove were bought at a kiosk.
        // Neither is a catalogue, so "sold" is a floor and the page says so.
        app.MapGet("/api/loot", (LogLibrary lib, UexData uex, int? days) =>
        {
            var receipts = lib.Receipts();
            var loot = lib.GameCommodities.Loot;

            return lib.Pickups(days ?? 0).Select(p =>
            {
                var uuid = lib.ItemUuid(p.ItemClass);
                var receipt = receipts.GetValueOrDefault(p.ItemClass);
                var listed = uex.TypicalItemPrice(uuid);

                // What the game's own tables say beside what was found: the
                // best single roll anywhere, and how many kinds of place and
                // body can produce it at all.
                var hits = loot.For(p.ItemClass);
                var best = hits.Count > 0 ? hits.MaxBy(h => h.PerRoll) : null;

                return new
                {
                    p.At,
                    p.Item,
                    p.ItemClass,
                    p.Place,
                    p.Category,
                    price = listed ?? receipt?.UnitPrice,
                    pricedFrom = listed is not null ? "market" : receipt is not null ? "receipt" : null,
                    sold = uex.ItemMarket(uuid).Count > 0 || receipt is not null,
                    bestRoll = best?.PerRoll,
                    bestFrom = best is null ? null : LootSourceLabel(best.Source),
                    lootSources = hits.Select(h => (h.Source.Kind, h.Source.Preset)).Distinct().Count()
                };
            });
        });

        // Where an item can be found, from the game's loot tables - the
        // loot-verse question answered from this install rather than a site.
        // Every row is a kind of place or body and a per-roll estimate; how
        // many rolls a container makes depends on its size and is not in the
        // number, which the page says.
        app.MapGet("/api/loot/where", (LogLibrary lib, UexData uex, string item) => LootWhere(lib, uex, item));

        // Every item the tables can produce whose name or class holds the
        // query, best roll first - the search box on the Loot page.
        // A whole list at once - the Checklists page's "Where to get these".
        // For each line, where it can be found, who carries it, where it is
        // sold and whether it can be crafted; and the places that yield the
        // most of the list, which is what loot-verse calls the basket.
        app.MapPost("/api/loot/farm", (LogLibrary lib, UexData uex, FarmRequest body) =>
        {
            var loot = lib.GameCommodities.Loot;
            var index = LootNameIndex(lib);
            var receipts = lib.Receipts();

            var names = (body.Names ?? [])
                .Select(n => n?.Trim() ?? "")
                .Where(n => n.Length > 0)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(60)
                .ToList();

            var found = names
                .Select(n => (Written: n, Class: index.TryGetValue(n, out var c) ? c : null))
                .ToList();

            var resolved = found.Where(f => f.Class is not null).ToList();
            var ranked = LootBasket.Rank(
                [.. resolved.Select(f => (f.Class!, loot.PlacesFor(f.Class)))], take: int.MaxValue);
            var basket = ranked.Take(10).ToList();

            // One crate set placed at forty security posts makes forty equal
            // places; the page says so rather than letting the first ten look best.
            var tied = basket.Count == 0 ? 0 : ranked.Count(p =>
                p.Items.Count == basket[0].Items.Count && Math.Abs(p.Score - basket[0].Score) < 1e-9);

            var crafted = lib.GameCommodities.Blueprints
                .Where(b => b.Kind == "creation")
                .GroupBy(b => b.OutputClass, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            return new
            {
                uex = uex.IsEnabled,
                tied,
                items = resolved.Select(f =>
                {
                    var itemClass = f.Class!;
                    var places = loot.PlacesFor(itemClass);
                    var best = places.FirstOrDefault(p => p.Name is not null) ?? places.FirstOrDefault();
                    var npc = loot.NpcsFor(itemClass)
                        .GroupBy(n => LootLabels.Npc(n.Npc))
                        .Select(g => new { label = g.Key, share = g.Max(n => n.Share) })
                        .OrderByDescending(n => n.share)
                        .FirstOrDefault();
                    var recipe = crafted.GetValueOrDefault(itemClass);

                    return new
                    {
                        written = f.Written,
                        itemClass,
                        name = lib.ItemName(itemClass),
                        places = places.Count,
                        best = best is null ? null : new
                        {
                            best.Name,
                            best.Body,
                            chance = best.Best.PerRoll * best.Best.Source.SlotChance,
                        },
                        npcs = loot.NpcsFor(itemClass).Select(n => LootLabels.Npc(n.Npc)).Distinct().Count(),
                        npc,
                        ships = loot.ShipsFor(itemClass).Count,
                        buy = CheapestSeller(lib, uex, itemClass),
                        paid = WhatYouPaid(lib, receipts, itemClass),
                        craft = recipe is null ? null : new { recipe.CraftSeconds, recipe.Materials },
                    };
                }),
                places = basket.Select(p => new
                {
                    p.Name,
                    p.Body,
                    p.Id,
                    p.Spots,
                    score = p.Score,
                    items = p.Items.Select(i => new { itemClass = i.Item, name = lib.ItemName(i.Item), i.Chance }),
                }),
                unmatched = found.Where(f => f.Class is null).Select(f => f.Written),
            };
        });

        app.MapGet("/api/loot/search", (LogLibrary lib, string q) =>
        {
            var loot = lib.GameCommodities.Loot;
            var term = (q ?? "").Trim();
            if (term.Length < 2) return Results.Ok(Array.Empty<object>());

            // What the tables roll, and the parts NPC ships fly with: a power
            // plant comes off a ship, never out of a crate.
            var found = loot.Items
                .Where(loot.CanRoll)
                .Concat(loot.Ships.Keys)
                .Concat(loot.Npcs.Keys)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Select(c => (Class: c, Name: lib.ItemName(c)))
                .Where(i => i.Name.Contains(term, StringComparison.OrdinalIgnoreCase)
                    || i.Class.Contains(term, StringComparison.OrdinalIgnoreCase))
                .Take(400)
                .Select(i =>
                {
                    var hits = loot.For(i.Class);
                    return new
                    {
                        itemClass = i.Class,
                        name = i.Name,
                        bestRoll = hits.Count > 0 ? hits.Max(h => h.PerRoll) : (double?)null,
                        sources = hits.Select(h => (h.Source.Kind, h.Source.Preset)).Distinct().Count(),
                        ships = loot.ShipsFor(i.Class).Count,
                        npcs = loot.NpcsFor(i.Class).Select(n => LootLabels.Npc(n.Npc)).Distinct().Count()
                    };
                })
                .OrderByDescending(i => i.bestRoll ?? -1)
                .ThenByDescending(i => i.ships)
                .ThenByDescending(i => i.npcs)
                .Take(60)
                .ToList();

            return Results.Ok(found);
        });
        app.MapGet("/api/contracts", (LogLibrary lib, int? days) => lib.Contracts(days ?? 0));

        // Work done per faction, and the little reputation anyone has written
        // down. See LogLibrary.Standings for why those are two different things.
        app.MapGet("/api/standing", (LogLibrary lib, int? days) => lib.Standings(days ?? 0));

        // Reputation as the Rep app showed it, one photograph at a time. The
        // logs have none of it; see ReputationBoards. Whether this copy can
        // read screenshots at all goes with it, so an empty page can say why.
        app.MapGet("/api/reputation", (
            LogLibrary lib, ScreenReadingStore readings, ScreenInsightService insight, ScreenSettingsStore settings) =>
        {
            var board = ReputationBoards.Build(
                readings.ReputationHistory(), lib.GameCommodities.Reputation, [.. lib.ContractRecords()]);

            // Waiting to be read again, which needs the file; a reading whose
            // file has gone stays on the page without a rank.
            var waiting = insight.Unmeasured(install?.RootPath).Count;

            return new
            {
                board.Organisations,
                // 5.0's guilds, listed whether or not a screenshot has shown
                // them: what raises each is in the game files, not the photos.
                guilds = ReputationBoards.Guilds(lib.GameCommodities.Reputation, board.Organisations),
                board.Readings,
                unmeasured = waiting,
                unmeasurable = Math.Max(0, board.Unmeasured - waiting),
                canRead = insight.CanReadScreenshots,
                watching = settings.Current.Mode == ScreenMode.Screenshots && settings.Current.WatchScreenshots,
                ladders = lib.GameCommodities.Reputation.Scopes.Count,
            };
        });

        // An organisation's own mark, out of the game files, by the record id
        // the board handed the page. Only an id the catalogue knows is looked
        // up, so this cannot be pointed at any other archive entry.
        app.MapGet("/api/reputation/logo/{id}", (string id, LogLibrary lib, HttpContext ctx) =>
        {
            if (ReputationBoards.LogoEntry(id, lib.GameCommodities.Reputation) is not { } entry)
                return Results.NotFound();

            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return ArchivePicture(entry, "rep-logos");
        });

        // A guild's Career board header, by the guild id the board handed the
        // page; like the logos, only an id the catalogue knows is looked up.
        app.MapGet("/api/reputation/banner/{id}", (string id, LogLibrary lib, HttpContext ctx) =>
        {
            if (ReputationBoards.BannerEntry(id, lib.GameCommodities.Reputation) is not { } entry)
                return Results.NotFound();

            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return ArchivePicture(entry, "rep-banners");
        });

        // Who the party channel has named. See LogLibrary.Wingmen for why these
        // are floors rather than totals.
        app.MapGet("/api/crew", (LogLibrary lib, int? days) => lib.Wingmen(days ?? 0));

        // Its own route rather than a field on the crew rows: a pilot appears
        // once per ship here, so folding it in would either repeat every other
        // count or need the page to flatten it back out.
        app.MapGet("/api/crew/ships", (LogLibrary lib, int? days) => lib.SharedShips(days ?? 0));

        // Every shard the logs have placed this install on, with what the pilot
        // wrote about each. One request rather than two because the page's
        // whole point is the join: a visit without its note is a row of
        // numbers, and a note without its visits is advice about nowhere.
        app.MapGet("/api/servers", (LogLibrary lib, ShardNoteStore shards, LiveSessionService live) =>
        {
            var notes = shards.All().ToDictionary(n => n.Shard, StringComparer.Ordinal);
            // The live summary replaces the last stored Game.log copy, so the
            // row on screen is the active stay, with its real duration and
            // an explicit Open ending rather than a guessed disconnection.
            var liveSummary = live.LiveSummary;
            var rows = lib.Shards(liveSummary);
            var currentShard = liveSummary.CurrentShard;

            // A note on a shard the logs no longer carry - the backups rolled,
            // or the note came in a restore from another machine - is still the
            // pilot's, and still shown, with nothing counted against it.
            var orphans = notes.Values
                .Where(n => rows.All(r => r.Shard != n.Shard))
                .Select(n => ShardName.TryParse(n.Shard, out var name)
                    ? new ShardRecord(n.Shard, name.Region, name.RegionCode, name.Deployment, name.Number,
                        false, 0, 0, TimeSpan.Zero, n.CreatedAt, n.CreatedAt,
                        new Dictionary<string, int>(), ShardLeave.LogEnded, null, [], TimeSpan.Zero)
                    : null)
                .OfType<ShardRecord>();

            return new
            {
                current = currentShard,
                newestDeployment = rows.FirstOrDefault(r => r.Current)?.Deployment,
                servers = rows.Concat(orphans).Select(r => new
                {
                    r.Shard, r.Region, r.RegionCode, r.Deployment, r.Number, r.Current,
                    r.Visits, r.Sessions,
                    time = r.Time.TotalSeconds,
                    r.First, r.Last, r.Endings, r.LastEnding, r.LastSession, r.Places,
                    lastDuration = r.LastDuration.TotalSeconds,
                    note = notes.GetValueOrDefault(r.Shard)?.Note,
                    favorite = notes.GetValueOrDefault(r.Shard)?.Favorite ?? false,
                    seenName = notes.GetValueOrDefault(r.Shard)?.SeenName,
                    disposition = notes.GetValueOrDefault(r.Shard)?.Disposition,
                    noted = notes.GetValueOrDefault(r.Shard)?.UpdatedAt
                })
            };
        });

        app.MapPut("/api/servers/{shard}/note", (string shard, ShardNoteStore shards, TombstoneStore deleted, ShardNoteRequest body) =>
        {
            var kept = shards.SetNote(shard, body.Note);

            // Emptied is deleted: a restore must not bring the old note back.
            if (kept is null) deleted.Record(TombstoneStore.Kinds.Shards, shard);
            else deleted.Forget(TombstoneStore.Kinds.Shards, shard);

            return Results.Ok(new { shard, note = kept?.Note, favorite = kept?.Favorite ?? false,
                seenName = kept?.SeenName, disposition = kept?.Disposition });
        });

        app.MapPut("/api/servers/{shard}/favorite", (string shard, ShardNoteStore shards, TombstoneStore deleted, ShardFavoriteRequest body) =>
        {
            var kept = shards.SetFavorite(shard, body.Favorite);

            if (kept is null) deleted.Record(TombstoneStore.Kinds.Shards, shard);
            else deleted.Forget(TombstoneStore.Kinds.Shards, shard);

            return Results.Ok(new { shard, note = kept?.Note, favorite = kept?.Favorite ?? false,
                seenName = kept?.SeenName, disposition = kept?.Disposition });
        });

        app.MapPut("/api/servers/{shard}/seen-name", (string shard, ShardNoteStore shards, TombstoneStore deleted, ShardSeenNameRequest body) =>
        {
            var kept = shards.SetSeenName(shard, body.Name);
            if (kept is null) deleted.Record(TombstoneStore.Kinds.Shards, shard);
            else deleted.Forget(TombstoneStore.Kinds.Shards, shard);
            return Results.Ok(new { shard, note = kept?.Note, favorite = kept?.Favorite ?? false,
                seenName = kept?.SeenName, disposition = kept?.Disposition });
        });

        app.MapPut("/api/servers/{shard}/disposition", (string shard, ShardNoteStore shards, TombstoneStore deleted, ShardDispositionRequest body) =>
        {
            var kept = shards.SetDisposition(shard, body.Disposition);
            if (kept is null) deleted.Record(TombstoneStore.Kinds.Shards, shard);
            else deleted.Forget(TombstoneStore.Kinds.Shards, shard);
            return Results.Ok(new { shard, note = kept?.Note, favorite = kept?.Favorite ?? false,
                seenName = kept?.SeenName, disposition = kept?.Disposition });
        });

        // What the logs are still carrying. Unscoped by wipe on purpose - see
        // LogLibrary.Signals.
        app.MapGet("/api/signals", (LogLibrary lib) => lib.Signals());

        // The community catalogue joined onto this install's trades, plus UEX
        // live prices when that integration is on. Empty until the community
        // dataset is enabled, and the page explains that.
        app.MapGet("/api/market", (LogLibrary lib, UexData uex) =>
            lib.Market(uex).Select(entry => new
            {
                entry.Id,
                entry.Name,
                entry.Groups,
                entry.Sold,
                entry.Bought,
                entry.MyScuSold,
                entry.MyScuBought,
                entry.MyRevenue,
                entry.MyTrades,
                entry.Source,
                uex = uex.Best(entry.Name)
            }));

        // ---- reference catalogues: pure information display, no player ----
        // ---- data - what the community digest describes, priced by UEX ----

        MapReference(app);
        MapMissions(app);

        // Manufacturer codes to full names, for every page that shows a maker.
        app.MapGet("/api/manufacturers", (LogLibrary lib) => lib.Community.Manufacturers);

        // Every crafting blueprint, with the crafted item's shop price joined
        // by uuid - so crafting can be weighed against just buying one.
        app.MapGet("/api/reference/blueprints", (LogLibrary lib, UexData uex) =>
        {
            // The toast names a blueprint loosely ("Defiant"), the catalogue
            // names its output fully ("Defiant Ballistic Repeater"), so the
            // join is by name rather than an equality: BlueprintsNamed.
            var held = lib.BlueprintsHeld();

            // Said apart on the page, because "the log saw you get it" and "you
            // said you have it" are different kinds of knowing.
            var byHand = lib.BlueprintsMarkedByHand();

            // The install describes the recipe itself; the download adds how a
            // blueprint is obtained, which is not in the game files this reads.
            if (lib.GameCommodities.Blueprints.Count > 0)
            {
                var sources = lib.GameCommodities.Scenarios.BlueprintSources;
                return lib.GameCommodities.Blueprints.Select(b =>
                {
                    var facts = lib.GameCommodities.Item(b.OutputClass);
                    var mine = held.GetValueOrDefault(b.Output);
                    var shelf = BlueprintCategory.Of(facts?.Type, facts?.SubType, b.Output, b.OutputClass);

                    return (object)new
                    {
                        b.Output,
                        outputClass = b.OutputClass,
                        Type = facts?.Type,
                        Grade = facts?.Grade ?? 0,
                        Size = facts?.Size ?? 0,
                        category = shelf.Key,
                        part = shelf.Part,
                        weight = shelf.Weight,
                        // Contracts and event tiers known to pay one of its pools;
                        // none on 5.0 for 887 of 1,720.
                        ways = b.RewardPools.Sum(p => sources.TryGetValue(p, out var known) ? known.Count : 0),
                        b.Kind,
                        b.CraftSeconds,
                        // 5.0's ship fabricators: armour in 0.7 of the time.
                        faster = b.Faster ?? [],
                        b.Materials,
                        // The crafting settings' starting whitelist: nine on 4.10.2.
                        @default = b.Default,
                        b.RewardPools,
                        shopPrice = uex.ItemPrice(lib.ItemUuid(b.OutputClass)),
                        owned = mine is not null,
                        receivedAt = mine?.At,
                        byHand = mine is not null && byHand.Contains(mine.Name),
                        source = "install"
                    };
                });
            }

            return lib.Community.Blueprints.Select(b =>
            {
                var mine = held.GetValueOrDefault(b.Output);
                var shelf = BlueprintCategory.Of(b.Type, null, b.Output, null);

                return (object)new
                {
                    b.Output,
                    b.Type,
                    b.Grade,
                    category = shelf.Key,
                    part = shelf.Part,
                    b.Kind,
                    b.CraftSeconds,
                    b.Materials,
                    @default = b.Default,
                    b.RewardPools,
                    shopPrice = uex.ItemPrice(b.OutputUuid),
                    owned = mine is not null,
                    receivedAt = mine?.At,
                    byHand = mine is not null && byHand.Contains(mine.Name),
                    source = "dataset"
                };
            });
        });

        // What the logs say you were given, whether or not the catalogue
        // recognises the name.
        app.MapGet("/api/blueprints/owned", (LogLibrary lib) => lib.Blueprints());

        // The pilot's own word on a blueprint, for when the logs cannot know:
        // the ones that said so were lost with a reinstall, or a toast named
        // something they do not hold.
        app.MapPost("/api/blueprints/mine", (LogLibrary lib, BlueprintMineRequest body) =>
        {
            var output = body.Output?.Trim();
            if (string.IsNullOrEmpty(output) || output.Length > 200)
                return Results.BadRequest(new { message = "Name the blueprint." });

            lib.SetBlueprintOwned(output, body.Owned, DateTimeOffset.UtcNow);
            return Results.Ok(new { owned = lib.BlueprintReceived(output) is not null });
        });

        // The starmap's own paragraph about one place, for the map detail card.
        // The install carries the star map's own account of a place - its
        // paragraph, what it orbits, and the services it lists - so this answers
        // without the download; the download stays the fallback for the
        // paragraph where the install has none.
        app.MapGet("/api/map/lore", (LogLibrary lib, string name) =>
        {
            var place = lib.GameCommodities.Place(name);
            var lore = place?.Description ?? lib.Community.PlaceLore(name);

            if (lore is null && place is null) return Results.NotFound();

            return Results.Ok(new
            {
                lore,
                place?.Parent,
                place?.Kind,
                amenities = place?.Amenities ?? []
            });
        });

        // The game's own deposit spawn tables, with UEX's best sell joined on
        // resources that are also commodities - what to mine AND what it pays.
        app.MapGet("/api/reference/resources", (LogLibrary lib, UexData uex, UexFeeds feeds) =>
        {
            // Raw ore is listed under its own name ("Quartz (Raw)"), so the
            // join tries the decorated form the raw tables actually use.
            var raw = feeds.RawOrePrices
                .GroupBy(r => r.Commodity, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.MaxBy(r => r.Sell)!, StringComparer.OrdinalIgnoreCase);

            var refineries = feeds.RefineryYields
                .GroupBy(r => r.Commodity, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.OrderByDescending(r => r.Yield).ToList(),
                    StringComparer.OrdinalIgnoreCase);

            var spawns = SpawnMerge.Merge(lib.GameCommodities.Spawns, lib.Community.ResourceSpawns);

            return spawns.Select(s =>
            {
                var best = uex.Best(s.Resource);
                raw.TryGetValue($"{s.Resource} (Raw)", out var rawRow);
                rawRow ??= raw.GetValueOrDefault(s.Resource);

                var refinery = refineries.GetValueOrDefault($"{s.Resource} (Ore)")
                    ?? refineries.GetValueOrDefault(s.Resource);
                var bestRefinery = refinery?.FirstOrDefault();

                return new
                {
                    s.Resource,
                    s.Deposit,
                    s.MinPercent,
                    s.MaxPercent,
                    s.Kind,
                    s.Location,
                    s.System,
                    s.Group,
                    s.GroupChance,
                    s.Share,
                    s.Quality,
                    s.RespawnSeconds,
                    s.Source,
                    bestSell = best?.BestSell > 0 ? best.BestSell : (decimal?)null,
                    bestSellTerminal = best?.BestSell > 0 ? best.BestSellTerminal : null,
                    rawSell = rawRow?.Sell,
                    rawTerminal = rawRow?.Terminal,
                    refineryYield = bestRefinery?.Yield,
                    refineryTerminal = bestRefinery?.Terminal
                };
            });
        });

        app.MapGet("/api/reference/items", (LogLibrary lib, UexData uex) =>
            lib.Items()
                .Select(item =>
                {
                    var stock = uex.ItemMarket(item.Uuid);
                    var loot = lib.GameCommodities.Loot;
                    var rolls = loot.For(item.ClassName);
                    var cheapest = stock.Count > 0 ? stock.MinBy(r => r.Buy) : null;

                    return new
                    {
                        className = item.ClassName,
                        item.Name,
                        item.Type,
                        item.SubType,
                        item.Size,
                        item.Grade,
                        item.Manufacturer,
                        item.Source,
                        item.Description,
                        item.Tags,
                        item.MicroScu,
                        price = uex.ItemPrice(item.Uuid),
                        stockedAt = stock.Count,
                        cheapestAt = cheapest?.Terminal,
                        terminals = stock.Count > 0
                            ? stock.OrderBy(r => r.Buy).Select(r => $"{r.Terminal} — {r.Buy:N0} aUEC")
                            : null,
                        // Whether the game's own files put it anywhere to be found:
                        // the best single roll, and who wears or flies with it.
                        bestRoll = rolls.Count > 0 ? rolls.Max(h => h.PerRoll) : (double?)null,
                        npcs = loot.NpcsFor(item.ClassName).Count,
                        ships = loot.ShipsFor(item.ClassName).Count
                    };
                }));

        // Hauls worth flying, sized to a hold and a wallet the caller names.
        // Each end of a haul carries the map's own id for it where the terminal
        // could be matched, so planning a run puts real dots on the map instead
        // of the page guessing at the names a second time.
        app.MapGet("/api/routes", (LogLibrary lib, UexData uex, double? scu, decimal? capital, string? from,
            string? ranking, bool? freshOnly, string? evidence, string? safety, string? pad) =>
        {
            // The security and pad answers live in RouteEnds, shared with the
            // circuits endpoint so the panel under the table cannot disagree
            // with it.
            RouteEnds.End End(string terminal) => RouteEnds.Of(lib, terminal);

            var selectedSafety = safety?.ToLowerInvariant() ?? "any";
            var selectedPad = pad?.ToLowerInvariant() ?? "any";

            // The safety and pad filters run over the whole ranking, not its
            // top thirty. They used to sift the thirty rows the ranker had
            // already chosen, and on the matrix as measured 28 of those 30
            // touched Pyro - so "Monitored only" left one row and the page
            // then said no monitored route existed, which was false. Routes()
            // ranks everything before it takes, so asking for all of it costs
            // nothing extra; the thirty are taken after the filter.
            var candidates = uex.Routes(
                    scu ?? 0,
                    capital ?? 0,
                    from,
                    limit: int.MaxValue,
                    reliableFirst: !string.Equals(ranking, "profit", StringComparison.OrdinalIgnoreCase),
                    freshOnly: freshOnly == true,
                    evidence: evidence ?? "any")
                .Select((route, index) => new { route, index, buy = End(route.BuyAt), sell = End(route.SellAt) })
                .Where(row => RouteEnds.MatchesSafety(row.buy.Security, row.sell.Security, selectedSafety))
                .Where(row => RouteEnds.MatchesPads(row.buy.Pads, row.sell.Pads, selectedPad));

            if (selectedSafety == "prefer-monitored")
                candidates = candidates.OrderByDescending(row => RouteEnds.SafetyRank(row.buy.Security, row.sell.Security))
                    .ThenBy(row => row.index);

            return candidates.Take(30).Select(row => new
            {
                row.route.Commodity,
                row.route.BuyAt,
                buyAtId = row.buy.PlaceId,
                row.route.BuyPrice,
                buySecurity = row.buy.Security,
                buyAmenities = row.buy.Amenities,
                buyLandingPads = row.buy.Pads,
                row.route.SellAt,
                sellAtId = row.sell.PlaceId,
                row.route.SellPrice,
                sellSecurity = row.sell.Security,
                sellAmenities = row.sell.Amenities,
                sellLandingPads = row.sell.Pads,
                row.route.MarginPerScu,
                row.route.Units,
                row.route.Profit,
                row.route.Outlay,
                row.route.LimitedBy,
                row.route.DesiredUnits,
                row.route.BuyStockScu,
                row.route.SellDemandScu,
                row.route.BuyAvailability,
                row.route.SellAvailability,
                row.route.Availability,
                mapReady = !string.IsNullOrWhiteSpace(row.buy.PlaceId)
                    && !string.IsNullOrWhiteSpace(row.sell.PlaceId),
                row.route.BuySeenAt,
                row.route.SellSeenAt,
                row.route.Freshness,
                fallbackSells = row.route.FallbackSells.Select(fallback =>
                {
                    var end = End(fallback.Terminal);
                    return new
                    {
                        fallback.Terminal,
                        placeId = end.PlaceId,
                        security = end.Security,
                        amenities = end.Amenities,
                        landingPads = end.Pads,
                        fallback.SellPrice,
                        fallback.DemandScu,
                        fallback.SeenAt,
                        fallback.Freshness
                    };
                })
            });
        });

        // A return load makes the route a circuit rather than a one-way margin.
        // Kept apart from /api/routes because its second leg is a different
        // decision: the main table remains one row per simple haul. It takes
        // the table's filters, though, and both legs honour them: the panel
        // sits under the table, and a loop through a system the pilot asked
        // to avoid is not a return load, whatever it pays.
        app.MapGet("/api/routes/circuits", (LogLibrary lib, UexData uex, double? scu, decimal? capital, string? from,
            string? ranking, bool? freshOnly, string? evidence, string? safety, string? pad) =>
            uex.Circuits(
                    scu ?? 0,
                    capital ?? 0,
                    from,
                    reliableFirst: !string.Equals(ranking, "profit", StringComparison.OrdinalIgnoreCase),
                    freshOnly: freshOnly == true,
                    evidence: evidence ?? "any",
                    admits: route => RouteEnds.Admits(lib, route,
                        safety?.ToLowerInvariant() ?? "any",
                        pad?.ToLowerInvariant() ?? "any"))
                .Select(c => new
            {
                commodity = c.Outbound.Commodity,
                buyAt = c.Outbound.BuyAt,
                buyAtId = lib.Terminals.IdFor(c.Outbound.BuyAt),
                buyPrice = c.Outbound.BuyPrice,
                sellAt = c.Outbound.SellAt,
                sellAtId = lib.Terminals.IdFor(c.Outbound.SellAt),
                sellPrice = c.Outbound.SellPrice,
                units = c.Outbound.Units,
                outboundProfit = c.Outbound.Profit,
                returnCommodity = c.ReturnCommodity,
                returnBuyAt = c.ReturnBuyAt,
                returnBuyAtId = lib.Terminals.IdFor(c.ReturnBuyAt),
                returnBuyPrice = c.ReturnBuyPrice,
                returnSellAt = c.ReturnSellAt,
                returnSellAtId = lib.Terminals.IdFor(c.ReturnSellAt),
                returnSellPrice = c.ReturnSellPrice,
                returnUnits = c.ReturnUnits,
                returnProfit = c.ReturnProfit,
                totalProfit = c.Outbound.Profit + c.ReturnProfit
            }));

        // Where the player last woke, for the Now card. Its own endpoint
        // because the casualties page recomputes every statistic to answer,
        // and the dashboard's first paint should not pay for that.
        app.MapGet("/api/respawn", (LogLibrary lib) =>
        {
            var respawns = lib.Respawns();
            var beds = lib.MedicalBeds();

            // Two different signals, shown side by side rather than ranked:
            // a bed is where regen gets set but is also just where someone
            // healed, and waking somewhere is proof of nothing but the past.
            var bed = beds.Count > 0
                ? new { beds[0].Place, beds[0].At, times = beds.Count }
                : null;

            if (respawns.Count == 0)
                return Results.Ok(new { known = bed is not null, bed });

            var latest = respawns[0];

            // How settled the answer is: the same place for the last few
            // deaths reads as a regen point, a different one every time reads
            // as coincidence, and the card says which.
            var recent = respawns.Take(4).ToList();
            var agreeing = recent.Count(r =>
                string.Equals(r.Place, latest.Place, StringComparison.OrdinalIgnoreCase));

            return Results.Ok(new
            {
                known = true,
                latest.Place,
                latest.At,
                latest.Cause,
                agreeing,
                of = recent.Count,
                settled = agreeing >= 2,
                bed
            });
        });

        // What dying has cost: deaths and incapacitations over time, where they
        // happened, and the claim fees the fleet implies.
        app.MapGet("/api/casualties", (LogLibrary lib, UexFeeds feeds, int? days) =>
        {
            var stats = lib.Stats(days ?? 0);
            var sessions = lib.Sessions()
                .Where(s => (days ?? 0) == 0 || s.StartedAt >= DateTimeOffset.UtcNow.AddDays(-days!.Value))
                .ToList();

            // The place a session ended is the closest the logs come to naming
            // where things went wrong; a session with no death names nowhere.
            var byPlace = sessions
                .Where(s => s.Deaths > 0 && s.LastLocation is { Length: > 0 })
                .GroupBy(s => s.LastLocation!, StringComparer.OrdinalIgnoreCase)
                .Select(g => new { place = g.Key, deaths = g.Sum(s => s.Deaths) })
                .OrderByDescending(x => x.deaths)
                .Take(15);

            var byShip = sessions
                .Where(s => s.Deaths > 0 && s.PrimaryShip is { Length: > 0 })
                .GroupBy(s => s.PrimaryShip!, StringComparer.OrdinalIgnoreCase)
                .Select(g => new { ship = g.Key, deaths = g.Sum(s => s.Deaths) })
                .OrderByDescending(x => x.deaths)
                .Take(15);

            var timeline = sessions
                .Where(s => s.Deaths > 0 || s.Incapacitations > 0)
                .OrderByDescending(s => s.StartedAt)
                .Take(60)
                .Select(s => new
                {
                    at = s.StartedAt,
                    s.Deaths,
                    s.Incapacitations,
                    place = s.LastLocation,
                    ship = s.PrimaryShip
                });

            // What a claim costs is a property of the ship, so the exposure is
            // the fleet's own expedite fees rather than one blanket number.
            var fees = stats.Ships
                .Select(s => new { s.Name, fee = s.Reference?.ExpeditedCost ?? 0 })
                .Where(s => s.fee > 0)
                .OrderByDescending(s => s.fee)
                .ToList();

            var deaths = sessions.Sum(s => s.Deaths);

            // Where the player woke after dying: the closest thing to a
            // respawn point the logs allow, and an inference rather than a
            // reading - the UI says so.
            var respawns = lib.Respawns(days ?? 0);

            var wokeAt = respawns
                .GroupBy(r => r.Place, StringComparer.OrdinalIgnoreCase)
                .Select(g => new { place = g.Key, times = g.Count(), last = g.Max(r => r.At) })
                .OrderByDescending(x => x.times)
                .ThenByDescending(x => x.last)
                .Take(10)
                .ToList();

            // The other signal: beds are where regen is set, when it is set.
            var beds = lib.MedicalBeds(days ?? 0);

            // Waking up at login is not a visit to a clinic, and the game says
            // both with the same line - so the counted ones are the beds the
            // player went to, and the rest are reported separately rather than
            // dropped.
            //
            // The place directory can rule a bed OUT of being medical, and
            // nothing more: somewhere with no clinic had no clinic bed to use,
            // whatever the toast said. It cannot rule one IN - Port Tressler
            // has habs and a clinic, so a bed there is still either - and a
            // place the directory does not carry says nothing at all.
            string Sort(Quantumwake.Core.State.MedicalBedVisit bed) => bed.Kind switch
            {
                "wake" or "after-death" => bed.Kind,
                _ when feeds.HasClinic(bed.Place) == false => "hab",
                _ => "heal",
            };

            var sorted = beds.Select(b => new { Bed = b, Kind = Sort(b) }).ToList();
            var deliberate = sorted.Where(b => b.Kind != "wake" && b.Kind != "hab").ToList();

            var bedsUsed = deliberate
                .GroupBy(b => b.Bed.Place, StringComparer.OrdinalIgnoreCase)
                .Select(g => new
                {
                    place = g.Key,
                    times = g.Count(),
                    last = g.Max(b => b.Bed.At),
                    afterDeath = g.Count(b => b.Kind == "after-death")
                })
                .OrderByDescending(x => x.last)
                .Take(10)
                .ToList();

            var bedKinds = new
            {
                wake = sorted.Count(b => b.Kind == "wake"),
                afterDeath = sorted.Count(b => b.Kind == "after-death"),
                hab = sorted.Count(b => b.Kind == "hab"),
                heal = sorted.Count(b => b.Kind == "heal"),

                // Whether the directory could be asked at all, and whether the
                // copy on disk is new enough to carry the flag - so the page
                // can offer a refresh rather than quietly sorting nothing.
                directory = feeds.PlaceDirectory.Count,
                clinicsKnown = feeds.PlaceDirectory.Count(p => p.Clinic is not null)
            };

            return new
            {
                deaths,
                lastWokeAt = respawns.Count > 0 ? respawns[0].Place : null,
                lastWokeWhen = respawns.Count > 0 ? respawns[0].At : (DateTimeOffset?)null,
                lastBedAt = beds.Count > 0 ? beds[0].Place : null,
                lastBedWhen = beds.Count > 0 ? beds[0].At : (DateTimeOffset?)null,
                wokeAt,
                bedsUsed,
                bedKinds,
                incapacitations = sessions.Sum(s => s.Incapacitations),
                sessionsWithDeaths = sessions.Count(s => s.Deaths > 0),
                averageFee = fees.Count > 0 ? fees.Average(f => f.fee) : 0,
                estimatedFees = fees.Count > 0 ? deaths * fees.Average(f => f.fee) : 0,
                byPlace,
                byShip,
                timeline,
                fees
            };
        });

        // Replacing a kit: which shop carries the most of what you were
        // wearing, and what the trip costs.
        app.MapGet("/api/outfitting", (LogLibrary lib, UexData uex, UexFeeds feeds) =>
        {
            var worn = lib.Stats().Loadout
                .SelectMany(slot => slot.Items)
                .Select(i => new { i.Name, uuid = i.Reference?.Uuid })
                .Where(i => i.uuid is not null)
                .DistinctBy(i => i.uuid)
                .ToList();

            // Terminal to what it stocks of this kit, and for how much.
            var shops = new Dictionary<string, List<(string Item, decimal Price)>>(StringComparer.OrdinalIgnoreCase);

            foreach (var item in worn)
                foreach (var row in uex.ItemMarket(item.uuid))
                {
                    if (!shops.TryGetValue(row.Terminal, out var carried))
                        shops[row.Terminal] = carried = [];

                    if (!carried.Any(c => c.Item == item.Name))
                        carried.Add((item.Name, row.Buy));
                }

            var ranked = shops
                .Select(s => new
                {
                    terminal = s.Key,
                    covers = s.Value.Count,
                    total = s.Value.Sum(i => i.Price),
                    items = s.Value.OrderByDescending(i => i.Price).Select(i => new { i.Item, i.Price })
                })
                .OrderByDescending(s => s.covers)
                .ThenBy(s => s.total)
                .Take(10);

            return new
            {
                kitSize = worn.Count,
                priced = worn.Count(w => uex.ItemPrice(w.uuid) is > 0),
                cheapest = worn.Sum(w => uex.ItemPrice(w.uuid) ?? 0),
                shops = ranked
            };
        });

        // ---- jobs: the player's own plans, checked against what they hold ----

        app.MapGet("/api/jobs", (JobStore jobs, LogLibrary lib, UexData uex,
            ImportStore imports, string? imported) =>
        {
            var stats = lib.Stats();
            var held = HeldPlaces(stats);

            var worn = stats.Loadout
                .SelectMany(slot => slot.Items)
                .Select(i => i.Name)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);

            // The reference by exact name, for telling a recolour from another
            // piece of the same range - see HeldNames.Alike.
            Dictionary<string, ItemInfo>? reference = null;
            ItemInfo? Reference(string name)
            {
                reference ??= lib.Community.Items.Values
                    .Where(i => i.Name is { Length: > 0 })
                    .GroupBy(i => i.Name!, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
                return reference.GetValueOrDefault(name);
            }

            object Project(Job job, ImportBatch? from)
            {
                var lines = job.Items.Select(item =>
                {
                    var where = HeldWhere(held, item.Name);

                    // Held in another colour or version (1.2.60): said, never
                    // counted - the pilot knows whether Red will do for Grey.
                    var alike = where.Count > 0 || item.Got
                        ? []
                        : held.Where(h => HeldNames.Alike(h.Key, item.Name, Reference))
                            .Select(h => new { name = h.Key, places = h.Value })
                            .ToList();
                    var inventorySighting = where.Count > 0 || worn.Contains(item.Name);

                    // A stash log says only that this part was once visible in
                    // an inventory. It never records putting it onto another
                    // ship, so using that sighting to close a Garage fit can
                    // turn "buy a second one" into "nothing to buy". Keep a
                    // Garage line open until the pilot resolves it instead.
                    var needsLoosePart = !ShoppingAvailability.CountsInventorySighting(job.Source);

                    // A sighting is presence, never a count - stash listings
                    // record that a thing was there, and removals are never
                    // logged - so it can close a line for one of something and
                    // nothing more. "23 Hadanite" with one stone seen used to
                    // read as in hand.
                    var countable = item.Needed <= 1 && !string.Equals(item.Unit, "SCU", StringComparison.OrdinalIgnoreCase);
                    var proven = inventorySighting && !needsLoosePart && countable;

                    // Where to get what is missing: a commodity has a cheapest
                    // terminal, an item has a shop.
                    var commodity = uex.Best(item.Name);
                    var buyPrice = commodity?.BestBuy > 0 ? commodity.BestBuy : (decimal?)null;
                    var buyAt = commodity?.BestBuy > 0 ? commodity.BestBuyTerminal : null;

                    // A ship or ground vehicle (1.2.69), asked before the items:
                    // the item match is loose, and "Cutlass Black" would
                    // otherwise find a paint named after it and price the livery.
                    var vehicleShops = buyPrice is null ? uex.VehicleShops(item.Name) : [];
                    if (vehicleShops.Count > 0)
                    {
                        buyPrice = vehicleShops[0].Price;
                        buyAt = vehicleShops[0].Terminal;
                    }
                    else if (buyPrice is null && MatchItem(lib, item.Name) is { Uuid: { } uuid })
                    {
                        buyPrice = uex.ItemPrice(uuid);

                        // A price with no counter behind it is half an answer:
                        // the card said what a shield costs and left "where"
                        // blank, which is the only part you can act on. The
                        // same loose match the shopping lookup uses, so a line
                        // reading "Hydro Jet" still finds the HydroJet.
                        buyAt = uex.ItemMarket(uuid).MinBy(r => r.Buy)?.Terminal;
                    }

                    // A store chosen for the line is where it will be bought,
                    // so it is the counter and the price the card shows; the
                    // cheapest is a click away in the chooser. No price when
                    // the feed does not list it there - the store stands, as
                    // it is the pilot's word, but the cheapest's price beside
                    // it would read as that store's.
                    if (item.Store is { } store)
                    {
                        bool There(string terminal) => string.Equals(terminal, store, StringComparison.OrdinalIgnoreCase);
                        buyAt = store;
                        buyPrice = uex.Market(item.Name).Where(r => r.Buy > 0 && There(r.Terminal)).Select(r => (decimal?)r.Buy).Min();
                        if (vehicleShops.Count > 0)
                            buyPrice = vehicleShops.Where(s => There(s.Terminal)).Select(s => (decimal?)s.Price).Min();
                        else if (buyPrice is null && MatchItem(lib, item.Name) is { Uuid: { } stocked })
                            buyPrice = uex.ItemMarket(stocked).Where(r => r.Buy > 0 && There(r.Terminal)).Select(r => (decimal?)r.Buy).Min();
                    }

                    return new
                    {
                        item.Name,
                        item.Needed,
                        item.Unit,
                        item.Note,
                        // The pilot's tick, or what the logs can prove.
                        have = item.Got || proven,
                        got = item.Got,
                        where,
                        wornNow = worn.Contains(item.Name) && !needsLoosePart,
                        inventoryUnconfirmed = inventorySighting && !item.Got && !proven,
                        alike,
                        buyPrice,
                        buyAt,
                        // So the name opens the ship's card, not an item's.
                        vehicle = vehicleShops.Count > 0,
                        store = item.Store,
                        storeId = item.StoreId,
                    };
                }).ToList();

                return new
                {
                    // Never the id the file carried - see SharedId.
                    Id = from is null ? job.Id : SharedId(from, job.Id),
                    job.Title,
                    job.Destination,
                    job.DestinationId,
                    job.Kind,
                    job.Source,
                    job.CreatedAt,
                    job.Done,

                    // Pinning is this machine's business whatever a file says.
                    Pinned = from is null && job.Pinned,
                    imported = from is null ? null : Marker(from),
                    items = lines,
                    haveCount = lines.Count(l => l.have),
                    totalCount = lines.Count
                };
            }

            // The reader's own first, then whatever they asked to see beside it.
            // The stash and loadout joins apply to imported rows too, and that is
            // the point: "Bob needs four Agricium" is worth much more next to
            // "and you have some at Port Tressler".
            return jobs.All().Select(job => Project(job, null))
                .Concat(Shared(imports, imported)
                    .SelectMany(batch => (batch.Authored?.Jobs ?? [])
                        .Select(job => Project(job, batch))));
        });

        // ---- Wikelo: what the emporium trades, from the install, against what is held ----

        // The emporium as the installed patch states it - every trade, its
        // price and its reward - with each requirement marked held or not the
        // way a job line is: a stash sighting is presence, never a count, so
        // "have" means "seen somewhere", and the page says where. A trade the
        // pilot is already collecting for names its job, so the button reads
        // "tracking" rather than making a second list.
        // Event journals: the installed game's points table against the
        // contracts this install finished. The live session is asked as well as
        // the store because the completion that matters most is the one that
        // landed a minute ago, before any scan has stored it - and an event
        // started today has nothing else yet. Totals are floors; see
        // EventProgress for why, and the page says so.
        app.MapGet("/api/events", (LogLibrary lib, LiveSessionService live, EventTrackStore track, UexData uex) =>
        {
            var catalogue = lib.GameCommodities.Scenarios;
            var current = live.LiveSummary.Contracts;
            var pay = EventPay.For(catalogue);

            return Results.Ok(new
            {
                available = catalogue.Scenarios.Count > 0,

                // The event the pilot chose to keep on the Now page. Sent as
                // stored: one the installed game no longer lists is dropped
                // by the page, and the card goes back to following play.
                tracked = track.Tracked,
                countedFrom = lib.Wipe is { At: var at, Scope: var scope } && at > DateTimeOffset.MinValue && scope.HasFlag(WipeScope.History)
                    ? at : (DateTimeOffset?)null,
                events = EventProgress.Build(catalogue, lib.ContractRecords().Concat(current)),

                // What each reward item is and what it costs, by class, for the
                // tier rows to expand into. The price is UEX's typical one and
                // only when that feed is on; null with the feed on means no
                // terminal UEX knows stocks it, which for an event reward is
                // the usual answer and worth saying.
                prices = uex.IsEnabled,
                rewards = catalogue.Scenarios
                    .SelectMany(s => s.Tracks).SelectMany(t => t.Tiers).SelectMany(t => t.Items ?? [])
                    .Where(i => i.Class is not null)
                    .DistinctBy(i => i.Class, StringComparer.OrdinalIgnoreCase)
                    .ToDictionary(i => i.Class!, i =>
                    {
                        var facts = lib.GameCommodities.Item(i.Class);
                        var uuid = lib.GameCommodities.ItemUuid(i.Class);
                        return new
                        {
                            // A livery's item says "Paints"; the reward is the paint.
                            type = i.Kind == "Paint" ? "Paint" : facts?.Type ?? i.Kind,
                            subType = facts?.SubType,
                            size = facts?.Size,
                            grade = facts?.Grade,
                            maker = facts?.Manufacturer,
                            price = uex.IsEnabled ? uex.TypicalItemPrice(uuid) : null,
                        };
                    }, StringComparer.OrdinalIgnoreCase),

                // What is in the journal right now and pays into an event, so
                // the page and the Now card can say what finishing it is worth.
                open = current
                    .Where(c => c.Outcome is ContractOutcome.InProgress or ContractOutcome.Unknown)
                    .Select(c => (Contract: c, Pay: pay.Pay(c.Raw)))
                    .Where(x => x.Pay is not null)
                    .Select(x => new
                    {
                        contract = x.Contract.Raw,
                        title = ContractTags.Clean(x.Contract.Name),
                        points = x.Pay!.Points,
                        @event = x.Pay.Event,
                        tracks = x.Pay.Tracks,
                        since = x.Contract.FirstSeen,
                    }),
            });
        });

        // A picture of an event reward, by class: the game's own paint render
        // for a livery, else the wiki's picture once the community dataset is
        // on - the same route the Garage and the Armoury take for a cooler or
        // a rifle. Only a class some event tier names is served, so this
        // cannot be used to look up arbitrary items.
        app.MapGet("/api/events/picture/{cls}", async (string cls, LogLibrary lib, PartPictures pictures, IHttpClientFactory httpFactory, HttpContext ctx) =>
        {
            var game = lib.GameCommodities;
            var named = game.Scenarios.Scenarios
                .SelectMany(s => s.Tracks).SelectMany(t => t.Tiers).SelectMany(t => t.Items ?? [])
                .FirstOrDefault(i => string.Equals(i.Class, cls, StringComparison.OrdinalIgnoreCase));
            if (named is null) return Results.NotFound();

            if (game.Paints.FirstOrDefault(p => string.Equals(p.Item, cls, StringComparison.OrdinalIgnoreCase)) is { } paint)
            {
                ctx.Response.Headers.CacheControl = "private, max-age=86400";
                return ArchivePicture(paint.Render, "paint-renders");
            }

            if (!lib.Community.IsEnabled) return Results.NotFound();

            var picture = await pictures.GetItemAsync(httpFactory.CreateClient("community"), game.ItemUuid(cls), named.Name, ctx.RequestAborted);
            if (picture is null) return Results.NotFound();

            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.File(picture.Bytes, picture.ContentType);
        });

        // Keep an event on the Now page whatever is being played, or let it
        // follow play again. Only an event the installed game lists can be
        // chosen, so a typo cannot pin the card to nothing.
        app.MapPost("/api/events/track", (LogLibrary lib, EventTrackStore track, string? id) =>
        {
            if (string.IsNullOrWhiteSpace(id))
                return Results.Ok(new { tracked = track.Save(null) });

            if (!lib.GameCommodities.Scenarios.Scenarios.Any(s => string.Equals(s.Id, id, StringComparison.Ordinal)))
                return Results.NotFound(new { trouble = "the installed game does not list that event" });

            return Results.Ok(new { tracked = track.Save(id) });
        });

        app.MapGet("/api/wikelo", (LogLibrary lib, JobStore jobs) =>
        {
            var catalogue = lib.GameCommodities.Wikelo;
            var held = HeldPlaces(lib.Stats());
            var tracked = jobs.All()
                .Where(j => j.Source is { } s && s.StartsWith("wikelo:", StringComparison.Ordinal))
                .ToDictionary(j => j.Source!["wikelo:".Length..], j => j, StringComparer.OrdinalIgnoreCase);

            // What a class is, so the page can open the right window for it:
            // a hull the ship card, an ore the commodity drawer, a gun the
            // item card. The trade file mixes all three in one list and says
            // nothing about which is which, so until this the page left every
            // name as words rather than send one in three to the wrong window.
            // Null for a class none of the catalogues knows.
            var items = lib.Items().Select(i => i.ClassName).ToHashSet(StringComparer.OrdinalIgnoreCase);
            // The trade file writes an ore as its name ("Quantanium"), not as
            // the lower-case resource id the logs carry, so both spellings of
            // both catalogues are accepted. Checked on this install: 5 of 442
            // things are ores, and none of them resolved by id alone.
            // The value is the name the Market page lists it under, which is
            // what opens the commodity drawer; the file's own spelling can
            // differ ("Quantainium"). The dataset's name first, since the
            // Market is built from it.
            var commodities = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var (id, info) in lib.Community.All) { commodities.TryAdd(id, info.Name); commodities.TryAdd(info.Name, info.Name); }
            foreach (var (id, name) in lib.GameCommodities.All) { commodities.TryAdd(id, name); commodities.TryAdd(name, name); }
            string? KindOf(string cls) =>
                lib.GameCommodities.Vehicle(cls) is not null || lib.Community.Ships.ContainsKey(cls) ? "ship"
                : commodities.ContainsKey(cls) ? "commodity"
                : items.Contains(cls) ? "item"
                : null;
            // A catalogue that knows only the id answers with the id; that is
            // no name for the drawer, so the page keeps the trade's own words.
            string? CommodityOf(string cls) =>
                commodities.TryGetValue(cls, out var name) && !string.Equals(name, cls, StringComparison.OrdinalIgnoreCase) ? name : null;

            return Results.Ok(new
            {
                available = catalogue.Trades.Count > 0,
                standings = catalogue.Standings,
                trades = catalogue.Trades.Select(t => new
                {
                    t.Id, t.Title, t.Description, t.Group, t.Reputation, t.MinStanding, t.Retired,
                    rewards = t.Rewards.Select(r => new { r.Class, r.Name, r.Count, r.Unit, kind = KindOf(r.Class), commodity = CommodityOf(r.Class) }),
                    requirements = t.Requirements.Select(r =>
                    {
                        var where = HeldWhere(held, r.Name);
                        return new { r.Class, r.Name, r.Count, r.Unit, kind = KindOf(r.Class), commodity = CommodityOf(r.Class), have = where.Count > 0, where };
                    }),
                    trackedJobId = tracked.TryGetValue(t.Id, out var job) && !job.Done ? job.Id : null,
                    trackedDone = tracked.TryGetValue(t.Id, out var done) && done.Done,
                }),
            });
        });

        // Collecting for a trade is a shopping list: the requirements become
        // its lines, held counts and prices come from the ordinary job join,
        // and it shows on Now and the MFD like any other list. One per trade -
        // a second press returns the list that exists.
        app.MapPost("/api/wikelo/{id}/track", (string id, LogLibrary lib, JobStore jobs) =>
        {
            var trade = lib.GameCommodities.Wikelo.Trades.FirstOrDefault(t =>
                string.Equals(t.Id, id, StringComparison.OrdinalIgnoreCase));
            if (trade is null)
                return Results.NotFound(new { trouble = "the installed game does not list that trade" });

            var source = $"wikelo:{trade.Id}";
            if (jobs.All().FirstOrDefault(j => j.Source == source && !j.Done) is { } existing)
                return Results.Ok(new { job = existing, existed = true });

            var reward = trade.Rewards.FirstOrDefault()?.Name;
            var job = jobs.Add(
                reward is { Length: > 0 } ? $"Wikelo: {reward}" : $"Wikelo: {trade.Title}",
                "list",
                source,
                [.. trade.Requirements.Select(r => new JobItem(r.Name, r.Count, r.Unit))]);

            return Results.Ok(new { job, existed = false });
        });

        app.MapPost("/api/jobs", (JobStore jobs, JobRequest body) =>
            Results.Ok(jobs.Add(
                body.Title ?? "Untitled job",
                body.Kind ?? "list",
                body.Source,
                body.Items ?? [],
                body.Destination,
                body.DestinationId)));

        // Where a list is to be shopped. Cleared by sending nothing, which is
        // a real answer: a list for wherever you happen to be.
        app.MapPost("/api/jobs/{id}/destination", (string id, JobStore jobs, DestinationRequest body) =>
            jobs.SetDestination(id, body.Place, body.PlaceId)
                ? Results.Ok(new { id, body.Place })
                : Results.NotFound());

        // One thing added from a catalogue page, into whichever list the
        // player is currently filling.
        app.MapPost("/api/jobs/collect", (JobStore jobs, CollectRequest body) =>
        {
            if (string.IsNullOrWhiteSpace(body.Name))
                return Results.BadRequest(new { trouble = "nothing named to add" });

            var job = jobs.Collect(new JobItem(body.Name.Trim(), body.Needed, body.Unit ?? "", Store: body.Store, StoreId: body.StoreId), body.JobId);
            return Results.Ok(new { job.Id, job.Title });
        });

        // Where one line is to be bought (1.2.65). Cleared by sending no
        // store, which hands the line back to the list's run.
        app.MapPost("/api/jobs/{id}/store", (string id, JobStore jobs, StoreRequest body) =>
            body.Name is { Length: > 0 } name && jobs.SetStore(id, name, body.Store, body.StoreId)
                ? Results.Ok(new { id, name, body.Store })
                : Results.NotFound());

        app.MapPost("/api/jobs/{id}/toggle", (string id, JobStore jobs) =>
            jobs.Toggle(id) ? Results.Ok(new { id }) : Results.NotFound());

        // A saved list rewritten from its card: title and lines together, the
        // way it was first written. Nothing left means delete it instead.
        app.MapPost("/api/jobs/{id}/edit", (string id, JobStore jobs, JobEditRequest body) =>
            body.Items is not { Count: > 0 }
                ? Results.BadRequest(new { trouble = "a list needs at least one line" })
                : jobs.Edit(id, body.Title, body.Items) ? Results.Ok(new { id }) : Results.NotFound());

        // The pilot saying one line is in hand, which the logs often cannot.
        app.MapPost("/api/jobs/{id}/got", (string id, JobStore jobs, JobLineRequest? body) =>
            body?.Name is { Length: > 0 } name && jobs.ToggleGot(id, name)
                ? Results.Ok(new { id, name })
                : Results.NotFound());

        app.MapPost("/api/jobs/{id}/pin", (string id, JobStore jobs) =>
            jobs.TogglePin(id) ? Results.Ok(new { id }) : Results.NotFound());

        app.MapDelete("/api/jobs/{id}", (string id, JobStore jobs, TombstoneStore deleted) =>
        {
            if (!jobs.Remove(id)) return Results.NotFound();

            deleted.Record(TombstoneStore.Kinds.Jobs, id);
            return Results.Ok(new { id });
        });

        // ---- checklists: authored preparation, never guessed from the log ----

        app.MapGet("/api/checklists",
            (ChecklistStore checklists, ImportStore imports, LogLibrary lib, string? imported) =>
        {
            // When a line names something to buy and the logs then show it
            // bought, the line has been done whether or not anybody ticked it.
            // Matched on the name the app itself put on the line, which means
            // going through the display name: purchases are logged by class.
            var bought = lib.Bought();
            var sighted = lib.Sighted();

            return checklists.All().Select(list => Draw(list, null, bought, sighted))
                .Concat(Shared(imports, imported)
                    .SelectMany(batch => (batch.Authored?.Checklists ?? [])
                        .Select(list => Draw(list, batch, bought, sighted))));
        });

        app.MapPost("/api/checklists", (ChecklistStore checklists, ChecklistRequest body) =>
            Results.Ok(checklists.Add(body.Title)));

        app.MapPost("/api/checklists/{id}/items", (string id, ChecklistStore checklists, ChecklistItemRequest body) =>
        {
            var list = checklists.AddItem(id, body.Text, body.DueAt, body.Note, body.Attachments);
            return list is null ? Results.NotFound() : Results.Ok(list);
        });

        app.MapPost("/api/checklists/{id}/items/{itemId}/toggle", (string id, string itemId, ChecklistStore checklists) =>
            checklists.ToggleItem(id, itemId) ? Results.Ok(new { id, itemId }) : Results.NotFound());

        app.MapPost("/api/checklists/{id}/pin", (string id, ChecklistStore checklists) =>
            checklists.TogglePin(id) ? Results.Ok(new { id }) : Results.NotFound());

        app.MapDelete("/api/checklists/{id}/items/{itemId}", (string id, string itemId, ChecklistStore checklists) =>
            checklists.RemoveItem(id, itemId) ? Results.Ok(new { id, itemId }) : Results.NotFound());

        app.MapDelete("/api/checklists/{id}", (string id, ChecklistStore checklists, TombstoneStore deleted) =>
        {
            if (!checklists.Remove(id)) return Results.NotFound();

            deleted.Record(TombstoneStore.Kinds.Checklists, id);
            return Results.Ok(new { id });
        });

        // ---- sharing: a file of the pilot's own, for a pilot they fly with ----

        // POST, not GET, and that is the whole security story for this feature.
        //
        // LanGuard whitelists by method, so a GET here would hand every receipt,
        // blueprint, job and the pilot's handle to anyone on the same wifi the
        // moment -Lan is on - in one request, in a form built for keeping. The
        // existing reads let somebody look at a page; this one lets them take
        // the lot. As a POST it is refused off-machine by the rule that already
        // exists, with no deny-list for anyone to remember to update.
        app.MapPost("/api/export", (ExportRequest body, ExportBuilder exports) =>
        {
            var choice = body.Choice();

            if (choice.AskedForNothing)
                return Results.BadRequest(new { message = "Choose at least one thing to export." });

            var document = exports.Build(choice, Producer(), DateTimeOffset.UtcNow);
            var bytes = JsonSerializer.SerializeToUtf8Bytes(document, ExportDocument.Json);

            return Results.File(bytes, "application/json", ExportFileName(document));
        });

        // What to send with a bug report. Read-only, and built by allow-list:
        // every field is one this code chose to put in, rather than a log with
        // the bad parts taken out. See Diagnostics for why that way round.
        //
        // No install path - it names a user folder on plenty of machines, and
        // answers no parser question. No UEX keys; whether keys exist is a
        // boolean. No handles: the one field carrying log text is scrubbed
        // against the identifiers this install is known to have.
        app.MapGet("/api/diagnostics", (LogLibrary lib, WipeStore wipes, UexData uex, bool? samples) =>
        {
            var sessions = lib.Store.All().ToList();
            var stats = lib.Stats();

            var known = sessions
                .SelectMany(session => new[] { session.Handle, session.Geid })
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Example lines are a second yes, not part of the first: they are raw
            // log text, and the only reason one exists is that a format changed -
            // which is exactly when a name can appear in a shape nothing knows.
            var health = lib.Health(known, samples == true);

            return Results.Ok(new
            {
                producer = Producer(),
                takenAt = DateTimeOffset.UtcNow,
                install = new
                {
                    found = install is not null,
                    channel = install?.Channel,
                    hasGameLog = install?.HasGameLog ?? false,
                    backups = install?.BackupLogs().Count() ?? 0,
                },
                library = new
                {
                    sessions = sessions.Count,
                    counted = sessions.Count - lib.SessionsBeforeWipe(),
                    first = sessions.Count > 0 ? sessions.Min(x => x.StartedAt) : (DateTimeOffset?)null,
                    last = sessions.Count > 0 ? sessions.Max(x => x.StartedAt) : (DateTimeOffset?)null,
                    builds = sessions
                        .Select(x => CommunityData.BuildIn(x.BuildTag))
                        .Where(x => x is not null)
                        .GroupBy(x => x!, StringComparer.Ordinal)
                        .OrderByDescending(g => g.Count())
                        .Select(g => new { build = g.Key, sessions = g.Count() }),
                },
                parser = new
                {
                    unread = health.Unread,
                    samples = samples == true,
                    tags = health.ByTag,
                },
                // The counts behind "this page is empty for me".
                views = new
                {
                    ships = stats.Ships.Count,
                    places = stats.Locations.Count,
                    destinations = stats.Destinations.Count,
                    contracts = stats.ContractsSeen,
                    purchases = stats.PurchaseCount,
                    trades = stats.TradeCount,
                    fleet = stats.FleetSize,
                    loadout = stats.Loadout.Count,
                    stash = stats.Stash.Count,
                },
                data = new
                {
                    community = lib.Community.IsEnabled,
                    communityDump = lib.Community.Dump,
                    uex = uex.IsEnabled,
                    uexKeysStored = uex.HasCredentials,
                },
                wipe = new
                {
                    at = wipes.Current.At,
                    patch = wipes.Current.Patch,
                    scope = wipes.Current.Scope.ToString(),
                    hidden = lib.SessionsBeforeWipe(),
                },
            });
        });

        // The full trace is deliberately separate from the scrubbed support
        // report: it is for a pilot investigating a process crash, and they
        // choose explicitly whether to save or share it.
        app.MapGet("/api/diagnostics/trace", () => DiagnosticTrace.Snapshot());

        app.MapPost("/api/diagnostics/trace", (bool enabled) =>
            Results.Ok(DiagnosticTrace.Configure(enabled)));

        // POST makes the trace local-only when the dashboard is opened to the
        // LAN. The normal report is safe to read remotely; a crash timeline is
        // intentionally not exposed beyond the computer collecting it.
        app.MapPost("/api/diagnostics/trace/file", () =>
            DiagnosticTrace.Read() is { } trace
                ? Results.File(Encoding.UTF8.GetBytes(trace), "text/plain", "quantumwake-trace.log")
                : Results.NotFound(new { message = "No detailed trace has been recorded yet." }));

        // Counts and the window, never rows: nothing leaves without a click, and
        // a click is worth more when it follows seeing what would go.
        /*
         * A backup: everything typed, in one file, for getting a machine back.
         * Separate from /api/export, which is a selection offered to somebody
         * else - the two have different rules about what may be left out, and
         * folding them together is how a backup quietly stops being complete.
         */
        app.MapGet("/api/backup", (BackupBuilder backups, LogLibrary lib) =>
        {
            var document = backups.Build(Producer(), DateTimeOffset.UtcNow, lib.Handle());
            var bytes = JsonSerializer.SerializeToUtf8Bytes(document, ExportDocument.Json);

            return Results.File(bytes, "application/json",
                $"quantumwake-backup-{DateTimeOffset.Now:yyyy-MM-dd}.json");
        });

        // What it would hold, so the page can say so before anything is written.
        app.MapGet("/api/backup/preview", (BackupBuilder backups) => backups.Preview());

        /*
         * Restoring is two calls on purpose. The first says what would change
         * and writes nothing; the second does that and nothing else, and has to
         * quote back the hash of the file the first one read. A file swapped
         * between them is refused rather than quietly restored - the preview is
         * only a promise if the thing it described is the thing that runs.
         */
        app.MapPost("/api/backup/plan", async (HttpRequest request, RestoreService restore) =>
        {
            var (contents, hash, problem) = BackupReader.Read(await Body(request));

            return problem is not null
                ? Results.Json(new { problem = problem.Message }, statusCode: problem.Status)
                : Results.Ok(restore.Plan(contents!, hash!));
        });

        app.MapPost("/api/backup/restore", async (HttpRequest request, RestoreService restore,
            string? hash, string? take, string? leave) =>
        {
            var (contents, actual, problem) = BackupReader.Read(await Body(request));

            if (problem is not null)
                return Results.Json(new { problem = problem.Message }, statusCode: problem.Status);

            var plan = restore.Plan(contents!, actual!);

            var result = restore.Apply(contents!, plan, hash ?? string.Empty,
                new RestoreChoices(Keys(take), Keys(leave)));

            return result is null
                ? Results.BadRequest(new
                {
                    problem = "That is not the file you were shown. Check the backup and preview it again."
                })
                : Results.Ok(result);
        });

        app.MapGet("/api/export/preview", (ExportBuilder exports,
            bool? receipts, bool? blueprints, bool? authored, int? days, bool? points) =>
        {
            var choice = new ExportChoice(
                receipts == true, blueprints == true, authored == true,
                days ?? ExportBuilder.DefaultDays, Points: points == true);

            var counts = exports.Preview(choice);

            return Results.Ok(new
            {
                counts.Receipts, counts.Blueprints, counts.Jobs, counts.Checklists, counts.Trips, counts.Points,
                days = choice.Days,
                defaultDays = ExportBuilder.DefaultDays,
            });
        });

        // Imports live in their own store and are never folded into the
        // authored files. Removing one has to leave the pilot's own work
        // untouched, and that is only cheap if it was never mixed in.
        app.MapGet("/api/imports", (ImportStore imports) => new
        {
            batches = imports.All().Select(Summarise),
            quarantined = imports.Quarantined,
        });

        app.MapGet("/api/imports/{id}", (string id, ImportStore imports) =>
        {
            var batch = imports.Find(id);
            return batch is null ? Results.NotFound() : Results.Ok(batch);
        });

        app.MapPost("/api/imports", (ImportRequest body, ImportStore imports, bool? force) =>
        {
            var text = body.Document ?? string.Empty;

            if (ImportReader.TooBig(System.Text.Encoding.UTF8.GetByteCount(text)) is { } tooBig)
                return Results.Json(new { message = tooBig.Message }, statusCode: tooBig.Status);

            var fingerprint = ImportStore.FingerprintOf(text);

            // The common way to arrive here twice is a double-clicked picker, so
            // ask rather than refuse: re-importing something purged on purpose
            // is just as legitimate, and only the reader knows which this is.
            if (force != true && imports.Matching(fingerprint) is { } already)
                return Results.Conflict(new { duplicate = true, batch = Summarise(already) });

            var (reading, problem) = ImportReader.Read(text, DateTimeOffset.UtcNow);

            if (problem is not null)
                return Results.Json(new { message = problem.Message }, statusCode: problem.Status);

            return Results.Ok(new { batch = Summarise(imports.Add(reading!, fingerprint, body.SourceName, DateTimeOffset.UtcNow)) });
        });

        // Receipts and blueprints keep their own doors, and this is deliberate.
        //
        // /api/commodities feeds four separate aggregates on the Cargo page and
        // /api/blueprints/owned feeds the "Set as goal" picker. Concatenating
        // would mean remembering to filter in five places, which is how one gets
        // forgotten - and the one that gets forgotten produces a lifetime
        // earnings figure counting somebody else's sales, or a build plan for a
        // blueprint the reader does not hold. Arriving in a different payload
        // makes that impossible rather than merely unlikely.
        app.MapGet("/api/imports/receipts", (ImportStore imports, string? imported) =>
            Shared(imports, imported ?? "all").SelectMany(batch =>
                (batch.Receipts?.Rows ?? []).Select(row => new
                {
                    row.At, row.IsSell, row.Place, row.PlaceId, row.Scu,
                    row.Amount, row.UnitPrice, row.Commodity, row.ResourceId,
                    observedTo = batch.Receipts!.ObservedTo,
                    imported = Marker(batch),
                })));

        app.MapGet("/api/imports/blueprints", (ImportStore imports, string? imported) =>
            Shared(imports, imported ?? "all").SelectMany(batch =>
                (batch.Blueprints?.Rows ?? []).Select(row => new
                {
                    row.At,
                    row.Name,
                    imported = Marker(batch),
                })));

        // Somebody else's points, measured from wherever this pilot last copied
        // a location when there is such a place - the same rule as the pilot's
        // own: a point in another system, or in no known system, is never given
        // a distance.
        app.MapGet("/api/imports/points", (ImportStore imports, ScreenReadingStore readings, string? imported) =>
        {
            var from = readings.Clipboards().FirstOrDefault();

            return Shared(imports, imported ?? "all").SelectMany(batch =>
                (batch.Points?.Rows ?? []).Select(row => new
                {
                    row.At, row.Label, row.Category, row.Note, row.System, row.SystemByPilot, row.Believed,
                    row.X, row.Y, row.Z, row.Gigametres,
                    metres = from is null ? (double?)null : PointDistances.Between(from.X, from.Y, from.Z, row.X, row.Y, row.Z),
                    sameSystem = from is not null && PointDistances.SameSystem(from.System, row.System),
                    imported = Marker(batch),
                }));
        });

        // One of somebody else's points, kept as the pilot's own. Goes through
        // the pins store as a fresh pin rather than a merge: the copy is theirs
        // from then on, edited and backed up like any other, and removing the
        // import no longer touches it. The note says who it came from, since a
        // month later that is the fact most worth having.
        app.MapPost("/api/imports/{id}/points/keep", (string id, DateTimeOffset at, ImportStore imports, ScreenReadingStore readings) =>
        {
            var batch = imports.All().FirstOrDefault(b => b.Id == id);
            var row = batch?.Points?.Rows.FirstOrDefault(r => r.At == at);
            if (batch is null || row is null)
                return Results.NotFound(new { trouble = "that shared point is no longer here" });

            if (readings.Pinned().Any(p => p.SourceAt == row.At))
                return Results.Conflict(new { trouble = "you already have a point from that same copy" });

            var from = $"Shared by {batch.Handle ?? "someone"}.";
            var pin = new PinnedLocation(
                row.At, DateTimeOffset.UtcNow, row.X, row.Y, row.Z, row.Gigametres,
                row.Believed, row.System, row.Label, row.Category ?? "General",
                string.IsNullOrWhiteSpace(row.Note) ? from : $"{row.Note}\n\n{from}",
                SystemByPilot: row.SystemByPilot);
            readings.PutPin(pin);
            return Results.Ok(pin);
        });

        app.MapPost("/api/imports/{id}/hide", (string id, ImportStore imports) =>
            imports.ToggleHidden(id) ? Results.Ok(new { id }) : Results.NotFound());

        app.MapDelete("/api/imports/{id}/{cls}", (string id, string cls, ImportStore imports) =>
            imports.RemoveClass(id, cls) ? Results.Ok(new { id, cls }) : Results.NotFound());

        app.MapDelete("/api/imports/{id}", (string id, ImportStore imports) =>
            imports.Remove(id) ? Results.Ok(new { id }) : Results.NotFound());

        app.MapDelete("/api/imports", (ImportStore imports) => Results.Ok(new { removed = imports.Clear() }));

        // ---- flight plans: where to go next, in order ----

        // ---- the wipe: where the player's countable history begins ----

        app.MapGet("/api/wipe", (WipeStore wipes, LogLibrary lib) => Describe(wipes.Current, lib));

        app.MapPost("/api/wipe", (WipeRequest body, WipeStore wipes, LogLibrary lib) =>
        {
            var wipe = wipes.Set(body.At, body.Patch, ScopeOf(body.Covers));
            lib.Wipe = wipe;

            return Results.Ok(Describe(wipe, lib));
        });

        app.MapGet("/api/trips", (TripStore trips, ImportStore imports,
            RunSettingsStore settings, LiveSessionService live, string? imported) =>
        {
            // Swept here rather than on a timer: the list is the only place the
            // result is visible, so filing on read costs nothing and cannot
            // drift out of step with what is on screen.
            trips.SweepQuiet(settings.Current.Idle, DateTimeOffset.UtcNow);

            // Which contracts are still open is only known while a session
            // runs. Out of the game nothing is called ended, because a plan
            // for tomorrow evening's hauls is not stale for want of a game.
            var open = live.Current.InGame ? live.OpenMissions : null;

            return trips.All().Select(trip => Draw(trip, null, open))
                .Concat(Shared(imports, imported)
                    .SelectMany(batch => (batch.Authored?.Trips ?? [])
                        .Select(trip => Draw(trip, batch))));
        });

        /*
         * A run has a beginning and an end, and neither is inferred. Only the
         * pilot knows when they set off, and the app has no way to tell a break
         * from an abandonment - so it files quiet runs rather than guessing,
         * and resuming one is a click.
         */
        app.MapPost("/api/trips/{id}/start", (string id, TripStore trips) =>
            trips.Start(id, DateTimeOffset.UtcNow) ? Results.Ok(new { id }) : Results.NotFound());

        app.MapPost("/api/trips/{id}/finish", (string id, TripStore trips) =>
            trips.Finish(id, DateTimeOffset.UtcNow) ? Results.Ok(new { id }) : Results.NotFound());

        app.MapPost("/api/trips/{id}/resume", (string id, TripStore trips) =>
            trips.Resume(id) ? Results.Ok(new { id }) : Results.NotFound());

        // Clears the lines for contracts the session no longer holds. Refused
        // out of the game: with no session to ask, every contract would look
        // ended and the whole run sheet would go.
        app.MapPost("/api/trips/{id}/ended/remove", (string id, TripStore trips, LiveSessionService live) =>
        {
            if (!live.Current.InGame)
                return Results.BadRequest(new { message = "No session running, so which contracts are still open is not known." });

            var open = live.OpenMissions;
            return trips.RemoveEnded(id, open.Contains) is { } removed
                ? Results.Ok(new { id, removed })
                : Results.NotFound();
        });

        // Undoes the above, one contract at a time. Allowed out of the game:
        // it asks the session nothing, it only returns what the pilot took off.
        app.MapPost("/api/trips/{id}/ended/restore", (string id, string mission, TripStore trips) =>
            trips.PutBack(id, mission) is { } restored
                ? Results.Ok(new { id, restored })
                : Results.NotFound());

        app.MapPost("/api/trips/{id}/repeat", (string id, TripStore trips) =>
            trips.Repeat(id, DateTimeOffset.UtcNow) is { } copy
                ? Results.Ok(new { copy.Id, copy.Title, stops = copy.Stops.Count })
                : Results.NotFound());

        /*
         * What a run planned against what the logs recorded while it ran.
         * Computed, never stored: a rescan can improve the answer, and a saved
         * one would freeze whichever reading was current when it was filed.
         */
        app.MapGet("/api/trips/{id}/review", (string id, TripStore trips, LogLibrary lib, UexData uex) =>
        {
            var trip = trips.All().FirstOrDefault(t => t.Id == id);

            if (trip is null) return Results.NotFound();

            return RunReviewer.Build(trip, lib.Ledger(), DateTimeOffset.UtcNow) is { } review
                ? Results.Ok(review)
                : Results.BadRequest(new
                {
                    problem = "This plan has never been started, so there is nothing to compare against yet."
                });
        });

        // A tweak changes the plan itself - fewer SCU, a buyer's new price -
        // and the store keeps the first figures beside it.
        app.MapPost("/api/trips/{id}/stops/{stopId}/actions/{actionId}/tweak",
            (string id, string stopId, string actionId, TripStore trips, RunActionTweak body) =>
            trips.Tweak(id, stopId, actionId, body.Quantity, body.Price)
                ? Results.Ok(new { id, stopId, actionId })
                : Results.NotFound());

        // A correction sits beside the estimate rather than replacing it.
        app.MapPost("/api/trips/{id}/stops/{stopId}/actions/{actionId}/actual",
            (string id, string stopId, string actionId, TripStore trips, decimal? amount) =>
            trips.Correct(id, stopId, actionId, amount)
                ? Results.Ok(new { id, stopId, actionId })
                : Results.NotFound());

        /*
         * Saved kits: a loadout the pilot keeps, and what it would take to put
         * it back together. The preparing half writes nothing - it is a reading
         * of the logs and a set of questions only the pilot can answer.
         */
        // Named setups (1.2.36): Routes presets and Stream Deck choices, kept
        // like kits - their own file, in the backup - rather than in one
        // browser's storage, where the overlay never saw them.
        app.MapGet("/api/setups", (SetupStore setups, string? kind) =>
            kind is null ? setups.All() : setups.Of(kind));

        app.MapPost("/api/setups", (SetupStore setups, SetupRequest body) =>
            setups.Save(body.Kind, body.Name, body.Data) is { } saved
                ? Results.Ok(saved)
                : Results.BadRequest(new { message = "A setup needs a known kind, a name and its settings." }));

        app.MapDelete("/api/setups/{id}", (string id, SetupStore setups, TombstoneStore deleted) =>
        {
            if (!setups.Remove(id)) return Results.NotFound();
            deleted.Record(TombstoneStore.Kinds.Setups, id);
            return Results.Ok(new { id });
        });

        app.MapGet("/api/kits", (KitStore kits) => kits.All());

        // The guns in each kit, as the Armoury knows them, with the kit's own
        // attachments assigned to the gun they fit - so a kit row can open its
        // rifle on the Armoury with the suppressor it is carried with already
        // on. A kit keeps display names, not classes, so the names are matched
        // here against the install's: a finish's name finds its plain gun, and
        // an attachment goes on the first gun in the kit with a free slot that
        // takes it, by the files' rule. A kit with no gun is left out.
        app.MapGet("/api/kits/guns", (KitStore kits, LogLibrary lib) =>
        {
            var armoury = lib.GameCommodities.Armoury;
            var plainGun = armoury.Weapons
                .GroupBy(w => w.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.Select(w => w.BaseClass ?? w.Class).First(), StringComparer.OrdinalIgnoreCase);
            var gunOf = armoury.Weapons.Where(w => w.BaseClass is null).ToDictionary(w => w.Class, StringComparer.OrdinalIgnoreCase);
            var pieceOf = armoury.Attachments
                .GroupBy(a => a.Name, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);
            var plainPiece = armoury.Attachments.Where(a => a.BaseClass is null).ToDictionary(a => a.Class, StringComparer.OrdinalIgnoreCase);

            var answer = new List<object>();
            foreach (var kit in kits.All())
            {
                var guns = kit.Items
                    .Select(i => plainGun.GetValueOrDefault(i.Name))
                    .Where(c => c is not null && gunOf.ContainsKey(c))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .Select(c => (Gun: gunOf[c!], Taken: new List<(WeaponPort Port, WeaponAttachment Piece)>()))
                    .ToList();
                if (guns.Count == 0) continue;

                foreach (var item in kit.Items)
                {
                    if (!pieceOf.TryGetValue(item.Name, out var piece)) continue;
                    // A finish fits where its plain piece does; the picker lists plain pieces.
                    var plain = piece.BaseClass is { } b && plainPiece.TryGetValue(b, out var p) ? p : piece;
                    foreach (var (gun, taken) in guns)
                    {
                        var port = gun.Ports.FirstOrDefault(port => Armoury.Fits(port, plain) && taken.All(t => t.Port != port));
                        if (port is null) continue;
                        taken.Add((port, plain));
                        break;
                    }
                }

                answer.Add(new
                {
                    kitId = kit.Id,
                    guns = guns.Select(g => new
                    {
                        @class = g.Gun.Class,
                        name = g.Gun.Name,
                        with = g.Taken.Select(t => new { slot = t.Port.Slot, @class = t.Piece.Class, name = t.Piece.Name }),
                    }),
                });
            }
            return Results.Ok(answer);
        });

        app.MapPost("/api/kits", (KitStore kits, KitRequest body) =>
            Results.Ok(kits.Add(body.Name, body.Items)));

        app.MapPut("/api/kits/{id}", (string id, KitStore kits, KitRequest body) =>
            kits.Replace(id, body.Name, body.Items) ? Results.Ok(new { id }) : Results.NotFound());

        app.MapDelete("/api/kits/{id}", (string id, KitStore kits, TombstoneStore deleted) =>
        {
            if (!kits.Remove(id)) return Results.NotFound();

            deleted.Record(TombstoneStore.Kinds.Kits, id);
            return Results.Ok(new { id });
        });

        app.MapGet("/api/kits/{id}/prepare", (string id, KitStore kits, LogLibrary lib) =>
            kits.Find(id) is { } kit
                ? Results.Ok(KitPreparer.Prepare(kit, lib.Stats(), DateTimeOffset.UtcNow))
                : Results.NotFound());

        /*
         * The answers to the questions come back here, and only here: a
         * sighting the pilot has not spoken about is left as held, because the
         * cost of that being wrong is a wasted trip rather than a purchase
         * nobody needed.
         */
        app.MapPost("/api/kits/{id}/shopping",
            (string id, KitStore kits, LogLibrary lib, JobStore jobs, string? gone) =>
        {
            if (kits.Find(id) is not { } kit) return Results.NotFound();

            var prepared = KitPreparer.Prepare(kit, lib.Stats(), DateTimeOffset.UtcNow);
            var wanted = KitPreparer.Shopping(prepared, Keys(gone));

            if (wanted.Count == 0)
                return Results.Ok(new { job = (string?)null, items = 0 });

            var job = jobs.Add($"{kit.Name} - replacements", "list", null,
                [.. wanted.Select(line => new JobItem(line.Name, line.Quantity))]);

            return Results.Ok(new { job = job.Id, items = wanted.Count });
        });

        // ---- the screen panel ----
        //
        // Nothing here reads the screen. It reads a file the pilot saved and
        // the clipboard the pilot filled, both on a button, and it says which
        // of those it is able to do at all.

        // Live reading is the exception, and only after a yes: the dashboard
        // asks at start until it has an answer, and both answers are kept.
        app.MapGet("/api/live", (LiveScreenStore live, LiveScreenService service) => Results.Ok(service.Describe(live)));

        app.MapPost("/api/live", (LiveAnswer answer, LiveScreenStore live, LiveScreenService service) =>
        {
            // A yes on a copy that cannot read the screen is kept as a no:
            // nothing should come on later, on another machine, unasked.
            var on = answer.Enabled && service.Available;
            live.Answer(on, answer.Targets is { } targets ? targets && on : null);
            return Results.Ok(service.Describe(live));
        });

        // Identifying targets, from Settings and the Log page: its own yes
        // (1.2.47), never turned on by the reading switch or anything else.
        app.MapPost("/api/live/targets", (LiveTargets body, LiveScreenStore live, LiveScreenService service) =>
        {
            live.SetTargets(body.On);
            return Results.Ok(service.Describe(live));
        });

        // The voice is a switch of its own, under the reading one: on means
        // callouts are spoken, and it is never turned on by anything else.
        app.MapPost("/api/live/voice", (LiveVoice body, LiveScreenStore live, LiveScreenService service) =>
        {
            live.SetVoice(body.Enabled, body.Combat, body.Mining, body.Missions, body.Playful);
            return Results.Ok(service.Describe(live));
        });

        // One sound on or off, from Settings → Callouts. The voice and the
        // group switches are left alone; a kind this build does not know is
        // refused rather than stored.
        app.MapPost("/api/live/callout", (LiveCallout body, LiveScreenStore live, LiveScreenService service) =>
            live.SetCallout(body.Kind, body.On) is null
                ? Results.Problem($"no callout called '{body.Kind}'", statusCode: 400)
                : Results.Ok(service.Describe(live)));

        // The fight record's switch (1.2.21): its own agreement, off until
        // turned on, because the privacy page promised the locked ship was
        // never written down until it was.
        app.MapPost("/api/live/fights", (LiveFights body, LiveScreenStore live, LiveScreenService service) =>
        {
            live.SetKeepFights(body.On);
            return Results.Ok(service.Describe(live));
        });

        // Pictures of stray fracture bars (1.2.58): its own agreement, off
        // until turned on, because no picture of the screen was kept before.
        app.MapPost("/api/live/strays", (LiveStrays body, LiveScreenStore live, LiveScreenService service) =>
        {
            live.SetCatchStrayBars(body.On);
            return Results.Ok(service.Describe(live));
        });

        // The fights kept between two times, for a session's debrief.
        app.MapGet("/api/combat", (DateTimeOffset from, DateTimeOffset to, CombatLog log, LiveScreenStore live) =>
            Results.Ok(new CombatRecord(live.Current.KeepFights, log.Any(), CombatLog.Fights(log.Between(from, to)))));

        app.MapDelete("/api/combat", (CombatLog log) => Results.Ok(new { forgotten = log.Forget() }));

        // The rocks worked between two times, each with its scan when one was
        // read (1.2.23), for a session's debrief.
        app.MapGet("/api/rocks", (DateTimeOffset from, DateTimeOffset to, RockLog log, ScreenReadingStore readings) =>
            Results.Ok(new { rocks = RockLog.WithScans(log.Between(from, to), readings.All()) }));

        // How pings are read, from Mining → Radar: the place, the wanted
        // rocks, and whether only those are said.
        app.MapPost("/api/live/ping", (LivePing body, LiveScreenStore live, LiveScreenService service) =>
        {
            live.SetPing(body.Place, body.Wanted, body.WantedOnly);
            return Results.Ok(service.Describe(live));
        });

        // The game's hologram of the locked ship, cut from the frame being read;
        // see LiveScreenService.Hologram. Never cached: it is the frame of now.
        app.MapGet("/api/live/hologram", (LiveScreenService service, HttpContext ctx) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            return service.Hologram() is { } png ? Results.File(png, "image/png") : Results.NotFound();
        });

        // The power screen's pips for the MFD (1.3.53): the last frame to mark
        // the screen on, the mark - kept only once a read through it finds
        // the screen - and forgetting one. Never cached: the frame is now's.
        app.MapGet("/api/live/power", (LiveScreenService service) => Results.Ok(service.PowerNow()));

        app.MapGet("/api/live/power/frame", (LiveScreenService service, HttpContext ctx) =>
        {
            ctx.Response.Headers.CacheControl = "no-store";
            if (service.PowerFrame() is not { } shot) return Results.NotFound();
            ctx.Response.Headers["X-Frame-At"] = shot.At.ToString("O");
            return Results.File(shot.Png, "image/png");
        });

        app.MapPost("/api/live/power/mark", async (PowerMarkBody body, LiveScreenService service, CancellationToken token) =>
        {
            var result = await service.MarkPower(body, token);
            return result.Kept ? Results.Ok(result) : Results.UnprocessableEntity(result);
        });

        app.MapDelete("/api/live/power/mark", (string ship, LiveScreenService service) =>
            service.ForgetPower(ship) ? Results.Ok(service.PowerNow()) : Results.NotFound());

        // Says one sample callout, so the pilot hears the voice before a fight
        // does: ?kind= picks the sound, as each row of Settings → Callouts does.
        app.MapPost("/api/live/voice/test", (string? kind, LiveScreenService service) =>
            service.TestVoice(kind) ? Results.Ok() : Results.Problem("this copy has no voice - only the Windows app speaks", statusCode: 409));

        // The last few lines the voice was asked to say, newest first, for the
        // MFD to put up on the glass as they are spoken. Small on purpose: the
        // frame asks every second and a half.
        app.MapGet("/api/heard", (HeardVoice heard) => Results.Ok(heard.Recent()));

        // The install comes from the closure and not the container: on a
        // machine with none it is not registered, and a GET cannot take it
        // as a body the way the scan endpoint's POST can.
        app.MapGet("/api/screen/settings", (
            ScreenSettingsStore settings, ScreenInsightService insight) => Results.Ok(new
        {
            settings.Current.Mode,
            settings.Current.Watch,
            settings.Current.WatchScreenshots,
            canReadScreenshots = insight.CanReadScreenshots,
            canReadClipboard = insight.CanReadClipboard,

            // Which engine reads, and whether its models are on disk yet: the
            // ONNX one fetches 14 MB on first use, and a first read that takes
            // a minute should not look like a read that failed.
            engine = screen is Quantumwake.Ocr.Onnx.OnnxScreenReader onnx
                ? new { name = "onnx", ready = onnx.Ready }
                : new { name = "windows", ready = true },

            // Where the watch looks, said out loud: the pilot is agreeing to a
            // folder being followed, and should be able to see which.
            folder = install is null ? null : Screenshots.FolderFor(install.RootPath),

            // How many screenshots in that folder the app has never read. The
            // watch reads nothing from before it began, so this is what the
            // "read older" button has to offer - and zero is what hides it.
            unread = insight.Unread(install?.RootPath).Count,
        }));

        app.MapPost("/api/screen/settings", (
            ScreenSettingsStore settings, ScreenMode? mode, bool? watch, bool? watchScreenshots) =>
        {
            var saved = settings.Save(mode, watch, watchScreenshots);

            // Asking for screenshots is the moment to fetch the models, so
            // they are there before the first frame rather than in front of it.
            if (saved.Mode == ScreenMode.Screenshots && screen is Quantumwake.Ocr.Onnx.OnnxScreenReader { Ready: false } onnx)
                _ = Task.Run(async () =>
                {
                    // Through the reader, not around it: a watch tick or a scan
                    // fetching at the same moment then waits for this one.
                    try
                    {
                        await onnx.PrepareAsync();
                        DiagnosticTrace.Mark("screen", "OCR models fetched.");
                    }
                    catch (ScreenEngineUnavailableException e)
                    {
                        DiagnosticTrace.Mark("screen", $"OCR models could not be fetched ({e.InnerException?.GetType().Name ?? "backing off"}).");
                    }
                });

            return Results.Ok(saved);
        });

        // What the screenshots said, newest first, with what the logs believed
        // beside each. The whole store: it is bounded, and a page that has to
        // page through three hundred one-line readings is not a page anybody
        // wants.
        // Both halves of the history: what was photographed and what was
        // pasted. One list on the page, because to the pilot they are the same
        // act - a thing they showed the app - and only the app cares that one
        // came through an engine and the other through the clipboard.
        app.MapGet("/api/screen/readings", (ScreenReadingStore readings, int? take) =>
        {
            var many = take is > 0 ? take.Value : 50;

            // Each call takes the lock and copies the whole bounded list, so
            // they are taken once rather than once per field.
            var all = readings.All();
            var pastes = readings.Clipboards();
            var pinned = readings.Pinned();

            return Results.Ok(new
            {
                readings = all.Take(many),
                clipboard = pastes.Take(many),
                pins = pinned,
                total = all.Count,
                pastes = pastes.Count,
            });
        });

        // A copied /showlocation has exact coordinates but no game-owned name.
        // Keeping a pin is a pilot decision, separate from clearing the log it
        // came through, so it remains useful after routine log cleanup.
        app.MapPost("/api/screen/clipboard/pin", (ClipboardPinRequest request, ScreenReadingStore readings) =>
            readings.Pin(request.At, request.Label, request.Category) is { } pin
                ? Results.Ok(pin)
                : Results.NotFound(new { trouble = "that copied location is no longer in the log" }));

        // The points on their own, for the page that is about them rather than
        // about what was read. Newest pinned first, as the store keeps them.
        app.MapGet("/api/screen/pins", (ScreenReadingStore readings) => readings.Pinned());

        // Mark here (1.4.63): what the marker can do on this copy, and what the
        // last mark came to - the deck and the voice say it out loud, and the
        // page shows it, since neither waits for the game to copy.
        app.MapGet("/api/points/mark", (LocationMarker marker) => Results.Ok(new
        {
            canType = marker.CanType,
            canRead = marker.CanRead,
            busy = marker.Busy,
            last = marker.Last,
            marks = VoiceCommands.Marks.Select(m => new { id = m.Command.Id, m.Command.Phrase, m.Label, m.Category, m.Measure, m.Replace }),
        }));
        app.MapPost("/api/points/mark", (MarkRequest request, LocationMarker marker) =>
        {
            var mark = VoiceCommands.Marks.FirstOrDefault(m => m.Command.Id == (request.Id ?? "markhere"));
            if (mark is null) return Results.BadRequest(new { trouble = "no such mark" });
            return marker.Start(mark)
                ? Results.Ok(new { started = true })
                : Results.Conflict(new { trouble = "still marking the last one" });
        });

        // Every point measured from wherever the pilot last copied a location -
        // the one question a coordinate answers that a name cannot. An object
        // with a null "from" when nothing has been copied, so the page can say
        // so rather than mistake it for a failed request.
        app.MapGet("/api/screen/pins/nearest", (ScreenReadingStore readings) =>
        {
            var from = readings.Clipboards().FirstOrDefault();
            if (from is null) return Results.Ok(new PointsFromHere(null, []));

            var points = PointDistances
                .From(from.X, from.Y, from.Z, from.System, readings.Pinned())
                .Select(NearPoint.Of)
                .ToList();

            return Results.Ok(new PointsFromHere(from, points));
        });

        app.MapPut("/api/screen/pins", (PinUpdateRequest request, ScreenReadingStore readings) =>
            readings.UpdatePin(request.SourceAt, request.Label, request.Category, request.Note, request.System) is { } pin
                ? Results.Ok(pin)
                : Results.NotFound(new { trouble = "that point of interest is already gone" }));

        app.MapDelete("/api/screen/pins", (DateTimeOffset at, ScreenReadingStore readings, TombstoneStore deleted) =>
        {
            if (!readings.Unpin(at))
                return Results.NotFound(new { trouble = "that point of interest is already gone" });

            // Remembered as removed, so a restore from an older backup asks
            // before bringing it back rather than quietly undoing the removal.
            deleted.Record(TombstoneStore.Kinds.Pins, PinnedLocation.IdFor(at));
            return Results.Ok(new { removed = true });
        });

        // The newest loadout read for each ship, for the fleet page - dated,
        // because a screenshot is a moment and never a state.
        app.MapGet("/api/screen/fittings", (ScreenReadingStore readings, LogLibrary lib) =>
        {
            var byName = VehicleClasses(lib);
            return Results.Ok(readings.LatestLoadouts().Select(s => new
            {
                s.Shot,
                s.ShotAt,
                ship = s.Loadout!.Ship,
                className = byName.GetValueOrDefault(s.Loadout.Ship!),
                s.Loadout.Scope,
                s.Loadout.Fittings,
            }));
        });

        // The newest Fleet Manager reading: where each ship was, the last time
        // the terminal was photographed. Nothing in the logs says where a
        // ship sits, so this is the only source.
        // Each berth with the class behind the name and whether the logs ever
        // saw it flown. A ship at the Fleet Manager the logs never flew has no
        // card on the Fleet page - the cards are sorties - so this is how the
        // page knows to give it one that says so. The Ironclad of 2026-09-15
        // was in the terminal's list, in this reading, and nowhere on the page.
        app.MapGet("/api/screen/fleet", (ScreenReadingStore readings, LogLibrary lib) =>
        {
            if (readings.LatestFleet() is not { } s)
                return Results.Ok(new { shot = (string?)null, shotAt = (DateTimeOffset?)null, ships = Array.Empty<object>() });

            var flown = lib.Stats().Ships.Select(x => x.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);
            var byName = VehicleClasses(lib);

            return Results.Ok(new
            {
                s.Shot, s.ShotAt,
                ships = s.Fleet!.Ships.Select(row => new
                {
                    row.Read, row.Ship, row.LooksLike, row.Location, row.State, row.Focus, row.Cargo,
                    className = row.Ship is not null && byName.TryGetValue(row.Ship, out var cls) ? cls : null,
                    flown = row.Ship is not null && flown.Contains(row.Ship),
                }),
            });
        });

        app.MapDelete("/api/screen/readings", (ScreenReadingStore readings) =>
        {
            readings.Clear();
            return Results.Ok(new { cleared = true });
        });

        // One reading, set aside or taken back. It stays in the log - the file
        // must not be read a second time, and the misreading is worth seeing -
        // but the wallet, the fleet, the fittings and the Now card stop
        // believing it.
        app.MapPost("/api/screen/readings/dismiss", (ReadingDismissRequest request, ScreenReadingStore readings) =>
            readings.Dismiss(request.Shot, request.Dismissed) is { } reading
                ? Results.Ok(reading)
                : Results.NotFound(new { trouble = "that screenshot is no longer in the log" }));

        app.MapPost("/api/screen/clipboard", async (
            ScreenInsightService insight,
            ScreenSettingsStore settings,
            bool? watched,
            CancellationToken token) =>
        {
            // The setting is enforced here and not only in the page. A panel
            // that has been switched off should be switched off however the
            // request arrives.
            if (settings.Current.Mode == ScreenMode.Off)
                return Results.Ok(new ClipboardReading(false, null, null, null, null, "the screen panel is off"));

            return Results.Ok(await insight.ReadClipboardAsync(watched == true, token));
        });

        app.MapPost("/api/screen/scan", async (
            ScreenInsightService insight,
            ScreenSettingsStore settings,
            GameInstall? install,
            CancellationToken token) =>
        {
            if (settings.Current.Mode != ScreenMode.Screenshots)
            {
                return Results.Ok(new ScreenSighting(
                    "", DateTimeOffset.UtcNow, ScreenKind.Unknown,
                    "screenshot analysis is switched off", [], null, null, null, null, [], 0));
            }

            return Results.Ok(await insight.ScanNewestAsync(install?.RootPath, token));
        });

        // A log entry carries a file name, never its path. Resolve that name
        // under the game's screenshot folder here so the review queue can open
        // the evidence without turning this local server into a file browser.
        string? ShotPath(string shot)
        {
            if (install is null || !string.Equals(Path.GetFileName(shot), shot, StringComparison.Ordinal)
                || !ScreenFolder.IsScreenshot(shot))
                return null;

            var path = Path.Combine(Screenshots.FolderFor(install.RootPath), shot);
            return File.Exists(path) ? path : null;
        }

        app.MapGet("/api/screen/shots/{shot}", (string shot) =>
        {
            if (ShotPath(shot) is not { } path) return Results.NotFound();

            var contentType = Path.GetExtension(shot).Equals(".png", StringComparison.OrdinalIgnoreCase)
                ? "image/png" : "image/jpeg";
            return Results.File(path, contentType);
        });

        // Prices read off kiosks for one commodity, each beside UEX's for the
        // counter the logs put the pilot at when the frame was taken (1.2.22).
        app.MapGet("/api/kiosk-prices", (string commodity, ScreenReadingStore readings, LogLibrary lib, UexData uex) =>
        {
            var beliefs = new LibraryBeliefs(lib, acrossWipes: true);
            return Results.Ok(KioskPrices.For(commodity, readings.All(),
                at => beliefs.WhereAt(at)?.Name, uex.TerminalFor, uex.Market));
        });

        // The price book (1.2.135): every kiosk visit, newest first, and each
        // station's newest prices beside UEX's. What the Routes page lists as
        // "prices read", so a pilot at a kiosk can see the numbers landed.
        app.MapGet("/api/kiosk-book", (ScreenReadingStore readings, LogLibrary lib, UexData uex, LiveSessionService live) =>
            Results.Ok(KioskBook(readings, lib, uex, live)));

        // Routes through stations the pilot picks, priced only from their own
        // kiosks. Repeated ?place= names the stations; none means all of them.
        app.MapGet("/api/kiosk-book/routes", (ScreenReadingStore readings, LogLibrary lib, UexData uex, LiveSessionService live,
            [FromQuery] string[]? place, double? capital, double? scu, double? maxHours, double? minFill, double? minProfit) =>
        {
            var book = KioskBook(readings, lib, uex, live);
            return Results.Ok(KioskRoutes.Plan(book.Stations, place,
                Math.Max(0, capital ?? 0), Math.Max(0, scu ?? 0),
                maxHours is > 0 ? TimeSpan.FromHours(maxHours.Value) : null,
                DateTimeOffset.Now, minFill: minFill ?? 0, minProfit: minProfit ?? 0));
        });

        // Forget one visit the pilot does not trust - a kiosk read while the
        // logs placed them somewhere else, or a list the reader got wrong.
        app.MapDelete("/api/kiosk-book/visit", (ScreenReadingStore readings, DateTimeOffset from, DateTimeOffset to) =>
            Results.Ok(new { forgotten = readings.Prices.Forget(from, to) }));

        // Price recon (1.2.136): which stations to stand at before a run,
        // what to look at on each kiosk, and the run that comes out of it.
        // The suggestion is UEX's; the run at the end is the pilot's own.
        app.MapGet("/api/recon/suggest", (LogLibrary lib, UexData uex, LiveSessionService live, double? capital, double? scu,
            string? system, string? from, int? stops, double? minFill, double? minProfit, [FromQuery] string[]? place) =>
        {
            var table = TradeRunPicture.LiftedTable(lib, uex, live.LiveSummary);
            if (table.Count == 0)
                return Results.Ok(new { trouble = "UEX prices are off or not downloaded yet: turn them on in Settings to get stations suggested." });
            var suggestion = KioskRecon.Suggest(table,
                terminal => lib.Terminals.Resolve(terminal) is { } place ? (place.Name, place.System) : null,
                Math.Max(0, capital ?? 0), Math.Max(0, scu ?? 0),
                string.IsNullOrWhiteSpace(system) ? null : system,
                string.IsNullOrWhiteSpace(from) ? null : uex.TerminalIdFor(from),
                stops ?? 4, DateTimeOffset.Now, minFill ?? 0, minProfit ?? 0, uex.TerminalName, place);
            return Results.Ok(suggestion);
        });

        app.MapGet("/api/recon", (ReconStore recon, ScreenReadingStore readings, LogLibrary lib, UexData uex, LiveSessionService live) =>
            recon.Current is { } task
                ? Results.Ok(KioskRecon.Status(task, KioskBook(readings, lib, uex, live).Stations, uex.TerminalIdFor, uex.TerminalName))
                : Results.Ok(new { none = true }));

        app.MapPost("/api/recon", (ReconStore recon, ReconTask task) =>
        {
            if (task.Stops is not { Count: > 0 })
                return Results.BadRequest(new { trouble = "a recon needs at least one station" });
            return Results.Ok(recon.Start(task with { Created = DateTimeOffset.Now }));
        });

        app.MapPost("/api/recon/mark", (ReconStore recon, ReconMarkRequest mark) =>
            recon.Mark(mark.TerminalId, mark.Commodity, mark.Buying, mark.Price, mark.Missing, DateTimeOffset.Now)
                ? Results.Ok(new { marked = true })
                : Results.NotFound(new { trouble = "no recon has that station" }));

        app.MapDelete("/api/recon/stop", (ReconStore recon, int terminalId) =>
            recon.Drop(terminalId) ? Results.Ok(new { dropped = true }) : Results.NotFound());

        app.MapDelete("/api/recon", (ReconStore recon) =>
        {
            recon.Clear();
            return Results.Ok(new { cleared = true });
        });

        // The run through the recon's stops, from what their kiosks showed and
        // what the pilot typed - never UEX.
        app.MapGet("/api/recon/route", (ReconStore recon, ScreenReadingStore readings, LogLibrary lib, UexData uex, LiveSessionService live,
            double? capital, double? scu, double? maxHours, double? minFill, double? minProfit) =>
        {
            if (recon.Current is not { } task) return Results.NotFound(new { trouble = "no recon in progress" });
            var stations = KioskMarket.LiftDemand(
                KioskRecon.Stations(task, KioskBook(readings, lib, uex, live).Stations, uex.TerminalIdFor, TradeRunPicture.Demand(uex)),
                TradeRunPicture.Sold(lib, live.LiveSummary));
            var plan = KioskRoutes.Plan(stations, null,
                Math.Max(0, capital ?? task.Capital), Math.Max(0, scu ?? task.Hold),
                maxHours is > 0 ? TimeSpan.FromHours(maxHours.Value) : null,
                DateTimeOffset.Now, minFill: minFill ?? 0, minProfit: minProfit ?? 0);
            return Results.Ok(plan with
            {
                Missing = [.. task.Stops.Select(s => s.Place)
                    .Where(p => !stations.Any(s => string.Equals(s.Place, p, StringComparison.OrdinalIgnoreCase)))],
            });
        });

        // The loops through the recon's stops (1.2.149): circuits to fly round
        // and round, one per ring, starting where the pilot is when they can.
        // What is worth flying does not apply: every hop of a loop is flown
        // whatever it carries, so a small load beats an empty hold. On his
        // 2026-12-17 recon a quarter-hold floor cut every hop home - Quartz
        // capped at 264 SCU by demand, Steel at 228 by stock, of 1,200 - and
        // no loop closed at all.
        app.MapGet("/api/recon/loops", (ReconStore recon, ScreenReadingStore readings, LogLibrary lib, UexData uex, LiveSessionService live,
            double? capital, double? scu, double? maxHours, string? from) =>
        {
            if (recon.Current is not { } task) return Results.NotFound(new { trouble = "no recon in progress" });
            var stations = KioskMarket.LiftDemand(
                KioskRecon.Stations(task, KioskBook(readings, lib, uex, live).Stations, uex.TerminalIdFor, TradeRunPicture.Demand(uex)),
                TradeRunPicture.Sold(lib, live.LiveSummary));
            var plan = KioskRoutes.Plan(stations, null,
                Math.Max(0, capital ?? task.Capital), Math.Max(0, scu ?? task.Hold),
                maxHours is > 0 ? TimeSpan.FromHours(maxHours.Value) : null,
                DateTimeOffset.Now, legs: 0, runs: 6, loopsOnly: true, startAt: from);
            return Results.Ok(plan with
            {
                Missing = [.. task.Stops.Select(s => s.Place)
                    .Where(p => !stations.Any(s => string.Equals(s.Place, p, StringComparison.OrdinalIgnoreCase)))],
            });
        });

        // The run being flown (1.2.138): started from any run card, followed
        // by the kiosk transactions Game.log records, and planned again from
        // wherever the pilot is after each delivery.
        app.MapGet("/api/trade-run", (TradeRunStore runs, ReconStore recon, ScreenReadingStore readings,
            LogLibrary lib, UexData uex, LiveSessionService live) =>
            TradeRunPicture.Status(runs, recon, readings, lib, uex, live.LiveSummary) is { } status
                ? Results.Ok(status)
                : Results.Ok(new { none = true }));

        app.MapPost("/api/trade-run", (TradeRunStore runs, TradeRun run) =>
        {
            if (run.Stops is not { Count: > 0 } || run.Legs is not { Count: > 0 })
                return Results.BadRequest(new { trouble = "a run needs at least one hop" });
            runs.Start(run with { Started = DateTimeOffset.Now });
            return Results.Ok(new { started = true });
        });

        app.MapDelete("/api/trade-run", (TradeRunStore runs) =>
        {
            runs.Clear();
            return Results.Ok(new { cleared = true });
        });

        // The same file through the reader it has now. Every reader here was
        // written from a frame already in the log, and the frame that taught
        // it is the first one worth reading again - the log otherwise keeps
        // the old reading of it for good. A fresh reading replaces the old one
        // whole, dismissal included.
        app.MapPost("/api/screen/readings/reread", async (
            ReadingRereadRequest request,
            ScreenInsightService insight,
            ScreenSettingsStore settings,
            CancellationToken token) =>
        {
            if (settings.Current.Mode != ScreenMode.Screenshots)
                return Results.BadRequest(new { trouble = "screenshot analysis is switched off" });

            // Refused here rather than read as nothing: a reading that could
            // not happen must not come back looking like one that did.
            if (insight.Excuse(install?.RootPath) is { } excuse)
                return Results.BadRequest(new { trouble = excuse });

            if (ShotPath(request.Shot) is not { } path)
                return Results.NotFound(new { trouble = "that screenshot is no longer in the game's folder" });

            try
            {
                return Results.Ok(await insight.ReadShotAsync(path, token));
            }
            catch (ScreenEngineUnavailableException e)
            {
                return Results.BadRequest(new { trouble = e.Message });
            }
        });

        // Every screenshot no reader placed, through the readers there are now
        // (1.2.24). Readers arrive after the frames that teach them: of this
        // install's 42 Unknown screenshots, 8 were Freight Manager and refinery
        // screens kept from before those readers existed. Screenshots only -
        // a live reading of an unplaced screen was never kept to re-read.
        app.MapPost("/api/screen/readings/reread-unplaced", async (
            ScreenInsightService insight,
            ScreenReadingStore readings,
            ScreenSettingsStore settings,
            CancellationToken token) =>
        {
            if (settings.Current.Mode != ScreenMode.Screenshots)
                return Results.BadRequest(new { trouble = "screenshot analysis is switched off" });

            if (insight.Excuse(install?.RootPath) is { } excuse)
                return Results.BadRequest(new { trouble = excuse });

            var unplaced = readings.All()
                .Where(r => r.Kind is ScreenKind.Unknown or ScreenKind.MobiGlas)
                .Where(r => !r.Shot.StartsWith("live-", StringComparison.Ordinal))
                .ToList();

            int read = 0, placed = 0, gone = 0;
            try
            {
                foreach (var reading in unplaced)
                {
                    if (ShotPath(reading.Shot) is not { } path) { gone++; continue; }
                    var fresh = await insight.ReadShotAsync(path, token);
                    read++;
                    if (fresh.Kind is not (ScreenKind.Unknown or ScreenKind.MobiGlas)) placed++;
                }
            }
            catch (ScreenEngineUnavailableException e)
            {
                return Results.BadRequest(new { trouble = e.Message });
            }

            return Results.Ok(new { read, placed, gone });
        });

        // How the live reader's frames went this week, from its own frame log:
        // every kind counted, and the unplaced ones by shape (1.2.24).
        app.MapGet("/api/live/frames", () => Results.Ok(UnplacedFrames.Tally(Core.AppPaths.In("live"))));

        // The archive, on request. The watch reads nothing from before it
        // began - the pilot enabled reading their screenshots, not their
        // history - but the one loadout photograph of a ship is often from the
        // evening before the app was installed. A bounded batch, newest first,
        // and the count still waiting, so the button can say what is left and
        // a folder of two thousand shots is not one request.
        app.MapPost("/api/screen/readings/older", async (
            ScreenInsightService insight,
            ScreenSettingsStore settings,
            int? take,
            CancellationToken token) =>
        {
            if (settings.Current.Mode != ScreenMode.Screenshots)
                return Results.BadRequest(new { trouble = "screenshot analysis is switched off" });

            if (insight.Excuse(install?.RootPath) is { } excuse)
                return Results.BadRequest(new { trouble = excuse });

            try
            {
                var (read, remaining) = await insight.ReadOlderAsync(install?.RootPath, take is > 0 ? take.Value : 40, token);
                return Results.Ok(new
                {
                    read = read.Select(s => new { s.Shot, s.ShotAt, s.Kind, s.Summary }).ToList(),
                    remaining,
                });
            }
            catch (ScreenEngineUnavailableException e)
            {
                // Whatever was read before the engine gave out is kept; the
                // rest stays unread for the next press.
                return Results.Ok(new
                {
                    read = Array.Empty<object>(),
                    remaining = insight.Unread(install?.RootPath).Count,
                    trouble = e.Message,
                });
            }
        });

        // The dashboard's language. Kept on the server so the overlay, whose
        // WebView2 has storage of its own, reads in the same one as the browser.
        app.MapGet("/api/language", (LanguageStore language) => new
        {
            current = language.Current,
            available = LanguageStore.Available,
        });

        app.MapPost("/api/language", (LanguageStore language, string? code) =>
            Results.Ok(new { current = language.Save(code) }));

        // A blocking script in the page's <head>: the language and its whole
        // catalogue inline, so the first paint is already translated and an
        // English page loads nothing. A catalogue that is missing or will not
        // parse serves English rather than a script that throws, because a
        // syntax error here would cost the page every string, not just some.
        app.MapGet("/api/i18n.js", (LanguageStore language, HttpContext context) =>
        {
            context.Response.Headers.CacheControl = "no-store";

            var code = language.Current;
            var catalogue = code == LanguageStore.English ? null : ReadWebText($"locales/{code}.json");

            if (catalogue is not null)
            {
                try { using var _ = JsonDocument.Parse(catalogue); }
                catch (JsonException) { catalogue = null; }
            }

            var script = catalogue is null
                ? "window.QW_LANG = \"en\";\n"
                : $"window.QW_LANG = {JsonSerializer.Serialize(code)};\nwindow.QW_STRINGS = {catalogue};\n";

            return Results.Text(script, "text/javascript", Encoding.UTF8);
        });

        app.MapGet("/api/runs/settings", (RunSettingsStore settings) => settings.Current);

        app.MapPost("/api/runs/settings", (RunSettingsStore settings, int? days) =>
            Results.Ok(settings.Save(days)));

        // Every open hauling contract on one route. The logs give the
        // contracts and, with the text mod, one end of most; a Contracts-app
        // screenshot of a card gives that card's every leg. The plan says
        // which contract got which, and what a screenshot would still add.
        // Session-only, like the Jobs page's contract list: a contract from a
        // session that has ended is a ghost.
        app.MapGet("/api/haul/plan", (LiveSessionService live, ScreenReadingStore readings, LogLibrary lib) =>
        {
            var now = live.Current;
            var plan = now.InGame
                ? HaulPlanner.Plan(live.LiveSummary.Contracts, readings.ContractFrames(), name => ResolvePlace(lib, name), HaulStart(now))
                : new HaulPlan([], [], 0, []);

            // The ship's hold, when the live feed knows the ship and the
            // reference knows the hull - so the SCU floor can be read against
            // something. A ship the reference does not carry gets no number.
            double? hold = null;
            if (now.Ship is { Length: > 0 } ship
                && VehicleClasses(lib).TryGetValue(ship, out var cls)
                && lib.Community.GarageShip(cls) is { CargoScu: > 0 } hull)
                hold = hull.CargoScu;

            return Results.Ok(new
            {
                now.InGame,
                now.Ship,
                shipScu = hold,
                planId = HaulPlanner.Fingerprint(plan),
                plan.Contracts,
                plan.Stops,
                plan.KnownScu,
                plan.Notes,
                plan.Start,
                locationConfidence = now.Confidence,
                now.Travelling,
            });
        });

        // The plan written into a flight plan - tracked, because Add tracks a
        // new plan and Track would toggle it off again - so the Now page
        // and the overlay lead with the next stop. Each stop's loads and
        // unloads become the stop's actions, with the SCU where the screen
        // printed one; the pilot can reorder the stops from there.
        app.MapPost("/api/haul/plan/trip", (LiveSessionService live, ScreenReadingStore readings, LogLibrary lib, TripStore trips, HaulTripRequest? body) =>
        {
            var now = live.Current;
            if (!now.InGame)
                return Results.BadRequest(new { message = "No session running, so no contracts to plan." });

            var plan = HaulPlanner.Plan(live.LiveSummary.Contracts, readings.ContractFrames(), name => ResolvePlace(lib, name), HaulStart(now));

            if (plan.Stops.Count == 0)
                return Results.BadRequest(new { message = "Nothing to plan: no open hauling contract names a place yet." });

            // The button says "make it the flight plan", so it has to mean
            // this run and not whatever the route is by the time the click
            // lands. A card photographed - or a contract handed in - between
            // the render and the press moves the stops, and the old behaviour
            // wrote the new ones while reporting a count for them as though
            // the pilot had chosen them. Say so instead; the page re-reads.
            var current = HaulPlanner.Fingerprint(plan);
            if (body?.PlanId is { Length: > 0 } seen && seen != current)
                return Results.Json(
                    new { message = "The run changed since this was shown - here it is again, have another look.", planId = current },
                    statusCode: StatusCodes.Status409Conflict);

            var title = $"Hauling run · {plan.Contracts.Count} contract{(plan.Contracts.Count == 1 ? "" : "s")}";
            var trip = trips.Add(title, plan.Stops.Select(s => new TripStop("", s.PlaceId, s.Place, s.Note, false, null)), LoggedShip(now, lib));

            for (var i = 0; i < plan.Stops.Count && i < trip.Stops.Count; i++)
            {
                foreach (var action in plan.Stops[i].Actions)
                {
                    trips.AddAction(trip.Id, trip.Stops[i].Id, action.Kind, HaulLine(action), action.Scu, action.Scu is null ? null : "SCU",
                        new RunActionLink(action.MissionId, action.LegIds));
                }
            }

            return Results.Ok(new { trip.Id, trip.Title, stops = trip.Stops.Count });
        });

        // Hauling as a group (1.2.32): the wingmates, kept, and the open
        // contracts shared out between the ships on this run so the whole of
        // it is done soonest. Where each wingmate is comes with every ask,
        // because it changes every run.
        app.MapGet("/api/haul/crew", (CrewStore crew, LogLibrary lib) =>
        {
            var ships = lib.Community.Ships;
            double? Hold(string? cls) => cls is not null && ships.TryGetValue(cls, out var s) && s.CargoScu > 0 ? s.CargoScu : null;
            return Results.Ok(new
            {
                crew = crew.All.Select(m => new
                {
                    m.Id,
                    m.Name,
                    m.Hull,
                    hullName = m.Hull is { } h && ships.TryGetValue(h, out var s) ? s.Name : null,
                    scu = Hold(m.Hull),
                }),
                hulls = ships.Where(s => s.Value.IsSpaceship && s.Value.CargoScu > 0)
                    .Select(s => new { @class = s.Key, s.Value.Name, scu = s.Value.CargoScu })
                    .OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase),
                max = CrewStore.Max,
            });
        });

        app.MapPost("/api/haul/crew", (CrewStore crew, CrewRequest body) =>
            crew.Save(body.Id, body.Name, body.Hull) is { } mate
                ? Results.Ok(mate)
                : Results.BadRequest(new { message = $"A wingmate needs a name, and the list holds {CrewStore.Max}." }));

        app.MapDelete("/api/haul/crew/{id}", (string id, CrewStore crew) =>
            crew.Remove(id) ? Results.Ok() : Results.NotFound());

        app.MapPost("/api/haul/share", (LiveSessionService live, ScreenReadingStore readings, LogLibrary lib, CrewStore crew, HaulShareRequest body) =>
        {
            var (share, plan, error) = ShareOut(live, readings, lib, crew, body);
            if (error is not null) return error;
            return Results.Ok(new
            {
                planId = HaulPlanner.Fingerprint(plan!),
                share!.Runs,
                share.LongestGm,
                share.TotalGm,
                share.Split,
                share.LeftOut,
                share.Notes,
            });
        });

        // The pilot's own share, written into a tracked flight plan the way
        // the whole run is by "Make it the flight plan".
        app.MapPost("/api/haul/share/trip", (LiveSessionService live, ScreenReadingStore readings, LogLibrary lib, CrewStore crew, TripStore trips, HaulShareRequest body) =>
        {
            var (share, _, error) = ShareOut(live, readings, lib, crew, body);
            if (error is not null) return error;

            var mine = share!.Runs.FirstOrDefault(r => r.Ship.Me);
            if (mine is null || mine.Stops.Count == 0)
                return Results.BadRequest(new { message = "Your ship has nothing to do on this run." });

            var title = $"Hauling run · my share, {share.Runs.Count} ships";
            var trip = trips.Add(title, mine.Stops.Select(s => new TripStop("", s.PlaceId, s.Place, null, false, null)),
                mine.Ship.Hull is { } hull ? new PlannedShip(hull, null, mine.Ship.Scu, mine.Ship.Scu is null ? null : "log") : null);
            for (var i = 0; i < mine.Stops.Count && i < trip.Stops.Count; i++)
                foreach (var action in mine.Stops[i].Actions)
                    trips.AddAction(trip.Id, trip.Stops[i].Id, action.Kind, HaulLine(action), action.Scu, action.Scu is null ? null : "SCU",
                        new RunActionLink(action.MissionId, action.LegIds));

            return Results.Ok(new { trip.Id, trip.Title, stops = trip.Stops.Count });
        });

        // The lines of the run the pilot ticked, merged into a plan - the one
        // open on the Itinerary page, or a new one for "new". Checked against
        // the run the page was showing, as the button above is, because the
        // picks are positions in that run.
        app.MapPost("/api/trips/{id}/haul", (string id, LiveSessionService live, ScreenReadingStore readings, LogLibrary lib,
            TripStore trips, HaulMergeRequest body) =>
        {
            var now = live.Current;
            if (!now.InGame)
                return Results.BadRequest(new { message = "No session running, so no contracts to plan." });

            var plan = HaulPlanner.Plan(live.LiveSummary.Contracts, readings.ContractFrames(), name => ResolvePlace(lib, name), HaulStart(now));
            var current = HaulPlanner.Fingerprint(plan);
            if (body.PlanId is { Length: > 0 } seen && seen != current)
                return Results.Json(
                    new { message = "The run changed since this was shown - here it is again, have another look.", planId = current },
                    statusCode: StatusCodes.Status409Conflict);

            var picks = (body.Picks ?? [])
                .Where(p => p.Stop >= 0 && p.Stop < plan.Stops.Count && p.Action >= 0 && p.Action < plan.Stops[p.Stop].Actions.Count)
                .Distinct()
                .Select(p =>
                {
                    var stop = plan.Stops[p.Stop];
                    var action = stop.Actions[p.Action];
                    return new HaulPick(stop.PlaceId, stop.Place, action.Kind, HaulLine(action), action.Scu,
                        action.Scu is null ? null : "SCU", new RunActionLink(action.MissionId, action.LegIds));
                })
                .ToList();

            if (picks.Count == 0)
                return Results.BadRequest(new { message = "Nothing ticked to add." });

            var tripId = id;
            if (id == "new")
            {
                var contracts = picks.Select(p => p.Link?.MissionId).Distinct().Count();
                tripId = trips.Add($"Hauling run · {contracts} contract{(contracts == 1 ? "" : "s")}").Id;
            }

            return trips.Merge(tripId, picks) is { } merged
                ? Results.Ok(new { id = tripId, merged.Added, merged.AlreadyThere, merged.NewStops })
                : Results.NotFound();
        });

        // The plan's unfinished stops put in an order that can be flown - see
        // TripOrder. Where each stop is comes from the atlas by id, then by
        // name; where the pilot is comes from the live feed, and only counts
        // while a session is running.
        app.MapPost("/api/trips/{id}/optimise", (string id, TripStore trips, LiveSessionService live, LogLibrary lib) =>
        {
            if (trips.All().FirstOrDefault(t => t.Id == id) is not { } trip)
                return Results.NotFound();

            var atlas = lib.Atlas()
                .GroupBy(p => p.RawId, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            StopWhere Where(TripStop stop) =>
                stop.PlaceId.Length > 0 && atlas.TryGetValue(stop.PlaceId, out var known)
                    ? new StopWhere(known.Body, known.System)
                    : ResolvePlace(lib, stop.Place) is { } named ? new StopWhere(named.Body, named.System) : new StopWhere(null, null);

            var now = live.Current;
            var here = now.InGame ? HaulStart(now) : null;
            var start = here is null ? null : new TripStop("", here.Id, here.Name, null, false, null);

            var order = TripOrder.Optimise(trip, Where, start, here is null ? null : new StopWhere(here.Body, here.System),
                (a, b) => HaulShare.BodyGm(a, b, s => lib.Community.BodyPositions(s)));
            var moved = order.Where((stopId, i) => trip.Stops[i].Id != stopId).Count();

            return trips.Reorder(id, order) ? Results.Ok(new { id, moved }) : Results.Conflict(new { message = "The plan changed while it was being ordered. Try again." });
        });

        app.MapPost("/api/trips", (TripStore trips, TripRequest body) =>
            Results.Ok(trips.Add(body.Title, body.Stops, body.Ship)));

        // One stop added from the map, a route or a list, into whichever plan
        // the player is filling.
        app.MapPost("/api/trips/stops", (TripStore trips, TripStop body) =>
        {
            var trip = trips.AddStop(body);
            return Results.Ok(new { trip.Id, trip.Title, stops = trip.Stops.Count });
        });

        app.MapPost("/api/trips/{id}/track", (string id, TripStore trips) =>
            trips.Track(id) ? Results.Ok(new { id }) : Results.NotFound());

        app.MapPost("/api/trips/{id}/stops/{stopId}/toggle", (string id, string stopId, TripStore trips) =>
            trips.ToggleStop(id, stopId) ? Results.Ok(new { id }) : Results.NotFound());

        app.MapPost("/api/trips/{id}/stops/{stopId}/move", (string id, string stopId, int delta, TripStore trips) =>
            trips.MoveStop(id, stopId, delta) ? Results.Ok(new { id }) : Results.NotFound());

        app.MapPost("/api/trips/{id}/stops", (string id, TripStore trips, TripStop body) =>
            trips.AddStopTo(id, body) is { } trip
                ? Results.Ok(new { trip.Id, trip.Title, stops = trip.Stops.Count })
                : Results.NotFound());

        app.MapPost("/api/trips/{id}/stops/{stopId}/place", (string id, string stopId, int to, TripStore trips) =>
            trips.PlaceStop(id, stopId, to) ? Results.Ok(new { id }) : Results.NotFound());

        app.MapPost("/api/trips/{id}/stops/{stopId}/actions/{actionId}/move", (string id, string stopId,
            string actionId, string toStop, int to, TripStore trips) =>
            trips.MoveAction(id, stopId, actionId, toStop, to)
                ? Results.Ok(new { id, stopId = toStop, actionId }) : Results.NotFound());

        app.MapPost("/api/trips/{id}/stops/{stopId}/actions", (string id, string stopId,
            TripStore trips, RunActionRequest body) =>
            trips.AddAction(id, stopId, body.Kind, body.Text, body.Quantity, body.Unit, body.Link)
                ? Results.Ok(new { id, stopId }) : Results.NotFound());

        app.MapPost("/api/trips/{id}/stops/{stopId}/actions/{actionId}/toggle", (string id,
            string stopId, string actionId, TripStore trips) =>
            trips.ToggleAction(id, stopId, actionId)
                ? Results.Ok(new { id, stopId, actionId }) : Results.NotFound());

        app.MapDelete("/api/trips/{id}/stops/{stopId}/actions/{actionId}", (string id,
            string stopId, string actionId, TripStore trips) =>
            trips.RemoveAction(id, stopId, actionId)
                ? Results.Ok(new { id, stopId, actionId }) : Results.NotFound());

        app.MapDelete("/api/trips/{id}/stops/{stopId}", (string id, string stopId, TripStore trips) =>
            trips.RemoveStop(id, stopId) ? Results.Ok(new { id }) : Results.NotFound());

        app.MapDelete("/api/trips/{id}", (string id, TripStore trips, TombstoneStore deleted) =>
        {
            if (!trips.Remove(id)) return Results.NotFound();

            deleted.Record(TombstoneStore.Kinds.Trips, id);
            return Results.Ok(new { id });
        });

        // ---- map notes: personal POIs, deliberately not telemetry ----

        app.MapGet("/api/map-notes", (MapNoteStore notes) => notes.All());

        app.MapPost("/api/map-notes", (MapNoteStore notes, MapNoteRequest body) =>
        {
            var item = notes.Add(body.PlaceId, body.Place, body.Title, body.Note, body.Tags);
            return item is null ? Results.BadRequest(new { message = "Choose a map location first." }) : Results.Ok(item);
        });

        app.MapDelete("/api/map-notes/{id}", (string id, MapNoteStore notes, TombstoneStore deleted) =>
        {
            if (!notes.Remove(id)) return Results.NotFound();

            deleted.Record(TombstoneStore.Kinds.Notes, id);
            return Results.Ok(new { id });
        });

        // ---- optional UEX feeds, each switched on by itself ----

        app.MapGet("/api/uex/feeds", (UexFeeds feeds) =>
            UexFeeds.All.Select(f => new
            {
                f.Key,
                f.Title,
                f.Description,
                f.Cost,
                enabled = feeds.IsEnabled(f.Key),
                fetchedAt = feeds.FetchedAt(f.Key)
            }));

        app.MapPost("/api/uex/feeds/{key}/enable",
            async (string key, UexFeeds feeds, IHttpClientFactory httpFactory, ActivityBoard board) =>
            {
                using var job = board.Track("uex-feed", UexFeeds.All.FirstOrDefault(f => f.Key == key)?.Title ?? key);
                try
                {
                    var count = await feeds.EnableAsync(key, httpFactory.CreateClient("community"));
                    return Results.Ok(new { key, enabled = true, rows = count });
                }
                catch (ArgumentException)
                {
                    return Results.NotFound(new { message = $"No UEX feed called '{key}'." });
                }
                catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidDataException or JsonException)
                {
                    return Results.Problem(
                        title: $"The UEX {key} feed could not be fetched.",
                        detail: e.Message,
                        statusCode: 502);
                }
            });

        app.MapPost("/api/uex/feeds/{key}/disable", (string key, UexFeeds feeds) =>
        {
            feeds.Disable(key);
            return Results.Ok(new { key, enabled = false });
        });

        // What each feed knows, for the pages that show it.
        app.MapGet("/api/uex/rentals", (UexFeeds feeds) => feeds.RentalPrices);
        app.MapGet("/api/uex/fuel", (UexFeeds feeds) => feeds.FuelPrices);
        app.MapGet("/api/uex/refineries", (UexFeeds feeds) => feeds.RefineryYields);
        app.MapGet("/api/uex/raw-prices", (UexFeeds feeds) => feeds.RawOrePrices);
        app.MapGet("/api/uex/places", (UexFeeds feeds) => feeds.PlaceDirectory);
        app.MapGet("/api/uex/marketplace", (UexFeeds feeds) => new
        {
            enabled = feeds.IsEnabled(UexFeeds.Marketplace),
            fetchedAt = feeds.FetchedAt(UexFeeds.Marketplace),
            listings = feeds.Listings.Select(ListingCard)
        });

        // ---- UEX: live prices in, logged sale prices out. Both opt-in. ----

        app.MapGet("/api/uex", (UexData uex) => new
        {
            enabled = uex.IsEnabled,
            prices = uex.Count,
            fetchedAt = uex.FetchedAt,
            hasCredentials = uex.HasCredentials,
            source = "api.uexcorp.space"
        });

        // ---- the garage: a ship's numbers, and what a part would do to them ----

        // Who is in the garage: the ships the logs have seen you fly, most
        // flown first, then everything the reference knows. Class names
        // throughout, because that is what the sheet is keyed by.
        app.MapGet("/api/garage", (LogLibrary lib) =>
        {
            var community = lib.Community;
            var mine = lib.Stats().Ships
                .Select(s => (Ship: s, Base: community.GarageShip(s.ClassName)))
                .Where(x => x.Base is not null)
                .Select(x => new
                {
                    x.Base!.Class,
                    x.Base.Name,
                    x.Ship.Sorties,
                    x.Ship.LastFlown
                })
                .ToList();

            return new
            {
                known = community.HasGarage,
                dump = community.Dump,
                mine,
                all = community.GarageShips.Values
                    .Where(s => s.IsSpaceship)
                    .OrderBy(s => s.Manufacturer).ThenBy(s => s.Name)
                    .Select(s => new { s.Class, s.Name, s.Manufacturer, s.Role, s.Size })
            };
        });

        // The sheet for one ship as it comes, with the ports a pilot can change.
        // Every figure is recomputed from the parts by the model docs/garage.md
        // describes; the dump's own totals are kept beside them only for the
        // test that checks the two agree.
        app.MapGet("/api/garage/{cls}", (string cls, LogLibrary lib) =>
            GarageSheet(lib, cls, null));

        // The same sheet with parts changed: port id → class. Nothing is
        // stored; this is the bench asking "and if I put this here".
        app.MapPost("/api/garage/{cls}/sheet", (string cls, LogLibrary lib, GarageSwapRequest body) =>
            GarageSheet(lib, cls, body.Swaps));

        // What could go in one port: every part of a kind the port takes, in
        // a size it takes, with its figures and - when UEX is on - what it
        // costs and where. A part nobody sells is still offered: the bench is
        // for finding out what a part would do, and the shop is the next
        // question, not a gate on the first.
        // ---- shopping for a fit ----

        // The bench's changes as a shopping list: one line per distinct part
        // with how many, a job of kind "list" like any the pilot writes by hand,
        // and the destination that sells the most of it proposed - or none,
        // said plainly, when UEX is off or nothing on the list is stocked.
        // From here it is the ordinary flow: the Now page, the overlay, the
        // MFD's List page.
        app.MapPost("/api/garage/{cls}/shop", (string cls, LogLibrary lib, UexData uex, JobStore jobs, TombstoneStore deleted, GarageShopRequest body) =>
        {
            var community = lib.Community;
            var ship = community.GarageShip(cls);
            if (ship is null) return Results.NotFound();

            var swaps = body.Swaps ?? new Dictionary<string, string?>();
            if (IndustrialSwapError(community, ship, swaps) is { } fitError)
                return Results.BadRequest(new { message = fitError });

            // Only what actually changed, and only what can be bought: a port
            // emptied is not a purchase, and a port put back to stock is not
            // a change.
            var wanted = new Dictionary<string, (PartStats Part, int Count)>(StringComparer.Ordinal);
            foreach (var (portId, toClass) in swaps)
            {
                if (toClass is null) continue;
                var port = FindPort(ship.Loadout, portId);
                if (port is null || string.Equals(port.Class, toClass, StringComparison.Ordinal)) continue;
                if (!community.Parts.TryGetValue(toClass, out var part)) continue;

                var so = wanted.GetValueOrDefault(toClass);
                wanted[toClass] = (part, so.Count + 1);
            }

            var title = string.IsNullOrWhiteSpace(body.Title) ? $"{ship.Name} fit" : body.Title.Trim();
            var source = $"garage:{ship.Class}";
            var existing = jobs.OpenList(source, title);

            // A bench put back to stock has nothing to buy - and a list the
            // Garage wrote for it is now a list of things not wanted. It goes,
            // and the page says so; a list the Garage never wrote is not made.
            if (wanted.Count == 0)
            {
                if (existing is not null && jobs.Remove(existing.Id))
                {
                    deleted.Record(TombstoneStore.Kinds.Jobs, existing.Id);
                    return Results.Ok(new { job = (Job?)null, removed = true, removedTitle = existing.Title });
                }
                return body.OnlyIfExists == true
                    ? Results.Ok(new { job = (Job?)null, removed = false })
                    : Results.BadRequest(new { message = "Nothing on the bench differs from stock, so there is nothing to buy." });
            }

            // A bench edit reconciles a list the Garage already keeps; it does
            // not start one the pilot never asked for.
            if (body.OnlyIfExists == true && existing is null)
                return Results.Ok(new { job = (Job?)null, removed = false });

            var lines = wanted.Values
                .Select(w => new ShoppingLine(
                    w.Part.Name,
                    w.Count,
                    uex.ItemMarket(w.Part.Uuid)
                        .GroupBy(r => r.Terminal, StringComparer.OrdinalIgnoreCase)
                        .Select(g => (g.Key, g.Min(r => r.Buy)))
                        .ToList()))
                .ToList();

            var proposal = GarageShopping.Propose(lines);
            var place = lib.Terminals.Resolve(proposal.Terminal);

            // Before Garage shopping had a complete-fit button, a direct Fit
            // made a one-part list named after that part. Fold exactly those
            // legacy automatic lists into the fit the pilot is saving now;
            // named saved-build lists remain separate work.
            var legacyAutoTitles = wanted.Values
                .SelectMany(w => new[]
                {
                    $"{ship.Name} · {w.Part.Name}",
                    $"{ship.Name} - {w.Part.Name}",
                })
                .ToHashSet(StringComparer.Ordinal);
            var saved = jobs.ReplaceOpenList(
                title,
                source,
                [.. wanted.Values.Select(w => new JobItem(w.Part.Name, w.Count))],
                place?.Name,
                place?.RawId,
                legacyAutoTitles);
            foreach (var id in saved.ConsolidatedIds)
                deleted.Record(TombstoneStore.Kinds.Jobs, id);

            return Results.Ok(new
            {
                job = saved.Job,
                saved.Created,
                Consolidated = saved.ConsolidatedIds.Count,
                saved.DestinationKept,
                proposal = new
                {
                    proposal.Terminal,
                    place = place?.Name,
                    placeId = place?.RawId,
                    system = place?.System,
                    proposal.Covered,
                    proposal.Of,
                    proposal.Total,
                    proposal.Missing,
                    pricesKnown = uex.IsEnabled
                }
            });
        });

        // A part's picture, from the wiki once and the disk after. 404 is the
        // answer for "no picture", and the page falls back to the maker's mark
        // on it; the wiki has one for about half the bench.
        app.MapGet("/api/garage/picture/{uuid}", async (string uuid, LogLibrary lib, PartPictures pictures, IHttpClientFactory httpFactory, HttpContext ctx) =>
        {
            if (!lib.Community.IsEnabled) return Results.NotFound();

            var part = lib.Community.Parts.Values.FirstOrDefault(p => string.Equals(p.Uuid, uuid, StringComparison.OrdinalIgnoreCase));
            if (part is null) return Results.NotFound();

            var picture = await pictures.GetAsync(httpFactory.CreateClient("community"), part, ctx.RequestAborted);
            if (picture is null) return Results.NotFound();

            // A day in the browser: the file on disk is for ever, the bench
            // reopens often, and a picture of a cooler does not change.
            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.File(picture.Bytes, picture.ContentType);
        });

        // A component maker's logo, for the forty-five the Fankit does not
        // cover. The game's own 256-square mark first - the archive has one
        // for 127 makers, every component maker among them - the wiki's
        // manufacturer page for a maker the install lacks, 404 for the
        // monogram. The maker's name for the wiki comes from the dataset's
        // own list, else from any part that names it.
        app.MapGet("/api/garage/maker/{code}", async (string code, LogLibrary lib, PartPictures pictures, IHttpClientFactory httpFactory, HttpContext ctx) =>
        {
            if (lib.GameCommodities.MakerLogo(code) is { } entry)
            {
                ctx.Response.Headers.CacheControl = "private, max-age=86400";
                return ArchivePicture(entry, "maker-logos");
            }

            if (!lib.Community.IsEnabled) return Results.NotFound();

            var name = lib.Community.Manufacturers.GetValueOrDefault(code)
                ?? lib.Community.Parts.Values.FirstOrDefault(p => string.Equals(p.MakerCode, code, StringComparison.OrdinalIgnoreCase))?.Manufacturer;
            if (string.IsNullOrWhiteSpace(name)) return Results.NotFound();

            var picture = await pictures.GetMakerAsync(httpFactory.CreateClient("community"), code, name, ctx.RequestAborted);
            if (picture is null) return Results.NotFound();

            ctx.Response.Headers.CacheControl = "private, max-age=86400";
            return Results.File(picture.Bytes, picture.ContentType);
        });

        // ---- saved builds: a fit under a name ----

        app.MapGet("/api/garage/builds", (BuildStore builds, string? ship) =>
            ship is { Length: > 0 } ? builds.For(ship) : builds.All());

        app.MapPost("/api/garage/builds", (BuildStore builds, BuildRequest body) =>
        {
            var build = builds.Add(body.ShipClass, body.Name, body.Swaps, body.Note);
            return build is null ? Results.BadRequest(new { message = "A build needs a ship." }) : Results.Ok(build);
        });

        app.MapPut("/api/garage/builds/{id}", (string id, BuildStore builds, BuildRequest body) =>
            builds.Update(id, body.Name, body.Swaps, body.Note) is { } build ? Results.Ok(build) : Results.NotFound());

        app.MapDelete("/api/garage/builds/{id}", (string id, BuildStore builds, TombstoneStore deleted) =>
        {
            if (!builds.Remove(id)) return Results.NotFound();

            deleted.Record(TombstoneStore.Kinds.Builds, id);
            return Results.Ok(new { id });
        });

        // Who is selling a part fit for this ship on UEX's player marketplace,
        // for the panel under the bench. Joined by uuid through the feed's
        // item table, then kept to what some port on the ship accepts at a
        // size it takes - a size 3 shield is not an offer for a Gladius. The
        // count of what the feed holds altogether is returned too, because a
        // panel of two rows needs to say whether that is two of five hundred
        // or two of two.
        app.MapGet("/api/garage/{cls}/market", (string cls, LogLibrary lib, UexFeeds feeds) =>
        {
            var community = lib.Community;
            var ship = community.GarageShip(cls);
            if (ship is null) return Results.NotFound();

            var ports = new List<FitPort>();
            void Walk(IReadOnlyList<FitPort> tree)
            {
                foreach (var port in tree)
                {
                    ports.Add(port);
                    Walk(port.Children);
                }
            }
            Walk(ship.Loadout);

            bool Fits(PartStats part) => ports.Any(p =>
                p.Accepts.Contains(part.Type, StringComparer.Ordinal) && part.Size >= p.MinSize && part.Size <= p.MaxSize);

            var byUuid = community.Parts.Values
                .Where(p => p.Uuid is { Length: > 0 } && GarageKinds.Contains(p.Type))
                .GroupBy(p => p.Uuid!, StringComparer.OrdinalIgnoreCase)
                .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

            var listings = feeds.Listings
                .Where(l => l.Operation.Equals("sell", StringComparison.OrdinalIgnoreCase) && !l.SoldOut && l.ItemUuid is not null)
                .Select(l => (Listing: l, Part: byUuid.GetValueOrDefault(l.ItemUuid!)))
                .Where(x => x.Part is not null && Fits(x.Part))
                .OrderByDescending(x => x.Listing.Added)
                .Select(x => new
                {
                    listing = ListingCard(x.Listing),
                    part = PartCard(x.Part!),
                    // The port(s) it would go in, so the row can open the bench there.
                    ports = ports
                        .Where(p => p.Accepts.Contains(x.Part!.Type, StringComparer.Ordinal) && x.Part.Size >= p.MinSize && x.Part.Size <= p.MaxSize)
                        .Select(p => p.PortId)
                        .Take(1)
                })
                .ToList();

            return Results.Ok(new
            {
                enabled = feeds.IsEnabled(UexFeeds.Marketplace),
                fetchedAt = feeds.FetchedAt(UexFeeds.Marketplace),
                total = feeds.Listings.Count,
                components = feeds.Listings.Count(l => l.ItemUuid is not null && byUuid.ContainsKey(l.ItemUuid)),
                listings
            });
        });

        // The ship's fit as last photographed at a Vehicle Loadout Manager,
        // as bench swaps: what the screen read, port by port, and what it did
        // not settle. 404 when no loadout reading is of this ship - the name
        // has to have read exactly; "looks like Drake Corsair" is not one.
        app.MapGet("/api/garage/{cls}/photographed", (string cls, LogLibrary lib, ScreenReadingStore readings) =>
        {
            var community = lib.Community;
            var ship = community.GarageShip(cls);
            if (ship is null) return Results.NotFound();

            var fit = GaragePhotograph.Latest(ship, readings.LatestLoadouts(), community.Parts, community.Ships, lib.Items());
            return fit is null
                ? Results.NotFound(new { message = $"No loadout screenshot of the {ship.Name} has been read." })
                : Results.Ok(new
                {
                    fit.Shot, fit.ShotAt, fit.Ship, fit.Scope, fit.Swaps, fit.Applied, fit.Changed,
                    ports = fit.Ports.Select(p => new
                    {
                        p.Slot, p.PortId, p.Name, p.Class, p.Applied, p.Changed, p.Why,
                        stockName = p.PortId is not null && FindPort(ship.Loadout, p.PortId)?.Class is { } stock
                            && community.Parts.TryGetValue(stock, out var was) ? was.Name : null
                    })
                });
        });

        app.MapGet("/api/garage/{cls}/options", (string cls, string port, LogLibrary lib, UexData uex, UexFeeds feeds) =>
        {
            var community = lib.Community;
            var ship = community.GarageShip(cls);
            if (ship is null) return Results.NotFound();

            var target = FindPort(ship.Loadout, port);
            if (target is null) return Results.NotFound(new { message = $"{ship.Name} has no port {port}." });
            if (IndustrialPortNote(community, target) is { } fixedReason)
                return Results.Ok(new { fixedReason, options = Array.Empty<object>() });

            var kinds = target.Accepts.Where(GarageKinds.Contains).ToHashSet(StringComparer.Ordinal);

            // Which kinds the game tags as shipped at all. The tag is not used
            // evenly - 196 of 203 guns carry it and not one of the 81 coolers -
            // so an untagged cooler is silence, not a warning.
            var tagged = lib.GameCommodities.ItemFacts.Values
                .Where(i => i.Tags.Contains("flightReady", StringComparison.OrdinalIgnoreCase))
                .Select(i => i.Type)
                .Where(t => t.Length > 0)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            // A recipe in the install means the component has a craft route,
            // not that the pilot already owns its blueprint. The bench needs
            // that distinction when there is no shop counter to send them to.
            var craftable = lib.GameCommodities.Blueprints
                .Where(b => b.Kind.Equals("creation", StringComparison.OrdinalIgnoreCase))
                .Select(b => b.OutputClass)
                .ToHashSet(StringComparer.OrdinalIgnoreCase);
            var options = community.Parts.Values
                .Where(p => kinds.Contains(p.Type) && p.Size >= target.MinSize && p.Size <= target.MaxSize)
                .Where(p => !IndustrialFit.IsGolemOnly(p.Class) || p.Class.Equals(target.Class, StringComparison.OrdinalIgnoreCase))
                .Where(p => p.Type != "WeaponMining" || IndustrialFit.IsMiningCandidate(p.Class))
                .Where(p => !p.Name.Equals(p.Class, StringComparison.Ordinal) && !p.Name.Contains("PLACEHOLDER", StringComparison.OrdinalIgnoreCase))
                .Select(p =>
                {
                    var facts = lib.GameCommodities.Item(p.Class);
                    return new
                    {
                        part = PartCard(p),
                        componentClass = ComponentClass(facts?.Description),
                        craftable = craftable.Contains(p.Class),
                        flightReady = facts is not null && tagged.Contains(facts.Type)
                            ? facts.Tags.Contains("flightReady", StringComparison.OrdinalIgnoreCase)
                            : (bool?)null,
                        price = uex.ItemPrice(p.Uuid),
                        // Players offering it this week, cheapest first, three at
                        // most; the panel under the bench has the rest.
                        listings = feeds.ListingsFor(p.Uuid).Take(3).Select(ListingCard).ToList(),
                        shops = uex.ItemMarket(p.Uuid)
                            .GroupBy(r => r.Terminal, StringComparer.OrdinalIgnoreCase)
                            .Select(g => g.MinBy(r => r.Buy)!)
                            .OrderBy(r => r.Buy)
                            .Take(4)
                            .Select(r =>
                            {
                                var place = lib.Terminals.Resolve(r.Terminal);
                                return new
                                {
                                    terminal = r.Terminal,
                                    placeId = place?.RawId ?? string.Empty,
                                    place = place?.Name,
                                    system = place?.System,
                                    price = r.Buy
                                };
                            })
                            .ToList()
                    };
                })
                .ToList();

            return Results.Ok(new
            {
                port = new { target.PortId, target.Hardpoint, kinds, target.MinSize, target.MaxSize, fitted = target.Class },
                pricesKnown = uex.IsEnabled,
                marketKnown = feeds.IsEnabled(UexFeeds.Marketplace),
                options
            });
        });
        /*
         * Everything a shopping list can be written from.
         *
         * A list line is free text and stays free text - the player knows what
         * they want better than this app does - but making them spell
         * "Quantanium" or "FR-76 Chest Armor" from memory is asking them to
         * guess at names already sitting in the reference data. Only things
         * that can actually be bought are offered: a name with no counter
         * behind it would put a line on the list that no plan could ever
         * route.
         */
        app.MapGet("/api/shopping/catalogue", (LogLibrary lib, UexData uex) =>
        {
            var commodities = lib.Community.All.Values
                .Select(c => c.Name)
                .Where(n => !string.IsNullOrWhiteSpace(n))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();

            var items = lib.Community.Items.Values
                .Where(i => i.Name is { Length: > 0 } && uex.ItemPrice(i.Uuid) is > 0)
                .Select(i => i.Name!)
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(n => n, StringComparer.OrdinalIgnoreCase)
                .ToList();

            // Ships and ground vehicles a shop sells (1.2.69), by their
            // Reference names - see BuyableVehicles.
            var vehicles = BuyableVehicles(lib, uex).Select(v => v.Name).ToList();

            return new { commodities, items, vehicles };
        });

        /*
         * The same things, each with the one counter worth naming beside it
         * (1.2.59): the nearest, the cheapest, or the one that is also a stop
         * for most of the list - see NearestSellers.
         *
         * Measured from where the pilot is while a session runs, else from
         * where the last session ended, else from nowhere, and the answer says
         * which: a list is often written between sessions, and "nearest"
         * without saying to what would be a ranking nobody could check.
         * "with" is the lines already on the list, joined by "|", for fewest
         * stops.
         */
        app.MapGet("/api/shopping/near", (LogLibrary lib, UexData uex, LiveSessionService live,
            string? sort, string? with) =>
        {
            var order = sort?.ToLowerInvariant() switch
            {
                "cheapest" => SellerOrder.Cheapest,
                "stops" => SellerOrder.FewestStops,
                _ => SellerOrder.Nearest,
            };

            var things = new List<BuyableThing>();

            foreach (var name in lib.Community.All.Values
                         .Select(c => c.Name)
                         .Where(n => !string.IsNullOrWhiteSpace(n))
                         .Distinct(StringComparer.OrdinalIgnoreCase))
                things.Add(new BuyableThing(name!, "commodity",
                    [.. uex.Market(name!).Where(r => r.Buy > 0).Select(r => new SellerCounter(r.Terminal, r.Buy))]));

            foreach (var (name, shops) in BuyableVehicles(lib, uex))
                things.Add(new BuyableThing(name, "vehicle", [.. shops.Select(s => new SellerCounter(s.Terminal, s.Price))]));

            foreach (var item in lib.Community.Items.Values.Where(i => i.Name is { Length: > 0 } && uex.ItemPrice(i.Uuid) is > 0))
                things.Add(new BuyableThing(item.Name!, "item",
                    [.. uex.ItemMarket(item.Uuid).Where(r => r.Buy > 0).Select(r => new SellerCounter(r.Terminal, r.Buy))]));

            var (from, source) = ShoppingFrom(lib, live);

            var rows = NearestSellers.Rank(
                things,
                from,
                terminal => lib.Terminals.Resolve(terminal) is { } p ? new SellerPlace(p.RawId, p.Name, p.Body, p.System) : null,
                (a, b) => HaulShare.BodyGm(a, b, s => lib.Community.BodyPositions(s)),
                order,
                with?.Split('|', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

            return new
            {
                from = from is null ? null : new { from.Name, from.Id, from.Body, from.System, source },
                sort = order switch { SellerOrder.Cheapest => "cheapest", SellerOrder.FewestStops => "stops", _ => "nearest" },
                pricesKnown = uex.IsEnabled,
                rows,
            };
        });

        /*
         * Where to buy one named thing - whatever kind of thing it is.
         *
         * A shopping list is written by hand, so a line on it can be a
         * commodity ("Agricium"), a ship part ("Atlas Quantum Drive"), or a
         * typo. The trade market and the item shops are two different feeds
         * with two different join keys, and the list should not have to know
         * which one its line belongs to - so both are tried here and the
         * answer says which one replied.
         */
        app.MapGet("/api/shopping/sellers", (LogLibrary lib, UexData uex, LiveSessionService live, string name) =>
        {
            // How far each counter is from the pilot (1.2.60), so a list's
            // run can be planned nearest-first as well as cheapest-first.
            var (from, source) = ShoppingFrom(lib, live);

            object Row(string kind, string terminal, decimal price, decimal scu, DateTimeOffset? seen)
            {
                var place = lib.Terminals.Resolve(terminal);
                var here = from is not null && place is not null &&
                    (from.Id.Length > 0 ? string.Equals(from.Id, place.RawId, StringComparison.OrdinalIgnoreCase)
                        : string.Equals(from.Name, place.Name, StringComparison.OrdinalIgnoreCase));

                return new
                {
                    kind,
                    terminal,
                    placeId = place?.RawId ?? string.Empty,
                    place = place?.Name,
                    body = place?.Body,
                    system = place?.System,
                    security = TerminalPlaces.SecurityOfSystem(place?.System),
                    price,
                    scu,
                    seenAt = seen,
                    here,
                    gm = here ? 0
                        : from is null || place is null ? null
                        : HaulShare.BodyGm(new StopWhere(from.Body, from.System), new StopWhere(place.Body, place.System),
                            s => lib.Community.BodyPositions(s)),
                };
            }

            var measured = from is null ? null : new { from.Name, from.Id, from.Body, from.System, source };

            var traded = uex.Market(name)
                .Where(r => r.Buy > 0)
                .OrderBy(r => r.Buy)
                .Select(r => Row("commodity", r.Terminal, r.Buy, r.BuyScu,
                    r.Seen > 0 ? DateTimeOffset.FromUnixTimeSeconds(r.Seen) : null))
                .ToList();

            if (traded.Count > 0)
                return new { name, kind = "commodity", sellers = (IReadOnlyList<object>)traded, from = measured };

            // Items join on the game's entity uuid, which only the reference
            // data knows, so the written name has to find the item first.
            // A ship or ground vehicle (1.2.69), before the loose item match -
            // see the same order in /api/jobs.
            var shipShops = uex.VehicleShops(name);
            if (shipShops.Count > 0)
                return new
                {
                    name,
                    kind = "vehicle",
                    sellers = (IReadOnlyList<object>)[.. shipShops.Select(s => Row("vehicle", s.Terminal, s.Price, 0, null))],
                    from = measured,
                };

            var item = MatchItem(lib, name);

            if (item is null)
                return new { name, kind = "unknown", sellers = (IReadOnlyList<object>)Array.Empty<object>(), from = measured };

            var stocked = uex.ItemMarket(item.Uuid)
                .GroupBy(r => r.Terminal, StringComparer.OrdinalIgnoreCase)
                .Select(g => g.MinBy(r => r.Buy)!)
                .OrderBy(r => r.Buy)
                .Select(r => Row("item", r.Terminal, r.Buy, 0, null))
                .ToList();

            return new { name = item.Name ?? name, kind = "item", sellers = (IReadOnlyList<object>)stocked, from = measured };
        });

        // Every counter that trades one commodity, with where it is and how
        // rough the neighbourhood is - so the page can offer a choice rather
        // than one number, and say what taking the best price would cost.
        app.MapGet("/api/uex/market", (LogLibrary lib, UexData uex, string commodity) =>
            uex.Market(commodity).Select(r =>
            {
                var place = lib.Terminals.Resolve(r.Terminal);

                return new
                {
                    terminal = r.Terminal,

                    // The map's own id for the place this counter stands in,
                    // empty when the two naming schemes cannot be reconciled.
                    // The page shades and plans by this rather than matching
                    // names itself.
                    placeId = place?.RawId ?? string.Empty,
                    place = place?.Name,
                    system = place?.System,
                    security = TerminalPlaces.SecurityOfSystem(place?.System),
                    buy = r.Buy,
                    sell = r.Sell,
                    buyScu = r.BuyScu,
                    sellScu = r.SellScu,
                    seenAt = r.Seen > 0 ? DateTimeOffset.FromUnixTimeSeconds(r.Seen) : (DateTimeOffset?)null
                };
            }));

        app.MapPost("/api/uex/enable", async (UexData uex, IHttpClientFactory httpFactory, ActivityBoard board) =>
        {
            using var job = board.Track("uex");
            try
            {
                var count = await uex.EnableAsync(httpFactory.CreateClient("community"));

                // Not "enabled = true". A fetch that finished after somebody
                // pressed Disable stands down and applies nothing, and saying
                // otherwise would leave the page showing an integration that is
                // off as though it were on.
                return Results.Ok(new { enabled = uex.IsEnabled, prices = count });
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or InvalidDataException or JsonException)
            {
                return Results.Problem(title: "UEX could not be fetched.", detail: e.Message, statusCode: 502);
            }
        });

        app.MapPost("/api/uex/disable", (UexData uex) =>
        {
            uex.Disable();
            return Results.Ok(new { enabled = false });
        });

        // What a commodity has been doing lately. A fetch per counter, so it
        // happens on the click that opens the page and is then cached - never
        // as part of a page load, and never at all while UEX is off.
        app.MapGet("/api/uex/history", async (
            UexData uex, IHttpClientFactory httpFactory, string commodity,
            int? perSide, CancellationToken token) =>
        {
            if (!uex.IsEnabled)
                return Results.Ok(new UexHistory(commodity, 0, 0, []));

            // Each counter is a separate request to UEX, so the caller says how
            // many it needs and the number is clamped here rather than trusted.
            // The Market panel's strip asks for one per side; the commodity page,
            // which is a deliberate drill-down, asks for the default four.
            var sample = Math.Clamp(perSide ?? 4, 1, 8);

            try
            {
                return Results.Ok(await uex.HistoryAsync(
                    commodity, httpFactory.CreateClient("community"), sample, token));
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException)
            {
                return Results.Problem(
                    title: "UEX history could not be fetched.", detail: e.Message, statusCode: 502);
            }
        });

        // Whether prices may refetch themselves, and when one was last tried.
        // staleAfterHours is served rather than duplicated in the page: the
        // interval is a judgement about someone else's server, and it should be
        // stated in one place.
        app.MapGet("/api/uex/auto", (TradeDataStore auto, UexData uex) =>
        {
            var preference = auto.Current;

            return new
            {
                preference.Asked,
                preference.Automatic,
                preference.LastCheckedAt,
                staleAfterHours = TradeDataStore.StaleAfter.TotalHours,
                fetchedAt = uex.FetchedAt,

                // The toggle is meaningless while UEX is off, and the page says
                // so rather than offering a switch that does nothing.
                uexEnabled = uex.IsEnabled
            };
        });

        app.MapPost("/api/uex/auto/answer", (bool automatic, TradeDataStore auto) =>
        {
            var preference = auto.Answer(automatic);
            return Results.Ok(new { preference.Asked, preference.Automatic });
        });

        // Stored only in local app data; posting empty values removes them.
        app.MapPost("/api/uex/credentials", (UexData uex, UexCredentialsRequest body) =>
        {
            uex.SetCredentials(body.Token, body.Secret);
            return Results.Ok(new { hasCredentials = uex.HasCredentials });
        });

        // What a push would send: every named sale in the last 30 days (the UEX
        // window), with the terminal match or the reason there is none.
        app.MapGet("/api/uex/pushable", (LogLibrary lib, UexData uex) =>
            uex.Pushable(RecentSales(lib)));

        app.MapPost("/api/uex/push", async (LogLibrary lib, UexData uex, IHttpClientFactory httpFactory) =>
        {
            if (!uex.HasCredentials)
                return Results.Problem(title: "No UEX credentials stored.", statusCode: 400);

            var rows = uex.Pushable(RecentSales(lib));
            var matched = rows.Where(r => r.TerminalId is not null && r.CommodityId is not null).ToList();

            if (matched.Count == 0)
                return Results.Ok(new { sent = 0, results = Array.Empty<string>() });

            try
            {
                var results = await uex.PushAsync(httpFactory.CreateClient("community"), matched);
                return Results.Ok(new { sent = matched.Count, results });
            }
            catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
            {
                return Results.Problem(title: "The UEX submission failed.", detail: e.Message, statusCode: 502);
            }
        });

        app.MapGet("/api/loadout", (LogLibrary lib) => lib.Stats().Loadout);
        app.MapGet("/api/loadout/asof", (LogLibrary lib) => new { asOf = lib.Stats().LoadoutAsOf });

        app.MapGet("/api/stash", (LogLibrary lib, bool? everSeen) => lib.Stash(everSeen ?? false));

        app.MapGet("/api/map", (LogLibrary lib) =>
        {
            var stats = lib.Stats();

            // Real body coordinates from the community starmap, per system, so
            // the layout can be geometry instead of an even ring. Empty until
            // the dataset is enabled, and the client falls back to the ring.
            var positions = new[] { "stanton", "pyro", "nyx" }
                .Select(system => (System: system, Bodies: lib.Community.BodyPositions(system)))
                .Where(x => x.Bodies.Count > 0)
                .ToDictionary(x => x.System, x => x.Bodies);

            // The atlas carries unvisited places too, so the map can show the whole
            // system and let the player filter down to where they have actually been.
            var atlas = lib.Atlas();

            // Where each place itself sits, for the ones the starmap names at one
            // spot (1.4.64) - only those the atlas has, which is all the map can
            // draw - and the belts. Null "places" on a cache from before 1.4.64,
            // so the map can ask for a refresh rather than draw the old heap
            // without a word.
            var digest = lib.Community.Places;
            object? places = null;
            object? bands = null;
            object? spread = null;
            object? landmarks = null;
            if (digest is not null)
            {
                // What the starmap shows that neither the logs nor the gazetteer
                // name (1.4.68): 311 places in Stanton, its three gateways and
                // most outposts among them. For the 3D map alone, which has
                // somewhere to put them.
                var known = atlas
                    .Where(n => n.System is { Length: > 0 } && n.Name is { Length: > 0 })
                    .Select(n => $"{n.System}|{n.Name.Replace(" ", "")}")
                    .ToHashSet(StringComparer.OrdinalIgnoreCase);
                landmarks = digest.Places.ToDictionary(s => s.Key.ToLowerInvariant(), s => s.Value
                    .Where(p => p.Value.Type is not null && !known.Contains($"{s.Key}|{p.Key.Replace(" ", "")}"))
                    .Select(p => new { name = p.Key, type = p.Value.Type, x = p.Value.X, y = p.Value.Y, z = p.Value.Z })
                    .ToList());

                places = atlas
                    .Where(n => n.System is { Length: > 0 } && n.Name is { Length: > 0 })
                    .Select(n => (System: n.System!.ToLowerInvariant(), n.Name))
                    .Distinct()
                    .Select(n => (n.System, n.Name, At: digest.Places
                        .FirstOrDefault(p => string.Equals(p.Key, n.System, StringComparison.OrdinalIgnoreCase)).Value?
                        .FirstOrDefault(p => SamePlaceName(p.Key, n.Name)).Value))
                    .Where(n => n.At is not null)
                    .GroupBy(n => n.System)
                    .ToDictionary(g => g.Key, g => g.DistinctBy(n => n.Name, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(n => n.Name, n => new { x = n.At!.X, y = n.At.Y, z = n.At.Z }));
                bands = digest.Bands.ToDictionary(b => b.Key.ToLowerInvariant(), b => b.Value);

                // The rest, where the starmap says how far out they are but not
                // where: by the name, by its family, or by the belt the resolver
                // put them in. The map draws these in that range and says the
                // spot is estimated.
                spread = atlas
                    .Where(n => n.System is { Length: > 0 } && n.Name is { Length: > 0 })
                    .Select(n => (System: n.System!.ToLowerInvariant(), n.Name, Band: MapBands.Of(digest, n)))
                    .Where(n => n.Band is not null)
                    .GroupBy(n => n.System)
                    .ToDictionary(g => g.Key, g => g.DistinctBy(n => n.Name, StringComparer.OrdinalIgnoreCase).ToDictionary(n => n.Name, n => n.Band!));
            }

            return Results.Ok(new { nodes = atlas, destinations = stats.Destinations, positions, places, bands, spread, landmarks });
        });

        // Warm the cache in the background so first paint is not blocked by a cold
        // 400 MB backfill.
        var gameData = app.Services.GetRequiredService<GameDataStatus>();

        if (install is null)
        {
            gameData.NoInstall();
            DiagnosticTrace.Mark("game data", "Skipped because no game install was found.");
        }
        else
        {
            _ = Task.Run(() =>
            {
                try
                {
                    // Names first: cheap when cached, and every view reads better with them.
                    gameData.Begin();
                    DiagnosticTrace.Mark("game data", "Reading game names and cached data began.");
                    library.LoadNames(install.RootPath);

                    // Said out loud, because for the half minute this takes every
                    // page backed by it is empty and there is otherwise no way to
                    // tell that from a failure.
                    gameData.Ready(new Dictionary<string, int>
                    {
                        ["commodities"] = library.GameCommodities.Count,
                        ["items"] = library.GameCommodities.FactCount,
                        ["recipes"] = library.GameCommodities.Blueprints.Count,
                        ["deposits"] = library.GameCommodities.Spawns.Count,
                        ["places"] = library.GameCommodities.PlaceCount,

                        // Not the same as "places": the Settings copy compares
                        // how far each source reaches, and that is the number of
                        // distinct spots deposits sit in, not the whole gazetteer.
                        ["spawnplaces"] = library.GameCommodities.Spawns
                            .Select(s => s.Location)
                            .Distinct(StringComparer.OrdinalIgnoreCase).Count(),
                    });

                    app.Logger.LogInformation("Game names: {Items} items, {Vehicles} vehicles.",
                        library.Names.ItemCount, library.Names.VehicleCount);
                    DiagnosticTrace.Mark("game data", "Reading game names and cached data completed.");
                }
                catch (Exception e)
                {
                    gameData.Failed($"The game files could not be read: {e.Message}");
                    app.Logger.LogError(e, "Reading the game files failed.");
                    DiagnosticTrace.Failed("game data", e);
                }

                // Deliberately a second attempt rather than an else. Reading the
                // game files and parsing the logs fail for unrelated reasons and
                // neither needs the other to have worked, but they shared a catch:
                // one unreadable backup reported the install as unreadable, which
                // sends someone off to verify game files that were never at fault.
                var status = app.Services.GetRequiredService<ScanStatus>();
                try
                {
                    status.Begin();
                    DiagnosticTrace.Mark("log scan", "Initial scan began.");
                    var parsed = library.Scan(install, Progress(status));
                    app.Logger.LogInformation("Library ready: {Parsed} newly parsed, {Total} sessions.",
                        parsed, library.Store.Count());
                    DiagnosticTrace.Mark("log scan", "Initial scan completed.");
                }
                catch (Exception e)
                {
                    app.Logger.LogError(e, "Initial scan failed.");
                    DiagnosticTrace.Failed("log scan", e);
                }
                finally
                {
                    // Always: a scan left open reads on the page as one still running.
                    status.Finish();
                }
            });
        }

        app.Logger.LogInformation(
            "Quantum Wake by nekron - http://{Host}:{Port}", lan ? "0.0.0.0" : "127.0.0.1", port);
        return app;
    }

    /// <summary>
    /// One name for one place, whatever the spaces: the logs say "GrimHEX" and
    /// the starmap says "Grim HEX", which left it the one large station with
    /// no spot on the 3D map (1.4.68).
    /// </summary>
    private static bool SamePlaceName(string starmap, string logged) =>
        string.Equals(starmap, logged, StringComparison.OrdinalIgnoreCase)
        || string.Equals(starmap.Replace(" ", ""), logged.Replace(" ", ""), StringComparison.OrdinalIgnoreCase);

    /// <summary>
/// The wipe as the page reads it: names rather than a flags number, and the
/// count of what it is holding back, which is the honest part.
/// </summary>
/// <summary>
/// The build tag of the most recent session, or null when nothing is stored.
/// </summary>
/// <remarks>
/// The newest session rather than the newest by version string, because
/// "4.10" sorts below "4.9" as text and the question is what was played last.
/// </remarks>
static string? PlayedBuild(LogLibrary lib) =>
    lib.Store.All()
        .Where(s => !string.IsNullOrWhiteSpace(s.BuildTag))
        .OrderByDescending(s => s.StartedAt)
        .Select(s => s.BuildTag)
        .FirstOrDefault();

static object Describe(Wipe wipe, LogLibrary lib) => new

{
    at = wipe.At == DateTimeOffset.MinValue ? (DateTimeOffset?)null : wipe.At,
    wipe.Patch,

    // A patch that landed after the line currently drawn. The page offers it
    // and the player decides: the logs can date a patch, but nothing in them
    // says whether it wiped.
    suggested = lib.PatchSinceWipe() is { } found
        ? new { patch = $"Alpha {found.Patch}", at = found.At }
        : null,
    covers = Enum.GetValues<WipeScope>()
        .Where(v => v is not (WipeScope.None or WipeScope.Everything) && wipe.Scope.HasFlag(v))
        .Select(v => v.ToString().ToLowerInvariant())
        .ToArray(),
    hidden = lib.SessionsBeforeWipe(),
    stored = lib.Store.Count(),
    @default = WipeStore.Default.At
};

/// <summary>
/// What the page said the wipe took.
/// </summary>
/// <remarks>
/// Unknown names are ignored rather than refused: a scope this build does not
/// have is a page from a newer one, and the sensible reading of "money and
/// something I have never heard of" is money.
/// </remarks>
static WipeScope ScopeOf(List<string>? covers)
{
    if (covers is null || covers.Count == 0)
        return WipeScope.Everything;

    var scope = WipeScope.None;

    foreach (var name in covers)
        if (Enum.TryParse<WipeScope>(name, ignoreCase: true, out var one))
            scope |= one;

    return scope == WipeScope.None ? WipeScope.Everything : scope;
}

/// <summary>A run's load or unload as a plan's line reads it: the cargo, then the contract it is for.</summary>
/// <summary>
/// The open contracts shared between the pilot's ship and the wingmates
/// asked for, or why not. Checked against the run the page showed, as the
/// other haul buttons are, so a share is never of contracts nobody saw.
/// </summary>
static (SharePlan? Share, HaulPlan? Plan, IResult? Error) ShareOut(
    LiveSessionService live, ScreenReadingStore readings, LogLibrary lib, CrewStore crew, HaulShareRequest body)
{
    var now = live.Current;
    if (!now.InGame)
        return (null, null, Results.BadRequest(new { message = "No session running, so no contracts to share." }));

    var plan = HaulPlanner.Plan(live.LiveSummary.Contracts, readings.ContractFrames(), name => ResolvePlace(lib, name), HaulStart(now));
    var current = HaulPlanner.Fingerprint(plan);
    if (body.PlanId is { Length: > 0 } seen && seen != current)
        return (null, plan, Results.Json(
            new { message = "The run changed since this was shown - here it is again, have another look.", planId = current },
            statusCode: StatusCodes.Status409Conflict));

    var hulls = lib.Community.Ships;
    double? Hold(string? cls) => cls is not null && hulls.TryGetValue(cls, out var s) && s.CargoScu > 0 ? s.CargoScu : null;
    var start = HaulStart(now);
    ResolvedPlace? Where(string? place) =>
        string.IsNullOrWhiteSpace(place) ? start : ResolvePlace(lib, place) ?? new ResolvedPlace("", place.Trim(), null, null);

    var asked = body.Ships ?? [];
    var myClass = now.Ship is { Length: > 0 } name && VehicleClasses(lib).TryGetValue(name, out var cls) ? cls : null;
    var ships = new List<ShareShip>
    {
        new("me", "You", now.Ship, Hold(myClass), Where(asked.FirstOrDefault(s => s.Id == "me")?.Place), Me: true),
    };
    var roster = crew.All.ToDictionary(m => m.Id, StringComparer.Ordinal);
    foreach (var want in asked.Where(s => s.Id != "me").DistinctBy(s => s.Id))
        if (roster.TryGetValue(want.Id, out var mate))
            ships.Add(new ShareShip(mate.Id, mate.Name, mate.Hull is { } h && hulls.TryGetValue(h, out var s) ? s.Name : null,
                Hold(mate.Hull), Where(want.Place)));

    var share = HaulShare.Share(plan.Contracts, ships, body.Split, name => ResolvePlace(lib, name), s => lib.Community.BodyPositions(s));
    return (share, plan, null);
}

/// <summary>The ship the log has the pilot in, with the reference's hold: what a haul run made from the log is sized against.</summary>
static PlannedShip? LoggedShip(NowState now, LogLibrary lib)
{
    if (now.Ship is not { Length: > 0 } name) return null;
    var cls = VehicleClasses(lib).TryGetValue(name, out var c) ? c : null;
    double? hold = cls is not null && lib.Community.Ships.TryGetValue(cls, out var s) && s.CargoScu > 0 ? s.CargoScu : null;
    return new PlannedShip(name, cls, hold, hold is null ? null : "log");
}

static string HaulLine(HaulAction action) =>
    $"{action.Commodity ?? "cargo"} — {action.ContractTitle}{(action.Note is null ? "" : $" ({action.Note})")}";

/// <summary>
/// Where shopping distances are measured from (1.2.60): where the pilot is,
/// else where they were last seen, else where the newest session ended - and
/// which of those it is, since "nearest" means nothing without saying to what.
/// A list is often written between sessions, when the live feed has nothing.
/// </summary>
static (ResolvedPlace? From, string Source) ShoppingFrom(LogLibrary lib, LiveSessionService live)
{
    var now = live.Current;
    if (HaulStart(now) is { } start)
        return (start, now.InGame ? "live" : "last-seen");

    if (lib.Sessions().Where(s => s.LastLocation is { Length: > 0 }).MaxBy(s => s.StartedAt) is { } last)
        return (ResolvePlace(lib, last.LastLocation!) ?? new ResolvedPlace("", last.LastLocation!, null, null), "last-session");

    return (null, "none");
}

/// <summary>The last known location is an origin, not evidence that cargo was loaded there.</summary>
static ResolvedPlace? HaulStart(NowState now) =>
    now.Location is { Length: > 0 } name && now.Confidence != "None"
        ? new ResolvedPlace(now.LocationId ?? "", name, now.LocationBody, now.LocationSystem)
        : null;

/// <summary>
/// A place the contract text names, on the map - or null, and the stop keeps
/// its name. The atlas is the places the logs have seen visited, resolved the
/// way a price terminal is: by the place whose name the text contains.
/// </summary>
static ResolvedPlace? ResolvePlace(LogLibrary lib, string name) =>
    lib.Terminals.Resolve(name) is { } place
        ? new ResolvedPlace(place.RawId, place.Name, place.Body, place.System)
        : null;

/// <summary>The game's class id for each display name this install can resolve.</summary>
static Dictionary<string, string> VehicleClasses(LogLibrary lib)
{
    var byName = lib.GameCommodities.Vehicles.Values
        .GroupBy(v => v.Name, StringComparer.OrdinalIgnoreCase)
        .ToDictionary(g => g.Key, g => g.First().Class, StringComparer.OrdinalIgnoreCase);

    foreach (var ship in lib.Community.Ships)
        byName.TryAdd(ship.Value.Name, ship.Key);

    return byName;
}

/// <summary>
/// The reference item a written line means, or null.
/// </summary>
/// <remarks>
/// Hand-written names are close, not exact: "Atlas quantum drive" for "Atlas",
/// a manufacturer word in front, a plural on the end. An exact name wins; then
/// a whole-word containment either way, longest first, so "Bulwark" does not
/// beat "Bulwark Mk2" for a line naming the Mk2. A guess this loose is only
/// safe because the answer is shown with its price and shop: the player sees
/// what was matched before flying anywhere.
/// </remarks>
/// <summary>
/// Where each held thing is. Stash listings are per location and record
/// presence, not counts - removals are never logged - so a list can say WHERE
/// something is but never how many. Shared by the jobs page and the Wikelo
/// page so the two never disagree about what "have" means.
/// </summary>
static Dictionary<string, List<string>> HeldPlaces(LibraryStats stats)
{
    var held = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

    foreach (var place in stats.Stash)
        foreach (var group in place.Groups)
            foreach (var item in group.Items)
            {
                if (!held.TryGetValue(item.Name, out var places))
                    held[item.Name] = places = [];

                if (!places.Contains(place.Name, StringComparer.OrdinalIgnoreCase))
                    places.Add(place.Name);
            }

    return held;
}

/// <summary>An exact stash name, else one <see cref="HeldNames.Matches"/> accepts - "Hadanite" finds "Hadanite (Raw)".</summary>
static List<string> HeldWhere(Dictionary<string, List<string>> held, string name) =>
    held.TryGetValue(name, out var exact)
        ? exact
        : held.Where(h => HeldNames.Matches(h.Key, name))
            .SelectMany(h => h.Value)
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

static ItemInfo? MatchItem(LogLibrary lib, string written)
{
    var wanted = Compact(written);
    if (wanted.Length < 3)
        return null;

    ItemInfo? best = null;
    var bestLength = 0;

    foreach (var item in lib.Community.Items.Values)
    {
        if (item.Name is not { Length: > 0 } name || item.Uuid is null)
            continue;

        var compact = Compact(name);
        if (compact.Length == 0)
            continue;

        if (compact == wanted)
            return item;

        if (compact.Length > bestLength
            && (compact.Contains(wanted, StringComparison.Ordinal) || wanted.Contains(compact, StringComparison.Ordinal)))
        {
            best = item;
            bestLength = compact.Length;
        }
    }

    return best;

    static string Compact(string value) =>
        new([.. value.Where(char.IsLetterOrDigit).Select(char.ToLowerInvariant)]);
}

/// <summary>Bridges the library's progress callback to the shared status.</summary>


    static IProgress<ScanProgress> Progress(ScanStatus status) =>
        new Progress<ScanProgress>(p => status.Report(p.Done, p.Total, p.CurrentFile, p.WasCached));

    /// <summary>
    /// The shared files a page should draw beside the reader's own work.
    /// </summary>
    /// <remarks>
    /// None unless asked for. Importing a friend's forty jobs and finding your
    /// own page now has forty-three cards on it is an ambush by a feature
    /// somebody used once, so this answers nothing until a page says otherwise.
    /// </remarks>
    static IEnumerable<ImportBatch> Shared(ImportStore imports, string? imported)
    {
        if (string.IsNullOrWhiteSpace(imported) || imported == "none")
            return [];

        var batches = imports.All().Where(b => b.Readable && !b.Hidden);

        return imported == "all" ? batches : batches.Where(b => b.Id == imported);
    }

    /// <summary>A checklist as a page sees it, with whose it is when it is not the reader's.</summary>
    static object Draw(
        Checklist list,
        ImportBatch? from,
        IReadOnlyDictionary<string, DateTimeOffset>? bought = null,
        IReadOnlyDictionary<string, IReadOnlyList<DateTimeOffset>>? sighted = null) => new
    {
        Id = from is null ? list.Id : SharedId(from, list.Id),
        list.Title,
        list.CreatedAt,
        Pinned = from is null && list.Pinned,
        Items = list.Items.Select(i => new
        {
            Id = from is null ? i.Id : SharedId(from, i.Id),
            i.Text,
            i.DueAt,
            i.Note,
            i.Attachments,
            i.Done,
            i.DoneAt,
            // What the logs say about the thing this line names. Reported rather
            // than written back: the list is the pilot's, and a name match is an
            // observation about it, not permission to edit it.
            Bought = BoughtSince(i, list.CreatedAt, bought),
            // In the inventory listings since the line was written, and
            // whether it had been listed before - in which case it may be one
            // already owned, which the page says rather than claiming a find.
            Found = SeenSince(i, list.CreatedAt, sighted) is { } seen ? seen.At : (DateTimeOffset?)null,
            FoundBefore = SeenSince(i, list.CreatedAt, sighted)?.Before ?? false,
        }),
        imported = from is null ? null : Marker(from),
    };

    /// <summary>
    /// When the thing a line names was bought, if it was bought since the line
    /// was written.
    /// </summary>
    /// <remarks>
    /// The floor matters. Without it a rifle bought last month ticks off a line
    /// added this morning, and the list quietly claims work nobody did.
    /// </remarks>
    static DateTimeOffset? BoughtSince(
        ChecklistItem item,
        DateTimeOffset listCreated,
        IReadOnlyDictionary<string, DateTimeOffset>? bought)
    {
        if (bought is null || bought.Count == 0) return null;

        var since = item.AddedAt ?? listCreated;

        return item.Attachments
            .Where(a => a.Kind is "item" or "commodity")
            .Select(a => a.Target ?? a.Label)
            .Where(name => name is { Length: > 0 })
            .Select(name => bought.TryGetValue(name!, out var at) ? at : (DateTimeOffset?)null)
            .Where(at => at >= since)
            .OrderByDescending(at => at)
            .FirstOrDefault();
    }

    /// <summary>
    /// The latest time a line's item was listed in an inventory since the
    /// line was written, and whether it had been listed before that.
    /// </summary>
    static (DateTimeOffset At, bool Before)? SeenSince(
        ChecklistItem item,
        DateTimeOffset listCreated,
        IReadOnlyDictionary<string, IReadOnlyList<DateTimeOffset>>? sighted)
    {
        if (sighted is null || sighted.Count == 0) return null;

        var since = item.AddedAt ?? listCreated;
        var times = item.Attachments
            .Where(a => a.Kind == "item")
            .Select(a => a.Target ?? a.Label)
            .Where(name => name is { Length: > 0 })
            .SelectMany(name => sighted.TryGetValue(name!, out var at) ? at : [])
            .ToList();

        var after = times.Where(t => t >= since).ToList();
        return after.Count == 0 ? null : (after.Max(), times.Any(t => t < since));
    }

    /// <summary>A flight plan as a page sees it.</summary>
    static object Draw(Trip trip, ImportBatch? from, IReadOnlySet<string>? openMissions = null) => new
    {
        Id = from is null ? trip.Id : SharedId(from, trip.Id),
        trip.Title,
        trip.CreatedAt,
        Tracked = from is null && trip.Tracked,
        Stops = from is null
            ? trip.Stops
            : [.. trip.Stops.Select(s => s with
            {
                Id = SharedId(from, s.Id),
                Actions = [.. (s.Actions ?? []).Select(action => action with { Id = SharedId(from, action.Id) })],
            })],
        trip.Next,
        trip.Done,

        // The lifecycle, and only for your own runs: a shared file carries
        // somebody else's plan, and their run being underway is not a state
        // this machine can act on.
        StartedAt = from is null ? trip.StartedAt : null,
        FinishedAt = from is null ? trip.FinishedAt : null,
        Archived = from is null ? trip.Archived : Archived.No,
        Flying = from is null && trip.Flying,
        ElapsedSeconds = from is null ? trip.Elapsed(DateTimeOffset.UtcNow)?.TotalSeconds : null,

        // The contracts this plan was written for that the session no longer
        // holds - null when no session is running to ask.
        EndedMissions = from is null && openMissions is not null
            ? TripStore.EndedMissions(trip, openMissions.Contains)
            : null,

        // What "Remove ended lines" took off, so it can be put back. Never on a
        // shared plan: nothing of somebody else's was removed here.
        Removed = from is null ? trip.Removed : null,
        imported = from is null ? null : Marker(from),
    };

    /// <summary>Whose a row is, for a page that has to say so.</summary>
    /// <remarks>
    /// An object rather than a flag, because the card needs the handle to name
    /// them and the batch id to offer hiding the file inline. A boolean would
    /// have to be widened later across every endpoint at once.
    /// </remarks>
    static object Marker(ImportBatch batch) => new
    {
        batchId = batch.Id,
        batch.Handle,
        batch.ImportedAt,
        batch.Note,
    };

    /// <summary>
    /// An imported row's id on the wire, which is never the id the file carried.
    /// </summary>
    /// <remarks>
    /// Job, checklist and trip ids are eight hex characters minted locally with
    /// no namespace, so a file exported from this very machine and read back
    /// carries ids identical to the reader's own by construction - not by bad
    /// luck. The page builds /api/jobs/{id}/pin and DELETE /api/jobs/{id}
    /// straight out of them, so a collision would mean clicking Delete on
    /// somebody else's card deleting your own job.
    ///
    /// Prefixed, those routes simply miss and answer 404. Safe because the id
    /// cannot address anything, rather than safe because every future caller
    /// remembers to check.
    /// </remarks>
    static string SharedId(ImportBatch batch, string id) => $"imp:{batch.Id}:{id}";

    /// <summary>
    /// A batch without its contents: what the imports list draws.
    /// </summary>
    /// <remarks>
    /// The rows stay behind deliberately. This endpoint is asked for on every
    /// visit to the page, and a batch can hold twenty thousand receipts.
    /// </remarks>
    static object Summarise(ImportBatch batch) => new
    {
        batch.Id,
        batch.ImportedAt,
        batch.ExportedAt,
        batch.Handle,
        batch.Note,
        batch.SourceName,
        batch.FormatVersion,
        batch.ContentVersion,
        batch.ProducerVersion,
        batch.Classes,
        batch.Counts,
        batch.Rejected,
        batch.Truncated,
        batch.Hidden,
        batch.Readable,
    };

    /// <summary>What this build stamps on a file it writes.</summary>
    /// <remarks>
    /// Reflection rather than a constant, for the same reason /api/version uses
    /// it: a number written by hand is one that can disagree with the assembly
    /// that wrote the file, and the file outlives the build.
    /// </remarks>
    static ExportProducer Producer()
    {
        var assembly = typeof(ServerHost).Assembly;

        return new ExportProducer(
            "Quantum Wake",
            assembly.GetName().Version?.ToString(3) ?? "0.0.0",
            assembly
                .GetCustomAttributes(typeof(System.Reflection.AssemblyInformationalVersionAttribute), false)
                .OfType<System.Reflection.AssemblyInformationalVersionAttribute>()
                .FirstOrDefault()?.InformationalVersion);
    }

    /// <summary>
    /// What the browser saves it as: the handle, the date, and nothing a file
    /// system will argue about.
    /// </summary>
    static string ExportFileName(ExportFile document)
    {
        var who = new string((document.Handle ?? "export")
            .ToLowerInvariant()
            .Where(c => char.IsAsciiLetterOrDigit(c) || c == '-')
            .ToArray());

        if (who.Length == 0)
            who = "export";

        return $"quantumwake-{who}-{document.ExportedAt:yyyyMMdd-HHmm}.json";
    }

    /// <summary>
    /// The sales a UEX push draws from: named commodity sells inside UEX's
    /// 30-day submission window, with the unit price the kiosk actually showed.
    /// </summary>
    static IEnumerable<(DateTimeOffset At, string Commodity, string Place, decimal UnitPrice, int Scu)>
        RecentSales(LogLibrary lib) =>
        lib.TradesWithin(30)
            .Where(t => t.IsSell && t.Commodity is not null && t.Scu > 0)
            .Select(t => (t.At, t.Commodity!, t.Place, t.UnitPrice, t.Scu));

    /// <summary>The price book read as visits and stations, each frame placed by the logs.</summary>
    private static KioskBookReport KioskBook(ScreenReadingStore readings, LogLibrary lib, UexData uex, LiveSessionService live) =>
        TradeRunPicture.Book(readings, lib, uex, live.LiveSummary);

    private static IEnumerable<object> ArmouryModeRows(PersonalWeapon w) => w.Modes.Select(m => (object)new
    {
        m.Name, m.Kind, m.RoundsPerMinute, m.Pellets, m.AmmoPerShot, m.BurstShots, m.BurstCooldown,
        m.ChargeSeconds, m.ChargeDamageMultiplier, m.ChargeAmmoMultiplier, m.ChargePellets,
        m.BeamDamagePerSecond, m.BeamFullRange, m.BeamZeroRange, m.BeamAmmoPerSecond, m.HeatPerShot, m.Condition, m.SecondaryAmmo,
        hit = Armoury.Hit(w, m),
        sustainedRoundsPerMinute = Armoury.SustainedRoundsPerMinute(m),
        damagePerShot = Armoury.DamagePerShot(w, m),
        damagePerSecond = Armoury.DamagePerSecond(w, m),
        damagePerMagazine = Armoury.DamagePerMagazine(w, m),
        secondsToEmpty = Armoury.SecondsToEmpty(w, m),
    });

    /// <summary>
    /// A gun's attachment slots and the plain pieces that go in each, by the
    /// files' rule. The shipped piece is named by its plain class, since a
    /// finish has the same figures and the picker lists plain pieces only.
    /// </summary>
    private static IEnumerable<object> ArmouryPorts(PersonalWeapon w, IReadOnlyList<WeaponAttachment> pieces) => w.Ports.Select(p =>
    {
        var fits = pieces.Where(a => a.BaseClass is null && Armoury.Fits(p, a)).Select(a => a.Class).ToList();
        var shipped = p.Default is { } d ? pieces.FirstOrDefault(a => a.Class.Equals(d, StringComparison.OrdinalIgnoreCase)) : null;
        var plain = shipped?.BaseClass ?? shipped?.Class;
        return (object)new
        {
            p.Slot, p.Name, minSize = p.MinSize, maxSize = p.MaxSize, p.Fixed,
            @default = plain is not null && fits.Contains(plain, StringComparer.OrdinalIgnoreCase) ? plain : null,
            fits,
        };
    });

    /// <summary>The whole request body as text, for the file-shaped endpoints.</summary>
    private static async Task<string> Body(HttpRequest request)
    {
        using var reader = new StreamReader(request.Body, System.Text.Encoding.UTF8);
        return await reader.ReadToEndAsync();
    }

    /// <summary>
    /// A comma-separated list of plan keys, as the page sends its exceptions.
    /// </summary>
    /// <remarks>
    /// Exceptions rather than a decision per line, so approving a long plan
    /// untouched sends nothing - and a line this build did not know about
    /// cannot arrive unanswered and be read as a refusal.
    /// </remarks>
    private static IReadOnlyList<string> Keys(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? []
            : [.. value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)];

    /// <summary>One mining head on a hull: the port, its size, and the laser it ships with.</summary>
    public sealed record MiningHead(string PortId, int Size, string? Stock, bool? Editable = null, string? Note = null);

    /// <summary>A hull with mining heads.</summary>
    public sealed record MiningShip(string Class, string Name, IReadOnlyList<MiningHead> Heads);

    /// <summary>The crates the install sizes, or the table read from it on 2026-09-16 until the install is in.</summary>
    static IReadOnlyList<CargoCrate> Crates(LogLibrary lib) =>
        lib.GameCommodities.Crates.Count > 0 ? lib.GameCommodities.Crates : CargoFit.StandardCrates;

    /// <summary>
    /// A ceiling on what a refinery run comes back as: the SCU that went in at
    /// UEX's best refined sell, and the station's bonus on top where the
    /// yields feed reports one for that ore at that refinery. Null when UEX
    /// has no price for the ore. The station is matched to the feed's
    /// terminal loosely, one name containing the other, and not at all
    /// otherwise - a bonus at the wrong station is worse than none.
    /// </summary>
    /// <summary>"Copper (Ore)", "Quantainium (Raw)", "Ore Iron" - the refined commodity's name, which is what UEX prices.</summary>
    static string RefinedName(string name) => name
        .Replace(" (Raw)", "", StringComparison.OrdinalIgnoreCase).Replace("Raw ", "", StringComparison.OrdinalIgnoreCase)
        .Replace(" (Ore)", "", StringComparison.OrdinalIgnoreCase).Replace("Ore ", "", StringComparison.OrdinalIgnoreCase).Trim();

    static object? RefineryEstimate(MiningRun run, UexData uex, UexFeeds feeds)
    {
        if (run.Scu <= 0 || string.IsNullOrWhiteSpace(run.Resource)) return null;
        var refined = RefinedName(run.Resource);
        var best = uex.Best(refined);
        if (best is null || best.BestSell <= 0) return null;

        var place = run.Refinery?.Place ?? "";
        var bonus = place.Length >= 4
            ? feeds.RefineryYields
                .Where(y => RefinedName(y.Commodity).Equals(refined, StringComparison.OrdinalIgnoreCase)
                    && (y.Terminal.Contains(place, StringComparison.OrdinalIgnoreCase) || place.Contains(y.Terminal, StringComparison.OrdinalIgnoreCase)))
                .OrderByDescending(y => y.Yield)
                .FirstOrDefault()
            : null;

        var gross = (decimal)run.Scu * best.BestSell;
        return new
        {
            perScu = best.BestSell,
            sellAt = best.BestSellTerminal,
            gross,
            bonusPercent = bonus?.Yield,
            bonusAt = bonus?.Terminal,
            withBonus = bonus is not null ? gross * (1 + (decimal)bonus.Yield / 100) : (decimal?)null,
            bonusKnown = feeds.IsEnabled(UexFeeds.Refineries),
        };
    }

    /// <summary>
    /// The hulls that carry a mining head, from the community dataset's
    /// loadout trees: a <c>WeaponMining</c> port anywhere in the tree. The
    /// Prospector's sits under its arm's gimbal, the MOLE's three under its
    /// cab turrets, the Golem's under its arm - the tree is walked, not
    /// the top level. Variants (Alliance, Teach's) are their own hulls and
    /// come out on their own.
    /// </summary>
    public static IEnumerable<MiningShip> MiningShips(CommunityData community)
    {
        foreach (var ship in community.GarageShips.Values.OrderBy(s => s.Name, StringComparer.OrdinalIgnoreCase))
        {
            var heads = new List<MiningHead>();
            Walk(ship.Loadout);
            if (heads.Count > 0) yield return new MiningShip(ship.Class, ship.Name, heads);

            void Walk(IReadOnlyList<FitPort> ports)
            {
                foreach (var port in ports)
                {
                    if (string.Equals(port.Type, "WeaponMining", StringComparison.Ordinal)
                        || (port.Class?.StartsWith("Mining_Laser_", StringComparison.OrdinalIgnoreCase) ?? false))
                        heads.Add(new MiningHead(port.PortId, port.MaxSize, port.Class,
                            community.HasIndustrialPorts ? port.Editable : null,
                            IndustrialPortNote(community, port)));
                    Walk(port.Children);
                }
            }
        }
    }

    static IEnumerable<MiningPlace> MiningPlaces(LogLibrary lib, UexData uex)
    {
        var spawns = lib.GameCommodities.Spawns.Count > 0
            ? lib.GameCommodities.Spawns.Select(s => (
                s.Location, s.System, s.Resource, s.MinPercent, s.MaxPercent,
                Odds: s.GroupChance * s.Share, s.RespawnSeconds, s.Quality))
            : [];

        return spawns
            .GroupBy(s => s.Location, StringComparer.OrdinalIgnoreCase)
            .Select(place =>
            {
                // One line per ore. The same ore appears once per table a
                // place has - Cave Rich, Cave Medium, Cave Poor - and listing
                // those separately would name Hadanite three times as the
                // three best things here.
                var rows = place
                    .GroupBy(s => s.Resource, StringComparer.OrdinalIgnoreCase)
                    .Select(ore =>
                    {
                        // Each variant carries its own likelihood, so the ore's
                        // figures are the average across them weighted by it -
                        // not the best of them. Taking the maximum let a rare
                        // rich seam stand in for every common poor one: a place
                        // with a 90% chance of 10%-copper rock and a 10% chance
                        // of 90%-copper reported 900 aUEC per SCU when the rock
                        // a player actually breaks is worth 180.
                        var weight = ore.Sum(s => s.Odds);
                        var sell = uex.Best(ore.Key)?.BestSell is { } best && best > 0 ? best : 0m;

                        // The middle of the ore range, as the table uses.
                        var variants = ore
                            .Select(s => s.MinPercent is { } low && s.MaxPercent is { } high
                                ? (Share: weight > 0 ? s.Odds / weight : 0, Middle: (low + high) / 2)
                                : (Share: weight > 0 ? s.Odds / weight : 0, Middle: 0d))
                            .ToList();

                        return new
                        {
                            Resource = ore.Key,
                            Odds = weight,
                            Worth = variants.Sum(v => (decimal)(v.Share * v.Middle / 100) * sell),

                            // How much of the rock is worth having, which is a
                            // different question from what it sells for.
                            Ore = variants.Sum(v => v.Share * v.Middle),
                        };
                    })
                    // Kept on having ore, not on having a price. UEX is
                    // optional, and without it every worth is zero - which
                    // used to empty this table and leave the page claiming
                    // the deposit tables could not be read. How rich a rock
                    // is comes from the install and is the question this
                    // page exists to answer.
                    .Where(r => r.Ore > 0)
                    .ToList();

                // A place draws on several tables and each is normalised
                // within itself, so their odds sum past one. Normalising
                // again here makes this "given you find a rock, what is it
                // worth" - the only comparison between places the data
                // actually supports.
                var total = rows.Sum(r => r.Odds);

                return new MiningPlace(
                    place.Key,
                    place.Select(s => s.System).FirstOrDefault(s => s is not null),
                    total > 0 ? rows.Sum(r => (decimal)(r.Odds / total) * r.Worth) : 0m,
                    // Two kinds of rich, and they are not the same. Ore is
                    // how much of a rock is the good stuff; quality is what
                    // grade it assays at, and a place can override the usual.
                    total > 0 ? rows.Sum(r => r.Odds / total * r.Ore) : 0,
                    place
                        .Where(s => s.Quality is not null)
                        .OrderByDescending(s => s.Quality!.Min)
                        .Select(s => new MiningQuality(s.Quality!.Min, s.Quality.Local))
                        .FirstOrDefault(),
                    rows.Count,
                    place.Select(s => s.RespawnSeconds).FirstOrDefault(r => r is > 0),
                    [.. rows.OrderByDescending(r => r.Odds * (double)r.Worth)
                        .Take(3)
                        .Select(r => new MiningBest(r.Resource, r.Worth))]);
            })
            .Where(p => p.Ore > 0)
            // Value first where there is any, richness otherwise, so the
            // ranking still means something with prices switched off.
            .OrderByDescending(p => p.PerRock)
            .ThenByDescending(p => p.Ore);
    }

    /// <summary>
    /// The garage's answer for one ship: what it is, the sheet for the given
    /// fit, and the ports a pilot can change.
    /// </summary>
    /// <remarks>
    /// Told apart on purpose: a reference that predates the garage needs a
    /// refresh, a class the reference has never heard of needs nothing, and
    /// neither is a sheet full of zeros.
    /// </remarks>
    static IResult GarageSheet(LogLibrary lib, string cls, IReadOnlyDictionary<string, string?>? swaps)
    {
        var community = lib.Community;

        if (!community.HasGarage)
            return Results.Json(new { known = false, message = "The reference data predates the garage. Refresh the community dataset in Settings." }, statusCode: 409);

        var ship = community.GarageShip(cls);
        if (ship is null)
            return Results.NotFound(new { message = $"The reference does not know a ship called {cls}." });
        if (IndustrialSwapError(community, ship, swaps) is { } fitError)
            return Results.BadRequest(new { message = fitError });

        var sheet = ShipSheet.Compute(ship, community.Parts, swaps);

        // The bench's rows: every editable port, with what is in it now. Parts
        // nobody can change - life support, armour, the thrusters - shape the
        // numbers but are not offered as decisions.
        var ports = sheet.Parts
            .Where(p => IsEditable(ship.Loadout, p.PortId) || p.Group is "WeaponMining" or "SalvageHead")
            .Select(p => new
            {
                p.PortId, p.Hardpoint, p.Group, p.MinSize, p.MaxSize,
                p.Class, p.Name, p.StockClass, p.Changed,
                // The hardpoint names from the hull down - what the 3D view
                // matches its own loadout tree on, since the ids above are
                // positions in the dump's list rather than names.
                path = HardpointPath(ship.Loadout, p.PortId),
                fixedReason = FindPort(ship.Loadout, p.PortId) is { } port ? IndustrialPortNote(community, port) : null,
                stockName = p.StockClass is not null && community.Parts.TryGetValue(p.StockClass, out var stock) ? stock.Name : null,
                fitted = p.Class is not null && community.Parts.TryGetValue(p.Class, out var part) ? PartCard(part) : null
            });

        return Results.Ok(new
        {
            known = true,
            dump = community.Dump,
            industrialPortsKnown = community.HasIndustrialPorts,
            ship = new
            {
                ship.Class, ship.Name, ship.Manufacturer, ship.Role, ship.Career, ship.Size, ship.Crew,
                ship.HullMass, ship.Health, ship.CargoScu, ship.QuantumFuel, ship.HydrogenFuel,
                ship.Flight, ship.PowerPools,
                stockMass = ship.Dataset.MassTotal
            },
            sheet,
            ports
        });

        static bool IsEditable(IReadOnlyList<FitPort> ports, string portId)
        {
            foreach (var port in ports)
            {
                if (port.PortId == portId) return port.Editable;
                if (IsEditable(port.Children, portId)) return true;
            }

            return false;
        }
    }

    static string? IndustrialPortNote(CommunityData community, FitPort port)
    {
        if (port.Type is not ("WeaponMining" or "SalvageHead")) return null;
        return (!community.HasIndustrialPorts ? "Refresh the community dataset in Settings to check this head's compatibility."
                : !port.Editable ? "Fixed head — the reference loadout does not allow replacements." : null);
    }

    static string? IndustrialSwapError(CommunityData community, ShipBase ship, IReadOnlyDictionary<string, string?>? swaps)
    {
        foreach (var (id, candidate) in swaps ?? new Dictionary<string, string?>())
        {
            var port = FindPort(ship.Loadout, id);
            if (port is null || string.Equals(candidate, port.Class, StringComparison.OrdinalIgnoreCase)) continue;
            if (IndustrialPortNote(community, port) is { } reason) return reason;
            if (IndustrialFit.IsGolemOnly(candidate)) return "The Pitman head has only been seen fitted to the Golem.";
        }
        return null;
    }

    /// <summary>The kinds the bench offers - what a shop counter sells and a pilot swaps.</summary>
    static readonly HashSet<string> GarageKinds = new(StringComparer.Ordinal)
    {
        "QuantumDrive", "Shield", "PowerPlant", "Cooler",
        "WeaponGun", "MissileLauncher", "Missile",
        "Radar", "EMP", "QuantumInterdictionGenerator", "WeaponMining", "SalvageHead",
    };

    /// <summary>A port anywhere in the tree, by the dump's id for it.</summary>
    static string? HardpointPath(IReadOnlyList<FitPort> ports, string portId)
    {
        foreach (var port in ports)
        {
            if (port.PortId == portId) return port.Hardpoint;
            if (HardpointPath(port.Children, portId) is { } below) return $"{port.Hardpoint}/{below}";
        }
        return null;
    }

    static FitPort? FindPort(IReadOnlyList<FitPort> ports, string portId)
    {
        foreach (var port in ports)
        {
            if (port.PortId == portId) return port;
            if (FindPort(port.Children, portId) is { } found) return found;
        }

        return null;
    }

    /// <summary>
    /// A marketplace advertisement as a page shows it: the ask, who, where,
    /// and the way to UEX. What the item is comes from the install by uuid,
    /// on the part card beside this, never from UEX's copy of the same facts.
    /// </summary>
    static object ListingCard(UexListing l) => new
    {
        l.Id, l.Title, l.Operation, l.Type, l.ItemUuid,
        l.Price, l.Unit, l.InStock, l.Quality, l.Location, l.Seller, l.Added, l.Expires, l.Photo, l.SoldOut, l.Url
    };

    /// <summary>A part as the bench shows it: identity plus the figures that matter for its kind.</summary>
    static object PartCard(PartStats part) => new
    {
        part.Class, part.Type, part.SubType, part.Size, part.Grade, part.Name, part.Manufacturer, part.MakerCode, part.Uuid,
        part.Mass, part.Em, part.Ir, part.Health,
        part.PowerGen, part.PowerUseMax, part.CoolantGen, part.CoolantUseMax,
        part.Weapon, part.Shield, part.Quantum, part.Missile, part.Armor
    };

    /// <summary>The component class stated in the game's own item description.</summary>
    static string? ComponentClass(string? description)
    {
        if (string.IsNullOrWhiteSpace(description)) return null;

        // DataCore's item prose stores line breaks as the literal two-character
        // sequence "\\n", while the community file uses real newlines.
        var line = description.Replace("\\n", "\n").Split('\n').FirstOrDefault(line =>
            line.TrimStart().StartsWith("Class:", StringComparison.OrdinalIgnoreCase));
        if (line is null) return null;

        var value = line[(line.IndexOf(':') + 1)..].Trim();
        return value.Equals("Civilian", StringComparison.OrdinalIgnoreCase)
            || value.Equals("Industrial", StringComparison.OrdinalIgnoreCase)
            || value.Equals("Military", StringComparison.OrdinalIgnoreCase)
            ? value
            : null;
    }

    /// <summary>Builds the short list of useful things at the player's live place.</summary>
    /// <remarks>
    /// A briefing is deliberately narrower than its source pages. The next three
    /// stops are enough to act on without hiding the rest of a plan, and the
    /// shopping/stash lists are capped for the same reason: Now is for deciding
    /// what to do before leaving a hangar, not for replacing their full views.
    /// </remarks>
    static PilotBriefing BuildBriefing(
        NowState now, TripStore trips, JobStore jobs, LogLibrary lib, UexData uex, UexFeeds feeds,
        string? chosenFocus = null)
    {
        var trip = trips.Tracked();

        // The same rule as Trip.Next, and it has to be: arriving ticks the stop,
        // so selecting on Done alone drops it from the briefing at the exact
        // moment its run sheet starts to matter. That was the third copy of this
        // condition and the one nobody updated, which is the argument for
        // asking the trip rather than re-deciding it here.
        var stops = trip?.Stops.Where(Trip.Outstanding).Take(3)
            .Select(s => new BriefingStop(s.Id, s.PlaceId, s.Place, s.Note,
                [.. (s.Actions ?? []).Where(a => !a.Done)]))
            .ToList() ?? [];

        if (!now.InGame || string.IsNullOrWhiteSpace(now.Location))
            return new PilotBriefing(now.LocationId, now.Location, trip?.Id, trip?.Title, stops, [], [], [], []);

        var placeId = now.LocationId;
        var place = now.Location;
        var stats = lib.Stats();

        // A shopping list already says "in hand" for anything found in any
        // stash. Keep that same conservative reading here: a line may be at a
        // different moon, but recommending a second purchase would be worse
        // than leaving the player to move what they already own.
        var held = stats.Stash
            .SelectMany(s => s.Groups)
            .SelectMany(g => g.Items)
            .Select(i => i.Name)
            .ToList();

        var worn = stats.Loadout
            .SelectMany(slot => slot.Items)
            .Select(i => i.Name)
            .ToList();

        // The same matching as the Shopping card, so the briefing and the list
        // never disagree about whether a line is still to buy.
        bool InHand(string name) => worn.Contains(name, StringComparer.OrdinalIgnoreCase)
            || held.Any(h => HeldNames.Matches(h, name));

        // A sighting proves one of a thing, never how many - as on the card.
        static bool Countable(JobItem i) => i.Needed <= 1 && !string.Equals(i.Unit, "SCU", StringComparison.OrdinalIgnoreCase);

        bool AtHere(string terminal)
        {
            var resolved = lib.Terminals.Resolve(terminal);

            return placeId is { Length: > 0 } && resolved?.RawId == placeId
                || string.Equals(resolved?.Name, place, StringComparison.OrdinalIgnoreCase);
        }

        var shopping = new List<BriefingShopping>();

        foreach (var job in jobs.All().Where(j => !j.Done))
        foreach (var item in job.Items.Where(i => !i.Got && !(Countable(i)
            && ShoppingAvailability.CountsInventorySighting(job.Source) && InHand(i.Name))))
        {
            var commodity = uex.Market(item.Name)
                .Where(row => row.Buy > 0 && AtHere(row.Terminal))
                .OrderBy(row => row.Buy)
                .Select(row => new { row.Terminal, row.Buy, Kind = "commodity" })
                .FirstOrDefault();

            var stocked = commodity is null && MatchItem(lib, item.Name) is { Uuid: { } uuid }
                ? uex.ItemMarket(uuid)
                    .Where(row => AtHere(row.Terminal))
                    .OrderBy(row => row.Buy)
                    .Select(row => new { row.Terminal, row.Buy, Kind = "item" })
                    .FirstOrDefault()
                : null;

            var seller = commodity ?? stocked;
            if (seller is not null)
                shopping.Add(new BriefingShopping(
                    job.Id, job.Title, item.Name, item.Needed, item.Unit,
                    seller.Terminal, seller.Buy, seller.Kind));
        }

        var stash = stats.Stash
            .FirstOrDefault(s => placeId is { Length: > 0 }
                ? s.LocationId == placeId
                : string.Equals(s.Name, place, StringComparison.OrdinalIgnoreCase));

        var stashItems = stash?.Groups
            .SelectMany(group => group.Items.Select(item =>
                new BriefingStash(item.Name, group.Category, item.LastSeen)))
            .OrderBy(item => ItemCategories.Rank(item.Category))
            .ThenBy(item => item.Name, StringComparer.OrdinalIgnoreCase)
            .Take(8)
            .ToList() ?? [];

        var services = new List<BriefingService>
        {
            // A listed item is evidence of an actual shop at this location;
            // absence is deliberately not read as "no shops", because the
            // catalogue only knows things currently on the player's lists.
            new("Shops", shopping.Count > 0 ? "items listed" : "not reported", uex.IsEnabled),
            new("Trade counter", uex.TerminalFor(place) is not null ? "known" : "not listed", uex.IsEnabled),
            new("Refuel", feeds.FuelPrices.Any(f => AtHere(f.Terminal)) ? "known" : "not listed",
                feeds.IsEnabled(UexFeeds.Fuel)),
            new("Clinic", feeds.HasClinic(place) switch
            {
                true => "known",
                false => "not listed",
                _ => "not reported"
            }, feeds.IsEnabled(UexFeeds.Places)),

            // Neither Game.log nor the installed UEX feeds describe repair
            // services. Leaving that uncertainty visible is more useful than
            // treating a refuel counter as proof a repair pad is present.
            new("Repair", "not reported", false)
        };

        var trade = uex.Opportunities(place, limit: 3)
            .Select(o => new BriefingTrade(
                o.Commodity, o.BuyHere, o.SellThere, o.SellTerminal, o.MarginPerScu))
            .ToList();

        // What the pilot came out to do, read from the ship they retrieved.
        // NowState.Ship carries the raw log form - "DRAK Corsair" - which is
        // the reference key with a space in it, so this lookup is exact where
        // the Fleet page's has to try the class name first.
        var reference = lib.Community.Ship(now.Ship);

        // Named the way the Fleet page names it. The live state carries the raw
        // log form - "ANVL Hornet F7CM Mk2" - and putting that in a sentence
        // about the pilot's own ship reads like a parser leaking.
        var focus = now.Ship is { Length: > 0 } flying
            && ShipFocus.Of(reference?.Career, reference?.Role) is { } chosen
                ? new BriefingFocus(
                    chosen.Key, chosen.Label, reference?.Name ?? flying,
                    reference?.Career, reference?.Role)
                : null;

        // The focus the extras are built for. The pilot's own choice wins, and
        // "off" wins over both - a pilot who asked for the plain card must not
        // have the next ship swap hand them one back. focus itself still
        // reports what the ship said, so the card can name whose idea it was.
        var wanted = chosenFocus is { Length: > 0 } ? chosenFocus : focus?.Key;

        // Both extras are built only for the focus that asks for them. A combat
        // pilot has no use for ore prices, and computing them anyway would put
        // the whole deposit table through this call once a second.
        var mining = wanted == ShipFocus.Mining.Key
            ? NearbyMining(lib, uex, now.LocationSystem)
            : [];

        var claim = wanted == ShipFocus.Combat.Key && reference is not null
            ? new BriefingClaim(
                reference.Name,
                reference.ExpeditedCost,
                reference.ExpeditedClaimTime,
                reference.StandardClaimTime)
            : null;

        return new PilotBriefing(
            placeId, place, trip?.Id, trip?.Title, stops,
            [.. shopping.Take(8)], trade, services, stashItems,
            focus, mining, claim);
    }

    /// <summary>
    /// The best places to mine, preferring the system the pilot is in.
    /// </summary>
    /// <remarks>
    /// "Near you" is answerable only where the deposit table's own designation
    /// carried a system - Stanton1a does, Aaron Halo and the Ship Graveyard do
    /// not, which is the read GameSpawns describes. Where no
    /// place in this system is known, the best anywhere beats an empty section,
    /// and every row is flagged with whether it is actually here so the card
    /// can say which of the two it is showing.
    /// </remarks>
    static IReadOnlyList<BriefingMining> NearbyMining(LogLibrary lib, UexData uex, string? system)
    {
        var places = MiningPlaces(lib, uex).ToList();

        var here = system is { Length: > 0 }
            ? places.Where(p => string.Equals(p.System, system, StringComparison.OrdinalIgnoreCase)).ToList()
            : [];

        return
        [
            .. (here.Count > 0 ? here : places)
                .Take(3)
                .Select(p => new BriefingMining(
                    p.Place, p.System, p.PerRock, p.Ore,
                    p.Best.FirstOrDefault()?.Resource,
                    here.Count > 0))
        ];
    }

    /// <summary>
    /// Where one item comes from - crates, places, NPC ships, NPCs on foot -
    /// and where to buy it instead: the Loot page's panel and the Reference
    /// modal's, one answer for both.
    /// </summary>
    static object LootWhere(LogLibrary lib, UexData uex, string item)
    {
        var loot = lib.GameCommodities.Loot;
        var hits = loot.For(item);

        return new
        {
            item,
            name = lib.ItemName(item),
            tables = loot.Rolls.Count,
            loot.PlacesRead,
            // Where to buy it instead: the cheapest counter in the UEX
            // prices when that feed is on, and what this install has
            // itself been charged - first-party, but only for what was bought.
            uex = uex.IsEnabled,
            buy = CheapestSeller(lib, uex, item),
            paid = WhatYouPaid(lib, lib.Receipts(), item),
            // Each place once, with the best container it holds for the
            // item: the answer to "where do I go", ahead of the kinds.
            places = loot.PlacesFor(item).Select(p => new
            {
                p.Name,
                p.Body,
                p.Id,
                p.Spots,
                p.Presets,
                chance = p.Best.PerRoll * p.Best.Source.SlotChance,
                perRoll = p.Best.PerRoll,
                label = LootSourceLabel(p.Best.Source),
                // A 5.0 faction land's encounter setting, Social or Combat.
                encounter = loot.EncounterOf(p.Best.Source.Preset),
                containerName = lib.ItemName(p.Best.Source.Container),
                p.Best.Source.RespawnSeconds
            }),
            hits = hits.Select(h => new
            {
                h.Source.Kind,
                h.Source.Preset,
                label = LootSourceLabel(h.Source),
                group = h.Source.Group.Length > 0 ? h.Source.Group : null,
                h.Source.Container,
                containerName = lib.ItemName(h.Source.Container),
                h.Source.SlotChance,
                h.Source.RespawnSeconds,
                h.Source.Table,
                h.Source.ChanceToGenerate,
                h.PerRoll,
                h.Via,
                places = h.Source.Kind == "slot" ? loot.PlacesOf(h.Source.Preset).Count : (int?)null
            }),
            // Every NPC ship that flies with it fitted, by who flies it.
            ships = loot.ShipsFor(item).Select(s => new
            {
                s.Ship,
                name = lib.GameCommodities.Vehicle(s.Ship)?.Name is { Length: > 0 } vn ? vn : lib.ItemName(s.Ship),
                crew = GameShipLoot.Crew(s.Ship),
                s.Count
            }),
            // NPCs on foot, one row per kind: the male and female classes
            // of one guard carry the same kit and read as one.
            npcs = loot.NpcsFor(item)
                .GroupBy(n => LootLabels.Npc(n.Npc))
                .Select(g => new { label = g.Key, share = g.Max(n => n.Share), classes = g.Select(n => n.Npc).ToList() })
                .OrderByDescending(n => n.share)
                .ThenBy(n => n.label, StringComparer.Ordinal)
        };
    }

    /// <summary>The cheapest counter the UEX prices list for an item, or null.</summary>
    static object? CheapestSeller(LogLibrary lib, UexData uex, string itemClass)
    {
        var uuid = lib.ItemUuid(itemClass);
        var cheapest = uuid is null ? null : uex.ItemMarket(uuid).Where(r => r.Buy > 0).MinBy(r => r.Buy);

        return cheapest is null ? null : new
        {
            place = lib.Terminals.Resolve(cheapest.Terminal)?.Name ?? cheapest.Terminal,
            price = cheapest.Buy,
        };
    }

    /// <summary>
    /// What this install has been charged for an item, per unit, and where it
    /// was last bought - or null when it never has been.
    /// </summary>
    /// <remarks>
    /// The one price that needs no feed. The game files carry none that holds:
    /// the encrypted shop tables are a 2018 economy (docs/untapped-signals.md,
    /// section 9), so a receipt is the offline answer, for what was bought.
    /// </remarks>
    static object? WhatYouPaid(LogLibrary lib, IReadOnlyDictionary<string, ReceiptPrice> receipts, string itemClass) =>
        receipts.TryGetValue(itemClass, out var r)
            ? new { price = r.UnitPrice, r.Times, r.Last, shop = r.Shop is { Length: > 0 } shop ? lib.ShopLabel(shop) : null }
            : null;

    /// <summary>
    /// One hull for Cargo fit, from the install first and the community dump
    /// only where the install places no grid.
    /// </summary>
    /// <remarks>
    /// The install answers 145 of the 149 hulls the dump credits with cargo,
    /// to the SCU, from each hull's default loadout (docs/cargo-fit.md). It is
    /// this patch's and needs no download. The dump stays as the fallback for
    /// the four it does not place: the Hammerhead, the Nomad, the 135c, and the
    /// rest of the 890 Jump's hold.
    /// </remarks>
    static CargoHullView? CargoHull(LogLibrary lib, string className)
    {
        var name = lib.GameCommodities.Vehicle(className)?.Name is { Length: > 0 } vn ? vn : null;
        var community = lib.Community.GarageShip(className);

        if (lib.GameCommodities.CargoHull(className) is { } hull && hull.Grids.Count > 0
            && !(community?.CargoGrids is { Count: > 0 } dump && dump.Sum(g => g.Scu) > hull.Scu))
            return new CargoHullView(className, name ?? community?.Name ?? className, hull.Scu, hull.Grids, hull.Spaceship, "install");

        if (community is null)
            return name is null ? null : new CargoHullView(className, name, 0, [], true, null);

        var grids = community.CargoGrids ?? [];
        return new CargoHullView(community.Class, community.Name, community.CargoScu, grids, community.IsSpaceship,
            grids.Count > 0 ? "community" : lib.Community.HasCargoGrids ? "community" : null);
    }

    /// <summary>
    /// Every flyable hull with grids, install and dump together, one per name:
    /// NPC variants, Teach copies and collector editions are the same hold.
    /// </summary>
    static List<CargoHullView> CargoHulls(LogLibrary lib)
    {
        var classes = lib.GameCommodities.CargoHulls.Keys
            .Where(c => !GameShipLoot.IsNpcShip(c) && !NotAHull().IsMatch(c))
            .Concat(lib.Community.GarageShips.Values.Where(s => s.CargoGrids is { Count: > 0 }).Select(s => s.Class))
            .Distinct(StringComparer.OrdinalIgnoreCase);

        return [.. classes
            .Select(c => CargoHull(lib, c))
            .OfType<CargoHullView>()
            .Where(h => h.Grids.Count > 0)
            .GroupBy(h => h.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => g.OrderBy(h => h.Class.Length).First())];
    }

    [System.Text.RegularExpressions.GeneratedRegex(@"_Teach|_Collector|_Boarded|_TEMP|_Template|_Unmanned|_Test|_EA_|_Dummy", System.Text.RegularExpressions.RegexOptions.IgnoreCase)]
    private static partial System.Text.RegularExpressions.Regex NotAHull();

    private static readonly object LootNamesLock = new();
    private static (GameLootData For, Dictionary<string, string> Index)? _lootNames;

    /// <summary>
    /// Every item the loot model or a recipe knows, by its display name and by its class,
    /// to the class - so a list line written as "Gallant Rifle" finds
    /// <c>klwe_rifle_energy_01</c>.
    /// </summary>
    /// <remarks>
    /// Built once per game-data load: naming every item the tables, ships and
    /// outfits mention is several thousand lookups, and a list is asked about
    /// every time the panel opens. Where two classes share a name - an armour
    /// colour the game left unnamed - the first one kept is the one with a
    /// crate behind it.
    /// </remarks>
    static Dictionary<string, string> LootNameIndex(LogLibrary lib)
    {
        var loot = lib.GameCommodities.Loot;
        lock (LootNamesLock)
        {
            if (_lootNames is { } cached && ReferenceEquals(cached.For, loot)) return cached.Index;

            var index = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (var itemClass in loot.Items.Where(loot.CanRoll).Concat(loot.Npcs.Keys).Concat(loot.Ships.Keys)
                .Concat(lib.GameCommodities.Blueprints.Select(b => b.OutputClass)))
            {
                index.TryAdd(itemClass, itemClass);
                index.TryAdd(lib.ItemName(itemClass), itemClass);
            }

            _lootNames = (loot, index);
            return index;
        }
    }

    /// <summary>A kind of place for a crate slot, who it was for a body.</summary>
    static string LootSourceLabel(LootSource source) =>
        source.Kind == "body" ? LootLabels.Body(source.Preset) : LootLabels.Preset(source.Preset);

    /// <summary>Maps service evidence onto the app's own atlas identifiers.</summary>
    static IReadOnlyList<MapServicePlace> BuildMapServices(LogLibrary lib, UexData uex, UexFeeds feeds)
    {
        var servicesByPlace = new Dictionary<string, HashSet<string>>(StringComparer.OrdinalIgnoreCase);

        void Add(string? terminalOrPlace, string service)
        {
            var place = lib.Terminals.Resolve(terminalOrPlace);
            if (place is null)
                return;

            if (!servicesByPlace.TryGetValue(place.RawId, out var services))
                servicesByPlace[place.RawId] = services = new(StringComparer.Ordinal);

            services.Add(service);
        }

        // A known counter is a useful broad answer to "shops". It does not
        // claim a particular item is stocked; the briefing makes that narrower
        // assertion only when a current shopping-list line matches it.
        foreach (var terminal in uex.KnownTerminals())
            Add(terminal, "shop");

        foreach (var terminal in feeds.FuelPrices.Select(fuel => fuel.Terminal))
            Add(terminal, "refuel");

        foreach (var place in feeds.PlaceDirectory.Where(place => place.Clinic is true))
            Add(place.Name, "clinic");

        return servicesByPlace
            .OrderBy(entry => entry.Key, StringComparer.Ordinal)
            .Select(entry => new MapServicePlace(entry.Key, [.. entry.Value.OrderBy(service => service)]))
            .ToList();
    }

    static GameInstall? ResolveInstall(string[] args, IConfiguration configuration)
    {
        var index = Array.IndexOf(args, "--path");
        if (index >= 0 && index + 1 < args.Length)
            return GameInstallLocator.FromPath(args[index + 1]);

        var configured = configuration["InstallPath"];
        if (!string.IsNullOrWhiteSpace(configured))
            return GameInstallLocator.FromPath(configured);

        // A folder the user pointed us at once beats any amount of guessing.
        if (InstallPathStore.Load() is { } remembered
            && GameInstallLocator.FromPath(remembered) is { } saved)
            return saved;

        return GameInstallLocator.Preferred();
    }

    /// <summary>
    /// A language's catalogue as the page is served it, or null for English.
    /// The desktop app reads its own words from the same file, so a language
    /// stays one file however many places show it.
    /// </summary>
    public static string? CatalogueText(string? code)
    {
        var clean = LanguageStore.Clean(code);
        return clean == LanguageStore.English ? null : ReadWebText($"locales/{clean}.json");
    }

    /// <summary>A file of the web UI as text, from whichever copy the page itself is served from.</summary>
    static string? ReadWebText(string relative)
    {
        var root = ResolveWebRoot();
        if (root is null)
            return EmbeddedWeb.ReadText(relative);

        var path = Path.Combine(root, relative);
        return File.Exists(path) ? File.ReadAllText(path) : null;
    }

    /// <summary>Finds the shared web/ directory whether running from source or published.</summary>
    static string? ResolveWebRoot()
    {
        var candidates = new[]
        {
            Path.Combine(AppContext.BaseDirectory, "web"),
            Path.Combine(Directory.GetCurrentDirectory(), "web"),
            Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "..", "web"))
        };

        return candidates.FirstOrDefault(Directory.Exists);
    }
}

/// <summary>Body of POST /api/uex/credentials. Empty values clear the store.</summary>
public sealed record UexCredentialsRequest(string? Token, string? Secret);

/// <summary>Body of POST /api/blueprints/mine: a recipe's output, and whether the pilot holds it.</summary>
public sealed record BlueprintMineRequest(string? Output, bool Owned);

/// <summary>Body of POST /api/logs/folders.</summary>
public sealed record LogFolderRequest(string? Path);

/// <summary>Body of POST /api/install/path. Empty clears the override.</summary>
public sealed record InstallPathRequest(string? Path);

/// <summary>Body of POST /api/jobs.</summary>
public sealed record JobRequest(
    string? Title,
    string? Kind,
    string? Source,
    List<JobItem>? Items,
    string? Destination = null,
    string? DestinationId = null);

/// <summary>Body of POST /api/jobs/{id}/edit: the title and every line, as rewritten.</summary>
public sealed record JobEditRequest(string? Title, List<JobItem>? Items);

/// <summary>Body of POST /api/jobs/{id}/got: the line, by name.</summary>
public sealed record JobLineRequest(string? Name);

/// <summary>
/// Body of POST /api/jobs/collect: one thing, and optionally the list to put
/// it on. With no list named it goes where <see cref="JobStore.Collect"/> says.
/// </summary>
public sealed record CollectRequest(string Name, double Needed, string? Unit = null, string? JobId = null, string? Store = null, string? StoreId = null);

/// <summary>Body of POST /api/jobs/{id}/store: the line, by name, and its store; no store clears it.</summary>
public sealed record StoreRequest(string? Name, string? Store, string? StoreId);

/// <summary>Body of POST /api/jobs/{id}/destination. Both null clears it.</summary>
public sealed record DestinationRequest(string? Place, string? PlaceId);

/// <summary>The clipboard reading a pilot has chosen to keep as a point of interest.</summary>
public sealed record ClipboardPinRequest(DateTimeOffset At, string? Label = null, string? Category = null);

/// <summary>The map's estimates for places the starmap does not put at one spot (1.4.64).</summary>
internal static class MapBands
{
    /// <summary>
    /// How far from the star a place lies, nearest and farthest, in metres:
    /// from every starmap entry of its name, else of its family, else the belt
    /// the resolver put it in ("Glaciem Ring"). Null when nothing says.
    /// </summary>
    public static double[]? Of(PlacesDigest digest, PlaceTotal place)
    {
        if (place.System is not { Length: > 0 } system) return null;
        var names = digest.Spread?.FirstOrDefault(d => string.Equals(d.Key, system, StringComparison.OrdinalIgnoreCase)).Value;
        if (names is not null)
        {
            var key = names.Keys.FirstOrDefault(k => string.Equals(k, place.Name, StringComparison.OrdinalIgnoreCase))
                ?? (CommunityData.Family(place.Name) is { } family ? names.Keys.FirstOrDefault(k => string.Equals(k, family, StringComparison.OrdinalIgnoreCase)) : null);
            if (key is not null) return names[key];
        }
        var band = digest.Bands.FirstOrDefault(b => string.Equals(b.Key, system, StringComparison.OrdinalIgnoreCase)).Value?
            .FirstOrDefault(b => b.Name is { } name && (string.Equals(name, place.Body, StringComparison.OrdinalIgnoreCase) || string.Equals(name, place.Name, StringComparison.OrdinalIgnoreCase)));
        return band is null ? null : [band.Inner, band.Outer];
    }
}

/// <summary>Which mark to make (1.4.63), by its voice id - <c>markmothership</c>; none is "mark here".</summary>
public sealed record MarkRequest(string? Id = null);

/// <summary>Which screenshot, and whether it is to be believed.</summary>
public sealed record ReadingDismissRequest(string Shot, bool Dismissed = true);

/// <summary>Which screenshot to put through the reader again.</summary>
public sealed record ReadingRereadRequest(string Shot);

/// <summary>A hand mark on a recon check: a typed price, "not on this kiosk", or neither to take it back.</summary>
public sealed record ReconMarkRequest(int TerminalId, string Commodity, bool Buying, double? Price, bool Missing);

/// <summary>Body of POST /api/mining/crack: the rock as the HUD scanned it, and the fit.</summary>
public sealed record MiningCrackRequest(double MassKg, double Resistance, double Instability, List<MiningHeadRequest>? Heads, string? Gadget, string? Ship = null);

/// <summary>A load to fit: crates by size, and the hull to draw it in, or none for the fleet answer alone.</summary>
public sealed record CargoFitRequest(string? Ship, Dictionary<int, int>? Crates);

/// <summary>One head of the fit: the laser's class and the module classes in its slots.</summary>
public sealed record MiningHeadRequest(string Laser, List<string>? Modules);

/// <summary>The pilot-owned details attached to an existing point of interest.</summary>
/// <param name="Note">Why the point was kept; null leaves the note as it is, blank clears it.</param>
/// <param name="System">The system the pilot says it is in; null or blank leaves the belief alone.</param>
public sealed record PinUpdateRequest(DateTimeOffset SourceAt, string? Label, string? Category, string? Note = null, string? System = null);

/// <summary>The current place joined onto the small set of decisions it enables.</summary>
public sealed record PilotBriefing(
    string? LocationId,
    string? Location,
    string? TripId,
    string? TripTitle,
    IReadOnlyList<BriefingStop> Stops,
    IReadOnlyList<BriefingShopping> Shopping,
    IReadOnlyList<BriefingTrade> Trade,
    IReadOnlyList<BriefingService> Services,
    IReadOnlyList<BriefingStash> Stash,
    BriefingFocus? Focus = null,
    IReadOnlyList<BriefingMining>? Mining = null,
    BriefingClaim? Claim = null);

/// <summary>
/// The work the retrieved ship implies, and the ship that implied it.
/// </summary>
/// <remarks>
/// The ship is carried alongside the answer because the page has to say why it
/// rearranged itself. A dashboard that quietly reorders on its own is one
/// people stop trusting; one that says "because you took the Hermes out" is one
/// they can correct.
/// </remarks>
public sealed record BriefingFocus(
    string Key, string Label, string Ship, string? Career, string? Role);

/// <summary>One place worth mining, as the deposit tables rank it.</summary>
/// <param name="Here">
/// Whether this is in the system the pilot is standing in. False means the
/// section fell back to the best anywhere, which the card says out loud.
/// </param>
public sealed record BriefingMining(
    string Place, string? System, decimal PerRock, double Ore, string? Best, bool Here);

/// <summary>
/// What losing this ship costs, for the pilot about to risk it.
/// </summary>
/// <remarks>
/// Reference data about the hull, never a claim in progress: Game.log records
/// no insurance claim at all, so this says what the game's own tables say a
/// claim takes and costs, and nothing about whether one is running.
/// </remarks>
public sealed record BriefingClaim(
    string Ship, decimal? ExpeditedCost, double? ExpeditedMinutes, double? StandardMinutes);

/// <summary>One place ranked by what its deposit tables are worth.</summary>
public sealed record MiningPlace(
    string Place, string? System, decimal PerRock, double Ore,
    MiningQuality? Quality, int Ores, int? Respawn, IReadOnlyList<MiningBest> Best);

/// <summary>The grade a place assays at, and whether it overrides the usual.</summary>
public sealed record MiningQuality(int Min, bool Local);

/// <summary>One of the best things a place has, and what a SCU of it fetches.</summary>
public sealed record MiningBest(string Resource, decimal Worth);

/// <summary>One outstanding flight-plan stop, in the order it will be flown.</summary>
/// <param name="Actions">
/// What is still to be done at this stop, so a card that keeps a landed stop
/// alive can say why it is keeping it.
/// </param>
public sealed record BriefingStop(
    string Id, string PlaceId, string Place, string? Note,
    IReadOnlyList<RunAction> Actions);

/// <summary>One missing shopping-list item stocked at the live place.</summary>
public sealed record BriefingShopping(
    string JobId, string JobTitle, string Name, double Needed, string Unit,
    string Terminal, decimal Price, string Kind);

/// <summary>A market lead, never a claim about cargo currently in the hold.</summary>
public sealed record BriefingTrade(
    string Commodity, decimal BuyHere, decimal SellThere, string SellTerminal, decimal MarginPerScu);

/// <summary>A service the installed data can identify, or explicitly cannot.</summary>
public sealed record BriefingService(string Name, string Status, bool DataEnabled);

/// <summary>One item last seen at the live place.</summary>
public sealed record BriefingStash(string Name, string Category, DateTimeOffset LastSeen);

/// <summary>One atlas place and the services the installed feeds can locate there.</summary>
public sealed record MapServicePlace(string PlaceId, IReadOnlyList<string> Services);


/// <summary>
/// Body of POST /api/wipe. A null date counts everything again, and
/// <paramref name="Covers"/> names what the wipe took - "money", "ships",
/// "inventory", "history" - with an empty list read as all of it.
/// </summary>
public sealed record WipeRequest(DateTimeOffset? At, string? Patch, List<string>? Covers);

/// <summary>Body of POST /api/trips.</summary>
public sealed record TripRequest(string? Title, List<TripStop>? Stops, PlannedShip? Ship = null);

/// <summary>
/// Body of POST /api/haul/plan/trip.
/// </summary>
/// <param name="PlanId">
/// The fingerprint of the run the page was showing when the button was
/// pressed. Omitted, the current run is committed unchecked - which is what
/// a caller that never rendered one wants.
/// </param>
public sealed record HaulTripRequest(string? PlanId);

/// <summary>Body of POST /api/haul/crew: a wingmate added, or changed when the id names one.</summary>
/// <param name="Hull">The game's class id for their usual ship.</param>
public sealed record CrewRequest(string? Id, string? Name, string? Hull);

/// <summary>Body of POST /api/haul/share[/trip]: the run the page showed, who is flying it, and whether contracts may be split.</summary>
public sealed record HaulShareRequest(string? PlanId, bool Split, List<ShareShipRequest>? Ships);

/// <summary>One ship on the run: <c>me</c> or a crew id, and where it is now - a place name, or empty for where the log puts the pilot.</summary>
public sealed record ShareShipRequest(string Id, string? Place);

/// <summary>Body of POST /api/trips/{id}/haul: the run the page showed, and the lines ticked in it.</summary>
public sealed record HaulMergeRequest(string? PlanId, List<HaulPickRef>? Picks);

/// <summary>One ticked line, by its stop's position in the run and its own position at that stop.</summary>
public sealed record HaulPickRef(int Stop, int Action);

/// <summary>Body of POST /api/trips/{id}/stops/{stopId}/actions.</summary>
public sealed record RunActionRequest(string? Kind, string? Text, decimal? Quantity, string? Unit, RunActionLink? Link = null);

/// <summary>Body of POST /api/trips/{id}/stops/{stopId}/actions/{actionId}/tweak: both figures, as they should now be.</summary>
public sealed record RunActionTweak(decimal? Quantity, decimal? Price);

/// <summary>Body of POST /api/map-notes.</summary>
public sealed record MapNoteRequest(
    string? PlaceId,
    string? Place,
    string? Title,
    string? Note,
    List<string>? Tags);

/// <summary>Body of PUT /api/servers/{shard}/note. Blank clears the note.</summary>
public sealed record ShardNoteRequest(string? Note);

/// <summary>Body of POST /api/garage/{class}/sheet: port id → class to fit there, null to empty the port.</summary>
public sealed record GarageSwapRequest(Dictionary<string, string?>? Swaps);

/// <summary>Body of POST and PUT /api/garage/builds. On PUT, null leaves a field alone.</summary>
public sealed record BuildRequest(string? ShipClass, string? Name, Dictionary<string, string?>? Swaps, string? Note);

/// <summary>Body of POST /api/garage/{class}/shop: the bench's swaps, and a title for the job.</summary>
/// <param name="OnlyIfExists">Reconcile a list the Garage already keeps; never start one. What a bench edit sends.</param>
public sealed record GarageShopRequest(Dictionary<string, string?>? Swaps, string? Title, bool? OnlyIfExists = null);

/// <summary>Body of PUT /api/servers/{shard}/favorite.</summary>
public sealed record ShardFavoriteRequest(bool Favorite);

/// <summary>Body of PUT /api/servers/{shard}/seen-name. This is the pilot's observation, not a CIG directory entry.</summary>
public sealed record ShardSeenNameRequest(string? Name);

/// <summary>Body of PUT /api/servers/{shard}/disposition. Only good, avoid, or blank are kept.</summary>
public sealed record ShardDispositionRequest(string? Disposition);

/// <summary>Body of POST /api/mining/log/{id}/submit.</summary>
public sealed record RefineryRequest(
    string? Place, string? Method, decimal? Cost, DateTimeOffset? ExpectedAt);

/// <summary>Body of POST /api/setups: which page, the name, and the page's settings as it keeps them.</summary>
public sealed record SetupRequest(string? Kind, string? Name, JsonElement Data);

/// <summary>Body of POST and PUT /api/kits.</summary>
public sealed record KitRequest(string? Name, IReadOnlyList<KitItem>? Items);

/// <summary>
/// Body of POST /api/export: what to share, and how far back.
/// </summary>
/// <remarks>
/// Every class is false unless asked for, even though the page's boxes start
/// ticked. The failure direction of a stale client or a typo has to be sharing
/// nothing rather than sharing everything.
/// </remarks>
public sealed record ExportRequest(
    bool Receipts = false,
    bool Blueprints = false,
    bool Authored = false,
    int? Days = null,
    bool Handle = true,
    string? Note = null,
    bool Points = false)
{
    public ExportChoice Choice() =>
        new(Receipts, Blueprints, Authored, Days ?? ExportBuilder.DefaultDays, Handle, Note, Points);
}

/// <summary>
/// Body of POST /api/imports: the file's text, as the picker read it.
/// </summary>
/// <remarks>
/// A JSON body rather than multipart. Nothing else in the app posts multipart,
/// FileReader hands back the string for nothing, and a body keeps the size check
/// a single question about how many bytes arrived.
/// </remarks>
public sealed record ImportRequest(string? Document, string? SourceName = null);

/// <summary>Body of POST /api/checklists.</summary>
public sealed record ChecklistRequest(string? Title);

/// <summary>A hull as Cargo fit packs it, wherever its grids were read.</summary>
/// <param name="Source">"install", "community", or null when no grid is known for it.</param>
public sealed record CargoHullView(string Class, string Name, double CargoScu, IReadOnlyList<CargoGrid> Grids, bool Spaceship, string? Source);

/// <summary>Body of POST /api/loot/farm: the names written on a list.</summary>
public sealed record FarmRequest(List<string?>? Names);

/// <summary>Body of POST /api/checklists/{id}/items.</summary>
public sealed record ChecklistItemRequest(
    string? Text,
    DateTimeOffset? DueAt,
    string? Note,
    List<ChecklistAttachment>? Attachments);

/// <summary>One line of the merged logbook timeline.</summary>
/// <param name="Subject">
/// The engine class the line is about, when it is about one item - a purchase
/// or a first sighting - so the page can open its Reference card. Null for a
/// session, a cargo trade or a contract, which have no card to open.
/// </param>
public sealed record LogbookLine(
    DateTimeOffset At, string Kind, string What, string Place, string Detail, decimal? Amount, string? Subject = null);

/// <summary>What a mining-run form posts.</summary>
public sealed record MiningRunEntry(
    string? Place, string? Resource, double Scu, int? Quality, decimal? Revenue, string? Note);

/// <summary>Compares an ore-and-place pair the way a reader would.</summary>
/// <remarks>
/// The two sources spell the same place differently in case alone often enough
/// that an ordinal match loses rows that plainly belong together.
/// </remarks>
/// <summary>
/// One deposit as the Mining page lists it, from either source or both.
/// </summary>
public sealed record MergedSpawn(
    string Resource, string? Deposit, double? MinPercent, double? MaxPercent, string Kind,
    string Location, string? System, string Group, double GroupChance, double Share,
    QualityBand? Quality, int? RespawnSeconds, string Source);

public static partial class SpawnMerge
{
    /// <summary>
    /// Joins what the install knows about a deposit to what the download knows.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Neither source is a superset. The download reaches further - 2,642 rows
    /// across 234 places against the install's 783 across 49 - and the install
    /// knows things the download never carried: how much of a rock each ore is,
    /// what quality it assays at, and how long the slot takes to refill.
    /// Choosing one threw the other away, so enabling the download silently
    /// lost every richness and quality figure on the page.
    /// </para>
    /// <para>
    /// Ore and place do not identify a deposit, which is the trap here. The same
    /// ore sits in different rocks at one place at wildly different
    /// concentrations: at Fuego, borase is 9.7-74.3% of a Borase (Ore) deposit
    /// and 2-5% of a Bexalite (Raw) one. Taking whichever came first stamped one
    /// of those onto the download's row - advertising a rich deposit at trace
    /// concentration - and then dropped the variants it had displaced, as though
    /// the pair were accounted for. Matching on the deposit instead is not open
    /// to us: the download names them in its own vocabulary ("Mineable Rock
    /// Asteroid Common"). So enrich only where there is nothing to choose
    /// between, and keep every variant whenever there is.
    /// </para>
    /// </remarks>
    public static List<MergedSpawn> Merge(
        IReadOnlyList<GameSpawn> install, IReadOnlyList<ResourceSpawn> dataset)
    {
        // Only the fields enrichment actually copies across. Install rows that
        // agree on all of them are interchangeable however many groups produced
        // them - an ore drawn from Cave Rich, Cave Medium and Cave Poor is one
        // deposit listed three times - and that is 542 of the 608 pairs.
        static (string?, double?, double?, QualityBand?, int?) Copied(GameSpawn s) =>
            (s.Deposit, s.MinPercent, s.MaxPercent, s.Quality, s.RespawnSeconds);

        static MergedSpawn FromInstall(GameSpawn s) => new(
            s.Resource, s.Deposit, s.MinPercent, s.MaxPercent, s.Kind, s.Location, s.System,
            s.Group, s.GroupChance, s.Share, s.Quality, s.RespawnSeconds, "install");

        if (dataset.Count == 0) return [.. install.Select(FromInstall)];

        var byPair = install
            .GroupBy(s => (s.Resource, s.Location), ResourcePlaceComparer.Instance)
            .ToDictionary(g => g.Key, g => g.ToList(), ResourcePlaceComparer.Instance);

        var covered = new HashSet<GameSpawn>();
        var merged = new List<MergedSpawn>(dataset.Count);

        foreach (var s in dataset)
        {
            GameSpawn? extra = null;
            if (byPair.TryGetValue((s.Resource, s.Location), out var variants)
                && variants.Select(Copied).Distinct().Count() == 1)
            {
                extra = variants[0];
                foreach (var variant in variants) covered.Add(variant);
            }

            merged.Add(new MergedSpawn(
                s.Resource, s.Deposit ?? extra?.Deposit, extra?.MinPercent, extra?.MaxPercent,
                s.Kind, s.Location, s.System, s.Group, s.GroupChance, s.Share,
                extra?.Quality, extra?.RespawnSeconds, extra is not null ? "both" : "dataset"));
        }

        // Rows the download does not have, and variants it could not be joined
        // to, are kept rather than dropped: the point of merging is that neither
        // side is complete.
        merged.AddRange(install.Where(s => !covered.Contains(s)).Select(FromInstall));
        return merged;
    }
}

public sealed class ResourcePlaceComparer : IEqualityComparer<(string Resource, string Location)>
{
    public static readonly ResourcePlaceComparer Instance = new();

    public bool Equals((string Resource, string Location) a, (string Resource, string Location) b) =>
        Ore(a.Resource) == Ore(b.Resource)
        && string.Equals(a.Location, b.Location, StringComparison.OrdinalIgnoreCase);

    public int GetHashCode((string Resource, string Location) key) =>
        HashCode.Combine(Ore(key.Resource), key.Location.ToLowerInvariant());

    /// <summary>
    /// One ore, however the two sources choose to name it.
    /// </summary>
    /// <remarks>
    /// The install writes "Copper Ore" and prefixes some with how they are
    /// mined - "GroundVehicle Beradom" - where the download writes plain
    /// "Copper". Matching on the raw strings joined 164 rows; on these it joins
    /// far more, and the ones left over are genuinely different ores rather than
    /// the same ore spelled differently. Spelling itself is left alone: the
    /// install says Aluminium and the download says Aluminum, and quietly
    /// treating those as one would be a guess rather than a normalisation.
    /// </remarks>
    private static string Ore(string name)
    {
        var trimmed = name.Trim();

        foreach (var prefix in new[] { "GroundVehicle ", "FPS ", "ShipMining " })
        {
            if (trimmed.StartsWith(prefix, StringComparison.OrdinalIgnoreCase))
                trimmed = trimmed[prefix.Length..];
        }

        if (trimmed.EndsWith(" Ore", StringComparison.OrdinalIgnoreCase))
            trimmed = trimmed[..^4];

        return trimmed.Trim().ToLowerInvariant();
    }
}    /// <summary>
    /// Where to go, rather than what to shoot. Each place is worth the sum of
    /// what spawns there: every deposit's share of the place times what a SCU
    /// of that rock sells for. Ranked, so the question has an answer rather
    /// than a table to read down.
    /// </summary>
    /// <remarks>
    /// Shared with the Now page's mining focus, which asks this same question
    /// narrowed to the system the pilot is standing in. Two rankings drifting
    /// apart would have the briefing recommending a place the Mining page does
    /// not rate, which is the kind of disagreement nobody reports and everybody
    /// stops trusting.
    /// </remarks>
    /// <summary>A gun's fire modes with the figures the Armoury derives from them, as the page reads them.</summary>
