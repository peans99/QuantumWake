using Quantumwake.Data;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// 1.2.94: telemetry is asked about once at start, like screen reading and
/// voice; and the keybindings are kept before an import file is written, as
/// they already were before a direct write.
/// </summary>
public sealed class ControlsAndTelemetryAskTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "qw-ask-" + Guid.NewGuid().ToString("N"));

    public ControlsAndTelemetryAskTests() => Directory.CreateDirectory(_dir);

    public void Dispose()
    {
        try { Directory.Delete(_dir, recursive: true); } catch (IOException) { }
    }

    [Fact]
    public void Telemetry_is_asked_until_answered_and_never_of_a_pilot_who_turned_it_on()
    {
        Assert.True(new TelemetrySettings().NeedsAsking);
        Assert.False(new TelemetrySettings(Enabled: true).NeedsAsking);
        Assert.False(new TelemetrySettings(Asked: true).NeedsAsking);
    }

    [Fact]
    public void A_no_is_kept_across_a_restart()
    {
        new TelemetryStore(_dir).Change(s => s with { Enabled = false, Asked = true });
        var again = new TelemetryStore(_dir).Current;
        Assert.False(again.Enabled);
        Assert.False(again.NeedsAsking);
    }

    [Fact]
    public void A_file_written_before_the_question_existed_is_asked()
    {
        File.WriteAllText(Path.Combine(_dir, "telemetry.json"), """{"Enabled":false,"Endpoint":null}""");
        Assert.True(new TelemetryStore(_dir).Current.NeedsAsking);
    }

    [Fact]
    public void The_profile_is_kept_before_an_import_file_and_only_once()
    {
        var profile = Path.Combine(_dir, "actionmaps.xml");
        File.WriteAllText(profile, """<ActionMaps><ActionProfiles profileName="default"><actionmap name="seat_general"><action name="v_toggle_landing_system"><rebind input="kb1_n"/></action></actionmap></ActionProfiles></ActionMaps>""");
        var store = new ControlsStore(Path.Combine(_dir, "backups"));

        var first = ControlsEndpoints.KeepBeforeImport(store, profile);
        var second = ControlsEndpoints.KeepBeforeImport(store, profile);

        Assert.NotNull(first);
        Assert.Equal(first, second);
        Assert.Single(store.Backups());
        Assert.Equal(File.ReadAllBytes(profile), store.Read(first!));
    }

    [Fact]
    public void No_profile_is_no_reason_to_refuse_the_change()
    {
        Assert.Null(ControlsEndpoints.KeepBeforeImport(new ControlsStore(Path.Combine(_dir, "backups")), Path.Combine(_dir, "missing.xml")));
    }
}
