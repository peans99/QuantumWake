using Quantumwake.Overlay;

namespace Quantumwake.Tests;

public class MfdLayoutTests
{
    private static readonly MfdMonitor[] Monitors = [new("main", 0, 0, 1920, 1080, true), new("cockpit", -1280, -200, 1280, 720, false)];

    [Fact]
    public void DefaultIsOffAndUsesSecondaryMonitorWithSeparateCougars()
    {
        var layout = MfdLayout.Default(Monitors).Validate(Monitors);
        Assert.False(layout.Enabled);
        Assert.All(layout.Panels, p => Assert.Equal("cockpit", p.Monitor));
        Assert.Equal(new[] { 1, 2 }, layout.Panels.Select(p => p.Cougar));
        Assert.True(layout.Panels[0].X + layout.Panels[0].Width <= layout.Panels[1].X);
    }

    /// <summary>
    /// The backdrop is what the frames are for, so it is on unless the pilot
    /// says otherwise - including for a file written before it existed, where
    /// the key is simply absent.
    /// </summary>
    [Fact]
    public void BlackoutIsOnUnlessTheFileTurnsItOff()
    {
        Assert.True(MfdLayout.Default(Monitors).Blackout);

        var older = System.Text.Json.JsonSerializer.Deserialize<MfdLayout>(
            """{"enabled":true,"panels":[{"id":"left","monitor":"cockpit"},{"id":"right","monitor":"cockpit","cougar":2}]}""",
            MfdLayout.JsonOptions)!.Validate(Monitors);
        Assert.True(older.Blackout);

        // Screen settings live beside it, and a file written before they existed
        // reads as untouched rather than as pitch black at zero.
        Assert.Equal(1, older.Brightness);
        Assert.Equal(1, older.TextScale);

        var off = (MfdLayout.Default(Monitors) with { Blackout = false }).Validate(Monitors);
        Assert.False(off.Blackout);
        Assert.False(System.Text.Json.JsonSerializer.Deserialize<MfdLayout>(
            System.Text.Json.JsonSerializer.Serialize(off, MfdLayout.JsonOptions),
            MfdLayout.JsonOptions)!.Blackout);
    }

    /// <summary>
    /// A slider can only send what it can reach; a hand-edited file cannot be
    /// allowed to leave the frame unreadable at 5% or scaled off the panel.
    /// </summary>
    [Fact]
    public void ScreenSettingsAreClampedToWhatTheSlidersCanReach()
    {
        var wild = (MfdLayout.Default(Monitors) with { Brightness = 12, TextScale = double.NaN })
            .Validate(Monitors);
        Assert.Equal(1, wild.Brightness);
        Assert.Equal(1, wild.TextScale);

        Assert.Equal(.4, (MfdLayout.Default(Monitors) with { Brightness = -4 }).Validate(Monitors).Brightness);
        Assert.Equal(1.5, (MfdLayout.Default(Monitors) with { TextScale = 9 }).Validate(Monitors).TextScale);

        // Off unless asked for, and never a value a menu could not offer.
        Assert.Equal(0, MfdLayout.Default(Monitors).SleepAfterMinutes);
        Assert.Equal(0, (MfdLayout.Default(Monitors) with { SleepAfterMinutes = -5 }).Validate(Monitors).SleepAfterMinutes);
        Assert.Equal(120, (MfdLayout.Default(Monitors) with { SleepAfterMinutes = 9999 }).Validate(Monitors).SleepAfterMinutes);
        Assert.Equal(20, (MfdLayout.Default(Monitors) with { SleepAfterMinutes = 20 }).Validate(Monitors).SleepAfterMinutes);

        // Follow the action: the right frame unless set, and nothing a menu could not offer.
        Assert.Equal("right", MfdLayout.Default(Monitors).Follow);
        Assert.Equal("left", (MfdLayout.Default(Monitors) with { Follow = " LEFT " }).Validate(Monitors).Follow);
        Assert.Equal("off", (MfdLayout.Default(Monitors) with { Follow = "off" }).Validate(Monitors).Follow);

        // Which reasons turn the page (1.2.123): not chosen stays null - the
        // display's default, the fight alone - while unticking everything is a
        // choice that is kept. Anything a tick could not send is dropped.
        Assert.Null(MfdLayout.Default(Monitors).Validate(Monitors).FollowSwitch);
        Assert.Empty((MfdLayout.Default(Monitors) with { FollowSwitch = [] }).Validate(Monitors).FollowSwitch!);
        Assert.Equal(["fight", "foot"], (MfdLayout.Default(Monitors) with { FollowSwitch = ["FOOT", "warp", " fight "] }).Validate(Monitors).FollowSwitch!);
        var saved = System.Text.Json.JsonSerializer.Serialize((MfdLayout.Default(Monitors) with { FollowSwitch = ["landing"] }).Validate(Monitors), MfdLayout.JsonOptions);
        Assert.Contains("\"followSwitch\"", saved);
        Assert.Equal(["landing"], System.Text.Json.JsonSerializer.Deserialize<MfdLayout>(saved, MfdLayout.JsonOptions)!.FollowSwitch!);
        Assert.Equal("right", (MfdLayout.Default(Monitors) with { Follow = "both" }).Validate(Monitors).Follow);
        Assert.Equal("right", (MfdLayout.Default(Monitors) with { Follow = null! }).Validate(Monitors).Follow);
        Assert.Equal("right", System.Text.Json.JsonSerializer.Deserialize<MfdLayout>("{\"panels\":[]}", MfdLayout.JsonOptions)!.Follow);

        // Four levels, and a value between two of them snaps rather than sitting
        // where no slider and no button on the frame can reach it again. A .7
        // from an older build is an exact tie, and goes to the brighter.
        Assert.Equal(new[] { .4, .6, .8, 1 }, MfdLayout.BrightnessLevels);
        Assert.Equal(.8, (MfdLayout.Default(Monitors) with { Brightness = .7 }).Validate(Monitors).Brightness);
        Assert.Equal(.4, (MfdLayout.Default(Monitors) with { Brightness = .45 }).Validate(Monitors).Brightness);

        var kept = (MfdLayout.Default(Monitors) with { Brightness = .6, TextScale = 1.2 }).Validate(Monitors);
        Assert.Equal(.6, kept.Brightness);
        Assert.Equal(1.2, kept.TextScale);
        Assert.Equal(.6, System.Text.Json.JsonSerializer.Deserialize<MfdLayout>(
            System.Text.Json.JsonSerializer.Serialize(kept, MfdLayout.JsonOptions),
            MfdLayout.JsonOptions)!.Brightness);
    }

    [Fact]
    public void SharedAndSeparateMonitorsKeepIndependentGeometry()
    {
        var layout = MfdLayout.Default(Monitors);
        layout.Panels[1] = layout.Panels[1] with { Monitor = "main", X = 1200, Y = 350 };
        var validated = layout.Validate(Monitors);
        Assert.Equal(-1280, Monitors[1].X + validated.Panels[0].X);
        Assert.Equal(1200, validated.Panels[1].X);
        Assert.Equal(350, validated.Panels[1].Y);
    }

    [Fact]
    public void ResolutionChangeClampsSizeAndPositionWithoutOverflow()
    {
        var layout = MfdLayout.Default(Monitors);
        layout.Panels[0] = layout.Panels[0] with { X = int.MaxValue, Y = -200, Width = int.MaxValue, Height = 1 };
        var panel = layout.Validate(Monitors).Panels[0];
        Assert.Equal(1280, panel.Width);
        Assert.Equal(220, panel.Height);
        Assert.Equal(0, panel.X);
        Assert.Equal(0, panel.Y);
    }

    /// <summary>
    /// The captions' insets are clamped to the panel like its rectangle, and
    /// a side left blank stays blank - blank is "the page's default", and a
    /// file that says nothing about insets must read as it always did.
    /// </summary>
    [Fact]
    public void CaptionInsetsAreClampedToThePanelAndBlankStaysBlank()
    {
        var layout = MfdLayout.Default(Monitors);
        Assert.Null(layout.Panels[0].Inset);

        layout.Panels[0] = layout.Panels[0] with { Width = 600, Height = 600, Inset = new MfdInset(-5, null, 900, 40) };
        var panel = layout.Validate(Monitors).Panels[0];

        Assert.Equal(new MfdInset(0, null, 270, 40), panel.Inset);

        layout.Panels[0] = layout.Panels[0] with { Inset = new MfdInset(null, null, null, null) };
        Assert.Null(layout.Validate(Monitors).Panels[0].Inset);

        var json = System.Text.Json.JsonSerializer.Serialize(
            layout with { Panels = [layout.Panels[0] with { Inset = new MfdInset(12, null, 12, null) }, layout.Panels[1]] },
            MfdLayout.JsonOptions);
        Assert.Contains("\"inset\"", json);
        var read = System.Text.Json.JsonSerializer.Deserialize<MfdLayout>(json, MfdLayout.JsonOptions)!.Validate(Monitors);
        Assert.Equal(new MfdInset(12, null, 12, null), read.Panels[0].Inset);
        Assert.Null(read.Panels[1].Inset);
    }

    [Fact]
    public void MissingMonitorRetainsItsPlacementInsteadOfMovingOntoGame()
    {
        var layout = MfdLayout.Default(Monitors);
        Assert.Equal(layout.Panels[1], layout.Validate([Monitors[0]]).Panels[1]);
    }

    [Fact]
    public void RejectsDuplicateAssignmentsAndMalformedPanels()
    {
        var layout = MfdLayout.Default(Monitors);
        layout.Panels[1] = layout.Panels[1] with { Cougar = 1 };
        Assert.Throws<ArgumentException>(() => layout.Validate(Monitors));
        Assert.Throws<ArgumentException>(() => new MfdLayout { Panels = null! }.Validate(Monitors));
        Assert.Throws<ArgumentException>(() => new MfdLayout { Panels = [null!, null!] }.Validate(Monitors));
    }

    /// <summary>
    /// Absent means "use the shipped profile"; present means the pilot's map is
    /// the whole answer, empty included. Handing the defaults back to someone
    /// who cleared every button would be the app overruling them silently.
    /// </summary>
    [Fact]
    public void OnlyAnAbsentButtonMapMeansTheShippedProfile()
    {
        var layout = MfdLayout.Default(Monitors);
        Assert.Null(layout.Validate(Monitors).Buttons);
        Assert.Empty((layout with { Buttons = [] }).Validate(Monitors).Buttons!);
    }

    /// <summary>
    /// Shape only: what a command name means is the display's business, so an
    /// unknown one survives the file and is dropped where it is read.
    /// </summary>
    [Fact]
    public void ButtonMapKeepsUnknownCommandsAndDropsImpossibleButtons()
    {
        var stored = new Dictionary<int, string>
        {
            [0] = "nav", [1] = "nav", [28] = "confirm", [29] = "nav",
            [7] = "  ", [8] = new string('x', 97), [9] = "a-command-added-later",
            [10] = "game:spaceship_power/v_engineering_assignment_shields_increase",
        };
        var kept = (MfdLayout.Default(Monitors) with { Buttons = stored }).Validate(Monitors).Buttons!;
        Assert.Equal([1, 7, 9, 10, 28], kept.Keys.Order());
        Assert.Equal("a-command-added-later", kept[9]);
        // A blank is a button the pilot cleared, kept so a later default does
        // not fill it (1.2.80); a game action's 60-character id survives.
        Assert.Equal("", kept[7]);
        Assert.Equal("game:spaceship_power/v_engineering_assignment_shields_increase", kept[10]);
    }

    /// <summary>
    /// The map is written by a web page and read back into a dictionary keyed
    /// by number, so the file's string keys have to survive the trip both ways.
    /// </summary>
    [Fact]
    public void ButtonMapSurvivesTheJsonRoundTripTheSetupPageUses()
    {
        var saved = (MfdLayout.Default(Monitors) with
        {
            Buttons = new() { [1] = "nav", [8] = "confirm", [21] = "bright-up" }
        }).Validate(Monitors);

        var json = System.Text.Json.JsonSerializer.Serialize(saved, MfdLayout.JsonOptions);
        Assert.Contains("\"21\": \"bright-up\"", json);

        var read = System.Text.Json.JsonSerializer
            .Deserialize<MfdLayout>(json, MfdLayout.JsonOptions)!.Validate(Monitors);
        Assert.Equal(saved.Buttons, read.Buttons);
        Assert.Equal("confirm", read.Buttons![8]);
    }

    [Fact]
    public void ButtonEdgesIgnoreInitialHeldButtonAndRepeatThenAcceptRepress()
    {
        var edges = new CougarEdges();
        Assert.Empty(edges.Read(1));
        Assert.Empty(edges.Read(1));
        Assert.Empty(edges.Read(0));
        Assert.Equal(new[] { 1, 20, 28 }, edges.Read(1u | (1u << 19) | (1u << 27)));
        Assert.Empty(edges.Read(1u | (1u << 19) | (1u << 27)));
        edges.Disconnect();
        Assert.Empty(edges.Read(1));
        Assert.Empty(edges.Read(0));
        Assert.Equal(new[] { 1 }, edges.Read(1));
    }

    [Fact]
    public void EachDeviceHasIndependentPressHistory()
    {
        var left = new CougarEdges(); var right = new CougarEdges();
        left.Read(0); right.Read(0);
        Assert.Equal(new[] { 3 }, left.Read(4));
        Assert.Equal(new[] { 3 }, right.Read(4));
        Assert.Empty(left.Read(4));
    }

    [Fact]
    public void HidButtonUsagesBecomeTheMaskTheEdgesRead()
    {
        // HID numbers buttons from 1, as the Cougar's labels and the edges do.
        Assert.Equal(1u | (1u << 19) | (1u << 27), CougarEdges.Buttons([1, 20, 28]));
        Assert.Equal(0u, CougarEdges.Buttons([]));
        // Usage 0 is "no button"; past 32 cannot be held in the mask.
        Assert.Equal(1u << 31, CougarEdges.Buttons([0, 32, 33]));
        var edges = new CougarEdges();
        edges.Read(0);
        Assert.Equal(new[] { 21 }, edges.Read(CougarEdges.Buttons([21])));
    }
}
