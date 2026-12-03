using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// The Cougar switch's import file waiting for the game (1.2.109). With the
/// game running a Confirm can only save an import file, and the switch, read
/// from the profile, went straight back to where it was - the click looked
/// lost. This is what lets it say the change is on its way instead.
/// </summary>
public sealed class CougarImportPendingTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "qw-cougar-pending-" + Guid.NewGuid().ToString("N"));
    private readonly string _profile, _mappings;
    private static readonly DateTime T0 = new(2026, 12, 3, 13, 12, 0, DateTimeKind.Utc);

    public CougarImportPendingTests()
    {
        _mappings = Path.Combine(_root, "mappings");
        Directory.CreateDirectory(_mappings);
        _profile = Path.Combine(_root, "actionmaps.xml");
        File.WriteAllText(_profile, "<ActionMaps/>");
        File.SetLastWriteTimeUtc(_profile, T0);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private void Export(string name, DateTime at)
    {
        var path = Path.Combine(_mappings, $"layout_{name}_exported.xml");
        File.WriteAllText(path, "<ActionMaps/>");
        File.SetLastWriteTimeUtc(path, at);
    }

    [Fact]
    public void An_import_for_quantum_wake_saved_after_the_profile_is_waiting_with_its_console_command()
    {
        Export("quantumwake-cougars", T0.AddMinutes(3));

        var pending = GameActions.PendingImport(_profile, _mappings, runs: "game");

        Assert.NotNull(pending);
        Assert.Equal("app", pending.To);
        Assert.Equal("pp_rebindkeys layout_quantumwake-cougars_exported.xml", pending.Command);
    }

    [Fact]
    public void Once_the_profile_is_rewritten_or_already_matches_nothing_is_waiting()
    {
        Export("quantumwake-cougars", T0.AddMinutes(3));

        // The profile already has the Cougars free: the import was loaded.
        Assert.Null(GameActions.PendingImport(_profile, _mappings, runs: "app"));

        // The game saved the profile after the import was written.
        File.SetLastWriteTimeUtc(_profile, T0.AddMinutes(5));
        Assert.Null(GameActions.PendingImport(_profile, _mappings, runs: "game"));
    }

    [Fact]
    public void The_newest_of_the_two_imports_says_which_way_is_waiting()
    {
        Export("quantumwake-cougars", T0.AddMinutes(1));
        Export("quantumwake-cougars-back", T0.AddMinutes(2));

        var pending = GameActions.PendingImport(_profile, _mappings, runs: "app");

        Assert.Equal("game", pending?.To);
        Assert.Equal("pp_rebindkeys layout_quantumwake-cougars-back_exported.xml", pending?.Command);
    }

    [Fact]
    public void No_import_at_all_is_nothing_waiting()
    {
        Assert.Null(GameActions.PendingImport(_profile, _mappings, runs: "game"));
    }
}
