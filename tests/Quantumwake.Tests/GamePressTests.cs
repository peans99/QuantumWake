using System.Net;
using System.Reflection;
using System.Text.Json;
using System.Xml.Linq;
using Microsoft.Extensions.DependencyInjection;
using Quantumwake.Core.Controls;
using Quantumwake.Core.GameData;
using Quantumwake.Core.Logging;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>A keyboard that writes down what it was asked to do, in the order it was asked.</summary>
internal sealed class NotedKeyboard : IGameKeyboard
{
    private readonly List<string> _did = [];
    public string? WhyNot { get; set; }
    public IReadOnlyList<string> Did { get { lock (_did) return [.. _did]; } }
    public void Forget() { lock (_did) _did.Clear(); }

    private KeyPress Note(string what, KeyPlan plan)
    {
        if (WhyNot is { } why) return KeyPress.Not(why);
        lock (_did) _did.Add($"{what} {string.Join('+', plan.Keys)}");
        return new KeyPress(true);
    }

    public KeyPress Press(KeyPlan plan) => Note(plan.Taps > 1 ? "press twice" : "press", plan);
    public KeyPress Down(KeyPlan plan) => Note("down", plan);
    public void Up(KeyPlan plan) { lock (_did) _did.Add($"up {string.Join('+', plan.Keys)}"); }
    public bool IsDown(string key) => false;
}

/// <summary>Time that moves when it is told to, timers included.</summary>
internal sealed class HandClock : TimeProvider
{
    private readonly Lock _gate = new();
    private readonly List<Alarm> _alarms = [];
    private DateTimeOffset _now = new(2026, 12, 31, 12, 0, 0, TimeSpan.Zero);

    public override DateTimeOffset GetUtcNow() => _now;
    public override long GetTimestamp() => _now.UtcTicks;
    public override long TimestampFrequency => TimeSpan.TicksPerSecond;

    public override ITimer CreateTimer(TimerCallback callback, object? state, TimeSpan dueTime, TimeSpan period)
    {
        var alarm = new Alarm(this, () => callback(state));
        lock (_gate) _alarms.Add(alarm);
        alarm.Change(dueTime, period);
        return alarm;
    }

    public void Pass(double ms)
    {
        List<Alarm> due;
        lock (_gate)
        {
            _now += TimeSpan.FromMilliseconds(ms);
            due = _alarms.Where(a => a.At <= _now).ToList();
            foreach (var a in due) a.At = null;
        }
        foreach (var a in due) a.Ring();
    }

    private sealed class Alarm(HandClock clock, Action ring) : ITimer
    {
        public DateTimeOffset? At;
        public Action Ring => ring;
        private bool _gone;
        public bool Change(TimeSpan due, TimeSpan period)
        {
            lock (clock._gate)
            {
                if (_gone) return false;
                At = due == Timeout.InfiniteTimeSpan ? null : clock._now + due;
                return true;
            }
        }
        public void Dispose() { lock (clock._gate) { _gone = true; At = null; clock._alarms.Remove(this); } }
        public ValueTask DisposeAsync() { Dispose(); return ValueTask.CompletedTask; }
    }
}

/// <summary>Keys held for a finger on the deck: they follow the finger, and nothing leaves one down.</summary>
public class HeldKeysTests
{
    private readonly NotedKeyboard _keyboard = new();
    private readonly HandClock _clock = new();
    private readonly HeldKeys _held;
    private static readonly KeyPlan Boost = new(["lshift"], 0.06, 1, "LShift", false);

    public HeldKeysTests() => _held = new HeldKeys(_keyboard, _clock);

    [Fact]
    public async Task A_key_is_down_for_as_long_as_the_finger_is()
    {
        var (sent, holding) = _held.Down("a", Boost, TimeSpan.Zero, tap: false);
        Assert.True(sent.Sent);
        Assert.True(holding);
        // Ten seconds of a finger that stays, spoken for every 400 ms.
        for (var i = 0; i < 25; i++) { _clock.Pass(400); Assert.True(_held.Still("a")); }
        Assert.Equal(["down lshift"], _keyboard.Did);

        Assert.True(await _held.UpAsync("a"));
        Assert.Equal(["down lshift", "up lshift"], _keyboard.Did);
        Assert.Equal(0, _held.Count);
        Assert.False(await _held.UpAsync("a"));
        Assert.Equal(2, _keyboard.Did.Count);
    }

    /// <summary>The word that the finger lifted never came: the plugin died, or the request was lost.</summary>
    [Fact]
    public void A_key_nobody_speaks_for_is_let_go_after_a_second_and_a_half()
    {
        _held.Down("a", Boost, TimeSpan.Zero, tap: false);
        _clock.Pass(1400);
        Assert.True(_held.Still("a"));
        _clock.Pass(1400);
        Assert.Equal(["down lshift"], _keyboard.Did);
        _clock.Pass(100);
        Assert.Equal(["down lshift", "up lshift"], _keyboard.Did);
        Assert.False(_held.Still("a"));
        Assert.Equal(TimeSpan.FromSeconds(1.5), HeldKeys.Lease);
    }

    /// <summary>
    /// A touch is never stretched to a hold the game asks for (1.2.9): only to
    /// the 60 ms that make it a tap, or to a hold the key itself was given.
    /// </summary>
    [Fact]
    public async Task A_brushed_key_comes_up_after_sixty_milliseconds_and_a_fixed_hold_runs_its_course()
    {
        _held.Down("a", Boost with { HoldSeconds = 0.7 }, TimeSpan.Zero, tap: false);
        var up = _held.UpAsync("a");
        _clock.Pass(59);
        Assert.False(up.IsCompleted);
        _clock.Pass(1);
        Assert.True(await up.WaitAsync(TimeSpan.FromSeconds(10)));

        _held.Down("b", Boost, TimeSpan.FromMilliseconds(450), tap: false);
        _clock.Pass(200);
        up = _held.UpAsync("b");
        _clock.Pass(249);
        Assert.False(up.IsCompleted);
        _clock.Pass(1);
        Assert.True(await up.WaitAsync(TimeSpan.FromSeconds(10)));

        // The page changed under the finger: up at once.
        _held.Down("c", Boost, TimeSpan.FromMilliseconds(450), tap: false);
        Assert.True(await _held.UpAsync("c", now: true));
    }

    [Fact]
    public async Task A_tap_key_comes_up_by_itself_and_a_double_tap_is_pressed_whole()
    {
        var (_, holding) = _held.Down("a", Boost, TimeSpan.Zero, tap: true);
        Assert.False(holding);
        _clock.Pass(60);
        for (var i = 0; i < 200 && _keyboard.Did.Count < 2; i++) await Task.Delay(10);
        Assert.Equal(["down lshift", "up lshift"], _keyboard.Did);

        _keyboard.Forget();
        Assert.False(_held.Down("b", Boost with { Taps = 2 }, TimeSpan.Zero, tap: false).Holding);
        Assert.Equal(["press twice lshift"], _keyboard.Did);
    }

    [Fact]
    public void The_same_press_twice_goes_down_once_and_a_key_that_did_not_go_down_is_owed_nothing()
    {
        _held.Down("a", Boost, TimeSpan.Zero, tap: false);
        Assert.True(_held.Down("a", Boost, TimeSpan.Zero, tap: false).Holding);
        Assert.Equal(["down lshift"], _keyboard.Did);

        _keyboard.WhyNot = "Star Citizen is not the window in front";
        var (sent, holding) = _held.Down("b", Boost, TimeSpan.Zero, tap: false);
        Assert.False(sent.Sent);
        Assert.False(holding);
        Assert.Equal(1, _held.Count);

        // Closing the app lets go of what is still down, whoever is in front.
        _held.Dispose();
        Assert.Equal(["down lshift", "up lshift"], _keyboard.Did);
    }
}

/// <summary>The one pipeline: which key each surface gets, and when.</summary>
public sealed class GamePressTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("qw-press-").FullName;
    private readonly SessionStore _store;
    private readonly LogLibrary _library;
    private readonly GameInstall _install;
    private readonly NotedKeyboard _keyboard = new();
    private readonly GamePress _press;

    public GamePressTests()
    {
        _store = new SessionStore(Path.Combine(_root, "s.db"));
        _library = new LogLibrary(_store);
        Give(_library, VoiceCommandTests.Catalogue);
        _install = new GameInstall("LIVE", Path.Combine(_root, "LIVE"));
        _press = new GamePress(_library, _install, _keyboard);
    }

    public void Dispose()
    {
        _store.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    /// <summary>The library's game data comes from Data.p4k; the controls half is put in by hand.</summary>
    internal static void Give(LogLibrary library, string catalogue)
    {
        var data = typeof(object).GetMethod("MemberwiseClone", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(GameCommodities.Empty, null)!;
        typeof(GameCommodities).GetField("_controls", BindingFlags.NonPublic | BindingFlags.Instance)!
            .SetValue(data, GameControlsData.Empty with { Catalogue = ControlCatalogue.Parse(XDocument.Parse(catalogue), new Dictionary<string, string>()) });
        typeof(LogLibrary).GetProperty(nameof(LogLibrary.GameCommodities))!.SetValue(library, data);
    }

    private void Bind(string action, string input)
    {
        var path = ControlsWatchService.ProfilePath(_install);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var before = File.Exists(path) ? File.GetLastWriteTimeUtc(path) : DateTime.UnixEpoch;
        var parts = action.Split('/');
        File.WriteAllText(path, $"""
            <ActionMaps><ActionProfiles profileName="default" version="1"><options type="keyboard" instance="1"/>
             <actionmap name="{parts[0]}"><action name="{parts[1]}"><rebind input="{input}"/></action></actionmap>
            </ActionProfiles></ActionMaps>
            """);
        // Two writes in one tick of the clock would read as the same file.
        File.SetLastWriteTimeUtc(path, before.AddSeconds(5) > DateTime.UtcNow ? before.AddSeconds(5) : DateTime.UtcNow);
    }

    private static VoiceCommand Action(string id) => new("game:" + id, id, [], id.Split('/')[0], id.Split('/')[1], "");

    private PressAs Deck(DeckPressBody body, HeldKeys held) =>
        StreamDeckProfiles.DeckPress(body, plan => held.Down(body.Press!, plan, TimeSpan.Zero, body.Tap).Pressed, _library.GameCommodities.Controls.Catalogue, _press.Profile);

    /// <summary>
    /// Before 1.4.79 the deck pressed the key its profile was built with, and
    /// the MFD the one bound now.
    /// </summary>
    [Fact]
    public async Task Every_surface_presses_the_key_as_it_is_bound_now()
    {
        const string Atc = "spaceship_movement/v_atc_request";
        using var held = new HeldKeys(_keyboard);
        Assert.Equal("LAlt + N", (await _press.RunAsync(Action(Atc), PressAs.Button)).Plan!.Shown);

        Bind(Atc, "kb1_f9");
        Assert.True((await _press.RunAsync(Action(Atc), PressAs.Button)).Sent);
        Assert.True((await _press.RunAsync(VoiceCommands.Find("atc")!, PressAs.Voice)).Sent);
        Assert.True((await _press.RunAsync(Action(Atc), Deck(new(Atc, Press: "p1", Key: "lalt+n"), held))).Sent);
        Assert.Equal(["press lalt+n", "press f9", "press f9", "down f9"], _keyboard.Did);

        // Cleared in game stays cleared: the profile's old key is not a way round it.
        Bind(Atc, "kb1_ ");
        var cleared = await _press.RunAsync(Action(Atc), Deck(new(Atc, Press: "p2", Key: "lalt+n"), held));
        Assert.Equal(PressEnd.NoKey, cleared.End);
        Assert.Equal(GamePress.NoKeyWord, cleared.Word);
        Assert.Equal(4, _keyboard.Did.Count);
    }

    /// <summary>One install had Request Jump as mo1_ralt+f9: the deck pressed it, and voice and the MFD said it had no key.</summary>
    [Fact]
    public async Task A_keyboard_chord_kept_in_the_mouses_column_is_a_key_for_every_surface()
    {
        Bind("spaceship_general/v_open_all_doors", "mo1_ralt+f9");
        Assert.True((await _press.RunAsync(Action("spaceship_general/v_open_all_doors"), PressAs.Button)).Sent);
        Assert.Equal(["press ralt+f9"], _keyboard.Did);
    }

    [Fact]
    public async Task What_the_profile_was_built_with_is_read_only_where_the_action_cannot_say()
    {
        using var held = new HeldKeys(_keyboard);
        // An action this game no longer has.
        await _press.RunAsync(Action("spaceship_general/v_gone"), Deck(new("spaceship_general/v_gone", Press: "a", Key: "ralt+r"), held));
        // One the pilot typed another key for on the deck itself.
        await _press.RunAsync(Action("seat_general/v_toggle_mining_mode"), Deck(new("seat_general/v_toggle_mining_mode", Press: "b", Key: "f13", Own: true), held));
        Assert.Equal(["down ralt+r", "down f13"], _keyboard.Did);
    }

    [Fact]
    public async Task A_press_that_does_not_go_says_which_of_the_three_reasons_it_was()
    {
        Assert.Equal((PressEnd.NoKey, "no key"), Short(await _press.RunAsync(Action("spaceship_general/v_open_all_doors"), PressAs.Button)));
        _keyboard.WhyNot = "Star Citizen is not the window in front";
        var behind = await _press.RunAsync(Action("spaceship_movement/v_atc_request"), PressAs.Button);
        Assert.Equal((PressEnd.NotSent, "game not in front"), Short(behind));
        Assert.Equal(_keyboard.WhyNot, behind.Why);
        Assert.Equal((PressEnd.NoKeyboard, "app can't press"),
            Short(await new GamePress(_library, _install).RunAsync(Action("spaceship_movement/v_atc_request"), PressAs.Button)));

        static (PressEnd, string?) Short(PressResult r) => (r.End, r.Word);
    }

    /// <summary>A plugin that stopped waiting must not have its key go down after it has gone.</summary>
    [Fact]
    public async Task A_press_given_up_on_is_not_pressed_late()
    {
        var done = await _press.RunAsync(Action("spaceship_movement/v_atc_request"), PressAs.Button, new CancellationToken(canceled: true));
        Assert.Equal(PressEnd.NotSent, done.End);
        Assert.Empty(_keyboard.Did);
    }

    [Fact]
    public void Only_voice_looks_before_it_presses()
    {
        Assert.True(PressAs.Voice is { ChecksState: true, FollowsSituation: true });
        Assert.True(PressAs.Button is { ChecksState: false, FollowsSituation: false });
        using var held = new HeldKeys(_keyboard);
        Assert.True(Deck(new("a/b", Press: "p"), held) is { ChecksState: false, FollowsSituation: false });
    }

    [Fact]
    public void A_wheel_notch_goes_the_way_the_key_was_built_and_never_by_the_games_route()
    {
        var game = ControlCatalogue.Parse(XDocument.Parse(VoiceCommandTests.Catalogue), new Dictionary<string, string>()) with
        { Actions = [new ActionInfo("spaceship_mining", "v_increase_mining_throttle", "Mining power", "", "", "maxis_z", "", "", "press", "")] };
        const string Id = "spaceship_mining/v_increase_mining_throttle";
        foreach (var way in new[] { "mwheel_up", "mwheel_down" })
        {
            var how = StreamDeckProfiles.DeckPress(new(Id, Press: "p", Key: way), _ => new(true), game, () => null);
            var plan = how.Key!(VoiceBinding.Plan(Action(Id), game, null));
            Assert.Equal([way], plan.Keys);
            Assert.True(plan.CanPress);
            Assert.Null(how.GameHold(0));
        }
    }
}

/// <summary>The deck's endpoint over HTTP: the new plugin, the old one, and what each is told.</summary>
[Collection("server")]
public class StreamDeckPressEndpointTests : IClassFixture<StreamDeckPressEndpointTests.WithKeyboard>
{
    public sealed class WithKeyboard : ServerUnderTest
    {
        internal NotedKeyboard Noted { get; } = new();
        protected override IGameKeyboard? Keyboard => Noted;
    }

    private const string Atc = "spaceship_movement/v_atc_request", Url = "/api/streamdeck/press";
    private readonly WithKeyboard _server;

    public StreamDeckPressEndpointTests(WithKeyboard server)
    {
        _server = server;
        _server.Noted.WhyNot = null;
        _server.Noted.Forget();
        GamePressTests.Give(_server.Services.GetRequiredService<LogLibrary>(), VoiceCommandTests.Catalogue);
    }

    private Task<JsonElement> Press(object body) => _server.Posted(Url, body);

    [Fact]
    public async Task A_new_plugin_has_the_app_hold_the_key_until_the_finger_lifts()
    {
        var down = await Press(new { press = "h1", action = Atc, holdMs = 0, tap = false, key = "lalt+n" });
        Assert.Equal("app", down.GetProperty("route").GetString());
        Assert.True(down.GetProperty("ok").GetBoolean());
        Assert.True(down.GetProperty("held").GetBoolean());
        Assert.Equal(["down lalt+n"], _server.Noted.Did);

        Assert.True((await Press(new { press = "h1", phase = "held" })).GetProperty("held").GetBoolean());
        Assert.False((await Press(new { press = "h1", phase = "up" })).GetProperty("held").GetBoolean());
        Assert.Equal(["down lalt+n", "up lalt+n"], _server.Noted.Did);
        Assert.False((await Press(new { press = "h1", phase = "held" })).GetProperty("held").GetBoolean());
    }

    /// <summary>
    /// Self destruct waits half a second, and that is its safety catch: the key
    /// is down only while the finger is, not for the hold voice and the MFD give it.
    /// </summary>
    [Fact]
    public async Task A_brush_of_self_destruct_does_not_hold_it()
    {
        await Press(new { press = "sd", action = "spaceship_general/v_self_destruct", holdMs = 0, tap = false });
        var clock = System.Diagnostics.Stopwatch.StartNew();
        await Press(new { press = "sd", phase = "up" });
        Assert.Equal(["down backspace", "up backspace"], _server.Noted.Did);
        Assert.True(clock.ElapsedMilliseconds < 450, $"up after {clock.ElapsedMilliseconds} ms");
    }

    [Fact]
    public async Task A_key_with_no_action_presses_what_is_written_on_it()
    {
        // Placed by hand from the plugin's own list, or built before 1.3.54.
        Assert.True((await Press(new { press = "k1", key = "ralt+r", tap = true })).GetProperty("ok").GetBoolean());
        // A tap key is let go by the app; wait for it, or the next test sees it.
        for (var i = 0; i < 200 && _server.Noted.Did.Count < 2; i++) await Task.Delay(10);
        Assert.Equal(["down ralt+r", "up ralt+r"], _server.Noted.Did);
        var unknown = await Press(new { press = "k2", key = "ralt+banana" });
        Assert.False(unknown.GetProperty("ok").GetBoolean());
        Assert.Contains("banana", unknown.GetProperty("why").GetString());
    }

    /// <summary>
    /// A plugin before 1.2.13.0 sends no press name and presses the key in its
    /// profile when told to. Pressing it here as well would press it twice.
    /// </summary>
    [Fact]
    public async Task An_old_plugin_is_still_told_to_press_the_key_itself()
    {
        var old = await Press(new { action = Atc, holdMs = 0, tap = false });
        Assert.Equal("key", old.GetProperty("route").GetString());
        var finger = await Press(new { action = "spaceship_general/v_self_destruct", holdMs = 0, tap = false });
        Assert.Equal("key", finger.GetProperty("route").GetString());
        Assert.Empty(_server.Noted.Did);
        Assert.Equal(HttpStatusCode.BadRequest, (await _server.Post(Url, new { key = "ralt+r" })).StatusCode);
    }

    [Fact]
    public async Task A_key_that_could_not_be_pressed_says_why_and_is_not_held()
    {
        _server.Noted.WhyNot = "Star Citizen is not the window in front";
        var behind = await Press(new { press = "b1", action = Atc });
        Assert.False(behind.GetProperty("ok").GetBoolean());
        Assert.False(behind.GetProperty("held").GetBoolean());
        Assert.Equal("game not in front", behind.GetProperty("word").GetString());
        Assert.Equal("no key", (await Press(new { press = "b2", action = "spaceship_general/v_open_all_doors" })).GetProperty("word").GetString());
    }

    /// <summary>
    /// The finger's word crosses loopback once each way. Measured here so a
    /// change that made it slow would be seen; the limit is far above what a
    /// desktop shows (a millisecond or so) because CI runners are not desktops.
    /// </summary>
    [Fact]
    public async Task The_word_that_a_finger_lifted_does_not_dawdle()
    {
        var took = new List<double>();
        for (var i = 0; i < 60; i++)
        {
            await Press(new { press = "t" + i, action = Atc, tap = false });
            await Task.Delay(65);
            var clock = System.Diagnostics.Stopwatch.StartNew();
            await Press(new { press = "t" + i, phase = "up" });
            took.Add(clock.Elapsed.TotalMilliseconds);
        }
        took.Sort();
        Assert.True(took[30] < 50, $"median {took[30]:0.0} ms");
    }

    [Fact]
    public async Task The_trigger_that_went_round_the_pipeline_is_gone() =>
        Assert.Equal(HttpStatusCode.NotFound, (await _server.Post("/api/telemetry/trigger", new { action = "v_eject" })).StatusCode);
}
