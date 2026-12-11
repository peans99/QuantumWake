using Quantumwake.Core.State;
using Quantumwake.Data;

namespace Quantumwake.Tests;

/// <summary>
/// Blueprints the pilot vouches for, or disowns, by hand.
/// </summary>
/// <remarks>
/// Asked for by a pilot who reinstalled Windows: the logs that said he was
/// given his blueprints went with it, and nothing else on the machine can say
/// so. The log's toast names a blueprint loosely ("Defiant") and the catalogue
/// fully ("Defiant Ballistic Repeater"), so every case here crosses that join.
/// </remarks>
public sealed class BlueprintClaimTests : IDisposable
{
    private static readonly DateTimeOffset Played = new(2026, 11, 2, 20, 0, 0, TimeSpan.Zero);
    private static readonly DateTimeOffset Now = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private readonly SessionStore _store = new(":memory:");
    private readonly LogLibrary _library;

    public BlueprintClaimTests()
    {
        _library = new LogLibrary(_store);
        _store.Save(new SessionSummary
        {
            Id = "Game Build(1) 02 Nov 26 (20 00 00)",
            SourceFile = "old.log",
            StartedAt = Played,
            EndedAt = Played.AddHours(2),
            Blueprints = [new BlueprintReceipt(Played.AddMinutes(30), "Defiant")],
        }, "fingerprint");
    }

    public void Dispose() => _store.Dispose();

    [Fact]
    public void A_blueprint_marked_by_hand_joins_the_list_dated_when_it_was_marked()
    {
        _library.SetBlueprintOwned("Arclight Pistol", owned: true, Now);

        var marked = Assert.Single(_library.Blueprints(), b => b.Name == "Arclight Pistol");
        Assert.Equal(Now, marked.At);
        Assert.Contains("Arclight Pistol", _library.BlueprintsMarkedByHand());
    }

    /// <summary>
    /// The log already knows this one. A second, hand-made entry would carry
    /// today's date and claim the blueprint arrived twice.
    /// </summary>
    [Fact]
    public void Marking_one_the_logs_already_name_adds_nothing()
    {
        _library.SetBlueprintOwned("Defiant Ballistic Repeater", owned: true, Now);

        var only = Assert.Single(_library.Blueprints());
        Assert.Equal("Defiant", only.Name);
        Assert.Equal(Played.AddMinutes(30), only.At);
        Assert.Empty(_library.BlueprintsMarkedByHand());
    }

    [Fact]
    public void Not_mine_sets_aside_the_toast_and_I_have_it_brings_it_back_with_its_own_date()
    {
        _library.SetBlueprintOwned("Defiant Ballistic Repeater", owned: false, Now);
        Assert.Empty(_library.Blueprints());

        _library.SetBlueprintOwned("Defiant Ballistic Repeater", owned: true, Now.AddHours(1));

        var back = Assert.Single(_library.Blueprints());
        Assert.Equal("Defiant", back.Name);
        Assert.Equal(Played.AddMinutes(30), back.At);
    }

    [Fact]
    public void Not_mine_on_a_hand_marked_blueprint_forgets_the_mark()
    {
        _library.SetBlueprintOwned("Arclight Pistol", owned: true, Now);
        _library.SetBlueprintOwned("Arclight Pistol", owned: false, Now.AddMinutes(5));

        Assert.DoesNotContain(_library.Blueprints(), b => b.Name == "Arclight Pistol");
        Assert.Empty(_store.BlueprintClaims());
    }

    /// <summary>
    /// A forced rescan clears the sessions and reads them again. What the pilot
    /// said is not in a log, so nothing would read it back.
    /// </summary>
    [Fact]
    public void A_full_re_read_keeps_what_the_pilot_said()
    {
        _library.SetBlueprintOwned("Arclight Pistol", owned: true, Now);
        _store.Clear();

        Assert.Single(_library.Blueprints(), b => b.Name == "Arclight Pistol");
    }

    [Fact]
    public void A_hand_mark_from_before_the_wipe_goes_with_the_inventory()
    {
        _library.SetBlueprintOwned("Arclight Pistol", owned: true, Now);
        _library.Wipe = new Wipe(Now.AddDays(1), "Alpha 4.11");

        Assert.Empty(_library.Blueprints());

        _library.Wipe = new Wipe(Now.AddDays(1), "Alpha 4.11", WipeScope.Money);
        Assert.Single(_library.Blueprints(), b => b.Name == "Arclight Pistol");
    }

    [Theory]
    [InlineData("Defiant Ballistic Repeater", "Defiant", true)]
    [InlineData("Defiant", "Defiant Ballistic Repeater", true)]
    [InlineData("arclight pistol", "Arclight Pistol", true)]
    [InlineData("Arclight Pistol", "Defiant", false)]
    public void The_toast_and_the_recipe_match_by_contains_either_way(string output, string received, bool same)
    {
        Assert.Equal(same, LogLibrary.BlueprintIs(output, received));
    }
}
