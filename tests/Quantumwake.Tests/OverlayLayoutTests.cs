using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// What the overlay shows. The interesting case is upgrade: a layout saved
/// before a card existed must not read as "the user switched it off".
/// </summary>
public class OverlayLayoutTests : IDisposable
{
    private readonly string _directory =
        Path.Combine(Path.GetTempPath(), $"qw-overlay-{Guid.NewGuid():N}");

    private string LayoutPath => Path.Combine(_directory, "overlay-layout.json");

    private void WriteLayout(string json)
    {
        Directory.CreateDirectory(_directory);
        File.WriteAllText(LayoutPath, json);
    }

    [Fact]
    public void A_card_added_since_the_layout_was_saved_arrives_switched_on()
    {
        // No "known" list: written before the app recorded what it offered.
        WriteLayout("""{"Tabs":["now"],"Cards":["location","ship"],"Density":"normal"}""");

        var cards = new OverlayLayoutStore(_directory).Current.Cards;

        Assert.Contains("console", cards);
        Assert.Contains("trip", cards);
        Assert.DoesNotContain("feed", cards);
    }

    [Fact]
    public void The_console_arrives_switched_on_in_a_layout_saved_before_it()
    {
        // Saved by 1.3.74, which offered everything but the console (1.3.75).
        WriteLayout("""
            {"Tabs":["now"],"Cards":["location","ship","feed"],"Density":"compact",
             "Known":["location","briefing","ship","session","handle","feed","stats","party","respawn","job","checklist","trip","trade","refinery","event","target","fracture","instruments"],
             "TelemetryOffered":true}
            """);

        var cards = new OverlayLayoutStore(_directory).Current.Cards;

        Assert.Contains("console", cards);
        Assert.DoesNotContain("briefing", cards);
    }

    [Fact]
    public void The_contract_and_gauges_leave_the_console_without_leaving_the_overlay()
    {
        // Saved by 1.4.18: the contract and the gauge groups rode with the
        // console, so where the console was on they were on, and stay so.
        WriteLayout(Saved118("console", "feed"));
        var withConsole = new OverlayLayoutStore(_directory).Current.Cards;
        Assert.Contains("contract", withConsole);
        Assert.Contains("gauges", withConsole);

        // Where the console was off, nobody saw them, and nobody does now.
        WriteLayout(Saved118("feed"));
        var without = new OverlayLayoutStore(_directory).Current.Cards;
        Assert.DoesNotContain("contract", without);
        Assert.DoesNotContain("gauges", without);
    }

    [Fact]
    public void The_evening_cards_are_offered_but_arrive_off()
    {
        WriteLayout(Saved118("console", "feed"));
        var layout = new OverlayLayoutStore(_directory).Current;
        foreach (var card in OverlayLayout.ArriveOff)
        {
            Assert.DoesNotContain(card, layout.Cards);
            Assert.Contains(card, layout.Known!);
        }
        // A fresh install too: the default is everything else.
        Assert.Empty(OverlayLayout.Default.Cards.Intersect(OverlayLayout.ArriveOff));
        // The ship panel is the cockpit display's job, and the widget has no room for it.
        Assert.DoesNotContain("panel", OverlayLayout.SelectableCards);
    }

    private static string Saved118(params string[] cards) =>
        $$"""
        {"Tabs":["now"],"Cards":[{{string.Join(",", cards.Select(c => $"\"{c}\""))}}],"Density":"compact",
         "Known":["console","location","briefing","ship","session","handle","feed","stats","party","respawn","job","checklist","trip","trade","refinery","event","target","fracture","instruments"],
         "TelemetryOffered":true}
        """;

    [Fact]
    public void A_card_switched_off_stays_off()
    {
        var store = new OverlayLayoutStore(_directory);
        store.Save(new OverlayLayout(["now"], ["console", "feed"], "normal"));

        var reopened = new OverlayLayoutStore(_directory).Current;

        Assert.Equal(["console", "feed"], reopened.Cards);
    }

    [Fact]
    public void Saving_records_what_the_app_offered()
    {
        var store = new OverlayLayoutStore(_directory);
        var saved = store.Save(new OverlayLayout(["now"], ["feed"], "normal"));

        Assert.Equal(OverlayLayout.SelectableCards, saved.Known);
    }

    [Fact]
    public void High_visibility_survives_saving_the_layout()
    {
        var store = new OverlayLayoutStore(_directory);

        var saved = store.Save(new OverlayLayout(["now"], ["feed"], "normal", HighContrast: true));

        Assert.True(saved.HighContrast);
        Assert.True(new OverlayLayoutStore(_directory).Current.HighContrast);
    }

    [Fact]
    public void The_target_pop_is_on_unless_switched_off_and_survives_saving()
    {
        Assert.True(OverlayLayout.Default.PopTarget);
        // A layout saved before the switch existed reads as on.
        Assert.True(System.Text.Json.JsonSerializer.Deserialize<OverlayLayout>(
            """{"Tabs":["now"],"Cards":["target"],"Density":"normal"}""")!.PopTarget);

        var store = new OverlayLayoutStore(_directory);
        Assert.False(store.Save(new OverlayLayout(["now"], ["target"], "normal", PopTarget: false)).PopTarget);
        Assert.False(new OverlayLayoutStore(_directory).Current.PopTarget);
    }

    [Fact]
    public void Unknown_names_are_dropped_and_the_widget_keeps_a_tab()
    {
        var store = new OverlayLayoutStore(_directory);

        var saved = store.Save(new OverlayLayout(["nonsense"], ["feed", "location", "nonsense"], "silly"));

        Assert.Equal(["now"], saved.Tabs);
        Assert.Equal(["feed"], saved.Cards);
        Assert.Equal("normal", saved.Density);
    }

    [Fact]
    public void A_corrupt_layout_falls_back_to_the_default()
    {
        WriteLayout("{ not json");

        Assert.Equal(OverlayLayout.Default.Cards, new OverlayLayoutStore(_directory).Current.Cards);
    }

    public void Dispose()
    {
        GC.SuppressFinalize(this);

        try
        {
            if (Directory.Exists(_directory))
                Directory.Delete(_directory, recursive: true);
        }
        catch (IOException)
        {
            // A leftover temp directory is not worth failing a test run over.
        }
    }

    /// <summary>
    /// The Current status and Instruments cards and the Telemetry tab were
    /// folded into the console, the gauges and "All readings". A layout that
    /// had one keeps what it showed, and one that had none grows no card.
    /// </summary>
    [Theory]
    [InlineData("\"now\",\"telemetry\",\"map\"", "\"console\",\"feed\"", "now,map", "console,readings,feed")]
    [InlineData("\"telemetry\"", "\"console\"", "now", "console,readings")] // the tab alone: Now is where it went
    [InlineData("\"now\"", "\"location\",\"ship\",\"feed\"", "now", "console,readings,feed")] // the status card, with the console off
    [InlineData("\"now\"", "\"console\",\"instruments\"", "now", "console,gauges,readings")] // the instruments, with the gauges off
    [InlineData("\"now\",\"map\"", "\"console\"", "now,map", "console")] // Minimal stays minimal
    public void What_was_folded_leaves_its_replacement_on(string tabs, string cards, string tabsAfter, string cardsAfter)
    {
        WriteLayout($$"""
            {"Tabs":[{{tabs}}],"Cards":[{{cards}}],"Density":"compact",
             "Known":["console","contract","gauges","tonight","money","perf","location","briefing","ship","session","handle","feed","stats","party","respawn","job","checklist","trip","trade","refinery","event","target","fracture","instruments"],
             "HighContrast":true,"PopTarget":true,"TelemetryOffered":true,
             "KnownTabs":["now","telemetry","jobs","map","commodities","market","loadout","stash","logbook","fleet","places"]}
            """);

        var store = new OverlayLayoutStore(_directory);
        Assert.Equal(tabsAfter, string.Join(',', store.Current.Tabs));
        Assert.Equal(cardsAfter, string.Join(',', store.Current.Cards));
        Assert.True(store.Current.HighContrast);

        // Switched off where its tick can be seen, it stays off.
        store.Save(new OverlayLayout(["now"], ["console"], "compact"));
        Assert.Equal(["console"], new OverlayLayoutStore(_directory).Current.Cards);
    }
}
