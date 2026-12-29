using Microsoft.Extensions.Logging.Abstractions;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// Mark here (1.4.63): one press or one phrase opens chat, types
/// <c>/showlocation</c>, waits for the game's copy and keeps it as a point.
/// The game is played by a fake keyboard that copies a location when Enter
/// sends the command, as the real one does.
/// </summary>
public sealed class LocationMarkerTests : IDisposable
{
    private const string Here = "Coordinates: x:-9641671346.904709 y:-11490734321.189394 z:-91805.115677";
    private const string TwelveKmOn = "Coordinates: x:-9641659346.904709 y:-11490734321.189394 z:-91805.115677";

    private readonly string _root = Path.Combine(Path.GetTempPath(), "qw-mark-" + Guid.NewGuid().ToString("N"));
    private readonly SessionStore _store = new(":memory:");
    private readonly LogLibrary _library;
    private readonly ScreenReadingStore _readings;
    private readonly TombstoneStore _deleted;
    private readonly Clip _clipboard = new();
    private readonly Game _game;
    private readonly Voice _voice = new();

    public LocationMarkerTests()
    {
        Directory.CreateDirectory(_root);
        _library = new LogLibrary(_store);
        _readings = new ScreenReadingStore(Path.Combine(_root, "data"));
        _deleted = new TombstoneStore(Path.Combine(_root, "data"));
        _game = new Game(_clipboard);
    }

    public void Dispose()
    {
        _store.Dispose();
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private LocationMarker Marker(IGameKeyboard? keyboard)
    {
        var voiceCommands = new VoiceCommandService(new VoiceCommandStore(Path.Combine(_root, "voice")), _library, new NoSticks(),
            NullLogger<VoiceCommandService>.Instance);
        return new LocationMarker(new ScreenInsightService(_library, _readings, clipboard: _clipboard), _readings, _deleted,
            voiceCommands, NullLogger<LocationMarker>.Instance, keyboard, _voice)
        {
            TypedWaitFor = TimeSpan.FromSeconds(2),
            PilotWaitFor = TimeSpan.FromMilliseconds(600),
            ChatOpensFor = 0,
            ChatPlan = () => new KeyPlan(["enter"], VoiceBinding.TapSeconds, 1, "Enter", true),
        };
    }

    private static MarkCommand Mark(string id) => VoiceCommands.Marks.Single(m => m.Command.Id == id);

    [Fact]
    public async Task One_press_opens_chat_types_the_command_and_keeps_the_spot()
    {
        _game.Copies = Here;
        var outcome = await Marker(_game).RunAsync(Mark("markhere"));

        Assert.True(outcome.Ok, outcome.Message);
        // Chat opened by its own key, the command typed, Enter to send it.
        Assert.Equal(["press enter", "type /showlocation", "press enter"], _game.Did);
        var point = Assert.Single(_readings.Pinned());
        Assert.Equal(-9641671346.904709, point.X, 3);
        Assert.Equal("General", point.Category);
        Assert.Equal("Marked", outcome.Spoken);
    }

    [Fact]
    public async Task The_same_spot_marked_twice_is_still_a_fresh_copy()
    {
        // Standing still, the game copies the very text already there: only
        // the clipboard's change count tells the new copy from the old one.
        _clipboard.Text = Here;
        _game.Copies = Here;
        var outcome = await Marker(_game).RunAsync(Mark("markhere"));

        Assert.True(outcome.Ok, outcome.Message);
        Assert.Single(_readings.Pinned());
    }

    [Fact]
    public async Task Marking_the_mothership_again_moves_it_and_keeps_its_note()
    {
        var marker = Marker(_game);
        _game.Copies = Here;
        var first = (await marker.RunAsync(Mark("markmothership"))).Point!;
        Assert.Equal("Mothership", first.Label);
        Assert.Equal("Meet point", first.Category);
        _readings.UpdatePin(first.SourceAt, null, null, "Polaris, hangar 2 open");

        await Task.Delay(5); // a new copy is a new moment, which is its identity
        _game.Copies = TwelveKmOn;
        var moved = await marker.RunAsync(Mark("markmothership"));

        var point = Assert.Single(_readings.Pinned());
        Assert.Equal(-9641659346.904709, point.X, 3);
        Assert.Equal("Polaris, hangar 2 open", point.Note);
        Assert.Contains("moved", moved.Message);
        // The old spot is remembered as removed, so a restore asks first.
        Assert.Contains(_deleted.All(), t => t.Store == TombstoneStore.Kinds.Pins && t.Id == PinnedLocation.IdFor(first.SourceAt));
    }

    [Fact]
    public async Task A_mining_spot_marked_again_is_another_spot()
    {
        var marker = Marker(_game);
        _game.Copies = Here;
        await marker.RunAsync(Mark("markmining"));
        await Task.Delay(5);
        _game.Copies = TwelveKmOn;
        await marker.RunAsync(Mark("markmining"));

        Assert.Equal(2, _readings.Pinned().Count(p => p.Label == "Mining spot"));
    }

    [Fact]
    public async Task How_far_says_the_distance_to_the_named_point()
    {
        var marker = Marker(_game);
        _game.Copies = Here;
        await marker.RunAsync(Mark("markmothership"));
        await Task.Delay(5);
        _game.Copies = TwelveKmOn;

        var outcome = await marker.RunAsync(Mark("farmothership"));

        Assert.True(outcome.Ok, outcome.Message);
        Assert.Equal(12_000, outcome.Metres!.Value, 0);
        Assert.Equal("Mothership, 12 kilometres", outcome.Spoken);
        // Measuring keeps the reading (the Points page measures from it) but pins nothing.
        Assert.Single(_readings.Pinned());
    }

    [Fact]
    public async Task How_far_to_a_point_never_marked_says_so()
    {
        _game.Copies = Here;
        var outcome = await Marker(_game).RunAsync(Mark("farbase"));

        Assert.False(outcome.Ok);
        Assert.Equal("No base marked", outcome.Spoken);
    }

    [Fact]
    public async Task Without_a_keyboard_it_waits_for_the_pilot_to_type_it()
    {
        var marker = Marker(keyboard: null);
        var waiting = marker.RunAsync(Mark("markhere"));
        await Task.Delay(150);
        _clipboard.Copy(Here); // the pilot typed it

        var outcome = await waiting;
        Assert.True(outcome.Ok, outcome.Message);
        Assert.Contains("Type show location", _voice.Said);
    }

    [Fact]
    public async Task Nothing_copied_is_said_rather_than_kept()
    {
        _game.Copies = null; // a menu in the way: the command went nowhere
        var outcome = await Marker(_game).RunAsync(Mark("markhere"));

        Assert.False(outcome.Ok);
        Assert.Equal("No location copied", outcome.Spoken);
        Assert.Empty(_readings.Pinned());
    }

    [Fact]
    public async Task Text_that_is_not_a_location_is_not_kept()
    {
        _game.Copies = "my password";
        var outcome = await Marker(_game).RunAsync(Mark("markhere"));

        Assert.False(outcome.Ok);
        Assert.Empty(_readings.Clipboards());
    }

    [Theory]
    [InlineData(350, "350 metres")]
    [InlineData(12_000, "12 kilometres")]
    [InlineData(12_345, "12.3 kilometres")]
    [InlineData(348_000_000, "348,000 kilometres")]
    [InlineData(4_200_000_000, "4.2 gigametres")]
    public void Distances_are_said_in_the_unit_a_pilot_flies_by(double metres, string said) =>
        Assert.Equal(said, LocationMarker.SpokenDistance(metres));

    [Theory]
    [InlineData("mark here", "markhere")]
    [InlineData("bookmark this spot", "markhere")]
    [InlineData("drop a marker", "markhere")]
    [InlineData("mark the mothership", "markmothership")]
    [InlineData("mark our carrier", "markmothership")]
    [InlineData("mark home base", "markbase")]
    [InlineData("mark the rendezvous", "markmeet")]
    [InlineData("mark this wreck", "markwreck")]
    [InlineData("how far is the mothership", "farmothership")]
    [InlineData("distance to base", "farbase")]
    [InlineData("how far to my last mark", "farlast")]
    public void The_marking_phrases_reach_their_command(string said, string id) =>
        Assert.Equal(id, VoiceCommands.ForPhrase(said)?.Id);

    [Fact]
    public void No_marking_phrase_is_also_a_game_command()
    {
        // Every wording spelled out and matched against the game commands: a
        // shared one would press whichever was listed first.
        var game = VoiceCommands.All.SelectMany(c => c.Phrases.Select(PhrasePattern.Parse)).ToList();
        var clashes = VoiceCommands.Marks
            .SelectMany(m => m.Command.Phrases.SelectMany(p => PhrasePattern.Parse(p).Expand()).Select(w => (m.Command.Id, Wording: w)))
            .Where(x => game.Any(g => g.Matches(x.Wording)))
            .Select(x => $"{x.Wording} ({x.Id})")
            .ToList();
        Assert.Empty(clashes);
        Assert.Equal(VoiceCommands.Marks.Count, VoiceCommands.Marks.Select(m => m.Command.Id).Distinct().Count());
        Assert.All(VoiceCommands.Marks, m => Assert.Null(VoiceCommands.Find(m.Command.Id)));
    }

    [Fact]
    public void The_deck_has_a_key_for_each_and_the_press_goes_to_the_app()
    {
        var keys = StreamDeckProfiles.Commands(new Quantumwake.Core.Controls.ControlCatalogue([], []), null)
            .Where(c => c.Group == StreamDeckProfiles.PointsGroup).ToList();
        Assert.Equal(VoiceCommands.Marks.Count, keys.Count);
        Assert.All(keys, k => Assert.Null(k.Problem));
        var here = keys.Single(k => k.Id == "points/markhere");
        Assert.Equal("Mark\nHere", here.Label);
        var settings = StreamDeckProfiles.KeySettings(here, null, "http://127.0.0.1:31337/api/streamdeck/press");
        Assert.Equal("quantumwake/markhere", settings["action"]);
        Assert.Equal("", settings["keyOverride"]);
    }

    private sealed class Clip : IClipboardReader
    {
        public string? Text { get; set; }
        public long Count { get; private set; }

        public void Copy(string text)
        {
            Text = text;
            Count++;
        }

        public Task<string?> ReadTextAsync(CancellationToken token = default) => Task.FromResult(Text);
        public long? ChangeCount() => Count;
    }

    /// <summary>Star Citizen, as far as chat goes: Enter after the typed command copies <see cref="Copies"/>.</summary>
    private sealed class Game(Clip clipboard) : IGameKeyboard
    {
        public string? Copies { get; set; }
        public List<string> Did { get; } = [];
        private string _typed = "";

        public KeyPress Press(KeyPlan plan)
        {
            Did.Add("press " + string.Join('+', plan.Keys));
            if (plan.Keys is ["enter"] && _typed == LocationMarker.ShowLocation && Copies is not null) clipboard.Copy(Copies);
            if (plan.Keys is ["enter"]) _typed = _typed == LocationMarker.ShowLocation ? "" : _typed;
            return new KeyPress(true);
        }

        public KeyPress Type(string text)
        {
            Did.Add("type " + text);
            _typed = text;
            return new KeyPress(true);
        }

        public bool IsDown(string key) => false;
    }

    private sealed class Voice : ICalloutVoice
    {
        public List<string> Said { get; } = [];
        public void Say(string text) => Said.Add(text);
    }

    private sealed class NoSticks : IJoystickReader
    {
        public bool Available => false;
        public IReadOnlyList<JoystickDevice> Devices() => [];
        public IReadOnlyList<JoystickReading> Read() => [];
    }
}
