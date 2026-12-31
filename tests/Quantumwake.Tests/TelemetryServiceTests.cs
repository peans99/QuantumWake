using System.Net;
using Microsoft.Extensions.Logging.Abstractions;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;
using Quantumwake.LogSim;
using Quantumwake.Server;

namespace Quantumwake.Tests;

public class TelemetryEncoderTests
{
    [Theory]
    [InlineData(12)]   // on foot
    [InlineData(35)]   // seated, powered, on the pad
    [InlineData(55)]   // climbing, gear moving
    [InlineData(78)]   // space, missile warning
    [InlineData(127)]  // paid, back on foot
    public void Every_moment_of_the_flight_survives_the_wire(double seconds)
    {
        var moment = new TelemetryFlight().At(seconds - 0.1, seconds);

        var frame = TelemetryFrame.Decode(TelemetryEncoder.Encode(moment.Values, moment.Sections));

        Assert.Empty(frame.Unknown);
        foreach (var (path, value) in moment.Values)
        {
            var isDefault = value is false || value is 0 or 0L or 0f || value as string is "" or "UNSPECIFIED";
            if (isDefault)
                Assert.False(frame.Values.ContainsKey(path), $"{path} at its default should not be sent");
            else
                Assert.Equal(Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture),
                    Convert.ToString(frame.Values[path], System.Globalization.CultureInfo.InvariantCulture));
        }
    }

    [Fact]
    public void A_path_the_table_lacks_is_refused_rather_than_dropped()
    {
        var e = Assert.Throws<ArgumentException>(() => TelemetryEncoder.Encode(
            new Dictionary<string, object> { ["vehicle.state.flight.instruments.spede"] = 3f }));
        Assert.Contains("spede", e.Message);
    }

    [Fact]
    public void A_repeated_field_needs_its_index()
    {
        Assert.Throws<ArgumentException>(() => TelemetryEncoder.Encode(
            new Dictionary<string, object> { ["weapons.weapons.name"] = "gun" }));
    }

    [Fact]
    public void An_empty_section_is_sent_when_named()
    {
        var frame = TelemetryFrame.Decode(TelemetryEncoder.Encode([], ["vehicle.state.flight"]));

        Assert.Contains("vehicle.state.flight", frame.Sections);
        Assert.Empty(frame.Values);
    }
}

public class TelemetryFlightTests
{
    private static TelemetryMoment At(double s) => new TelemetryFlight().At(s - 0.05, s);

    [Fact]
    public void The_menu_sends_nothing_as_the_game_does()
    {
        Assert.False(At(3).InWorld);
        Assert.True(At(TelemetryFlight.Spawn + 1).InWorld);
    }

    [Fact]
    public void Events_fire_once_at_their_moment_and_again_next_loop()
    {
        var script = new TelemetryFlight();

        Assert.Equal(["ACTOR_ENTER_SEAT"], script.At(29.9, 30.1).Events);
        Assert.Empty(script.At(30.1, 30.3).Events);
        Assert.Equal(["ACTOR_ENTER_SEAT"], script.At(TelemetryFlight.Length + 29.9, TelemetryFlight.Length + 30.1).Events);
    }

    [Fact]
    public void Space_turns_the_surface_instruments_into_the_no_reading_marker()
    {
        var pad = At(36).Values;
        var space = At(70).Values;

        Assert.Equal(0f, pad["vehicle.state.flight.instruments.radar_altitude"]);
        Assert.Equal(float.MaxValue, space["vehicle.state.flight.instruments.radar_altitude"]);
        Assert.Equal(float.MaxValue, space["vehicle.state.flight.instruments.altitude"]);
        Assert.False(space.ContainsKey("vehicle.state.flight.instruments.heading"));
    }

    [Fact]
    public void The_payout_lands_after_leaving_the_seat()
    {
        Assert.Equal(TelemetryFlight.Balance, At(TelemetryFlight.Paid - 1).Values["actor.state.uec_balance"]);
        Assert.Equal(TelemetryFlight.Balance + TelemetryFlight.Payout, At(TelemetryFlight.Paid + 1).Values["actor.state.uec_balance"]);
    }
}

/// <summary>The reader against the mock: the same HTTP/2 stream the game serves, scripted.</summary>
public class TelemetryServiceTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qw-telemetry-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    private static async Task Until(Func<bool> condition, int seconds = 10)
    {
        var deadline = DateTime.UtcNow.AddSeconds(seconds);
        while (!condition())
        {
            if (DateTime.UtcNow > deadline)
                throw new TimeoutException("The condition never held.");
            await Task.Delay(50);
        }
    }

    private async Task<(TelemetryMock Mock, TelemetryStore Store, TelemetryService Service)> Start(double seekTo, TimeSpan? stallAfter = null)
    {
        var mock = new TelemetryMock(new TelemetryFlight(), TimeSpan.FromMilliseconds(20));
        await mock.StartAsync();
        mock.Seek(seekTo);
        var store = new TelemetryStore(_dir);
        store.Change(s => s with { Endpoint = mock.Endpoint });
        var service = new TelemetryService(store, NullLogger<TelemetryService>.Instance, gameRunning: () => false, stallAfter: stallAfter);
        await service.StartAsync(CancellationToken.None);
        return (mock, store, service);
    }

    /// <summary>
    /// A pasted passphrase reaches a game that checks it, and a wrong one is
    /// said as refused rather than as a stream that never came (1.3.34).
    /// </summary>
    [Fact]
    public async Task A_pasted_passphrase_opens_a_game_that_asks_and_a_wrong_one_is_refused()
    {
        var (app, endpoint) = await TelemetryClientTests.Serve(async context =>
        {
            context.Response.ContentType = "application/grpc";
            if (context.Request.Headers.Authorization.FirstOrDefault() != "Bearer q7Xk2mPa")
            {
                context.Response.Headers["grpc-status"] = "16";
                return;
            }
            // Accepted and quiet, as the game is in its menu.
            await context.Response.Body.FlushAsync();
            await Task.Delay(Timeout.Infinite, context.RequestAborted).ContinueWith(_ => { });
        });
        await using var _ = app;

        var store = new TelemetryStore(_dir);
        store.Change(s => s with { Endpoint = endpoint, Enabled = true, Passphrase = "wrong" });
        var service = new TelemetryService(store, NullLogger<TelemetryService>.Instance, gameRunning: () => true);
        await service.StartAsync(CancellationToken.None);

        await Until(() => service.Link == TelemetryLink.Unauthenticated);
        Assert.Equal("unauthenticated", TelemetryService.Name(service.Link));

        store.Change(s => s with { Passphrase = "q7Xk2mPa" });
        await Until(() => service.Link == TelemetryLink.Quiet);
        await service.StopAsync(CancellationToken.None);
    }

    /// <summary>
    /// A game that crashes mid-stream cuts the connection under a read. That
    /// once escaped the reader, and a background service that throws stops
    /// the host: the game going down took Quantum Wake with it (1.3.55).
    /// </summary>
    [Fact]
    public async Task A_connection_cut_mid_stream_is_a_dropped_link_not_a_crash()
    {
        var connects = 0;
        var (app, endpoint) = await TelemetryClientTests.Serve(async context =>
        {
            context.Response.ContentType = "application/grpc";
            await TelemetryClientTests.Frame(context.Response, TelemetryFrameTests.Flying());
            await context.Response.Body.FlushAsync();
            await Task.Delay(100);
            if (Interlocked.Increment(ref connects) == 1)
            {
                context.Abort();
                return;
            }
            await Task.Delay(Timeout.Infinite, context.RequestAborted).ContinueWith(_ => { });
        });
        await using var _ = app;

        var store = new TelemetryStore(_dir);
        store.Change(s => s with { Endpoint = endpoint, Enabled = true });
        var service = new TelemetryService(store, NullLogger<TelemetryService>.Instance, gameRunning: () => true);
        await service.StartAsync(CancellationToken.None);

        await Until(() => Volatile.Read(ref connects) >= 2 && service.Link == TelemetryLink.Streaming);
        Assert.False(service.ExecuteTask!.IsFaulted);
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Off_means_no_connection_at_all()
    {
        var (mock, _, service) = await Start(seekTo: 40);
        await using var _ = mock;
        await Task.Delay(300);

        Assert.Equal(TelemetryLink.Off, service.Link);
        Assert.Equal(0, mock.Clients);
        Assert.Null(service.Fresh());
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task On_it_streams_and_the_ship_is_readable()
    {
        var (mock, store, service) = await Start(seekTo: 40);
        await using var _ = mock;

        store.Change(s => s with { Enabled = true });
        await Until(() => service.Link == TelemetryLink.Streaming && service.Fresh() is not null);

        var frame = service.Fresh()!;
        Assert.Equal("ANVL_Hornet_F7C_Mk2", frame.Text("vehicle.state.class_name"));
        Assert.Equal("DEPLOYED", frame.Text("vehicle.state.flight.state.gear"));
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Turning_it_off_drops_the_connection_at_once()
    {
        var (mock, store, service) = await Start(seekTo: 40);
        await using var _ = mock;
        store.Change(s => s with { Enabled = true });
        await Until(() => mock.Clients == 1 && service.Fresh() is not null);

        store.Change(s => s with { Enabled = false });

        await Until(() => mock.Clients == 0 && service.Link == TelemetryLink.Off, seconds: 3);
        Assert.Null(service.Fresh());
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task The_menu_is_a_quiet_connection_not_a_failure()
    {
        var (mock, store, service) = await Start(seekTo: 1);
        await using var _ = mock;
        mock.Pause(true);

        store.Change(s => s with { Enabled = true });
        // Waited for rather than slept on: under a full suite the headers can
        // take longer than any fixed pause to be read.
        await Until(() => service.Link == TelemetryLink.Quiet);
        await Task.Delay(300);

        Assert.Equal(TelemetryLink.Quiet, service.Link);
        Assert.Equal(1, mock.Clients);
        Assert.Null(service.Fresh());
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Frames_that_stop_make_the_state_stale_and_the_link_reconnect()
    {
        var (mock, store, service) = await Start(seekTo: 40, stallAfter: TimeSpan.FromMilliseconds(600));
        await using var _ = mock;
        store.Change(s => s with { Enabled = true });
        await Until(() => service.Fresh() is not null);

        // Back to the menu: the connection stays open and nothing comes.
        await new HttpClient().PostAsync($"{mock.ControlUrl}/world?inWorld=false", null);

        // Stalled, then remade and waiting quietly like any menu connection;
        // either way the last ship state is no longer offered.
        await Until(() => service.Fresh() is null, seconds: 5);
        await Until(() => service.Link is TelemetryLink.Stalled or TelemetryLink.Connecting or TelemetryLink.Quiet, seconds: 5);
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task Nothing_listening_is_said_as_such()
    {
        var store = new TelemetryStore(_dir);
        var probe = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        store.Change(s => s with { Enabled = true, Endpoint = $"http://127.0.0.1:{port}" });
        var service = new TelemetryService(store, NullLogger<TelemetryService>.Instance, gameRunning: () => false);
        await service.StartAsync(CancellationToken.None);

        await Until(() => service.Link == TelemetryLink.NotListening, seconds: 8);
        await service.StopAsync(CancellationToken.None);
    }

    private sealed class Heard : ICalloutVoice
    {
        public readonly List<string> Lines = [];
        public void Say(string text) { lock (Lines) Lines.Add(text); }
    }

    [Fact]
    public async Task The_mock_missile_is_said_once_through_the_callout_switches()
    {
        var (mock, store, service) = await Start(seekTo: TelemetryFlight.Missile - 1);
        await using var _ = mock;
        var live = new LiveScreenStore(_dir);
        live.SetVoice(true);
        var voice = new Heard();
        var callouts = new TelemetryCalloutService(service, live, NullLogger<TelemetryCalloutService>.Instance, voice);
        store.Change(s => s with { Enabled = true });

        // Through the missile and the two decoys, ticked by hand.
        // Generous: under the full suite the mock can take seconds to connect,
        // and the loop leaves as soon as the callout comes.
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline && !voice.Lines.Contains("Missile inbound"))
        {
            callouts.Tick(DateTimeOffset.UtcNow);
            await Task.Delay(50);
        }
        for (var i = 0; i < 20; i++) { callouts.Tick(DateTimeOffset.UtcNow); await Task.Delay(50); }

        Assert.Equal(["Missile inbound"], voice.Lines);
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task A_muted_kind_is_not_said()
    {
        var (mock, store, service) = await Start(seekTo: TelemetryFlight.Missile - 1);
        await using var _ = mock;
        var live = new LiveScreenStore(_dir);
        live.SetVoice(true);
        live.SetCallout(TelemetryWatch.MissileKind, false);
        var voice = new Heard();
        var callouts = new TelemetryCalloutService(service, live, NullLogger<TelemetryCalloutService>.Instance, voice);
        store.Change(s => s with { Enabled = true });

        var said = new List<CombatCallout>();
        // Generous: under the full suite the mock can take seconds to connect,
        // and the loop leaves as soon as the callout comes.
        var deadline = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < deadline && said.Count == 0)
        {
            said.AddRange(callouts.Tick(DateTimeOffset.UtcNow));
            await Task.Delay(50);
        }

        Assert.Equal("missile", Assert.Single(said).Kind);
        Assert.Empty(voice.Lines);
        await service.StopAsync(CancellationToken.None);
    }

    [Fact]
    public async Task A_held_value_overrides_the_script()
    {
        var (mock, store, service) = await Start(seekTo: 70);
        await using var _ = mock;
        mock.Hold(new Dictionary<string, object> { ["vehicle.state.flight.state.gear"] = "DEPLOYED" });
        store.Change(s => s with { Enabled = true });

        await Until(() => service.Fresh()?.Text("vehicle.state.flight.state.gear") == "DEPLOYED");
        await service.StopAsync(CancellationToken.None);
    }
}

public class TelemetrySettingsTests
{
    [Theory]
    [InlineData("http://127.0.0.1:2952", "http://127.0.0.1:2952")]
    [InlineData("http://localhost:2952/", "http://localhost:2952")]
    [InlineData("http://127.0.0.1:2942", null)]
    [InlineData("", null)]
    [InlineData("http://192.168.1.20:2942", null)]
    [InlineData("https://127.0.0.1:2942", null)]
    [InlineData("http://evil.example:2942", null)]
    [InlineData("http://127.0.0.1:2942/other", null)]
    public void Only_a_loopback_address_is_kept(string given, string? kept)
    {
        Assert.Equal(kept, TelemetryStore.CleanEndpoint(given));
    }

    [Fact]
    public void A_pasted_passphrase_is_kept_trimmed_and_a_bad_one_is_not()
    {
        Assert.Equal("q7Xk2mPa", TelemetryStore.CleanPassphrase("  q7Xk2mPa \n"));
        Assert.Null(TelemetryStore.CleanPassphrase("-q7Xk2mPa"));
        Assert.Null(TelemetryStore.CleanPassphrase("   "));
    }

    /// <summary>
    /// "Don't show this" on the line that says telemetry is off holds for as
    /// long as it is off, in every window; turning it on asks for it again.
    /// </summary>
    [Fact]
    public void A_dismissed_line_stays_away_until_the_switch_moves()
    {
        var dir = Directory.CreateTempSubdirectory("qw-line").FullName;
        try
        {
            new TelemetryStore(dir).Change(s => s.Answered(null, true));
            var kept = new TelemetryStore(dir).Current;
            Assert.True(kept.LineDismissed);
            Assert.False(kept.Asked); // the start question is another question

            // A no to the switch while it is off already changes nothing.
            Assert.True(kept.Answered(false, null).LineDismissed);
            Assert.True(kept.Answered(null, null).LineDismissed);
            var on = kept.Answered(true, null);
            Assert.True(on.Enabled && on.Asked);
            Assert.False(on.LineDismissed);
            Assert.False((on with { LineDismissed = true }).Answered(false, null).LineDismissed);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void It_starts_off_and_survives_a_restart()
    {
        var dir = Path.Combine(Path.GetTempPath(), "qw-tstore-" + Guid.NewGuid().ToString("N"));
        try
        {
            Assert.False(new TelemetryStore(dir).Current.Enabled);
            new TelemetryStore(dir).Change(s => s with { Enabled = true, Endpoint = "http://127.0.0.1:2952" });

            var again = new TelemetryStore(dir).Current;
            Assert.True(again.Enabled);
            Assert.Equal("http://127.0.0.1:2952", again.Address);
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }
}

public class TelemetryUserCfgTests : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("qw-usercfg-").FullName;

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private const string Both = "grpc.client.server.enabled = 1\r\nserver.game.telemetry.enabled = 1\r\n";

    [Theory]
    [InlineData("grpc.client.server.enabled = 1", true, false)]
    [InlineData("grpc.client.server.enabled=true\r\n", true, false)]
    [InlineData("  GRPC.Client.Server.Enabled = \"1\"", true, false)]
    [InlineData("grpc.client.server.enabled = 1\r\ngrpc.client.server.enabled = 0", false, false)]
    [InlineData("server.game.telemetry.enabled = 1", false, false)]
    [InlineData("; grpc.client.server.enabled = 1", false, false)]
    [InlineData("", false, false)]
    // His LIVE file since 2026-11-29: LIVE reads the first, 5.0 the second.
    [InlineData("g_language = english\r\nserver.game.telemetry.enabled = 1\r\ngrpc.client.server.enabled = 1\r\n", true, true)]
    public void It_reads_the_lines_the_way_the_game_would(string text, bool serves, bool on)
    {
        Assert.Equal(serves, TelemetryUserCfg.ServesToday(text));
        Assert.Equal(on, TelemetryUserCfg.IsOn(text));
    }

    [Fact]
    public void Switching_on_appends_both_lines_keeps_the_rest_and_a_copy()
    {
        var path = TelemetryUserCfg.PathIn(_root);
        File.WriteAllText(path, "g_language = english\r\nr_DisplayInfo = 0");

        Assert.True(TelemetryUserCfg.SwitchOn(_root));

        Assert.Equal("g_language = english\r\nr_DisplayInfo = 0\r\n" + Both, File.ReadAllText(path));
        Assert.Equal("g_language = english\r\nr_DisplayInfo = 0", File.ReadAllText(path + TelemetryUserCfg.BackupSuffix));
        Assert.False(TelemetryUserCfg.SwitchOn(_root));
    }

    /// <summary>A file with only the line LIVE reads gets only the one 5.0 adds.</summary>
    [Fact]
    public void Switching_on_adds_only_what_is_missing()
    {
        var path = TelemetryUserCfg.PathIn(_root);
        File.WriteAllText(path, "grpc.client.server.enabled = 1\r\n");

        Assert.True(TelemetryUserCfg.SwitchOn(_root));

        Assert.Equal(Both, File.ReadAllText(path));
    }

    [Fact]
    public void A_missing_file_is_made_with_just_the_lines()
    {
        Assert.True(TelemetryUserCfg.SwitchOn(_root));

        Assert.Equal(Both, File.ReadAllText(TelemetryUserCfg.PathIn(_root)));
        Assert.False(File.Exists(TelemetryUserCfg.PathIn(_root) + TelemetryUserCfg.BackupSuffix));
    }

    /// <summary>
    /// Taking it out (1.2.116) removes every line for either setting, the
    /// pilot's own too, and leaves the others byte for byte.
    /// </summary>
    [Fact]
    public void Switching_off_takes_out_every_telemetry_line_and_nothing_else()
    {
        var path = TelemetryUserCfg.PathIn(_root);
        File.WriteAllText(path, "g_language = english\r\nserver.game.telemetry.enabled = 1\r\nr_DisplayInfo = 0\r\n  GRPC.client.server.enabled=true\r\n");

        Assert.True(TelemetryUserCfg.SwitchOff(_root));

        Assert.Equal("g_language = english\r\nr_DisplayInfo = 0\r\n", File.ReadAllText(path));
        Assert.True(File.Exists(path + TelemetryUserCfg.BackupSuffix));
        Assert.False(TelemetryUserCfg.Mentions(File.ReadAllText(path)));
        Assert.False(TelemetryUserCfg.SwitchOff(_root));
    }

    [Fact]
    public void Switching_off_with_no_file_changes_nothing()
    {
        Assert.False(TelemetryUserCfg.SwitchOff(_root));
        Assert.False(File.Exists(TelemetryUserCfg.PathIn(_root)));
    }

    /// <summary>
    /// Game Telemetry Actions (1.3.52) is a permission of its own: turning
    /// telemetry on never adds it, its button adds it with whatever telemetry
    /// line is missing, and switching off takes it out with the rest.
    /// </summary>
    [Fact]
    public void Actions_are_their_own_line_and_leave_with_the_rest()
    {
        var path = TelemetryUserCfg.PathIn(_root);
        File.WriteAllText(path, "g_language = english\r\n");

        Assert.True(TelemetryUserCfg.SwitchOn(_root));
        Assert.False(TelemetryUserCfg.ActionsOn(File.ReadAllText(path)));

        Assert.True(TelemetryUserCfg.SwitchActionsOn(_root));
        Assert.Equal("g_language = english\r\n" + Both + TelemetryUserCfg.ActionsLine + "\r\n", File.ReadAllText(path));
        Assert.True(TelemetryUserCfg.ActionsOn(File.ReadAllText(path)));
        Assert.False(TelemetryUserCfg.SwitchActionsOn(_root));

        Assert.True(TelemetryUserCfg.SwitchOff(_root));
        Assert.Equal("g_language = english\r\n", File.ReadAllText(path));
    }

    /// <summary>
    /// 2026-12-20: user.cfg with no actions line, the profile with the in-game
    /// option on, and 8 presses run by the game. The option counts.
    /// </summary>
    [Fact]
    public void The_games_own_option_allows_actions_without_a_line_in_user_cfg()
    {
        const string cfg = "g_language = english\r\nserver.game.telemetry.enabled = 1\r\ngrpc.client.server.enabled = 1\r\n";
        static string Profile(string value) => $"""<Attributes Version="94"><Attr name="GameTelemetryEnabled" value="1"/><Attr name="GameTelemetryTriggerActions" value="{value}"/></Attributes>""";

        Assert.Equal("options", TelemetryUserCfg.ActionsAllowedBy(cfg, Profile("1")));
        Assert.Null(TelemetryUserCfg.ActionsAllowedBy(cfg, Profile("0")));
        Assert.Null(TelemetryUserCfg.ActionsAllowedBy(cfg, null));
        Assert.Null(TelemetryUserCfg.ActionsAllowedBy(cfg, "<Attributes><Attr name="));
        Assert.Equal("userCfg", TelemetryUserCfg.ActionsAllowedBy(cfg + TelemetryUserCfg.ActionsLine, Profile("0")));
        // The pilot's own line saying no is believed over the option: which the game keeps is not known.
        Assert.Null(TelemetryUserCfg.ActionsAllowedBy(cfg + TelemetryUserCfg.ActionsSetting + " = 0", Profile("1")));

        // From the install's two files.
        Assert.Null(TelemetryUserCfg.ActionsAllowedBy(_root));
        File.WriteAllText(TelemetryUserCfg.PathIn(_root), cfg);
        var profile = TelemetryPassphrase.ProfilePath(_root);
        Directory.CreateDirectory(Path.GetDirectoryName(profile)!);
        File.WriteAllText(profile, Profile("1"));
        Assert.Equal("options", TelemetryUserCfg.ActionsAllowedBy(_root));
    }

    [Fact]
    public void The_actions_button_alone_brings_the_telemetry_lines_it_needs()
    {
        Assert.True(TelemetryUserCfg.SwitchActionsOn(_root));
        var text = File.ReadAllText(TelemetryUserCfg.PathIn(_root));
        Assert.True(TelemetryUserCfg.IsOn(text));
        Assert.True(TelemetryUserCfg.ActionsOn(text));
    }
}
