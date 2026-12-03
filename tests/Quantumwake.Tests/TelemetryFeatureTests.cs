using System.Reflection;
using Microsoft.Extensions.Logging.Abstractions;
using Quantumwake.Core.Telemetry;
using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// A build can leave telemetry out (1.2.112): CIG switched the service off on
/// the 5.0 PTU, and no release ships it until it is confirmed to return.
/// </summary>
public sealed class TelemetryFeatureTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qw-tfeature-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        try { Directory.Delete(_dir, true); } catch (DirectoryNotFoundException) { }
    }

    [Theory]
    [InlineData(null, null, true)]      // an unstamped build, a test host: as before
    [InlineData(null, "off", false)]
    [InlineData(null, "on", true)]
    [InlineData("on", "off", true)]     // the bench, through a build that ships without
    [InlineData("off", "on", false)]
    [InlineData(null, "maybe", true)]   // only a plain "off" leaves it out
    [InlineData(" OFF ", null, false)]
    public void The_override_wins_then_the_stamp_then_on(string? environment, string? stamped, bool available)
    {
        Assert.Equal(available, TelemetryFeature.Decide(environment, stamped));
    }

    /// <summary>The property reaches the assemblies, or flipping it would change nothing.</summary>
    [Fact]
    public void The_build_stamps_its_choice_into_the_assembly()
    {
        var stamp = typeof(TelemetryStore).Assembly.GetCustomAttributes<AssemblyMetadataAttribute>()
            .SingleOrDefault(a => a.Key == TelemetryFeature.MetadataKey);

        Assert.NotNull(stamp);
        Assert.Contains(stamp.Value, new[] { "on", "off" });
    }

    [Fact]
    public void Left_out_it_reads_off_but_keeps_the_pilots_choice_for_later()
    {
        new TelemetryStore(_dir, available: true).Change(s => s with { Enabled = true, Asked = true });

        var without = new TelemetryStore(_dir, available: false);
        Assert.False(without.Available);
        Assert.False(without.Current.Enabled);

        Assert.True(new TelemetryStore(_dir, available: true).Current.Enabled);
    }

    [Fact]
    public void Left_out_it_is_neither_asked_about_nor_connected()
    {
        var store = new TelemetryStore(_dir, available: false);
        var service = new TelemetryService(store, NullLogger<TelemetryService>.Instance,
            new Quantumwake.Core.Logging.GameInstall("LIVE", _dir), gameRunning: () => false);

        var said = System.Text.Json.JsonSerializer.SerializeToElement(service.Describe());

        Assert.False(said.GetProperty("available").GetBoolean());
        Assert.False(said.GetProperty("ask").GetBoolean());
        Assert.False(said.GetProperty("enabled").GetBoolean());
        Assert.Equal("off", said.GetProperty("link").GetString());
    }
}
