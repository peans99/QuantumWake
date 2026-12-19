using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// Pairing a tablet (1.3.77): a code shown on the PC, typed on the device,
/// traded for a secret that opens one write - pressing game actions.
/// </summary>
public sealed class TabletPairingTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qw-tablets-" + Guid.NewGuid().ToString("N"));
    private DateTimeOffset _now = new(2026, 12, 19, 20, 0, 0, TimeSpan.Zero);

    private TabletPairingStore Store() => new(_dir, () => _now);

    public void Dispose()
    {
        if (Directory.Exists(_dir)) Directory.Delete(_dir, recursive: true);
    }

    [Fact]
    public void The_code_shown_pairs_once_and_the_secret_then_presses()
    {
        var store = Store();
        var code = store.NewCode();

        var paired = store.Pair(code.Code, "iPad · Safari");

        Assert.NotNull(paired);
        Assert.Equal("iPad · Safari", paired.Value.Tablet.Name);
        Assert.NotNull(store.Press(paired.Value.Token));
        Assert.Null(store.Pair(code.Code, "again"));
        Assert.Null(store.Code);
    }

    [Fact]
    public void Only_a_hash_of_the_secret_is_written_down_and_it_survives_a_restart()
    {
        var store = Store();
        var token = store.Pair(store.NewCode().Code, "Tab")!.Value.Token;

        Assert.DoesNotContain(token, File.ReadAllText(Path.Combine(_dir, "tablets.json")));
        Assert.True(Store().Knows(token));
    }

    [Fact]
    public void A_late_code_is_refused()
    {
        var store = Store();
        var code = store.NewCode();
        _now += TabletPairingStore.CodeLife + TimeSpan.FromSeconds(1);

        Assert.Null(store.Pair(code.Code, "Tab"));
        Assert.Empty(store.Tablets);
    }

    [Fact]
    public void Five_wrong_guesses_burn_the_code()
    {
        var store = Store();
        var code = store.NewCode();
        var wrong = code.Code == "000000" ? "111111" : "000000";

        for (var i = 0; i < TabletPairingStore.WrongGuesses; i++)
            Assert.Null(store.Pair(wrong, "guesser"));

        Assert.Null(store.Pair(code.Code, "Tab"));
        Assert.Null(store.Code);
    }

    [Fact]
    public void A_forgotten_device_cannot_press_and_a_stranger_never_could()
    {
        var store = Store();
        var paired = store.Pair(store.NewCode().Code, "Tab")!.Value;

        Assert.True(store.Forget(paired.Tablet.Id));

        Assert.Null(store.Press(paired.Token));
        Assert.Null(store.Press("0123456789abcdef"));
        Assert.Null(store.Press(null));
    }

    [Fact]
    public void The_network_switch_is_kept_for_the_next_start()
    {
        Store().SetNetwork(true);

        Assert.True(Store().Current.Network);
    }

    [Fact]
    public void A_device_name_is_kept_short_and_printable()
    {
        var store = Store();
        var tablet = store.Pair(store.NewCode().Code, "\u0007" + new string('x', 200))!.Value.Tablet;

        Assert.Equal(new string('x', 48), tablet.Name);
    }

    /// <summary>The guard opens exactly the pairing call and, for a paired device, the press.</summary>
    [Fact]
    public void Off_the_pc_pairing_and_a_paired_press_are_the_only_writes()
    {
        Assert.True(LanGuard.AllowsFromElsewhere("POST", "/api/tablets/pair"));
        Assert.True(LanGuard.AllowsFromElsewhere("POST", "/api/game/press", paired: true));

        Assert.False(LanGuard.AllowsFromElsewhere("POST", "/api/game/press"));
        Assert.False(LanGuard.AllowsFromElsewhere("POST", "/api/tablets/code"));
        Assert.False(LanGuard.AllowsFromElsewhere("POST", "/api/tablets/network"));
        Assert.False(LanGuard.AllowsFromElsewhere("DELETE", "/api/tablets/ab12cd34"));
        Assert.False(LanGuard.AllowsFromElsewhere("POST", "/api/game/press/extra", paired: true));
        Assert.False(LanGuard.AllowsFromElsewhere("POST", "/api/wipe", paired: true));
        Assert.False(LanGuard.AllowsFromElsewhere("POST", "/api/uex/credentials", paired: true));
    }

    /// <summary>The request a tablet sends, as the server's guard sees it.</summary>
    [Fact]
    public void A_press_from_another_machine_passes_with_the_paired_secret_and_only_then()
    {
        var store = Store();
        var token = store.Pair(store.NewCode().Code, "Tab")!.Value.Token;

        static Microsoft.AspNetCore.Http.DefaultHttpContext Request(string method, string path, string? secret)
        {
            var ctx = new Microsoft.AspNetCore.Http.DefaultHttpContext();
            ctx.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("192.168.1.40");
            ctx.Request.Method = method;
            ctx.Request.Path = path;
            if (secret is not null) ctx.Request.Headers[TabletEndpoints.Header] = secret;
            return ctx;
        }

        Assert.True(TabletEndpoints.AllowsFromElsewhere(Request("POST", "/api/game/press", token), store));
        Assert.False(TabletEndpoints.AllowsFromElsewhere(Request("POST", "/api/game/press", null), store));
        Assert.False(TabletEndpoints.AllowsFromElsewhere(Request("POST", "/api/game/press", "guess"), store));
        Assert.False(TabletEndpoints.AllowsFromElsewhere(Request("POST", "/api/settings", token), store));
        Assert.NotNull(store.Tablets[0].LastPress);
    }
}

/// <summary>The pairing API on the PC, through the real server.</summary>
[Collection("server")]
public sealed class TabletEndpointTests : IClassFixture<ServerUnderTest>
{
    private readonly ServerUnderTest _server;

    public TabletEndpointTests(ServerUnderTest server) => _server = server;

    [Fact]
    public async Task The_pc_makes_a_code_a_device_pairs_with_it_and_the_pc_forgets_it()
    {
        var before = await _server.Get("/api/tablets");
        Assert.True(before.GetProperty("here").GetBoolean());
        Assert.False(before.GetProperty("listening").GetBoolean());

        var code = (await _server.Posted("/api/tablets/code")).GetProperty("code").GetString();
        Assert.Equal(code, (await _server.Get("/api/tablets")).GetProperty("code").GetString());

        var refused = await _server.Post("/api/tablets/pair", new { code = "nope", name = "x" });
        Assert.Equal(System.Net.HttpStatusCode.Forbidden, refused.StatusCode);

        var paired = await _server.Posted("/api/tablets/pair", new { code, name = "iPad · Safari" });
        Assert.False(string.IsNullOrEmpty(paired.GetProperty("token").GetString()));
        var id = paired.GetProperty("id").GetString()!;

        var listed = (await _server.Get("/api/tablets")).GetProperty("tablets");
        Assert.Contains(listed.EnumerateArray(), t => t.GetProperty("name").GetString() == "iPad · Safari");
        Assert.False(listed.EnumerateArray().First().TryGetProperty("tokenHash", out _));

        Assert.True((await _server.Delete($"/api/tablets/{id}")).IsSuccessStatusCode);
        Assert.Empty((await _server.Get("/api/tablets")).GetProperty("tablets").EnumerateArray());
    }

    [Fact]
    public async Task The_network_switch_says_it_needs_a_restart()
    {
        var on = await _server.Posted("/api/tablets/network", new { on = true });
        Assert.True(on.GetProperty("restart").GetBoolean());

        var off = await _server.Posted("/api/tablets/network", new { on = false });
        Assert.False(off.GetProperty("restart").GetBoolean());
    }
}
