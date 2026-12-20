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

        Assert.Contains("location", cards);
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
        store.Save(new OverlayLayout(["now"], ["location", "ship"], "normal"));

        var reopened = new OverlayLayoutStore(_directory).Current;

        Assert.Equal(["location", "ship"], reopened.Cards);
    }

    [Fact]
    public void Saving_records_what_the_app_offered()
    {
        var store = new OverlayLayoutStore(_directory);
        var saved = store.Save(new OverlayLayout(["now"], ["location"], "normal"));

        Assert.Equal(OverlayLayout.SelectableCards, saved.Known);
    }

    [Fact]
    public void High_visibility_survives_saving_the_layout()
    {
        var store = new OverlayLayoutStore(_directory);

        var saved = store.Save(new OverlayLayout(["now"], ["location"], "normal", HighContrast: true));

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

        var saved = store.Save(new OverlayLayout(["nonsense"], ["location", "nonsense"], "silly"));

        Assert.Equal(["now"], saved.Tabs);
        Assert.Equal(["location"], saved.Cards);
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
    /// His layout on 2026-12-04: saved by a build that left telemetry out, so
    /// the Instruments tick was hidden, yet the card was recorded as offered
    /// and stayed off. It is switched on once (1.2.117).
    /// </summary>
    [Fact]
    public void A_layout_saved_without_telemetry_gets_the_instruments_card_once()
    {
        WriteLayout("""{"Tabs":["now"],"Cards":["location","ship"],"Density":"compact","Known":["location","briefing","ship","session","handle","feed","stats","party","respawn","job","checklist","trip","trade","refinery","event","target","fracture","instruments"],"HighContrast":false,"PopTarget":true}""");

        var store = new OverlayLayoutStore(_directory);
        // The console (1.3.75) is new to this layout too, so it arrives with it.
        Assert.Equal(["console", "location", "ship", "instruments"], store.Current.Cards);

        // Switched off where the tick can be seen, it stays off.
        var saved = store.Save(new OverlayLayout(["now"], ["location", "ship"], "compact"));
        Assert.True(saved.TelemetryOffered);
        Assert.Equal(["location", "ship"], new OverlayLayoutStore(_directory).Current.Cards);
    }

    /// <summary>
    /// The Telemetry view (1.2.118) is the first tab added since tabs were
    /// recorded, so a saved layout gets it once, and keeps it off once it
    /// has been switched off where its tick could be seen.
    /// </summary>
    [Fact]
    public void The_telemetry_view_arrives_once_and_stays_off_when_switched_off()
    {
        WriteLayout("""{"Tabs":["now","map","commodities","market"],"Cards":["location"],"Density":"compact","Known":["location","briefing","ship","session","handle","feed","stats","party","respawn","job","checklist","trip","trade","refinery","event","target","fracture","instruments"],"HighContrast":false,"PopTarget":true,"TelemetryOffered":true}""");

        var store = new OverlayLayoutStore(_directory);
        Assert.Equal(["now", "telemetry", "map", "commodities", "market"], store.Current.Tabs);

        var saved = store.Save(new OverlayLayout(["now", "map"], ["location"], "compact"));
        Assert.Equal(OverlayLayout.SelectableTabs, saved.KnownTabs);
        Assert.Equal(["now", "map"], new OverlayLayoutStore(_directory).Current.Tabs);
    }
}
