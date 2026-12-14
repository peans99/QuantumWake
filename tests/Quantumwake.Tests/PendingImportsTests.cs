using System.Xml.Linq;
using Quantumwake.Core.Controls;
using Quantumwake.Server;

namespace Quantumwake.Tests;

/// <summary>
/// The app's keybinding import files the game has not loaded (1.2.143). The
/// Stream Deck page asked for Mining Operator Mode's key on every visit while
/// the game ran: its import, written at 15:03, sat behind a profile last
/// written at 14:07, and nothing read it back.
/// </summary>
public sealed class PendingImportsTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "qw-pending-imports-" + Guid.NewGuid().ToString("N"));
    private readonly string _profile, _mappings;
    private static readonly DateTime T0 = new(2026, 12, 14, 14, 7, 0, DateTimeKind.Utc);

    private const string Live = """
        <ActionMaps><ActionProfiles version="1" profileName="default">
         <actionmap name="seat_general"><action name="v_toggle_mining_mode"><rebind input="js2_ "/></action></actionmap>
        </ActionProfiles></ActionMaps>
        """;

    private const string Deck = """
        <ActionMaps version="1" profileName="quantumwake-deck">
         <actionmap name="seat_general">
          <action name="v_toggle_mining_mode"><rebind input="js2_ "/><rebind input="kb1_rctrl+np_add"/></action>
          <action name="v_toggle_salvage_mode"><rebind input="kb1_rctrl+np_subtract"/></action>
         </actionmap>
        </ActionMaps>
        """;

    public PendingImportsTests()
    {
        _mappings = Path.Combine(_root, "mappings");
        Directory.CreateDirectory(_mappings);
        _profile = Path.Combine(_root, "actionmaps.xml");
        File.WriteAllText(_profile, Live);
        File.SetLastWriteTimeUtc(_profile, T0);
    }

    public void Dispose()
    {
        try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
    }

    private void Export(string file, string xml, DateTime at)
    {
        var path = Path.Combine(_mappings, file);
        File.WriteAllText(path, xml);
        File.SetLastWriteTimeUtc(path, at);
    }

    [Fact]
    public void An_import_written_after_the_profile_gives_its_new_keys_as_waiting()
    {
        Export("layout_quantumwake-deck_exported.xml", Deck, T0.AddMinutes(56));
        var pending = PendingImports.In(_profile, _mappings);
        var file = Assert.Single(pending);
        Assert.Equal("pp_rebindkeys layout_quantumwake-deck_exported.xml", file.Command);

        var live = ControlProfile.Parse(XDocument.Parse(Live));
        var mining = PendingImports.Waiting(pending, live, "seat_general", "v_toggle_mining_mode");
        Assert.NotNull(mining);
        Assert.Equal("kb1_rctrl+np_add", mining!.Value.Input.Raw);
        Assert.NotNull(PendingImports.Waiting(pending, live, "seat_general", "v_toggle_salvage_mode"));
        // The import repeats the whole profile: a binding the live one has is not news.
        Assert.Null(PendingImports.Waiting(pending, live, "seat_general", "v_toggle_scan_mode"));
    }

    [Fact]
    public void An_import_older_than_the_profile_or_not_the_apps_own_is_not_waiting()
    {
        // Loaded (the game rewrote the profile after it), or the pilot's own export.
        Export("layout_quantumwake-deck_exported.xml", Deck, T0.AddMinutes(-5));
        Export("layout_nick_exported.xml", Deck, T0.AddMinutes(5));
        Assert.Empty(PendingImports.In(_profile, _mappings));
    }
}
