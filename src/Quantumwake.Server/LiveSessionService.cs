using Microsoft.AspNetCore.SignalR;
using Quantumwake.Core.Events;
using Quantumwake.Core.GameData;
using Quantumwake.Core.Logging;
using Quantumwake.Core.State;
using Quantumwake.Data;
using System.Text.RegularExpressions;

namespace Quantumwake.Server;

/// <summary>The live "where am I right now" snapshot pushed to clients.</summary>
public sealed record NowState
{
    public bool Connected { get; init; }
    public bool InGame { get; init; }
    public string? GameRules { get; init; }
    public string? Handle { get; init; }
    public string? GameVersion { get; init; }

    public string? Location { get; init; }
    public string? LocationBody { get; init; }
    public string? LocationSystem { get; init; }
    public string? LocationId { get; init; }
    public string Confidence { get; init; } = "None";

    /// <summary>
    /// The one answer to "where is the pilot" (1.4.74): the game's place while
    /// a frame is fresh, else the log's with its confidence. This is what a
    /// page shows; the Location fields above are the log's alone, kept for
    /// what needs its place id. Null when neither knows, and in the main menu
    /// or a loading screen.
    /// </summary>
    public NowWhere? Where { get; init; }

    /// <summary>
    /// The one answer to "closed, menu, loading or playing" (1.4.74), from
    /// <see cref="GameStateNow"/>; null where nothing was asked, which is not
    /// closed. <see cref="InGame"/> is the log's gamerules alone.
    /// </summary>
    public string? GameState { get; init; }

    public bool Travelling { get; init; }
    public string? TravellingTo { get; init; }
    public string? TravellingToId { get; init; }

    public string? Ship { get; init; }

    /// <summary>
    /// The ship came from the game's telemetry (1.2.76): the one the pilot is
    /// sitting in now, rather than the log's last one retrieved.
    /// </summary>
    public bool ShipFromGame { get; init; }

    /// <summary>The seat's role from telemetry - "pilot", "gunner", "crew" - or null.</summary>
    public string? ShipRole { get; init; }

    /// <summary>
    /// The ship's record, display name, maker and picture from the game files
    /// (1.4.11), for the Now headline; null when the ship text resolves to no
    /// vehicle the files know and the stream names no maker.
    /// </summary>
    public NowShip? ShipFacts { get; init; }

    /// <summary>
    /// The air the game reports around the pilot and whether the worn suit
    /// copes (1.2.78); null without fresh telemetry.
    /// </summary>
    public EnvironmentNow? Environment { get; init; }

    /// <summary>
    /// The ship and body the pilot is in, from fresh telemetry (1.2.95):
    /// fuel, warning lights, guns, health, nutrition. Null without a frame.
    /// </summary>
    public SeatNow? Seat { get; init; }

    /// <summary>
    /// What the pilot is doing, from fresh telemetry (1.4.4): flight, combat,
    /// mining, salvage, scan, ground or foot - the same reading the deck's
    /// Follow Me keys and the Actions tab follow. Null without a frame.
    /// </summary>
    public string? Situation { get; init; }

    /// <summary>Place, law, crime stat and tracked contract as 5.0's telemetry states them (1.4.4); null without.</summary>
    public GameSays? GameSays { get; init; }

    /// <summary>
    /// Main menu, loading or in game, the pause menu and the game mode, as 5.0
    /// states them (1.4.6); null without a fresh frame or from a stream with no
    /// game block, when the page goes by the log as before.
    /// </summary>
    public Quantumwake.Core.Telemetry.GamePhase? Game { get; init; }
    public DateTimeOffset? SessionStarted { get; init; }
    public int Incapacitations { get; init; }

    /// <summary>Deaths, detected from corpse item-recovery bursts.</summary>
    public int Deaths { get; init; }

    /// <summary>
    /// Deaths and downs with the stream's events set against the log's, and
    /// which said them: the figures a live page shows. The two counts above
    /// stay the log's own.
    /// </summary>
    public NowCasualties? Casualties { get; init; }

    /// <summary>Always zero on SC 4.9 and 4.10 - no event identifies a killer any more.</summary>
    public int Kills { get; init; }

    public IReadOnlyList<TimelineEntry> RecentEvents { get; init; } = [];

    /// <summary>
    /// Everyone the party channel has named this session, most recent first.
    /// </summary>
    /// <remarks>
    /// Not a roster, and the view must not present it as one. A party member who
    /// was already online when you grouped up and never dropped produces no
    /// toast at all, so this is a floor: everyone here was mentioned, and being
    /// absent from it means nothing either way.
    /// </remarks>
    public IReadOnlyList<PartySighting> Party { get; init; } = [];

    /// <summary>True once a "Party Disbanded" toast has been seen this session.</summary>
    public bool PartyDisbanded { get; init; }

    /// <summary>The newest screenshot reading, or null when none has been taken.</summary>
    public NowScreen? Screen { get; init; }

    /// <summary>The newest kiosk visit the price book has, or null when no kiosk has been read.</summary>
    public NowPrices? Prices { get; init; }

    /// <summary>
    /// Hangar cargo transfers still loading, or done within the last
    /// <see cref="CargoTransferBook.Linger"/>, soonest end first. Empty when no
    /// screen has shown one.
    /// </summary>
    public IReadOnlyList<NowTransfer> Transfers { get; init; } = [];

    /// <summary>The price recon in progress, or null when none is.</summary>
    public NowRecon? Recon { get; init; }

    /// <summary>The trade run being flown, or null when none is.</summary>
    public NowRun? Run { get; init; }

    /// <summary>
    /// Contracts still open in this session, newest first.
    /// </summary>
    /// <remarks>
    /// This session only, and deliberately: /api/contracts reads the store, and
    /// the store gains a session on log rotation - so the contract being flown
    /// right now is the one thing that report cannot show. Filtered to the open
    /// ones and capped, because this rides a snapshot pushed every second and a
    /// history here would be a report inside a heartbeat.
    /// </remarks>
    public IReadOnlyList<NowContract> Contracts { get; init; } = [];

    /// <summary>What the kiosks recorded moving this session, or null when nothing has.</summary>
    public NowCargo? Cargo { get; init; }

    /// <summary>
    /// The shard the client is on, or null between placements. Not the region
    /// picked in the launcher: the name the matchmaker answered with.
    /// </summary>
    public string? Shard { get; init; }

    /// <summary>The shard as a pilot says it - "US East 150" - or null.</summary>
    public string? ShardShort { get; init; }

    /// <summary>
    /// What the pilot wrote about this shard last time, and whether they starred
    /// it. The reason the shard is on the Now page at all: the moment to decide
    /// whether to stay is the moment of landing on it.
    /// </summary>
    public string? ShardNote { get; init; }
    public bool ShardFavorite { get; init; }
    public string? ShardSeenName { get; init; }
    public string? ShardDisposition { get; init; }

    /// <summary>When the current placement happened, or null between placements.</summary>
    public DateTimeOffset? ShardSince { get; init; }

    /// <summary>How many times this install has been placed here before this stay.</summary>
    public int ShardVisitsBefore { get; init; }

    /// <summary>
    /// Whether the game is running, or null where nothing was asked (no
    /// Game.log to follow). A fresh frame counts as proof since 1.4.74.
    /// </summary>
    /// <remarks>
    /// Game.log outlives the game: it keeps the last session until the next
    /// launch rotates it, so a snapshot of it looks live for days. Before
    /// 0.20.31 the Now page's session clock counted up from that session's
    /// start for as long as the app ran.
    /// </remarks>
    public bool? GameRunning { get; init; }

    /// <summary>The newest line Game.log holds, so a closed session can say when it ended.</summary>
    public DateTimeOffset? LastSeen { get; init; }
}

/// <summary>One contract this session opened and has not closed.</summary>
/// <param name="Steps">
/// Journal objectives and how many of them finished. Zero steps means the
/// journal reported none, which is not the same as none remaining - so a view
/// showing "0 of 0" would be inventing progress, and must say the game was
/// quiet instead.
/// </param>
public sealed record NowContract(
    string Name,
    string Issuer,
    string? Type,
    string? Difficulty,
    int Steps,
    int StepsDone,
    DateTimeOffset Since,
    bool Hauling = false,
    string? Pickup = null,
    string? Delivery = null,
    string? Commodity = null,
    int Pickups = 0,
    int PickupsDone = 0,
    int Deliveries = 0,
    int DeliveriesDone = 0,
    int? EventPoints = null,
    string? Event = null,
    IReadOnlyList<string>? EventTracks = null)
{
    /// <summary>
    /// The contracts a session took and has not closed, newest first.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every <see cref="ContractRecord"/> comes from an objective marker, and
    /// the game creates objective markers for missions in the journal - so
    /// being here is what "taken" means. Open is then the outcome the logs
    /// never closed.
    /// </para>
    /// <para>
    /// Not <see cref="ContractRecord.Accepted"/>, which nothing sets: filtering
    /// on it returns an empty list for every session ever recorded. Found by
    /// running this page against a real install and getting no contracts out of
    /// a log carrying 24 acceptance toasts.
    /// </para>
    /// </remarks>
    public static IReadOnlyList<NowContract> OpenIn(SessionSummary summary, EventPay? events = null, Func<ContractRecord, string>? issuer = null) =>
        [.. summary.Contracts
            .Where(c => c.CompletedAt is null
                && c.Outcome is ContractOutcome.Unknown or ContractOutcome.InProgress)
            .OrderByDescending(c => c.FirstSeen)
            .Take(6)
            .Select(c =>
            {
                // Once per row: the pickup and the delivery come out of the
                // same split, and asking twice ran its regexes twice.
                var route = HaulingContract.RouteFromTitle(c.Title);

                return new NowContract(
                // The annotations come off the title here for the same reason
                // the logbook takes them off: a contract reads as its own name.
                ContractTags.Clean(c.Name),
                issuer?.Invoke(c) ?? c.Issuer,
                c.Type,
                c.Difficulty,
                c.Steps,
                c.StepsDone,
                c.FirstSeen,
                HaulingContract.IsHauling(c.Raw),
                route?.Pickup,
                route?.Delivery,
                HaulingContract.FromArchetype(c.Raw)?.Commodity,
                c.Pickups,
                c.PickupsDone,
                c.Deliveries,
                c.DeliveriesDone,
                events?.Pay(c.Raw)?.Points,
                events?.Pay(c.Raw)?.Event,
                events?.Pay(c.Raw)?.Tracks);
            })];
}

/// <summary>
/// The commodity counters' own account of this session.
/// </summary>
/// <remarks>
/// Not a manifest, and nothing built on it may be shown as one. Game.log never
/// states what is in a hold: these are buy and sell requests at a kiosk, so a
/// haul bought last session, transferred from another ship or blown out of the
/// back is invisible either way. Every figure here is a floor, over this
/// session alone.
/// </remarks>
public sealed record NowCargo(int BoughtScu, int SoldScu, NowKioskMove? Last)
{
    /// <summary>What the commodity counters moved this session, or null if none did.</summary>
    /// <param name="name">
    /// Resolves a logged resource id to the game's own word for it - see
    /// <see cref="LogLibrary.CommodityName"/>. Passed in rather than reached
    /// for so this stays a function of the session it is given.
    /// </param>
    /// <remarks>
    /// The last move is the newest by timestamp rather than the last in the
    /// list: the list is appended as events arrive, and the one thing this must
    /// not do is call an older receipt the current one.
    /// </remarks>
    public static NowCargo? From(SessionSummary summary, Func<string?, string?> name)
    {
        if (summary.Trades.Count == 0) return null;

        var last = summary.Trades.MaxBy(trade => trade.At)!;

        return new NowCargo(
            summary.Trades.Where(t => !t.IsSell).Sum(t => t.Quantity),
            summary.Trades.Where(t => t.IsSell).Sum(t => t.Quantity),
            new NowKioskMove(last.At, last.Shop, last.IsSell, last.Quantity, last.Amount, name(last.ResourceId)));
    }
}

/// <summary>The last thing a commodity counter was asked to move.</summary>
/// <param name="Commodity">
/// The resolved name, or null when the id names nothing the install or the
/// dataset knows - see <see cref="LogLibrary.CommodityName"/>. Never the raw
/// id: an unresolved id shown as a name is a cargo nobody carried.
/// </param>
public sealed record NowKioskMove(
    DateTimeOffset At, string Shop, bool Sell, int Scu, decimal Amount, string? Commodity);

/// <summary>The newest screenshot reading, for the Now card and the widget.</summary>
/// <remarks>
/// Without the frame's own text, deliberately. This rides a snapshot pushed
/// every second to every client, and seventy lines of OCR per push is a great
/// deal of nothing. The full reading is a fetch away on the settings page.
/// </remarks>
/// <summary>
/// The kiosk visit the price book heard last: where, when, and how many
/// prices it took on each tab - what tells a pilot at the kiosk that the app
/// got the numbers.
/// </summary>
/// <param name="Place">Where the pilot stood; null when the logs cannot say.</param>
/// <param name="Commodities">Every commodity priced on the visit, either tab.</param>
/// <summary>One hangar cargo transfer's clock, for the Now card and the MFD.</summary>
/// <param name="Left">
/// Seconds to go when this snapshot was made, never below zero. Sent beside
/// <paramref name="EndsAt"/> so a page on another device counts down from the
/// server's word rather than from its own clock, which may not agree.
/// </param>
/// <param name="Reads">Frames that read the clock: one is a single OCR read.</param>
/// <param name="Commodity">What the counter sold, when a purchase in the log lines up with the clock; null otherwise.</param>
/// <param name="Scu">How much of it, with <paramref name="Commodity"/>.</param>
/// <param name="Sell">True when the trade that lines up was a sale - the hangar unloading rather than loading.</param>
public sealed record NowTransfer(
    DateTimeOffset EndsAt,
    int Left,
    bool Done,
    string? Ship,
    string? Place,
    string Source,
    DateTimeOffset ReadAt,
    int Reads,
    string? Commodity,
    int? Scu,
    bool? Sell)
{
    /// <summary>
    /// The trade that started a clock first read at <paramref name="firstReadAt"/>: the
    /// newest one in the quarter hour before it. The kiosk shows the clock
    /// seconds after the purchase (8 s on 15 Dec 2026); the Fleet Manager can
    /// be opened any time in the ten minutes after, so a frame read later than
    /// that names no cargo rather than borrowing the wrong one.
    /// </summary>
    public static CommodityTrade? TradeFor(DateTimeOffset firstReadAt, IReadOnlyList<CommodityTrade> trades) =>
        trades.Where(t => t.At <= firstReadAt + TimeSpan.FromMinutes(1) && t.At >= firstReadAt - TimeSpan.FromMinutes(15))
            .MaxBy(t => t.At);

    public static IReadOnlyList<NowTransfer> From(
        IReadOnlyList<CargoTransfer> current, DateTimeOffset now, IReadOnlyList<CommodityTrade> trades, Func<string?, string?> name) =>
        [.. current.Select(t =>
        {
            var trade = TradeFor(t.FirstReadAt, trades);
            var left = (int)Math.Ceiling(Math.Max(0, (t.EndsAt - now).TotalSeconds));
            return new NowTransfer(t.EndsAt, left, left == 0, t.Ship, t.Place, t.Source, t.ReadAt, t.Reads,
                trade is null ? null : name(trade.ResourceId), trade?.Quantity, trade?.IsSell);
        })];
}

public sealed record NowPrices(
    DateTimeOffset From,
    DateTimeOffset To,
    string? Place,
    int Buy,
    int Sell,
    IReadOnlyList<string> Commodities);

/// <summary>
/// Where the price recon stands, for the MFD and the feed: how much is ticked,
/// and which stop is next.
/// </summary>
/// <param name="Here">The stop the newest kiosk visit was at, when it is one of the recon's.</param>
public sealed record NowRecon(
    int Done,
    int Total,
    int Stops,
    int StopsDone,
    string? Next,
    string? Here,
    int HereDone,
    int HereTotal);

/// <summary>
/// The trade run being flown, for the MFD: the one thing to do next, and what
/// the run has made so far.
/// </summary>
/// <param name="Next"><c>buy</c>, <c>sell</c> or <c>done</c>.</param>
/// <param name="Kiosk">The kiosk to open there, so live reading takes its prices.</param>
/// <param name="To">On a buy, where the load is going.</param>
/// <param name="Lap">On a loop, the lap being flown; 0 on a run that ends.</param>
public sealed record NowRun(
    string Next,
    string? Commodity,
    string? Place,
    string? Kiosk,
    int Units,
    string? To,
    double Realized,
    int Delivered,
    int HopsLeft,
    int Lap = 0);

public sealed record NowScreen(
    string Shot,
    DateTimeOffset ShotAt,
    string Kind,
    string Summary,
    IReadOnlyList<ScreenCheck> Checks)
{
    /// <summary>How many checks the screen and the logs disagreed on.</summary>
    public int Differs => Checks.Count(c => c.Verdict == "differs");
}

/// <summary>The last thing the party channel said about one player.</summary>
/// <param name="Moment">
/// The <see cref="PartyMoment"/> name, lowercased for display.
/// </param>
public sealed record PartySighting(string Handle, string Moment, DateTimeOffset At);

/// <summary>SignalR hub clients subscribe to for live updates.</summary>
public sealed class LiveHub : Hub
{
}

/// <summary>
/// Tails the live Game.log and broadcasts state to connected clients.
/// </summary>
/// <remarks>
/// Keeps a <see cref="SessionBuilder"/> for the session in progress, so the Now
/// view and the historical views share exactly one aggregation implementation.
/// On log rotation the finished session is persisted and a fresh builder starts.
/// </remarks>
public sealed partial class LiveSessionService : BackgroundService
{
    private readonly IHubContext<LiveHub> _hub;
    private readonly LogLibrary _library;

    // What each contract pays into an event, rebuilt only when the game data
    // is: the stream asks on every frame, and the catalogue changes per patch.
    private (GameScenarioCatalogue Catalogue, EventPay Pay)? _eventPay;
    private readonly GameInstall? _install;
    private readonly ILogger<LiveSessionService> _logger;
    private readonly TripStore? _trips;
    private readonly Lock _gate = new();

    /// <summary>Ship classes streamed in lately, for naming an UNKNOWN target; memory only.</summary>
    private readonly NearbyHulls? _nearby;

    /// <summary>The voice and its switches, for the mission toasts said aloud; both null on a server with no voice.</summary>
    private readonly LiveScreenStore? _liveScreen;
    private readonly ICalloutVoice? _voice;
    private readonly MissionWatch _missions = new();

    private SessionBuilder _builder;
    private LogTailer? _tailer;
    private string? _currentShip;
    private readonly List<TimelineEntry> _recent = [];

    /// <summary>Where the player was last seen, so an arrival fires once.</summary>
    private string? _lastPlace;

    /// <summary>Mission ids the session holds open, refreshed with every snapshot.</summary>
    private IReadOnlySet<string> _openMissions = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// The missions the session being played has taken and not closed. Empty
    /// when no session is running, which is not the same as every contract
    /// having ended - so callers ask <see cref="NowState.InGame"/> first.
    /// </summary>
    public IReadOnlySet<string> OpenMissions
    {
        get { lock (_gate) return _openMissions; }
    }

    private readonly ScreenReadingStore? _screen;

    /// <summary>The game's telemetry, for the ship the pilot sits in; null on a server without it.</summary>
    private readonly TelemetryService? _telemetry;
    private readonly ScreenSettingsStore? _screenSettings;

    /// <summary>The pilot's server notes. Optional like the rest; absent means the Now card names the shard and nothing more.</summary>
    private readonly ShardNoteStore? _shards;

    /// <summary>
    /// Earlier visits to the shard the client is on, looked up once per
    /// placement. The library walks every stored session to answer, and the
    /// snapshot is rebuilt every second.
    /// </summary>
    private (string Shard, DateTimeOffset PlacedAt, int Visits)? _visitsBefore;

    /// <summary>The newest screenshot already accounted for.</summary>
    private string? _lastScreenShot;

    /// <summary>
    /// Disagreements worth announcing, oldest first.
    /// </summary>
    /// <remarks>
    /// Kept beside the session's own timeline rather than in it: a screenshot
    /// is not something that happened in the game, and it must not end up in
    /// a saved session's history.
    /// </remarks>
    private readonly List<TimelineEntry> _screenNotes = [];

    /// <summary>
    /// "Cargo transfer complete", one per transfer whose clock ran out while
    /// the app was running. One that ran out before it started is not news:
    /// the pilot was there, or was not, and either way it is over.
    /// </summary>
    private readonly List<TimelineEntry> _transferNotes = [];
    private readonly DateTimeOffset _startedAt = DateTimeOffset.Now;

    /// <summary>Ten minutes, five minutes and done, said aloud as the transfer clocks cross them.</summary>
    private readonly CargoTransferWatch _cargoWatch = new();

    /// <summary>One feed entry per kiosk visit, updated in place as its frames arrive.</summary>
    /// <remarks>
    /// Updated rather than added to: scrolling a kiosk's list is a new frame
    /// every second, and a toast apiece would bury the one that matters. The
    /// text is fixed when the visit is first heard, so the toast key does not
    /// move and the visit is announced once; the detail carries the count as
    /// it grows.
    /// </remarks>
    private readonly List<TimelineEntry> _priceNotes = [];
    private readonly ReconStore? _reconStore;
    private readonly TradeRunStore? _runs;
    private (long Book, int Run, int Recon, int Trades) _runVersion = (-1, -1, -1, -1);
    private NowRun? _run;

    /// <summary>One feed entry per delivery on the run being flown, updated as its boxes sell.</summary>
    private readonly SortedDictionary<int, TimelineEntry> _runNotes = [];
    private DateTimeOffset? _runNotesFor;
    private readonly UexData? _uex;
    private long _pricesVersion = -1;
    private NowPrices? _prices;
    private (long Book, int Task) _reconVersion = (-1, -1);
    private NowRecon? _recon;

    /// <summary>
    /// The process check, replaceable so a test does not depend on whether
    /// the machine running it has the game open.
    /// </summary>
    internal Func<bool> GameProcessRunning { get; init; } = GameProcess.IsRunning;

    /// <summary>
    /// How recently the log must have been written to for the game to count
    /// as running whatever the process check says. The check is unmeasured
    /// under Wine (docs/linux.md), and a pilot mid-flight told the game is
    /// closed is worse than a closed game shown live for two more minutes.
    /// </summary>
    private static readonly TimeSpan FreshLog = TimeSpan.FromMinutes(2);

    /// <summary>
    /// The process list is asked at most this often. A snapshot is built per
    /// event, and the opening read of a long Game.log is thousands of events.
    /// </summary>
    private const long ProcessCheckMs = 5000;

    private long? _processCheckedAt;
    private bool _processSeen;

    /// <param name="install">
    /// Defaulted so the container can still build this service on a machine
    /// where no install was found: the live tail has nothing to follow, and
    /// the rest of the app runs regardless.
    /// </param>
    /// <param name="trips">
    /// Optional, so the container can build this service before flight plans
    /// exist as a concept - the live tail works with or without one.
    /// </param>
    /// <param name="screen">
    /// What the screenshots said. Optional for the same reason as the rest:
    /// a server with no reader has none, and the Now card then stays hidden.
    /// </param>
    /// <param name="screenSettings">
    /// Whether the pilot has the screen panel switched on. Optional like the
    /// rest; absent means nothing is filtered, which is what the tests want.
    /// </param>
    /// <param name="shards">
    /// What the pilot wrote about servers. Optional like the rest; absent means
    /// the Now card names the shard and has nothing to add.
    /// </param>
    public LiveSessionService(
        IHubContext<LiveHub> hub,
        LogLibrary library,
        ILogger<LiveSessionService> logger,
        GameInstall? install = null,
        TripStore? trips = null,
        ScreenReadingStore? screen = null,
        ScreenSettingsStore? screenSettings = null,
        ShardNoteStore? shards = null,
        NearbyHulls? nearby = null,
        LiveScreenStore? liveScreen = null,
        ICalloutVoice? voice = null,
        TelemetryService? telemetry = null,
        ReconStore? recon = null,
        UexData? uex = null,
        TradeRunStore? runs = null)
    {
        _runs = runs;
        _reconStore = recon;
        _uex = uex;
        _telemetry = telemetry;
        _liveScreen = liveScreen;
        _voice = voice;
        _hub = hub;
        _library = library;
        _install = install;
        _logger = logger;
        _trips = trips;
        _screen = screen;
        _screenSettings = screenSettings;
        _shards = shards;
        _nearby = nearby;
        _builder = new SessionBuilder(install?.GameLogPath ?? "live");

        // Whatever was already read is not news. Seeding this here is what
        // stops the app announcing a week-old disagreement the moment it
        // starts, which is the same mistake the toast code guards against on
        // the other side of the wire.
        _lastScreenShot = screen?.Latest?.Shot;
    }

    /// <summary>Current snapshot, also served over REST for first paint.</summary>
    public NowState Current { get; private set; } = new();

    /// <summary>
    /// The session being played, as it stands. For the Servers list, which
    /// otherwise knows only the copy of Game.log summarised at the last scan.
    /// </summary>
    public SessionSummary LiveSummary
    {
        get { lock (_gate) return _builder.Build(); }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        if (_install is null || !_install.HasGameLog)
        {
            _logger.LogWarning("No Game.log found; live view disabled.");

            // The screen reader runs without a game log, and since the readings
            // moved onto this channel there is no client-side poll left to fall
            // back on - so without this the Now card and the reading log never
            // see a thing on an install the tail cannot follow. Connected stays
            // false: there is no game here, only screenshots.
            if (_screen is not null)
                await BroadcastScreenOnlyAsync(stoppingToken);

            return;
        }

        _tailer = new LogTailer(_install.GameLogPath);
        _tailer.EventParsed += OnEvent;
        if (_nearby is { } nearby) _tailer.LineRead += line => nearby.Line(line.Raw, line.Timestamp);
        _tailer.Rotated += OnRotated;
        _tailer.Faulted += e => _logger.LogDebug(e, "Transient read failure while tailing.");

        _tailer.Start(fromStart: true);
        _logger.LogInformation("Tailing {Path}", _install.GameLogPath);

        // Push a snapshot periodically so clients see the session clock advance
        // even during quiet stretches.
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));
        while (await WaitAsync(timer, stoppingToken))
            await BroadcastAsync();
    }

    private static async Task<bool> WaitAsync(PeriodicTimer timer, CancellationToken token)
    {
        try
        {
            return await timer.WaitForNextTickAsync(token);
        }
        catch (OperationCanceledException)
        {
            return false;
        }
    }

    internal void OnEvent(GameEvent ev)
    {
        lock (_gate)
        {
            _builder.Add(ev);

            // A mission toast said aloud, under the same switches as the
            // screen's callouts - the voice sits under reading the game, so
            // it speaks only while that is on. MissionWatch drops the toasts
            // the start-up read of the whole log replays.
            if (_voice is not null && _liveScreen is { } live && _missions.See(ev, DateTimeOffset.UtcNow) is { } said)
            {
                _logger.LogInformation("Mission callout: {Text}", said.Text);
                var now = live.Current;
                if (now.Enabled && now.Speaks(said.Kind)) _voice.Say(said.Text);
            }

            // Leaving a ship clears it; retrieval is tracked by the builder,
            // which is the only signal a ship swap produces on SC 4.9 and 4.10.
            if (ev is VehicleControlEvent { Change: SeatChange.Left })
                _currentShip = null;

            Current = Snapshot();

            // Landing somewhere crosses that stop off the tracked plan. The app
            // already knows where the player is standing, so asking them to
            // tick a box for it would be asking for data it holds. Fired on the
            // change, not on every event, so a long stay ticks once.
            if (Current.LocationId is { Length: > 0 } here && here != _lastPlace)
            {
                _lastPlace = here;
                _trips?.Arrived(here, Current.Location, _openMissions.Contains);
            }
        }
    }

    internal void OnRotated()
    {
        lock (_gate)
        {
            _logger.LogInformation("Game.log rotated; archiving session and restarting.");

            try
            {
                var finished = _builder.Build();
                if (finished.StartedAt != default)
                    _library.Store.Save(finished, $"live:{finished.EndedAt.Ticks}");
            }
            catch (Exception e)
            {
                _logger.LogWarning(e, "Could not archive the rotated session.");
            }

            _builder = new SessionBuilder(_install?.GameLogPath ?? "live");
            _currentShip = null;
            _recent.Clear();

            // The notes belong to the session that just ended. Left here they
            // would be the whole of the next session's feed, on top of a
            // timeline that correctly says nothing has happened yet.
            // _lastScreenShot is deliberately kept: the readings themselves did
            // not rotate, and clearing it would announce the newest one again.
            _screenNotes.Clear();
            _priceNotes.Clear();
            _runNotes.Clear();
        }

        // Outside the lock: a backup can take a second or two to parse, and the
        // Now page should not stall behind it.
        ReadRotatedBackups();
    }

    /// <summary>
    /// Reads the backup the game has just rotated the log into, so the session
    /// lands in the store under its own name.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every session read from <c>Game.log</c> shares one id, the file's name,
    /// so the archive above is only ever a placeholder: the next rotation
    /// overwrites it. Until 0.17.9 nothing read the backup while the app ran,
    /// and two relaunches in one sitting lost the session between them
    /// outright. On 2026-10-12 that was a whole evening of Discovery Month -
    /// 2,123 points the journal had and the app did not, and a tier already
    /// paid out still shown as not reached.
    /// </para>
    /// <para>
    /// The scan is the one startup runs, so the placeholder is replaced the
    /// same way it is on a cold start: the backup under its own id, the new
    /// <c>Game.log</c> under the shared one. It only runs when a backup is
    /// there to read. A rotation noticed before the game has finished moving
    /// the old log would otherwise re-read the new one over the placeholder
    /// and lose the session that way instead; left alone, the next rotation
    /// or the next start picks the backup up.
    /// </para>
    /// </remarks>
    private void ReadRotatedBackups()
    {
        if (_install is null) return;

        try
        {
            var unread = _install.BackupLogs()
                .Any(file => !_library.Store.IsCurrent(file, SessionStore.Fingerprint(new FileInfo(file))));

            if (!unread)
            {
                _logger.LogInformation("No new backup yet; the rotated session stays archived until the next scan.");
                return;
            }

            var parsed = _library.Scan(_install);
            _logger.LogInformation("Read {Parsed} log files after the rotation.", parsed);
        }
        catch (Exception e)
        {
            _logger.LogWarning(e, "Could not read the rotated backup; the next start will.");
        }
    }

    /// <summary>Builds a snapshot. Caller must hold the lock.</summary>
    internal NowState Snapshot()
    {
        var summary = _builder.Build();
        var location = _builder.Location;
        var frame = _telemetry?.Fresh();
        var game = GameShip(frame);

        _openMissions = summary.Contracts
            .Where(c => c.MissionId is { Length: > 0 } && c.CompletedAt is null
                && c.Outcome is ContractOutcome.Unknown or ContractOutcome.InProgress)
            .Select(c => c.MissionId!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        // Keep the tail of the timeline for the live feed.
        _recent.Clear();
        _recent.AddRange(summary.Timeline.TakeLast(40).Reverse());

        // Before the initializer, not inside it: ScreenNow is what appends a
        // disagreement to _screenNotes, and Feed() reads that list. Left to the
        // initializer's own order the note arrived one snapshot after the feed
        // it was written for - which the two-second tick hid, and which the
        // next reordering of these lines would not have.
        var screen = ScreenNow();
        var recon = ReconNow(summary);
        var prices = PricesNow(location.Current?.DisplayName, recon);
        var run = RunNow(summary);
        var transfers = TransfersNow(summary);

        // Looked up per snapshot rather than cached on the join: the pilot
        // may write the note *because* of what this stay is doing to them, and
        // the card should show it without waiting for the next placement.
        var shard = summary.CurrentShard;
        var shardNote = shard is null ? null : _shards?.Get(shard);

        // Keyed by the placement, not the shard: A, leave, A again is a second
        // visit, and a cache keyed by the shard would answer with the first
        // count. The stored history excludes this file; the stays this session
        // has already finished on the same shard are added here.
        var placedAt = shard is null ? default : summary.Shards[^1].JoinedAt;
        if (shard is not null && (_visitsBefore is null || _visitsBefore.Value.Shard != shard || _visitsBefore.Value.PlacedAt != placedAt))
        {
            var earlierThisSession = summary.Shards.Count(s => s.Shard == shard) - 1;
            _visitsBefore = (shard, placedAt, _library.ShardVisitsBefore(shard, summary) + earlierThisSession);
        }

        var travel = TelemetryQuantumLeg.Travel(
            location.IsTravelling, location.TravellingTo?.DisplayName, location.TravellingTo?.RawId, location.AsOf,
            driveSaid: frame?.Text("vehicle.state.quantum_travel.state") is not null, _telemetry?.QuantumLeg());

        // Decided here and nowhere else (1.4.74): the page used to weigh the
        // frame against the log once per surface, and the surfaces disagreed.
        var says = GameSays.From(frame, _telemetry?.Contract());
        var phase = Quantumwake.Core.Telemetry.GamePhase.Of(frame);
        var running = frame is not null || GameRunningNow(summary.EndedAt);

        return new NowState
        {
            Shard = shard,
            ShardShort = ShardName.TryParse(shard, out var shardName) ? shardName.Short : shard,
            ShardNote = shardNote?.Note,
            ShardSince = shard is null ? null : placedAt,
            ShardFavorite = shardNote?.Favorite ?? false,
            ShardSeenName = shardNote?.SeenName,
            ShardDisposition = shardNote?.Disposition,
            ShardVisitsBefore = shard is not null && _visitsBefore is { } seen && seen.Shard == shard ? seen.Visits : 0,
            Connected = true,
            InGame = location.InGame,
            GameRules = location.GameRules,
            Handle = summary.Handle,
            GameVersion = summary.GameVersion,
            Location = location.Current?.DisplayName,
            LocationBody = location.Current?.Body,
            LocationSystem = location.Current?.System,
            LocationId = location.Current?.RawId,
            Confidence = location.Confidence.ToString(),
            Where = NowWhere.Resolve(says, phase, location),
            GameState = GameStateNow.Resolve(running, frame is not null, phase, location.InGame),
            Travelling = travel.Travelling,
            TravellingTo = travel.To,
            TravellingToId = travel.ToId,
            Ship = game?.Name ?? _builder.CurrentShip ?? _currentShip ?? summary.PrimaryShip,
            ShipFromGame = game is not null,
            ShipRole = game?.Role,
            ShipFacts = NowShip.Of(game?.Name ?? _builder.CurrentShip ?? _currentShip ?? summary.PrimaryShip, frame,
                _library.GameCommodities.Vehicle, cls => _library.GameCommodities.Item(cls)?.Manufacturer),
            Environment = frame is null ? null : SuitCheck.Now(frame, SuitCheck.Worn(summary.Loadout,
                _library.GameCommodities.Armoury.Armour,
                _library.GameCommodities.Armoury.Climate ?? Quantumwake.Core.GameData.GameClimateData.Empty)),
            Seat = SeatNow.From(frame),
            Situation = StreamDeckSituation.Of(frame),
            GameSays = says,
            Game = phase,
            SessionStarted = summary.StartedAt == default ? null : summary.StartedAt,
            Incapacitations = summary.Incapacitations,
            Deaths = summary.Deaths,
            Casualties = _telemetry?.Casualties(summary)
                ?? new(NowTally.Of([], summary.Deaths), NowTally.Of([], summary.Incapacitations)),
            Kills = summary.Kills,
            RecentEvents = Feed(),
            Screen = screen,
            Prices = prices,
            Transfers = transfers,
            Recon = recon,
            Run = run,
            Contracts = NowContract.OpenIn(summary, EventsPaid(), _library.IssuerOf),
            Cargo = NowCargo.From(summary, _library.CommodityName),
            Party = ReadParty(summary.PartyNotes),
            PartyDisbanded = summary.PartyNotes.Count > 0
                && summary.PartyNotes[^1].Moment == PartyMoment.Disbanded,
            GameRunning = running,
            LastSeen = summary.EndedAt == default ? null : summary.EndedAt
        };
    }

    /// <summary>
    /// The ship the pilot sits in, from a fresh telemetry frame (1.2.76).
    /// </summary>
    /// <remarks>
    /// The log knows the ship last retrieved, which is not always the one
    /// flown: a second ship claimed, a friend's ship crewed. Telemetry names
    /// the seat's own vehicle. Its class name is the record name,
    /// <c>MISC_Hull_B</c>, which with underscores as spaces is the same
    /// "MISC Hull B" the log's maker-and-model makes, so the Reference link
    /// and the maker's logo work the same. On foot there is no vehicle in the
    /// frame, and the log's answer stands.
    /// </remarks>
    internal static (string Name, string? Role)? GameShip(Quantumwake.Core.Telemetry.TelemetryFrame? frame)
    {
        if (frame?.Text("vehicle.state.class_name") is not { Length: > 0 } className)
            return null;
        var role = frame.Text("actor.state.crew_role") is { } r && r != "UNSPECIFIED" ? r.ToLowerInvariant() : null;
        return (className.Replace('_', ' '), role);
    }

    /// <summary>The game's process, or a log written to in the last two minutes.</summary>
    private bool GameRunningNow(DateTimeOffset lastSeen)
    {
        var now = Environment.TickCount64;
        if (_processCheckedAt is not { } checkedAt || now - checkedAt >= ProcessCheckMs)
        {
            _processSeen = GameProcessRunning();
            _processCheckedAt = now;
        }

        return _processSeen
            || (lastSeen != default && DateTimeOffset.UtcNow - lastSeen < FreshLog);
    }

    /// <summary>
    /// The session's own timeline and the screen's notes, newest first.
    /// </summary>
    private EventPay EventsPaid()
    {
        var catalogue = _library.GameCommodities.Scenarios;
        if (_eventPay is not { } cached || !ReferenceEquals(cached.Catalogue, catalogue))
            _eventPay = cached = (catalogue, EventPay.For(catalogue));
        return cached.Pay;
    }

    /// <summary>
    /// The whole session's timeline, oldest first and named as the feed names
    /// it, for Tonight so far (1.4.38). The feed keeps the newest 40 lines;
    /// on the first real 5.0 evening (2026-12-19) the session had 53, and the
    /// 13 it dropped ran from 21:19 to 22:36, the first purchase among them.
    /// </summary>
    public IReadOnlyList<TimelineEntry> Evening()
    {
        SessionSummary summary;
        lock (_gate) summary = _builder.Build();
        return [.. summary.Timeline.Select(Named).Select(Plain)];
    }

    private IReadOnlyList<TimelineEntry> Feed() =>
        [.. _recent.Concat(_screenNotes).Concat(_priceNotes).Concat(_runNotes.Values).Concat(_transferNotes)
            .OrderByDescending(entry => entry.At)
            .Take(40)
            .Select(Named)
            .Select(Plain)];

    /// <summary>Puts an item's name into a sentence written before it was known.</summary>
    /// <remarks>
    /// Done when the feed is served rather than when it is stored, because the
    /// name comes from catalogues in the install that the parser cannot see -
    /// and because a pilot who installs a later patch, or the app that learns a
    /// name it did not have, should get the better sentence without every old
    /// session having to be read again.
    /// </remarks>
    private TimelineEntry Named(TimelineEntry entry)
    {
        entry = ShopNamed(entry, _library.ShopLabel);
        entry = VehicleNamed(entry, ShipName);

        if (entry.Subject is not { Length: > 0 } itemClass) return entry;

        var name = _library.ItemName(itemClass);

        return name == itemClass
            ? entry
            : entry with { Text = entry.Text.Replace(itemClass, name, StringComparison.Ordinal) };
    }

    /// <summary>A ship's name for its class, the way the Reference pages find it; null when nothing knows it.</summary>
    private string? ShipName(string vehicleClass) => ShipName(_library, vehicleClass);

    /// <inheritdoc cref="ShipName(string)"/>
    internal static string? ShipName(LogLibrary library, string vehicleClass) =>
        library.GameCommodities.Vehicle(vehicleClass)?.Name is { Length: > 0 } name && !name.StartsWith('@') ? name
        : library.Community.Ships.TryGetValue(vehicleClass, out var ship) ? ship.Name
        : null;

    /// <summary>The vehicle's entity number the game appends to its class - <c>_9000000001</c>.</summary>
    [GeneratedRegex(@"_\d{6,}$")]
    private static partial Regex EntityNumberRegex();

    /// <summary>
    /// Puts a ship's name where a destruction line has the game's entity name
    /// (1.2.91): "ANVL_Hornet_F7C_Mk2_9000000001 destroyed" becomes "Hornet
    /// F7C Mk II destroyed".
    /// </summary>
    /// <remarks>
    /// The log names the vehicle entity - class and instance number - and the
    /// builder wrote it into the sentence as it came, so the Now page's recent
    /// events read like a parser leaking. Named here, at serving, for the same
    /// reason as items: the catalogue is the install's, not the parser's. A
    /// class nothing names still loses its number and underscores.
    /// </remarks>
    internal static TimelineEntry VehicleNamed(TimelineEntry entry, Func<string, string?> shipName)
    {
        if (entry.Kind != "vehicle-destroyed") return entry;
        var cut = entry.Text.LastIndexOf(' ');
        if (cut <= 0) return entry;
        var (entity, verb) = (entry.Text[..cut], entry.Text[cut..]);
        if (!entity.Contains('_')) return entry;

        var vehicleClass = EntityNumberRegex().Replace(entity, "");
        var name = shipName(vehicleClass) ?? vehicleClass.Replace('_', ' ');
        return entry with { Text = name + verb };
    }

    /// <summary>Puts the shop's name where a purchase or trade line has its id.</summary>
    /// <remarks>
    /// The builder writes "977 aUEC · Pyro RStop stall med 001 rund weaponsmith",
    /// the id with its underscores spaced out, and until now the feed served it
    /// that way for every shop - even Casaba, which the Ledger has always named.
    /// </remarks>
    internal static TimelineEntry ShopNamed(TimelineEntry entry, Func<string, string> shopLabel)
    {
        if (entry.Kind is not ("bought" or "sold") || entry.Detail is not { } detail)
            return entry;

        var cut = detail.LastIndexOf(" · ", StringComparison.Ordinal);
        if (cut < 0)
            return entry;

        var shop = detail[(cut + 3)..];
        var label = shopLabel(shop);

        return label == shop ? entry : entry with { Detail = detail[..(cut + 3)] + label };
    }

    /// <summary>
    /// The game's own emphasis markup, which belongs to its HUD and not to ours.
    /// </summary>
    /// <remarks>
    /// Contract notifications arrive wrapped in it - "Gabriel Lassort
    /// Elimination &lt;EM4&gt;[100 Rep] [BP]*&lt;/EM4&gt;" - and the tags are
    /// meaningless anywhere the game is not doing the drawing.
    /// </remarks>
    [GeneratedRegex(@"</?EM\d*>", RegexOptions.IgnoreCase)]
    private static partial Regex EmphasisRegex();

    /// <summary>Strips the game's markup from a feed entry.</summary>
    /// <remarks>
    /// Here rather than in each page that shows a feed. The dashboard had been
    /// doing it in the browser since the tags first appeared, and the in-game
    /// HUD - the one place the pilot cannot look away from - had not, so it
    /// printed the tags. Anything served this text gets it clean now, and the
    /// page's own guard can stay as a guard.
    /// </remarks>
    internal static TimelineEntry Plain(TimelineEntry entry)
    {
        var text = Tidy(entry.Text);
        var detail = entry.Detail is null ? null : Tidy(entry.Detail);

        return text == entry.Text && detail == entry.Detail
            ? entry
            : entry with { Text = text, Detail = detail };
    }

    /// <summary>
    /// Removing a tag can leave two spaces where one word met another, so the
    /// gap is closed rather than left for the reader to notice.
    /// </summary>
    private static string Tidy(string text) =>
        EmphasisRegex().Replace(text, "").Replace("  ", " ").Trim();

    /// <summary>
    /// The newest reading, and a note when it is the first sight of one that
    /// disagrees with the logs.
    /// </summary>
    /// <remarks>
    /// Only disagreements are announced. A pilot photographing a loadout takes
    /// several frames in a row, and a toast apiece would teach them to ignore
    /// the toasts - which is the one thing a notification cannot afford. A
    /// reading that agrees updates the card and says nothing.
    /// </remarks>
    private NowScreen? ScreenNow()
    {
        // Enforced here and not only on the page, for the same reason the scan
        // and clipboard endpoints enforce it: a panel that has been switched
        // off should be switched off however the reading arrives. Without it
        // the last screenshot read before the switch stays on the Now card and
        // in the widget for good.
        if (_screenSettings is not null && _screenSettings.Current.Mode != ScreenMode.Screenshots)
            return null;

        if (_screen?.Latest is not { } latest) return null;

        if (!string.Equals(latest.Shot, _lastScreenShot, StringComparison.OrdinalIgnoreCase))
        {
            _lastScreenShot = latest.Shot;

            if (latest.Checks.FirstOrDefault(check => check.Verdict == "differs") is { } differs)
            {
                _screenNotes.Add(new TimelineEntry(
                    latest.ShotAt,
                    "screen-differs",
                    $"{differs.Subject}: {differs.Claim}",
                    differs.Note ?? differs.Belief));

                if (_screenNotes.Count > 10) _screenNotes.RemoveAt(0);
            }
        }

        return new NowScreen(latest.Shot, latest.ShotAt, latest.Kind.ToString(), latest.Summary, latest.Checks);
    }

    /// <summary>
    /// The cargo transfers a screen has timed, and a feed entry for each one
    /// that finishes while the app is watching.
    /// </summary>
    private IReadOnlyList<NowTransfer> TransfersNow(SessionSummary summary)
    {
        if (_screen?.Transfers is not { } book) return [];

        var now = DateTimeOffset.Now;

        // A trade the kiosk gave an estimate for starts its clock when the
        // log writes it, whether or not the confirmation then reads: on
        // 15 Dec 2026 Windows' engine read none of the three.
        foreach (var trade in summary.Trades.Where(t => t.At >= now - TimeSpan.FromMinutes(30)))
            book.Start(trade.At, trade.IsSell);

        var current = book.Current(now);

        // Watched on every snapshot, voice or not, so switching the voice on
        // mid-load does not read the marks already passed as just crossed.
        // Under the same switches as every callout: the clock comes from
        // reading the screen, and the voice speaks while that is on.
        foreach (var call in _cargoWatch.See(current, now))
        {
            _logger.LogInformation("Cargo callout: {Text}", call.Text);
            if (_voice is not null && _liveScreen?.Current is { Enabled: true } live && live.Speaks(call.Kind))
                _voice.Say(call.Text);
        }

        foreach (var t in current)
        {
            if (t.EndsAt > now || t.EndsAt < _startedAt) continue;
            if (_transferNotes.Any(n => n.At == t.EndsAt)) continue;

            var where = string.Join(" · ", new[] { t.Ship, t.Place }.Where(part => !string.IsNullOrWhiteSpace(part)));
            _transferNotes.Add(new TimelineEntry(t.EndsAt, "cargo-ready", "Cargo transfer complete",
                where.Length > 0 ? where : "by the clock the screen showed"));
            if (_transferNotes.Count > 10) _transferNotes.RemoveAt(0);
        }

        return NowTransfer.From(current, now, summary.Trades, _library.CommodityName);
    }

    /// <summary>
    /// The newest kiosk visit in the price book, and a feed entry for it when
    /// it is happening now.
    /// </summary>
    /// <remarks>
    /// A visit is the newest run of frames no more than
    /// <see cref="KioskMarket.VisitGap"/> apart. The place is where the pilot
    /// is now when the visit is fresh - the live session knows that before
    /// the library does - and the logs' word at the time otherwise. Only a
    /// fresh visit goes in the feed: one from last week found on start-up is
    /// not news, and the Routes page lists it anyway.
    /// </remarks>
    private NowPrices? PricesNow(string? here, NowRecon? recon = null)
    {
        if (_screen?.Prices is not { } book) return null;
        if (book.Version == _pricesVersion) return _prices;
        _pricesVersion = book.Version;

        var frames = book.Frames();
        if (frames.Count == 0) return _prices = null;

        var visit = new List<KioskPriceFrame> { frames[0] };
        var from = frames[0].At;
        foreach (var f in frames.Skip(1))
        {
            if (from - f.Last > KioskMarket.VisitGap) break;
            visit.Add(f);
            if (f.At < from) from = f.At;
        }
        var to = visit.Max(f => f.Last);

        var fresh = DateTimeOffset.Now - to <= TimeSpan.FromMinutes(10);
        var place = fresh && _prices is { } before && before.From == from && before.Place is not null ? before.Place
            : fresh && here is not null ? here
            : new LibraryBeliefs(_library, acrossWipes: true).WhereAt(from)?.Name;

        int Count(bool buying) => visit.Where(f => f.Buying == buying)
            .SelectMany(f => f.Rows).Select(r => r.Commodity.ToLowerInvariant()).Distinct().Count();
        var commodities = visit.SelectMany(f => f.Rows).Select(r => r.Commodity)
            .Distinct(StringComparer.OrdinalIgnoreCase).Order(StringComparer.OrdinalIgnoreCase).ToList();

        _prices = new NowPrices(from, to, place, Count(true), Count(false), commodities);

        if (fresh)
        {
            var detail = string.Join(" · ", new[]
            {
                _prices.Sell > 0 ? $"{_prices.Sell} sell price{(_prices.Sell == 1 ? "" : "s")}" : null,
                _prices.Buy > 0 ? $"{_prices.Buy} buy price{(_prices.Buy == 1 ? "" : "s")}" : null,
                string.Join(", ", commodities.Take(8)) + (commodities.Count > 8 ? $" and {commodities.Count - 8} more" : ""),
                // The recon's word on this stop, so a pilot at the kiosk sees
                // the list tick without leaving the game.
                recon is { Here: { } stop } && place is not null
                    && string.Equals(stop, place, StringComparison.OrdinalIgnoreCase)
                    ? $"recon {recon.HereDone} of {recon.HereTotal} here"
                      + (recon.HereDone >= recon.HereTotal && recon.Next is { } next ? $", next {next}" : "")
                    : null,
            }.Where(p => !string.IsNullOrEmpty(p)));

            var at = _priceNotes.FindIndex(n => n.At == from);
            var text = at >= 0 ? _priceNotes[at].Text
                : place is null ? "Kiosk prices read" : $"Kiosk prices read at {place}";
            var note = new TimelineEntry(from, "prices-read", text, detail);
            if (at >= 0) _priceNotes[at] = note;
            else
            {
                _priceNotes.Add(note);
                if (_priceNotes.Count > 10) _priceNotes.RemoveAt(0);
            }
        }

        return _prices;
    }

    /// <summary>
    /// The party channel's latest word on each player, shaped for the client.
    /// </summary>
    private static IReadOnlyList<PartySighting> ReadParty(IReadOnlyList<PartyNote> notes) =>
        [.. Party.Latest(notes)
            .Select(note => new PartySighting(
                note.Handle!,
                note.Moment.ToString().ToLowerInvariant(),
                note.At))];

    /// <summary>
    /// The recon's progress, rebuilt when the price book or the recon moves.
    /// </summary>
    /// <remarks>
    /// The live session places the frames this session read: the library has
    /// Game.log only as of its last scan, and a kiosk read since docking is
    /// newer than that. Caller holds the lock.
    /// </remarks>
    private NowRecon? ReconNow(SessionSummary? live)
    {
        if (_reconStore is null || _uex is null || _screen?.Prices is not { } book) return null;
        if (_reconStore.Current is not { } task) return _recon = null;
        var version = (book.Version, _reconStore.Version);
        if (version == _reconVersion) return _recon;
        _reconVersion = version;

        var beliefs = new LibraryBeliefs(_library, acrossWipes: true, live);
        var report = KioskMarket.Read(book.Frames(),
            at => beliefs.WhereAt(at) is { } where ? (where.Name, where.System) : null,
            _uex.TerminalFor, _uex.Market, visits: 5, terminalIdFor: _uex.TerminalIdFor);
        var status = KioskRecon.Status(task, report.Stations, _uex.TerminalIdFor);

        var newest = report.Visits.FirstOrDefault();
        var here = newest?.Place is { } place
            ? status.Stops.FirstOrDefault(s => string.Equals(s.KioskPlace, place, StringComparison.OrdinalIgnoreCase))
            : null;

        return _recon = new NowRecon(status.Done, status.Total, status.Stops.Count, status.StopsDone, status.Next,
            here?.KioskPlace, here?.Done ?? 0, here?.Checks.Count ?? 0);
    }

    /// <summary>
    /// The run being flown, rebuilt when a kiosk is read, a transaction is
    /// logged, or the run or recon changes. Caller holds the lock.
    /// </summary>
    /// <remarks>
    /// A delivery made in the last ten minutes goes in the feed - and so on the
    /// toast - with what it made and the next step, so a pilot standing at the
    /// counter sees the run move on without leaving the game. One entry a
    /// delivery: a hold sold box by box grows its detail, not the feed.
    /// </remarks>
    private NowRun? RunNow(SessionSummary summary)
    {
        if (_runs is null || _uex is null || _reconStore is null || _screen?.Prices is not { } book) return null;
        if (_runs.Current is null) return _run = null;
        var version = (book.Version, _runs.Version, _reconStore.Version, summary.Trades.Count);
        if (version == _runVersion) return _run;
        _runVersion = version;

        TradeRunStatus? status;
        try
        {
            status = TradeRunPicture.Status(_runs, _reconStore, _screen, _library, _uex, summary,
                TradeRunPicture.Book(_screen, _library, _uex, summary, visits: 5));
        }
        catch (Exception e) when (e is InvalidOperationException or ArgumentException)
        {
            _logger.LogWarning(e, "The trade run could not be read.");
            return _run;
        }
        if (status is null) return _run = null;

        if (_runNotesFor != status.Started)
        {
            _runNotes.Clear();
            _runNotesFor = status.Started;
        }

        var next = status.Next switch
        {
            { Kind: "buy" } n => $"next: buy {n.Units} SCU {n.Commodity} at {n.Place}" + (n.Kiosk is { } k ? $" ({k})" : ""),
            { Kind: "sell" } n => $"next: sell {n.Units} SCU {n.Commodity} at {n.Place}" + (n.Kiosk is { } k ? $" ({k})" : ""),
            _ => "run complete",
        };
        for (var i = 0; i < status.Delivered.Count; i++)
        {
            var d = status.Delivered[i];
            var known = _runNotes.TryGetValue(i, out var before);
            if (!known && DateTimeOffset.Now - d.At > TimeSpan.FromMinutes(10)) continue;
            var detail = string.Join(" · ", new[]
            {
                $"{d.Units} SCU for {d.Revenue:N0} aUEC",
                d.Profit is { } p ? $"{(p >= 0 ? "+" : "")}{p:N0} aUEC" : "bought before the run",
                i == status.Delivered.Count - 1 ? next : null,
            }.Where(x => x is not null));
            // The first sale's moment and the text stay put, so the toast is
            // raised once; the detail grows as the boxes sell.
            _runNotes[i] = new TimelineEntry(known ? before!.At : d.At, "run-step",
                known ? before!.Text : $"Delivered {d.Commodity}" + (d.To is { } to ? $" at {to}" : ""), detail);
        }

        var n0 = status.Next;
        return _run = new NowRun(n0.Kind, n0.Commodity, n0.Place, n0.Kiosk, n0.Units, n0.To,
            status.Realized, status.Delivered.Count, status.HopsLeft, status.Lap);
    }

    /// <summary>
    /// Pushes snapshots on an install with no Game.log, where the only thing
    /// that can change is what the pilot has shown the app.
    /// </summary>
    private async Task BroadcastScreenOnlyAsync(CancellationToken token)
    {
        using var timer = new PeriodicTimer(TimeSpan.FromSeconds(2));

        while (await WaitAsync(timer, token))
        {
            NowState snapshot;
            lock (_gate)
            {
                var screen = ScreenNow();
                var recon = ReconNow(null);
                var prices = PricesNow(null, recon);
                snapshot = Current = new NowState { Screen = screen, Prices = prices, Recon = recon, RecentEvents = Feed() };
            }

            await _hub.Clients.All.SendAsync("now", snapshot, token);
        }
    }

    private async Task BroadcastAsync()
    {
        NowState snapshot;
        lock (_gate)
        {
            snapshot = Current = Snapshot();
        }

        await _hub.Clients.All.SendAsync("now", snapshot);
    }

    public override async Task StopAsync(CancellationToken cancellationToken)
    {
        if (_tailer is not null)
            await _tailer.DisposeAsync();

        await base.StopAsync(cancellationToken);
    }
}
