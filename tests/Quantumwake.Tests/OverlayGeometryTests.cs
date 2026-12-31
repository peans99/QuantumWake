using Quantumwake.Overlay;

namespace Quantumwake.Tests;

/// <summary>
/// How the overlay is left and comes back - place, strip, pin - and what its
/// hotkeys and its page's address come to.
/// </summary>
public sealed class OverlayGeometryTests : IDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "qw-overlay-" + Guid.NewGuid().ToString("N"));
    private string File_ => Path.Combine(_folder, "overlay.json");

    public void Dispose()
    {
        if (Directory.Exists(_folder)) Directory.Delete(_folder, true);
    }

    private OverlayGeometry? Back(OverlayGeometry left)
    {
        left.Save(File_);
        return OverlayGeometry.Load(File_);
    }

    [Fact]
    public void A_strip_comes_back_where_and_as_it_was_left()
    {
        // The one measured on 1.4.83: it came back 340x400 in the corner.
        var strip = new OverlayGeometry(5400, 720, 340, 94, true, 340, 400);
        Assert.Equal(strip, Back(strip));
        Assert.NotNull(Back(strip with { Height = OverlayGeometry.StripMinHeight }));
    }

    [Theory]
    [InlineData(340, 94, false)]  // a strip's height, but it is not a strip
    [InlineData(340, 20, true)]
    [InlineData(150, 94, true)]
    [InlineData(0, 0, true)]
    public void A_size_that_could_not_be_seen_is_still_refused(double width, double height, bool strip) =>
        Assert.Null(Back(new OverlayGeometry(100, 100, width, height, strip)));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void The_pin_is_kept(bool pinned) =>
        Assert.Equal(pinned, Back(new OverlayGeometry(100, 100, 340, 400, Pinned: pinned))!.Pinned);

    [Fact]
    public void A_file_from_before_the_pin_was_kept_opens_unpinned()
    {
        Directory.CreateDirectory(_folder);
        File.WriteAllText(File_, """{"Left":100,"Top":80,"Width":340,"Height":400,"Glance":false,"ExpandedWidth":340,"ExpandedHeight":400}""");
        var saved = OverlayGeometry.Load(File_);
        Assert.Equal((100d, 400d, false), (saved!.Left, saved.Height, saved.Pinned));
    }

    [Fact]
    public void A_place_on_a_monitor_that_is_gone_is_not_on_screen()
    {
        var there = new OverlayGeometry(5400, 720, 340, 94, true);
        Assert.True(there.IsOnScreen(0, 0, 6726, 1454));
        Assert.False(there.IsOnScreen(0, 0, 3440, 1440));
    }

    [Theory]
    [InlineData(OverlayRules.PinHotkey, "Pin")]
    [InlineData(OverlayRules.PreviousViewHotkey, "PreviousView")]
    [InlineData(OverlayRules.NextViewHotkey, "NextView")]
    [InlineData(OverlayRules.FullscreenHotkey, "Fullscreen")]
    [InlineData(OverlayRules.StripHotkey, "Strip")]
    public void A_hotkey_acts_on_an_overlay_that_shows_and_on_no_other(int hotkey, string command)
    {
        Assert.Equal(command, OverlayRules.Command(hotkey, shown: true).ToString());
        Assert.Null(OverlayRules.Command(hotkey, shown: false));
    }

    [Fact]
    public void A_hotkey_of_somebody_elses_is_left_alone() => Assert.Null(OverlayRules.Command(0xB01, shown: true));

    [Fact]
    public void The_page_is_asked_of_the_port_the_server_is_on()
    {
        var server = new Uri("http://127.0.0.1:31385/");
        Assert.Equal("http://127.0.0.1:31385/?overlay=1", OverlayRules.Page(server, strip: false).AbsoluteUri);
        Assert.Equal("http://127.0.0.1:31385/?overlay=1&glance=1", OverlayRules.Page(server, strip: true).AbsoluteUri);
    }
}
