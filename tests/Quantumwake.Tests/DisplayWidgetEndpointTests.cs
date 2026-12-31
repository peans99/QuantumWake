using System.Net;
using Microsoft.Extensions.DependencyInjection;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// The dashboard's way to the cockpit display's windows: that each route asks
/// the shell the thing it names, and what it answers when there is no shell.
/// The shell itself is WPF and not reachable from here.
/// </summary>
[Collection("server")]
public class DisplayWidgetEndpointTests : IClassFixture<ServerUnderTest>, IDisposable
{
    private readonly ServerUnderTest _server;
    private readonly DisplayBridge _bridge;

    public DisplayWidgetEndpointTests(ServerUnderTest server)
    {
        _server = server;
        _bridge = server.Services.GetRequiredService<DisplayBridge>();
    }

    public void Dispose() => _bridge.Widgets = null;

    private sealed class Shell : IDisplayWidgets
    {
        public List<string> Asked { get; } = [];
        public DisplayWidgetRefusal? Answer { get; set; }

        private DisplayWidgetRefusal? Ask(string what) { Asked.Add(what); return Answer; }

        public DisplayWidgetsState State() => new(true, true, false, "Ctrl+Alt+W", "Desk",
            [new("head", "Headline", 520, 120, 260, 60)],
            [new("w1", "head", "Headline", "screen 2, top left", "side", 0, 0, 520, 120, false, 100, false, false, true, true, true, false)],
            [new("Desk", true, 1)], [new("side", 2, 3440, 374, 1920, 1080, false, 1)])
        {
            Shape = "separate", Starters = [new("deck", "Flight deck", "One cluster.", "side", true, false, false, false, [new("head", 0, 0, 520, 120)])]
        };
        public DisplayWidgetRefusal? Add(DisplayWidgetChange change) => Ask($"add {change}");
        public DisplayWidgetRefusal? Update(string id, DisplayWidgetChange change) => Ask($"update {id} {change}");
        public DisplayWidgetRefusal? Remove(string id) => Ask($"remove {id}");
        public DisplayWidgetRefusal? Hide(bool hidden) => Ask($"hide {hidden}");
        public DisplayWidgetRefusal? SwitchLayout(string? name) => Ask($"switch {name}");
        public DisplayWidgetRefusal? SaveLayout(string? name) => Ask($"save {name}");
        public DisplayWidgetRefusal? DeleteLayout(string? name) => Ask($"delete {name}");
        public DisplayWidgetRefusal? SetShape(string? shape) => Ask($"shape {shape}");
        public DisplayWidgetRefusal? ApplyStarter(DisplayStarterBody starter) => Ask($"starter {starter}");
    }

    [Fact]
    public async Task Without_the_desktop_app_there_is_nothing_to_list_and_nothing_is_pretended()
    {
        var state = await _server.Get("/api/display/widgets");
        Assert.False(state.GetProperty("available").GetBoolean());
        Assert.Equal(0, state.GetProperty("windows").GetArrayLength());

        Assert.Equal(HttpStatusCode.Conflict, (await _server.Post("/api/display/widgets", new { widget = "head" })).StatusCode);
        Assert.Equal(HttpStatusCode.Conflict, (await _server.Delete("/api/display/widgets/w1")).StatusCode);
    }

    [Fact]
    public async Task Every_route_asks_the_shell_what_it_names_and_answers_with_the_whole_state()
    {
        var shell = new Shell();
        _bridge.Widgets = shell;

        var added = await _server.Posted("/api/display/widgets", new { widget = "head", seeThrough = true, opacity = 60, x = 12 });
        Assert.Equal("Desk", added.GetProperty("layout").GetString());
        Assert.Equal("screen 2, top left", added.GetProperty("windows")[0].GetProperty("place").GetString());
        Assert.Equal(260, added.GetProperty("widgets")[0].GetProperty("minWidth").GetInt32());

        await _server.Posted("/api/display/widgets/w1", new { pinned = true, onlyWhenActive = true });
        Assert.Equal(HttpStatusCode.OK, (await _server.Delete("/api/display/widgets/w1")).StatusCode);
        await _server.Posted("/api/display/hide?hidden=true");
        await _server.Posted("/api/display/window-layouts/switch", new { name = "Over the game" });
        await _server.Posted("/api/display/window-layouts/save", new { name = "Mining" });
        await _server.Posted("/api/display/window-layouts/delete", new { name = "Mining" });
        var one = await _server.Posted("/api/display/shape", new { shape = "one" });
        await _server.Posted("/api/display/window-layouts/starter", new { id = "deck", monitor = "side", replace = true });
        await _server.Posted("/api/display/widgets/w1", new { still = true });

        Assert.Equal("separate", one.GetProperty("shape").GetString());
        Assert.False(one.GetProperty("fresh").GetBoolean());
        Assert.Equal("showing", one.GetProperty("windows")[0].GetProperty("status").GetString());
        Assert.Equal(520, one.GetProperty("starters")[0].GetProperty("pieces")[0].GetProperty("width").GetInt32());

        Assert.Equal(
        [
            $"add {new DisplayWidgetChange("head", true, 60, X: 12)}",
            $"update w1 {new DisplayWidgetChange(Pinned: true, OnlyWhenActive: true)}",
            "remove w1", "hide True", "switch Over the game", "save Mining", "delete Mining",
            "shape one", $"starter {new DisplayStarterBody("deck", "side", true)}", $"update w1 {new DisplayWidgetChange(Still: true)}"
        ], shell.Asked);
    }

    [Fact]
    public async Task A_refusal_says_why_and_whether_it_was_the_thing_or_the_asking()
    {
        var shell = new Shell { Answer = new("There is no widget of that name.") };
        _bridge.Widgets = shell;
        var refused = await _server.Post("/api/display/widgets", new { widget = "warp-core" });
        Assert.Equal(HttpStatusCode.BadRequest, refused.StatusCode);
        Assert.Contains("no widget of that name", await ServerUnderTest.Refusal(refused));

        shell.Answer = new("That widget is not open.", Missing: true);
        Assert.Equal(HttpStatusCode.NotFound, (await _server.Post("/api/display/widgets/w9", new { pinned = true })).StatusCode);

        // The pilot's own layout is not written over without a yes.
        shell.Answer = new("You have a layout called Flight deck.", Taken: true);
        var taken = await _server.Post("/api/display/window-layouts/starter", new { id = "deck" });
        Assert.Equal(HttpStatusCode.Conflict, taken.StatusCode);
        Assert.Contains("\"taken\":true", await taken.Content.ReadAsStringAsync());
    }
}
