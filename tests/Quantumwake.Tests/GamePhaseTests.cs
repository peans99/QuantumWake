using Quantumwake.Core.Telemetry;
using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// 5.0's game block (1.4.6): main menu, loading or in game, the pause menu and
/// the mode, used where it makes the numbers more honest. None of it has been
/// seen in a real stream yet, so a frame without it must change nothing.
/// </summary>
public sealed class GamePhaseTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qw-phase-" + Guid.NewGuid().ToString("N"));
    private static readonly DateTimeOffset T0 = new(2026, 12, 19, 20, 0, 0, TimeSpan.Zero);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    private static TelemetryFrame F(params (string Path, object Value)[] values) =>
        TelemetryFrame.Decode(TelemetryEncoder.Encode(values.Select(v => new KeyValuePair<string, object>(v.Path, v.Value))));

    [Fact]
    public void A_stream_without_the_game_block_says_nothing()
    {
        // 4.10's stream, and the stand-in game: a body and a ship, no game block.
        Assert.Null(GamePhase.Of(F(("actor.state.locomotion", "SEATED"), ("vehicle.state.class_name", "AEGS_Gladius"))));
        Assert.Null(GamePhase.Of(null));
    }

    [Fact]
    public void The_state_mode_and_menu_are_read_as_sent()
    {
        var phase = GamePhase.Of(F(("game.state", "IN_GAME"), ("game.game_mode", "SC_Default"), ("game.menu_open", true)))!;

        Assert.Equal(("IN_GAME", true, "SC_Default"), (phase.State, phase.MenuOpen, phase.Mode));
        Assert.False(phase.Arena);
        Assert.True(phase.CountsAsPlay);   // the universe does not stop for the pause menu
        Assert.Equal("in game · SC_Default · menu open", phase.Describe());
    }

    [Theory]
    [InlineData("FRONT_END", null, false)]
    [InlineData("LOADING", "SC_Default", false)]
    [InlineData("IN_GAME", "EA_Duel", false)]
    [InlineData("IN_GAME", "EA_VanduulSwarm", false)]
    [InlineData(null, "SC_Frontend", false)]
    [InlineData("IN_GAME", "SC_Default", true)]
    [InlineData("IN_GAME", null, true)]
    [InlineData("IN_GAME", "SC_SomethingNew", true)]   // a renamed universe mode is not an evening lost
    public void Only_universe_play_counts(string? state, string? mode, bool counts)
    {
        var values = new List<(string, object)>();
        if (state is not null) values.Add(("game.state", state));
        if (mode is not null) values.Add(("game.game_mode", mode));

        Assert.Equal(counts, GamePhase.Of(F([.. values]))!.CountsAsPlay);
    }

    [Fact]
    public void Time_in_the_menu_is_no_streamed_hour_and_the_span_does_not_bridge_it()
    {
        var store = new TelemetryWalletStore(_dir);
        for (var s = 0; s <= 60; s++) store.Note(T0.AddSeconds(s), 1_000);
        // Thirty seconds in the main menu: inside the two-minute gap, so before
        // 1.4.6 the span ran straight through it.
        for (var s = 61; s <= 90; s++) store.Note(T0.AddSeconds(s), 1_000, play: false);
        for (var s = 91; s <= 150; s++) store.Note(T0.AddSeconds(s), 1_000);

        var spans = store.Spans;

        Assert.Equal(2, spans.Count);
        Assert.Equal(TimeSpan.FromSeconds(60), spans[0].Length);
        Assert.Equal(T0.AddSeconds(91), spans[1].From);
    }

    [Fact]
    public void A_menu_with_no_balance_still_ends_the_span()
    {
        var store = new TelemetryWalletStore(_dir);
        store.Note(T0, 1_000);
        store.Note(T0.AddSeconds(30), 1_000);
        store.OutOfPlay();                      // the main menu sent no balance at all
        store.Note(T0.AddSeconds(60), 1_000);

        Assert.Equal(2, store.Spans.Count);
        Assert.Equal(TimeSpan.FromSeconds(30), store.Spans[0].Length);
    }

    [Fact]
    public void Money_moved_in_arena_commander_is_kept_but_not_credited()
    {
        var store = new TelemetryWalletStore(_dir);
        // A reading a minute, as the service's are a second: inside the gap throughout.
        for (var m = 0; m <= 71; m++)
            store.Note(T0.AddMinutes(m), m switch { < 30 => 1_000, < 40 => 2_000, < 71 => 9_000, _ => 9_500 }, play: m is < 31 or > 40);

        var rate = BalanceRates.Over(store.Points, store.Spans, T0.AddHours(2));

        Assert.Equal(1_000 + 500, rate.Net);
        Assert.Equal(1, rate.Hours, 6);
        Assert.Contains(store.Points, p => p.Balance == 9_000);
    }

    [Fact]
    public void The_logbook_keeps_the_games_state_as_a_topic()
    {
        using var book = new TelemetryLogbook(_dir);
        book.Take(F(("game.state", "LOADING")), T0);
        book.Take(F(("game.state", "IN_GAME"), ("game.game_mode", "SC_Default"), ("actor.state.locomotion", "ON_FOOT")), T0.AddSeconds(40));
        book.Take(F(("game.state", "IN_GAME"), ("game.game_mode", "SC_Default"), ("game.menu_open", true), ("actor.state.locomotion", "ON_FOOT")), T0.AddSeconds(50));

        var games = book.Read(T0.AddMinutes(-1)).Where(l => l.Topic == TelemetryTopics.Game).Select(l => l.Value);

        Assert.Equal(["loading", "in game · SC_Default", "in game · SC_Default · menu open"], games);
    }
}
