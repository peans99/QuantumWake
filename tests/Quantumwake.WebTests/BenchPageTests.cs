namespace Quantumwake.WebTests;

/// <summary>
/// The test bench's own page (src/Quantumwake.LogSim/bench.html). It is not
/// served by the app, so nothing else here loads it, and from 1.2.108 to
/// 1.3.57 its script carried a line break inside a string: a syntax error
/// that left every button on the page dead while the page itself still drew.
/// </summary>
public class BenchPageTests
{
    private static string Script()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        var html = File.ReadAllText(Path.Combine(dir!.FullName, "src", "Quantumwake.LogSim", "bench.html"));
        var start = html.LastIndexOf("<script>", StringComparison.Ordinal) + "<script>".Length;
        return html[start..html.LastIndexOf("</script>", StringComparison.Ordinal)];
    }

    [Fact]
    public void The_bench_pages_script_parses()
    {
        // Parsing only: the script wants a real page and the bench behind it.
        var exception = Record.Exception(() => Jint.Engine.PrepareScript(Script()));
        Assert.Null(exception);
    }

    [Fact]
    public void The_bench_page_offers_every_answer_the_game_gives()
    {
        var script = Script();
        // TriggerStatus (src/Quantumwake.Core/Telemetry/TelemetryActions.cs), less Unspecified.
        foreach (var status in new[] { "Ok", "UnknownAction", "MapInactive", "RateLimited", "Failed", "HoldNotAllowed", "Filtered" })
            Assert.Contains($"'{status}'", script);
    }
}
