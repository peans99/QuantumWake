using Quantumwake.Core.Logging;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>What the live reader is doing, for the page.</summary>
/// <param name="State">off, unavailable, waiting (no frame to take) or reading.</param>
/// <param name="Why">The reason behind off, unavailable or waiting, in a sentence.</param>
/// <param name="LastFrameAt">When a frame was last read.</param>
/// <param name="LastKind">What that frame was - Mining, Unknown, and so on.</param>
/// <param name="LastSummary">What it said.</param>
/// <param name="Frames">Frames read since the app started.</param>
/// <param name="Kept">Readings kept in the reading log since the app started - rock scans and screens, each renewal counted.</param>
/// <param name="LastReadMs">How long the engine took over the last frame.</param>
/// <param name="Combat">The target panel as the combat watch has it: the lock, whether it is a fight, what was said.</param>
/// <param name="LastPanelMs">How long the last close read of the target panel took.</param>
/// <param name="Fracture">The fracture HUD as the mining watch has it: the charge against its window, cracks, what was said.</param>
public sealed record LiveScreenStatus(
    string State,
    string? Why = null,
    DateTimeOffset? LastFrameAt = null,
    string? LastKind = null,
    string? LastSummary = null,
    int Frames = 0,
    int Kept = 0,
    long LastReadMs = 0,
    CombatPicture? Combat = null,
    long LastPanelMs = 0,
    MiningPicture? Fracture = null);

/// <summary>What <c>/api/live</c> says.</summary>
/// <param name="Voice">Whether callouts are spoken at all.</param>
/// <param name="VoiceCombat">Whether combat callouts are, under it.</param>
/// <param name="VoiceMining">Whether mining callouts are, under it.</param>
/// <param name="CanSpeak">Whether this copy has a voice at all - the Windows app does, the server alone does not.</param>
/// <param name="VoiceTrouble">Why the last callout was not heard, when it was not.</param>
/// <param name="VoiceMissions">Whether mission callouts are, under it.</param>
/// <param name="Callouts">Every sound the voice can make and whether it is on, for Settings → Callouts.</param>
/// <param name="KeepFights">Whether each fight is written to the combat log for the Sessions debrief.</param>
/// <param name="CatchStrayBars">Whether stray fracture bars are pictured (1.2.58).</param>
/// <param name="StrayPictures">How many windows have been pictured, of <see cref="StrayBarCatcher.MostKept"/>.</param>
/// <param name="StrayFolder">Where they are.</param>
/// <param name="Power">The power screen's pips for the MFD (1.3.53).</param>
public sealed record LiveScreenState(
    bool Available,
    string? Unavailable,
    bool Asked,
    bool Enabled,
    DateTimeOffset? AnsweredAt,
    bool Ask,
    LiveScreenStatus Status,
    bool Voice = false,
    bool CanSpeak = false,
    string? VoiceTrouble = null,
    bool VoiceCombat = true,
    bool VoiceMining = true,
    bool VoiceMissions = true,
    IReadOnlyList<CalloutSwitch>? Callouts = null,
    PingSettings? Pings = null,
    bool KeepFights = false,
    bool Targets = false,
    bool TargetsAnswered = false,
    bool CatchStrayBars = false,
    int StrayPictures = 0,
    string? StrayFolder = null,
    bool Telemetry = false,
    LivePower? Power = null,
    bool Playful = true);

/// <summary>
/// The game's power screen as the MFD's POWER page shows it (1.3.53): the
/// pips read off the screen through the pilot's mark for this ship.
/// </summary>
/// <param name="Ship">The ship's class name as telemetry gives it, or null when telemetry has none.</param>
/// <param name="ShipName">The ship's name, for the page.</param>
/// <param name="Marked">Whether this ship, or any ship, has a mark to read through.</param>
/// <param name="MarkedFor">Which mark is used: the ship's own, or <see cref="PowerMark.AnyShip"/>.</param>
/// <param name="Reading">The last good reading, kept through failed looks so the page can show its age.</param>
/// <param name="ReadAt">When it was read.</param>
/// <param name="Why">Why the latest look found nothing; null when it read.</param>
/// <param name="Marks">Every ship with a mark, for Settings.</param>
public sealed record LivePower(
    string? Ship = null, string? ShipName = null, bool Marked = false, string? MarkedFor = null,
    PowerReading? Reading = null, DateTimeOffset? ReadAt = null, string? Why = null, IReadOnlyList<string>? Marks = null);

/// <summary>The four corners of the power screen, posted to <c>/api/live/power/mark</c>.</summary>
/// <param name="Corners">Top-left, top-right, bottom-right, bottom-left, x,y in fractions of the frame.</param>
/// <param name="AnyShip">Mark it for every ship without a mark of its own rather than for the ship flown now.</param>
public sealed record PowerMarkBody(double[] Corners, bool AnyShip = false);

/// <summary>What marking said: the mark kept and what it read, or why it was refused.</summary>
public sealed record PowerMarkResult(bool Kept, string Ship, PowerReading? Reading, string? Why);

/// <summary>The target switch, posted to <c>/api/live/targets</c>.</summary>
public sealed record LiveTargets(bool On);

/// <summary>The stray bar pictures' switch, posted to <c>/api/live/strays</c>.</summary>
public sealed record LiveStrays(bool On);

/// <summary>The fight record's switch, posted to <c>/api/live/fights</c>.</summary>
public sealed record LiveFights(bool On);

/// <summary>What <c>/api/combat</c> says.</summary>
/// <param name="Keeping">Whether the record is on now.</param>
/// <param name="Any">Whether anything was ever kept - a session with no fights reads differently from a record never turned on.</param>
/// <param name="Fights">The fights in the window asked about, oldest first.</param>
public sealed record CombatRecord(bool Keeping, bool Any, IReadOnlyList<Fight> Fights);

/// <summary>How pings are read, for Mining → Radar.</summary>
/// <param name="Place">The pilot's choice: null for where the log puts them, "*" for every rock, or a place.</param>
/// <param name="Here">The place the log puts them at now, when it is one with a deposit table.</param>
/// <param name="Places">Every place with mineables, to pick from.</param>
/// <param name="Wanted">The rocks marked wanted, by the name the voice says.</param>
/// <param name="WantedOnly">Whether only those are said.</param>
public sealed record PingSettings(string? Place, string? Here, IReadOnlyList<PingPlaceName> Places, IReadOnlyList<string> Wanted, bool WantedOnly);

/// <summary>A place to pick, with its system and whether it is an asteroid field.</summary>
public sealed record PingPlaceName(string Name, string? System, bool Asteroids);

/// <summary>How pings are read, posted to <c>/api/live/ping</c>; anything left out stays as it was.</summary>
/// <param name="Place">"auto", "*" or a place's name.</param>
public sealed record LivePing(string? Place = null, IReadOnlyList<string>? Wanted = null, bool? WantedOnly = null);

/// <summary>One row of Settings → Callouts.</summary>
/// <param name="On">Its own switch; the voice and the group's switch still have to be on too.</param>
/// <param name="Voice">Which voice says its sample: the recorded pack's name, or "windows" for a sentence the pack lacks a word of.</param>
public sealed record CalloutSwitch(string Kind, string Group, string Name, string Sample, bool On, string? Voice);

/// <summary>The pilot's answer, posted to <c>/api/live</c>.</summary>
/// <param name="Targets">Whether targets are identified, when the question offered it; null leaves it as it was.</param>
public sealed record LiveAnswer(bool Enabled, bool? Targets = null);

/// <summary>The voice switch, posted to <c>/api/live/voice</c>.</summary>
/// <param name="Combat">The combat callouts' own switch; left as it was when not sent.</param>
/// <param name="Mining">The mining callouts' own switch; left as it was when not sent.</param>
/// <param name="Missions">The mission callouts' own switch; left as it was when not sent.</param>
/// <param name="Playful">Settings → Callouts → Playful lines (1.4.9); left as it was when not sent.</param>
public sealed record LiveVoice(bool Enabled, bool? Combat = null, bool? Mining = null, bool? Missions = null, bool? Playful = null);

/// <summary>One callout switched on or off, posted to <c>/api/live/callout</c>.</summary>
public sealed record LiveCallout(string Kind, bool On);

/// <summary>
/// Reads the game's screen while the pilot has said yes to it.
/// </summary>
/// <remarks>
/// <para>
/// Only while Star Citizen is the window in front: <see cref="IGameScreenCapture"/>
/// refuses otherwise, so alt-tabbing to the dashboard stops it without anything
/// being switched. The frame goes through exactly what a screenshot does - the
/// same engine, the same second looks, the same screen recognisers - and is
/// overwritten by the next, so nothing of the screen is kept on disk.
/// </para>
/// <para>
/// What is kept is what a screenshot would have been taken of: the mining
/// scan panel, one reading a rock (see <see cref="LiveRocks"/>), and since
/// 1.1.21 every other screen the screenshot reader knows, one reading a
/// screen (see <see cref="LiveScreens"/>) - so with reading on, Print Screen
/// is no longer needed for the fleet, the map, a kiosk or the apps. A frame of
/// nothing this app reads, or of a mobiGlas app it has no reader for, is shown
/// as the last thing seen and not stored.
/// </para>
/// <para>
/// The cockpit's target panel sets a faster pace. A fight changes by the
/// second and the whole frame takes about a second to read at 3440x1440, so
/// once the panel has been found the loop reads only its patch - about 130 ms
/// on the 2026-11-05 recording - every second, and the whole frame every
/// third second, for the lock label's colour and everything else. Out of a
/// fight it reads a whole frame every two seconds, as it always did. The
/// combat watch keeps the current lock and the last few callouts in memory,
/// and the voice, when switched on, says them. Only with the fight record
/// turned on (1.2.21) is any of it written down: each lock as it ends and
/// each fight callout, to <see cref="CombatLog"/>.
/// </para>
/// </remarks>
public sealed class LiveScreenService(
    LiveScreenStore settings,
    ScreenInsightService insight,
    ScreenReadingStore readings,
    ILogger<LiveScreenService> logger,
    IGameScreenCapture? capture = null,
    LiveFrameLog? frames = null,
    ICalloutVoice? voice = null,
    NearbyHulls? nearby = null,
    LiveSessionService? session = null,
    CombatLog? fights = null,
    RockLog? rocks = null,
    StrayBarCatcher? strays = null,
    LogLibrary? library = null,
    TelemetryService? telemetry = null,
    PowerScreenStore? powerMarks = null) : BackgroundService
{
    /// <summary>The tick, at a fight's pace. Out of a fight every other tick is skipped.</summary>
    private static readonly TimeSpan Every = TimeSpan.FromSeconds(1);

    /// <summary>With a panel to follow, the whole frame is read once in this many ticks and the patch on the rest.</summary>
    private const int WholeEvery = 3;

    /// <summary>One line a frame, in the data folder's <c>live</c> folder; see <see cref="LiveFrameLog"/>.</summary>
    private readonly LiveFrameLog _log = frames ?? new LiveFrameLog(Core.AppPaths.In("live"));

    private readonly CombatLog _fights = fights ?? new CombatLog(Core.AppPaths.In("combat"));
    private readonly RockLog _worked = rocks ?? new RockLog(Core.AppPaths.In("rocks"));
    private readonly StrayBarCatcher _strays = strays ?? new StrayBarCatcher(Core.AppPaths.In("live", "stray-bars"));
    private readonly LiveRocks _rocks = new();
    private readonly LiveScreens _screens = new();
    private readonly Lock _gate = new();
    private LiveScreenStatus _status = new("off");
    private CombatWatch? _combat;
    private ScreenPatch? _panel;
    private ScreenPatch? _bar;

    /// <summary>The last whole frame was a terminal, an app or a tooltip rather than the view out of the ship.</summary>
    private bool _notFlight;

    /// <summary>
    /// Whether a screen of this kind can have the flight HUD on it: only one
    /// this app has no reader for, or the mining scan, which is drawn on it.
    /// </summary>
    internal static bool FlightView(ScreenKind kind) => kind is ScreenKind.Unknown or ScreenKind.Mining;

    /// <summary>How often the power screen is looked at: a pip changes at a press, and a look costs a text read.</summary>
    private static readonly TimeSpan PowerEvery = TimeSpan.FromMilliseconds(900);

    /// <summary>The power screen drawn flat for the text engine, beside the frame and gone with it.</summary>
    private static string PowerFlat => Core.AppPaths.In("live", "power.bmp");

    private LivePower _power = new();
    private DateTimeOffset _powerTried;

    private readonly MiningWatch _mining = new();
    private readonly MiningGate _mines = new();
    private readonly HudWatch _hud = new();
    private int _frameHeight;
    private long _tick;

    /// <summary>Shared with the telemetry callouts, so a missile is called once whichever of the two sees it.</summary>
    public MissileWarnings Missiles => _hud.Missiles;

    /// <summary>Whether this copy can read the screen live at all.</summary>
    public bool Available => capture is not null && insight.CanReadScreenshots;

    /// <summary>Why it cannot, or null.</summary>
    public string? Unavailable => capture is null
        ? "only the Windows app can read the screen - this copy is the server on its own"
        : insight.CanReadScreenshots ? null : "this copy has no text engine to read the screen with";

    public LiveScreenStatus Status
    {
        get { lock (_gate) return _status; }
    }

    /// <summary>
    /// The answer, whether there is one, and what reading is doing - what
    /// <c>/api/live</c> returns. <c>Ask</c> is the dashboard's cue: a copy that
    /// could read the screen and has never been told whether to.
    /// </summary>
    public LiveScreenState Describe(LiveScreenStore store)
    {
        var answer = store.Current;
        var status = Status;

        CombatPicture? picture;
        lock (_gate) picture = _combat?.Picture(DateTimeOffset.UtcNow);
        if (picture is not null) status = status with { Combat = picture };
        lock (_gate) status = status with { Fracture = _mining.Picture() };

        return new LiveScreenState(Available, Unavailable, answer.Asked, answer.Enabled, answer.AnsweredAt,
            Available && answer.NeedsAsking, status, answer.Voice, voice is not null, voice?.Trouble,
            answer.VoiceCombat, answer.VoiceMining, answer.VoiceMissions,
            [.. Callouts.All.Select(k => new CalloutSwitch(k.Kind, k.Group, k.Name, k.Sample, !answer.IsMuted(k.Kind), voice?.VoiceFor(k.Sample)))],
            new PingSettings(answer.PingPlace, Here()?.Name,
                [.. insight.PingPlaces().Select(p => new PingPlaceName(p.Name, p.System, p.Asteroids))],
                answer.Wanted ?? [], answer.WantedOnly),
            answer.KeepFights, answer.Targets == true, answer.Targets is not null,
            answer.CatchStrayBars, _strays.Count, _strays.Folder,
            // Game telemetry has callouts of its own (1.2.74), so the voice is
            // worth turning on with screen reading off.
            Telemetry: telemetry is not null && telemetry.Link != TelemetryLink.Off,
            Power: PowerNow(),
            Playful: answer.Playful);
    }

    /// <summary>The ship flown now as telemetry names it: class name and name, or nulls.</summary>
    private (string? Class, string? Name) Ship()
    {
        var frame = telemetry?.Fresh();
        var cls = frame?.Text("vehicle.state.class_name");
        return (string.IsNullOrWhiteSpace(cls) ? null : cls, frame?.Text("vehicle.state.name"));
    }

    /// <summary>The power screen's state for <c>/api/live</c>.</summary>
    public LivePower PowerNow()
    {
        if (powerMarks is null) return new LivePower();
        var (ship, name) = Ship();
        var mark = powerMarks.For(ship);
        LivePower power;
        lock (_gate) power = _power;
        return power with
        {
            Ship = ship, ShipName = name, Marked = mark is not null, MarkedFor = mark?.Ship,
            Marks = [.. powerMarks.All.Select(m => m.Ship)],
        };
    }

    /// <summary>
    /// The last frame copied while the game was in front, as a PNG, for the
    /// pilot to mark the power screen on; null when reading is off or there
    /// is no frame. Halved when wider than a dashboard: the corners are kept
    /// as fractions, so nothing is lost but pixels.
    /// </summary>
    /// <remarks>
    /// Read from the frame the loop keeps anyway, encoded in memory and never
    /// written anywhere: the promise on the privacy page that no picture of
    /// the screen is kept holds.
    /// </remarks>
    public (byte[] Png, DateTimeOffset At)? PowerFrame()
    {
        var frame = Core.AppPaths.In("live", "frame.bmp");
        if (!settings.Current.Enabled || !File.Exists(frame)) return null;
        try
        {
            var at = new DateTimeOffset(File.GetLastWriteTimeUtc(frame), TimeSpan.Zero);
            byte[] bytes;
            using (var stream = new FileStream(frame, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                bytes = copy.ToArray();
            }
            using var bitmap = SkiaSharp.SKBitmap.Decode(bytes);
            if (bitmap is null) return null;
            using var half = bitmap.Width > 1920
                ? bitmap.Resize(new SkiaSharp.SKImageInfo(bitmap.Width / 2, bitmap.Height / 2), new SkiaSharp.SKSamplingOptions(SkiaSharp.SKFilterMode.Linear))
                : null;
            using var image = SkiaSharp.SKImage.FromBitmap(half ?? bitmap);
            using var png = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 90);
            return (png.ToArray(), at);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>
    /// Keeps the four corners for the ship flown now - or for any ship - once
    /// a read through them on the last frame finds the power screen; refuses
    /// them, saying why, when it does not.
    /// </summary>
    /// <remarks>
    /// Read before it is kept so a mark that misses is caught while the pilot
    /// is looking at it, rather than as an MFD that never shows pips. Where
    /// the OUTPUT label sat is kept with it: a later read that finds it
    /// elsewhere is the pilot's head having moved, not a reading.
    /// </remarks>
    public async Task<PowerMarkResult> MarkPower(PowerMarkBody body, CancellationToken token = default)
    {
        var ship = body.AnyShip ? PowerMark.AnyShip : Ship().Class ?? PowerMark.AnyShip;
        if (powerMarks is null) return new PowerMarkResult(false, ship, null, "this copy keeps no power screen marks");
        var mark = new PowerMark(ship, body.Corners ?? [], DateTimeOffset.UtcNow);
        if (!mark.Valid()) return new PowerMarkResult(false, ship, null, "the four corners do not make a screen - mark them clockwise from the top left");

        var frame = Core.AppPaths.In("live", "frame.bmp");
        if (!settings.Current.Enabled || FrameSize(frame) is not { } size)
            return new PowerMarkResult(false, ship, null, "there is no frame to check the mark on - turn on reading the screen and look at the game first");

        var look = await insight.ReadPowerAsync(frame, mark, size.Width, size.Height, PowerFlat, token);
        if (look.Reading is null) return new PowerMarkResult(false, ship, null, look.Why);

        powerMarks.Save(mark with { OutputAt = look.Text?.OutputAt });
        lock (_gate) _power = _power with { Reading = look.Reading, ReadAt = DateTimeOffset.UtcNow, Why = null };
        return new PowerMarkResult(true, ship, look.Reading, null);
    }

    /// <summary>
    /// The frame's size from its header: a BMP from the capture, or the
    /// JPEG or PNG a replay copies under the same name.
    /// </summary>
    private static (int Width, int Height)? FrameSize(string frame)
    {
        try
        {
            using var stream = new FileStream(frame, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var codec = SkiaSharp.SKCodec.Create(stream);
            return codec is null ? null : (codec.Info.Width, codec.Info.Height);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>Forgets one ship's mark.</summary>
    public bool ForgetPower(string ship) => powerMarks?.Forget(ship) == true;

    /// <summary>
    /// Looks at the power screen through this ship's mark, at most once in
    /// <see cref="PowerEvery"/>: pixels from the frame just copied, then a
    /// text read of the patch to know it is the power screen and where.
    /// </summary>
    private async Task Power(string frame, GameCapture taken, DateTimeOffset at, CancellationToken token)
    {
        if (powerMarks?.For(Ship().Class) is not { } mark || at - _powerTried < PowerEvery) return;
        _powerTried = at;

        PowerLook look;
        try
        {
            look = await insight.ReadPowerAsync(frame, mark, taken.Width, taken.Height, PowerFlat, token);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            logger.LogWarning(e, "Power screen read failed");
            look = PowerLook.Not($"the power screen could not be read ({e.GetType().Name})");
        }

        // A failed look keeps the last reading: the page greys it with its age
        // rather than dropping pips the pilot set a moment ago.
        lock (_gate)
            _power = look.Reading is { } reading
                ? _power with { Reading = reading, ReadAt = at, Why = null }
                : _power with { Why = look.Why };
    }

    /// <summary>The place with a deposit table the log puts the pilot at: the body, the place, then where a jump is headed.</summary>
    private PingPlace? Here()
    {
        if (session?.Current is not { } now) return null;
        return PingPlaces.Find(insight.PingPlaces(), now.LocationBody, now.Location, now.TravellingTo);
    }

    /// <summary>The rows a ping is read against now, and how: the pilot's place, the log's, or every rock.</summary>
    private (IReadOnlyList<Quantumwake.Core.GameData.RadarRow> Rows, PingOptions Options) PingRows()
    {
        var answer = settings.Current;
        var rows = insight.RadarRows();
        var wanted = answer.Wanted is { Count: > 0 } w ? new HashSet<string>(w, StringComparer.Ordinal) : null;

        PingPlace? place;
        var chosen = answer.PingPlace is not null;
        if (answer.PingPlace == LiveScreenSettings.Anywhere) place = null;
        else if (chosen) place = PingPlaces.Find(insight.PingPlaces(), answer.PingPlace);
        else place = Here();

        // Narrowed in the mining watch, which falls back to every rock when the place reads nothing.
        return (rows, new PingOptions(place, chosen, wanted, answer.WantedOnly));
    }

    /// <summary>
    /// Says a sentence through the voice now, so the pilot can hear what it
    /// sounds like before a fight: the sample of <paramref name="kind"/>, or a
    /// target identified. Said whatever the switches are, because asking to
    /// hear one is the point.
    /// </summary>
    public bool TestVoice(string? kind = null)
    {
        if (voice is null) return false;
        voice.Say(Callouts.Find(kind)?.Sample ?? "Target identified: Vanduul Blade");
        return true;
    }

    /// <summary>
    /// Says what a watch said, when its sound is on, and keeps a fight's with
    /// the combat watch's so the page lists them together.
    /// </summary>
    private void Speak(IEnumerable<CombatCallout> said, string what, bool keep = false)
    {
        foreach (var callout in said)
        {
            logger.LogInformation("{What} callout: {Text}", what, callout.Text);
            if (keep) lock (_gate) _combat?.Note(callout);

            // A fight's callouts go in the record; "online" is the cockpit
            // powering up, said in peace as often as not.
            if (what is "Combat" or "HUD" && callout.Kind != "online" && settings.Current.KeepFights)
                _fights.Add(callout);
            if (settings.Current.Speaks(callout.Kind)) voice?.Say(callout.Text);
        }
    }

    /// <summary>
    /// Whether the stream is watching for missiles now, so the screen is not
    /// read for one: a fresh frame whose MISL light works. Asked again on every
    /// tick, so the band is read from the first tick after the stream goes.
    /// </summary>
    private bool MissileFromStream(DateTimeOffset at)
    {
        if (!TelemetryWatch.CarriesMissile(telemetry?.Fresh())) return false;

        // The screen's own watch would otherwise keep a warning it last saw
        // before the stream took over, and stay quiet at the next one it reads.
        lock (_gate) _hud.SeeMissile(false, at);
        return true;
    }

    /// <summary>
    /// A callout the telemetry made, kept where the screen's own were: a
    /// missile goes in the page's list and the fight record, which would have
    /// lost it when the screen stopped being read for one.
    /// </summary>
    /// <remarks>
    /// Only while live reading is on. The list and the record are that
    /// reading's, and a pilot who said no to it is not to find a fight written
    /// down. The other telemetry callouts never went in either.
    /// </remarks>
    public void FromStream(CombatCallout callout)
    {
        if (callout.Kind != TelemetryWatch.MissileKind || !settings.Current.Enabled || !Available) return;
        lock (_gate)
        {
            _combat ??= new CombatWatch(insight.SignatureBook());
            _combat.Note(callout);
        }
        if (settings.Current.KeepFights) _fights.Add(callout);
    }

    /// <summary>
    /// A fight under way - a hostile locked in the last half minute - when a
    /// new fracture bar is not taken up. Narrower than <see cref="InAFight"/>,
    /// which also counts hostile territory: rocks are mined there.
    /// </summary>
    private bool Fighting(DateTimeOffset at)
    {
        lock (_gate) return _combat?.Picture(at).Combat == true;
    }

    /// <summary>Whether a fight is on: the territory banner lately, or a hostile lock.</summary>
    private bool InAFight(DateTimeOffset at)
    {
        if (_hud.Hostile(at)) return true;
        lock (_gate) return _combat?.Picture(at).Combat == true;
    }

    /// <summary>The missile band read up close, and anything it says.</summary>
    private async Task Missile(string frame, int width, int height, DateTimeOffset at, CancellationToken token)
    {
        var showing = await insight.ReadMissileAsync(frame, width, height, token);
        IReadOnlyList<CombatCallout> said;
        lock (_gate) said = _hud.SeeMissile(showing, at);
        Speak(said, "HUD", keep: true);
    }

    /// <summary>A whole frame's HUD text: the missile warning when the stream carries none, the territory banner, a mission's health.</summary>
    private void Hud(IReadOnlyList<ScreenTextLine> lines, int width, int height, DateTimeOffset at)
    {
        // The banner and the health have no twin in the stream and are read either way.
        var streamed = MissileFromStream(at);
        IReadOnlyList<CombatCallout> missile, whole;
        lock (_gate)
        {
            missile = streamed ? [] : _hud.SeeMissile(HudText.Missile(lines, width, height), at);
            whole = _hud.SeeWhole(HudText.HostileTerritory(lines, width, height), HudText.Health(lines, width, height), at,
                HudText.FlightHud(lines));
        }
        Speak(missile.Concat(whole), "HUD", keep: true);
    }

    /// <summary>
    /// Writes the locks that have ended to the fight record when it is on, or
    /// drops them when it is not; <paramref name="flush"/> ends the current one
    /// too, for reading being switched off or the app closing.
    /// </summary>
    private void Record(bool flush = false)
    {
        IReadOnlyList<LockRecord> ended;
        IReadOnlyList<FractureRecord> windows;
        lock (_gate)
        {
            ended = _combat is null ? [] : flush ? _combat.Flush() : _combat.TakeEnded(DateTimeOffset.UtcNow);
            windows = _mining.TakeEnded();
        }

        // Rocks need no switch of their own: nothing read off the screen is
        // in a window's record, only the bar's colours turned into times.
        foreach (var window in windows) _worked.Add(window);

        if (!settings.Current.KeepFights) return;
        foreach (var record in ended) _fights.Add(record);
    }

    private void Set(Func<LiveScreenStatus, LiveScreenStatus> change)
    {
        lock (_gate) _status = change(_status);
    }

    private bool? _standingBack;

    /// <summary>
    /// Below-normal priority for the whole app while the screen is being read
    /// (1.1.17), so the game is first to every core when both want one - the
    /// reads, the OCR engine's threads and the dashboard alike. Back to normal
    /// when reading is off. A pilot felt the game lag with reading on.
    /// </summary>
    private void StandBack(bool reading)
    {
        if (_standingBack == reading || !OperatingSystem.IsWindows()) return;
        _standingBack = reading;
        try
        {
            using var self = System.Diagnostics.Process.GetCurrentProcess();
            self.PriorityClass = reading
                ? System.Diagnostics.ProcessPriorityClass.BelowNormal
                : System.Diagnostics.ProcessPriorityClass.Normal;
        }
        catch (Exception e) when (e is System.ComponentModel.Win32Exception or InvalidOperationException or PlatformNotSupportedException)
        {
            // Only a courtesy to the game; reading goes on at normal priority.
        }
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var frame = Core.AppPaths.In("live", "frame.bmp");
        using var timer = new PeriodicTimer(Every);

        try
        {
            while (await timer.WaitForNextTickAsync(stoppingToken))
            {
                StandBack(settings.Current.Enabled);

                if (!settings.Current.Enabled)
                {
                    Set(s => s with { State = "off", Why = null });
                    Record(flush: true);
                    _log.Stopped();
                    _panel = null;
                    _bar = null;
                    _notFlight = false;
                    Forget(frame);
                    Forget(PowerFlat);
                    continue;
                }

                if (Unavailable is { } why)
                {
                    Set(s => s with { State = "unavailable", Why = why });
                    _log.Waiting(why);
                    Record();
                    continue;
                }

                await Step(frame, stoppingToken);
                Record();
            }
        }
        catch (OperationCanceledException)
        {
            // Shutting down.
        }
        finally
        {
            Record(flush: true);
            Forget(frame);
            Forget(PowerFlat);
        }
    }

    /// <summary>One second of the loop: a whole look, the missile band alone, or nothing. Internal so a test can take the seconds itself.</summary>
    internal async Task Step(string frame, CancellationToken token)
    {
        _tick++;

        // Out of a fight or a fracture, the pace it always had: a frame
        // every two seconds. In a fight with nothing locked, the
        // missile band on the seconds between - the warning was up
        // about two seconds at a time on the recording, and a
        // whole-frame read every other second misses half of those.
        // With the stream watching for missiles those seconds have nothing
        // to look for, and no frame is copied.
        if (_panel is null && _bar is null && _tick % 2 != 0)
        {
            // Not while the last whole frame was a terminal or an
            // app: the band would be read on that screen's own text.
            var now = DateTimeOffset.UtcNow;
            if (!_notFlight && InAFight(now) && !MissileFromStream(now)) await Tick(frame, token, bandOnly: true);
            return;
        }

        await Tick(frame, token);
    }

    private async Task Tick(string frame, CancellationToken token, bool bandOnly = false)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(frame)!);

        GameCapture taken;
        var copying = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            taken = capture!.Capture(frame);
        }
        catch (Exception e)
        {
            logger.LogWarning(e, "Live capture failed");
            var failed = $"the screen could not be copied ({e.GetType().Name})";
            Set(s => s with { State = "waiting", Why = failed });
            _log.Waiting(failed);
            return;
        }
        copying.Stop();

        if (!taken.Taken)
        {
            Set(s => s with { State = "waiting", Why = taken.Why });
            _log.Waiting(taken.Why);
            return;
        }

        var at = DateTimeOffset.UtcNow;
        _frameHeight = taken.Height;

        // The power screen's pips (1.3.53), on every kind of tick: they are
        // read through the pilot's own mark, whatever else the frame holds.
        await Power(frame, taken, at, token);

        lock (_gate)
        {
            _combat ??= new CombatWatch(insight.SignatureBook());
            _combat.Book = insight.SignatureBook();
            if (nearby is not null)
            {
                _combat.Nearby = () => nearby.Classes(DateTimeOffset.UtcNow);
                _combat.Npcs = () => nearby.Npcs(DateTimeOffset.UtcNow);
            }
        }

        if (bandOnly)
        {
            var band = System.Diagnostics.Stopwatch.StartNew();
            await Missile(frame, taken.Width, taken.Height, at, token);
            _log.Read("Missile", copying.ElapsedMilliseconds, band.ElapsedMilliseconds, taken.Width, taken.Height, null);
            return;
        }

        // ---- the fracture HUD: pixels only, so every tick while a bar is held ----
        var charging = System.Diagnostics.Stopwatch.StartNew();
        ChargeReading? charge = null;
        // Not looked for at all while the last whole frame was a terminal or
        // an app: the bars found there are the screen's own (1.2.41). Nor where
        // a bar found would not be taken up - a bar already followed is the
        // exception, since only finding it gone ends its window. Stray bars
        // lose nothing by it: only one taken up is ever pictured.
        var mayStart = MayStart(at);
        bool following;
        lock (_gate) following = _mining.Active;
        if (!_notFlight && (mayStart || following))
        {
            charge = _bar is { } bar
                ? await insight.ReadChargeAsync(frame, ChargeWindow.Around(bar), taken.Height, token)
                : null;
            // Not where it was, or not looked for yet: the whole search area, still pixels only.
            charge ??= await insight.ReadChargeAsync(frame, ChargeWindow.SearchArea(taken.Width, taken.Height), taken.Height, token);
        }
        charging.Stop();
        _bar = charge?.Bar;

        // A tick that reads the whole frame waits for it before the watch
        // hears of a bar: the frame may say the bar is a terminal's.
        var whole = _tick % WholeEvery == 0;
        if (!whole) Fracture(charge, at, mayStart);

        // ---- the missile band, on the ticks that do not read the whole frame ----
        // A whole-frame read sees the warning in its own lines; the ticks
        // between read only a patch, so the band is read up close beside it.
        if (_tick % WholeEvery != 0 && (_panel is not null || (charge is not null && InAFight(at))) && !MissileFromStream(at))
            await Missile(frame, taken.Width, taken.Height, at, token);

        if (charge is not null && _panel is null && _tick % WholeEvery != 0)
        {
            _log.Read("Fracture", copying.ElapsedMilliseconds, charging.ElapsedMilliseconds, taken.Width, taken.Height, null);
            Set(s => s with
            {
                State = "reading", Why = null, LastFrameAt = at, LastKind = "Fracture",
                LastSummary = $"charge {charge.State} the window, crack {charge.Fill:P0}", Frames = s.Frames + 1,
            });
            return;
        }

        // Identifying targets is its own yes (1.2.47): turned off mid-follow,
        // the panel is dropped rather than read one more time.
        var targets = settings.Current.ReadsTargets;
        if (!targets) _panel = null;

        // ---- the panel alone, while there is one to follow ----
        if (_panel is { } known && _tick % WholeEvery != 0)
        {
            var close = System.Diagnostics.Stopwatch.StartNew();
            var (panel, stance) = await insight.ReadTargetAsync(frame, null, known, taken.Width, taken.Height, token);
            close.Stop();

            if (panel is not null)
            {
                See(panel, stance, at, await Hologram(frame, panel, taken.Height, token));
                _log.Read("Target", copying.ElapsedMilliseconds, close.ElapsedMilliseconds, taken.Width, taken.Height, null);
                Set(s => s with
                {
                    State = "reading", Why = null, LastFrameAt = at, LastKind = "Target",
                    LastSummary = Describe(panel), Frames = s.Frames + 1, LastPanelMs = close.ElapsedMilliseconds,
                });
                return;
            }

            // Lost: the whole frame says whether it moved or went away.
            _panel = null;
        }

        // ---- the whole frame ----
        ScreenSighting sighting;
        IReadOnlyList<ScreenTextLine> lines;
        StreamCover cover;
        try
        {
            (sighting, lines, cover) = await insight.ReadLiveFrameAsync(frame, $"live-{at:yyyyMMdd-HHmmss}", at, token);
        }
        catch (ScreenEngineUnavailableException e)
        {
            Set(s => s with { State = "waiting", Why = e.Message });
            _log.Waiting(e.Message);
            return;
        }

        // A mobiGlas app with no reader is kept for its balance alone, so with
        // the game giving that it leaves the screen log. This says why.
        _log.Gate("Balance", !cover.Balance, cover.Balance ? "the stream carries it" : "no balance in the stream");
        _log.Gate("Map check", !cover.Place, cover.Place ? "the stream names the place" : "no place in the stream");

        // Every kiosk frame goes to the price book, kept or not: the screen
        // log below keeps one reading per kiosk visit, and the rows a pilot
        // scrolls down to are on frames it does not keep.
        if (sighting.Kiosk is { } kiosk)
            readings.Prices.Record(KioskPriceBook.Live, at, kiosk);

        // The cargo transfer clock is on the kiosk for one confirmation and on
        // the Fleet Manager while it is open: every frame that shows it counts.
        readings.Transfers.Record(at, sighting);

        // The HUD's warnings are the flight view's (1.2.49). The Fleet
        // Manager's loadout lists "MSD-212 Missile Rack" and "Missiles: IXS2"
        // across the middle of the screen, where the missile warning is drawn,
        // and on 2026-11-15 opening it said "Missile inbound". On any other
        // screen the warning is put down unsaid, so it is said again the
        // moment a real one shows.
        if (FlightView(sighting.Kind)) Hud(lines, taken.Width, taken.Height, at);
        else lock (_gate) _hud.SeeMissile(false, at);

        // A mobiGlas app, a terminal, a kiosk or a tooltip is not the flight
        // view, so no bar on it is the fracture HUD: the Fleet terminal's own
        // bars were read as one (1.1.18). A bar found on this very frame is
        // therefore the screen's, and whatever was being followed is dropped
        // without a word or a record; with no bar on it, the window ends the
        // ordinary way, which is a pilot opening mobiGlas over a real rock.
        var flight = FlightView(sighting.Kind);
        if (!flight)
        {
            if (charge is not null)
            {
                lock (_gate) _mining.Disown();
                _strays.Drop();
            }
            else
                Fracture(null, at);
            _bar = null;
            charge = null;
        }
        else if (whole)
        {
            Fracture(charge, at, mayStart);
        }
        _notFlight = !flight;

        // Asked of every frame, a rock's included, so a screen interrupted by
        // something else has to be seen twice again before it is kept.
        var screenShot = _screens.Keep(sighting, at);
        var kept = 0;
        string? keptAs = null;
        if ((sighting.Mining is { } scan ? _rocks.Keep(scan, at) : screenShot) is { } shot)
        {
            readings.Renew(sighting with { Shot = shot });
            kept = 1;
            keptAs = shot;
            logger.LogInformation("Live {Kind} kept as {Shot}: {Summary}", sighting.Kind, shot, sighting.Summary);
        }

        var panelMs = 0L;
        TargetReading? target = null;
        // The target panel is part of the flight HUD. Looked for on a
        // terminal, an app or a tooltip it can only be that screen's own text
        // taken for one, and the frame log would not show it: such a frame is
        // logged under the screen's kind, not as Target. Nor is it looked for
        // at all unless the pilot said yes to identifying targets.
        if (sighting.Kind == ScreenKind.Unknown && targets)
        {
            var close = System.Diagnostics.Stopwatch.StartNew();
            (target, var stance) = await insight.ReadTargetAsync(frame, lines, _panel, taken.Width, taken.Height, token);
            close.Stop();
            panelMs = close.ElapsedMilliseconds;
            See(target, stance, at, await Hologram(frame, target, taken.Height, token));
        }
        else
        {
            See(null, TargetStance.Unread, at);
        }

        // The radar's signature readout, when nothing faster is going on: a
        // ping is read while the pilot sweeps across contacts, and a fight or
        // a fracture has the loop's attention.
        if (target is null && charge is null && sighting.Kind == ScreenKind.Unknown && MayPing())
        {
            var ping = await insight.ReadPingAsync(frame, taken.Width, taken.Height, token);
            IReadOnlyList<CombatCallout> pinged;
            var (rows, options) = PingRows();
            lock (_gate) pinged = _mining.SeePing(ping, rows, at, options);
            Speak(pinged, "Ping");
        }

        // An unplaced frame is logged with its shape - the app's word for what
        // it looked like, never the screen's - so a week of them says which
        // reader is worth writing next; see UnplacedFrames.
        var kind = target is not null && sighting.Kind == ScreenKind.Unknown ? "Target"
            : sighting.Kind == ScreenKind.Unknown ? UnplacedFrames.Kind(lines)
            : sighting.Kind.ToString();
        _log.Read(kind, copying.ElapsedMilliseconds, sighting.TookMs + panelMs, taken.Width, taken.Height, keptAs);

        Set(s => s with
        {
            State = "reading",
            Why = null,
            LastFrameAt = at,
            LastKind = kind,
            LastSummary = target is not null && sighting.Kind == ScreenKind.Unknown ? Describe(target) : sighting.Summary,
            Frames = s.Frames + 1,
            Kept = s.Kept + kept,
            LastReadMs = sighting.TookMs,
            LastPanelMs = panelMs,
        });
    }

    /// <summary>
    /// The game's own hologram of the locked ship, cut from the frame just
    /// read, as a PNG; null when reading is off or no panel is held.
    /// </summary>
    /// <remarks>
    /// The hologram sits under the target panel - 40 to 230 below the
    /// VELOCITY row and 80 left of it to 340 right, at 1440 high, which holds
    /// it on both HUDs in the recording though they centre it differently -
    /// and it is the one picture of the target that is always
    /// there: a fifth of the hulls have no vehicle icon in the game files
    /// (the Paladin, the Perseus and the Scythe among them). It also shows
    /// the damage, which a silhouette cannot. Cut in memory from the frame on
    /// request and never written anywhere.
    /// </remarks>
    public byte[]? Hologram()
    {
        if (!settings.Current.Enabled || _panel is not { } panel || _frameHeight <= 0)
            return null;

        var frame = Core.AppPaths.In("live", "frame.bmp");
        try
        {
            byte[] bytes;
            using (var stream = new FileStream(frame, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete))
            using (var copy = new MemoryStream())
            {
                stream.CopyTo(copy);
                bytes = copy.ToArray();
            }

            using var bitmap = SkiaSharp.SKBitmap.Decode(bytes);
            if (bitmap is null) return null;

            var u = _frameHeight / 1440.0;
            var rect = SkiaSharp.SKRectI.Intersect(
                new SkiaSharp.SKRectI(0, 0, bitmap.Width, bitmap.Height),
                SkiaSharp.SKRectI.Create((int)(panel.Left + 120 * u), (int)(panel.Top + 230 * u), (int)(420 * u), (int)(190 * u)));
            if (rect.Width <= 0 || rect.Height <= 0) return null;

            using var cut = new SkiaSharp.SKBitmap(rect.Width, rect.Height);
            if (!bitmap.ExtractSubset(cut, rect)) return null;
            using var image = SkiaSharp.SKImage.FromBitmap(cut);
            using var png = image.Encode(SkiaSharp.SKEncodedImageFormat.Png, 90);
            return png.ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Mid-write, or gone because reading just stopped: the next ask gets the next frame.
            return null;
        }
    }

    /// <summary>
    /// Whether a fracture bar may be looked for and taken up: no fight, and
    /// <see cref="MiningGate"/> says so. Which rule decided goes in the frame
    /// log, so the first real mining evening shows whether the game's mode can
    /// be trusted on its own.
    /// </summary>
    private bool MayStart(DateTimeOffset at)
    {
        var gate = _mines.Fracture(telemetry?.Fresh(), MayMine());
        _log.Gate("Fracture", gate.Read, gate.Why);
        return gate.Read && !Fighting(at);
    }

    /// <summary>Whether the radar's ping figure is worth a read; see <see cref="MiningGate.Ping"/>.</summary>
    private bool MayPing()
    {
        var gate = _mines.Ping(telemetry?.Fresh());
        _log.Gate("Ping", gate.Read, gate.Why);
        return gate.Read;
    }

    /// <summary>
    /// Whether the game's logs put the pilot in something that carries a
    /// mining head (1.2.60), so a fracture bar can be taken up at all.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Every false rock this install has kept came while the logs had the
    /// pilot on foot or in a ship with no mining laser - a Hermes, a Pisces, a
    /// Super Hornet, an Ironclad - and the pilot asked on 2026-11-16 for the
    /// mining callouts to wait for mining. The reference data says which
    /// hulls have a <c>WeaponMining</c> or <c>MiningArm</c> port (see
    /// <see cref="MiningHulls"/>): the Prospector, the MOLE, the Golem and the
    /// ROC do, the Golem OX, the Pisces and the Super Hornet do not.
    /// </para>
    /// <para>
    /// On foot is no, which costs hand mining with a multi-tool its callouts
    /// unless the stream says MINING (<see cref="MiningGate"/>).
    /// A hull the reference does not know - one newer than the data, or no
    /// data at all - is yes, so a new mining ship is not silenced by it; the
    /// window rules in MiningWatch still stand between it and a false call.
    /// </para>
    /// </remarks>
    private bool MayMine()
    {
        if (session is null) return true;
        var now = session.Current;
        if (!now.InGame) return true;
        if (string.IsNullOrWhiteSpace(now.Ship)) return false;

        if (library is null) return true;
        return MiningHulls.CanMine(library.Community.GarageShip(now.Ship), library.Community.Slots(now.Ship)) != false;
    }

    /// <summary>
    /// Hands a frame's charge to the mining watch, and anything it says to the
    /// voice; with stray bars to be pictured, cuts the pictures of a bar as it
    /// is taken up and keeps them if its window closes unworked.
    /// </summary>
    private void Fracture(ChargeReading? charge, DateTimeOffset at, bool mayStart = true)
    {
        IReadOnlyList<CombatCallout> said;
        IReadOnlyList<FractureRecord> strays;
        bool was, now;
        lock (_gate)
        {
            was = _mining.Active;
            said = _mining.See(charge, at, mayStart);
            now = _mining.Active;
            strays = _mining.TakeStrays();
        }
        Speak(said, "Mining");

        if (!settings.Current.CatchStrayBars)
        {
            _strays.Drop();
            return;
        }

        // The frame it was taken up on is the one with the bar plainly on it;
        // by the time the window closes the bar is gone.
        if (!was && now && charge is not null)
            _strays.Hold(Core.AppPaths.In("live", "frame.bmp"), charge.Bar);

        foreach (var window in strays)
            if (_strays.Keep(window) is { } name)
                logger.LogInformation("Stray fracture bar pictured as {Name}", name);

        if (was && !now) _strays.Drop();
    }

    /// <summary>
    /// The hologram under a panel just read, judged for damage: pixels only, a
    /// few milliseconds beside the panel read, so every frame with a panel.
    /// </summary>
    private async Task<HologramReading?> Hologram(string frame, TargetReading? panel, int height, CancellationToken token)
    {
        if (panel?.Panel is not { } where) return null;
        try
        {
            return await insight.ReadHologramAsync(frame, where, height, token);
        }
        catch (Exception e) when (e is not OperationCanceledException)
        {
            // A hologram not judged is a callout not made; the panel stands.
            logger.LogDebug(e, "Hologram not read");
            return null;
        }
    }

    /// <summary>Hands a frame's panel to the combat watch, and anything it says to the voice.</summary>
    private void See(TargetReading? panel, TargetStance stance, DateTimeOffset at, HologramReading? hologram = null)
    {
        _panel = panel?.Panel;

        IReadOnlyList<CombatCallout> said;
        lock (_gate) said = _combat!.See(panel, stance, at, hologram);
        Speak(said, "Combat");
    }

    private static string Describe(TargetReading panel) =>
        string.Join(" · ", new[]
        {
            panel.Name ?? "UNKNOWN",
            panel.SpeedMs is { } v ? $"{v:0} m/s" : null,
            panel.RangeKm is { } r ? $"{r:0.00} km" : null,
            panel.CrossSection is { } cs ? $"CS {cs / 1000:0.0}K" : null,
        }.Where(p => p is not null));

    /// <summary>The frame on disk goes when reading stops: nothing of the screen outlives the switch.</summary>
    private static void Forget(string frame)
    {
        try
        {
            if (File.Exists(frame)) File.Delete(frame);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Overwritten by the next frame, or deleted on the next tick.
        }
    }
}
