namespace Quantumwake.WebTests;

/// <summary>
/// The keys' look and feedback (1.3.58), drawn by the same key-art.js the
/// plugin runs. The device shows each image as a still, so what moves is the
/// plugin drawing a key again; these pin down which keys change between the
/// two beats and which must not, since a key that changes on every beat is
/// a key redrawn twice a second for nothing.
/// </summary>
public class StreamDeckKeyLookTests
{
    private const string Gear = "{label:'Landing\\nGear',color:'#77d8f0',icon:'gear',keyText:'N'}";

    [Fact]
    public void A_press_leaves_its_result_in_place_of_the_key_hint()
    {
        var page = new Page();
        page.Do($"const __plain = QWDeckArt.renderKey({Gear}), __refused = QWDeckArt.renderKey({{...{Gear}, flash:{{kind:'refused',text:'not here'}}}});");

        Assert.Contains(">N<", page.Text("__plain"));
        Assert.DoesNotContain(">N<", page.Text("__refused"));
        Assert.Contains(">NOT HERE<", page.Text("__refused"));
        Assert.Contains("#d9901c", page.Text("__refused"));
        Assert.Contains("· not here</title>", page.Text("__refused"));
        Assert.Contains("✓ GAME", page.Text($"QWDeckArt.renderKey({{...{Gear}, flash:{{kind:'game',text:'game'}}}})"));
        // An unknown kind draws nothing rather than a band in no colour.
        Assert.True(page.Truth($"QWDeckArt.renderKey({{...{Gear}, flash:{{kind:'odd',text:'x'}}}}) === QWDeckArt.renderKey({Gear})"));
    }

    /// <summary>
    /// A Follow Me key (1.3.71) carries the situation it is following where a
    /// figure would go, and a slot with nothing in it for that situation says
    /// so rather than going blank. A figure, when there is one, wins the corner.
    /// </summary>
    [Fact]
    public void A_follow_me_key_names_its_situation_and_an_empty_slot_says_so()
    {
        var page = new Page();
        Assert.Contains(">MINE<", page.Text($"QWDeckArt.renderKey({{...{Gear}, tag:'MINE'}})"));
        Assert.DoesNotContain(">MINE<", page.Text($"QWDeckArt.renderKey({{...{Gear}, tag:'MINE', value:{{text:'24'}}}})"));
        var empty = page.Text("QWDeckArt.renderKey({empty:true, tag:'FOOT'})");
        Assert.Contains(">FOOT<", empty);
        Assert.Contains("Nothing here", empty);
        Assert.Contains("<title>FOOT · Nothing here</title>", empty);
    }

    /// <summary>
    /// Tape (1.3.73): the scale slides under a fixed caret, so the same
    /// reading always sits at the caret and a change moves the marks, not the
    /// caret. A reading in degrees is a compass and wraps past 360.
    /// </summary>
    [Fact]
    public void A_tape_slides_its_marks_under_a_fixed_caret_and_a_compass_wraps()
    {
        var page = new Page();
        string Tape(string face) => page.Text($"QWDeckArt.renderLive({{face:{face},style:'tape',status:'live'}})");
        var speed = Tape("{title:'SPEED',text:'212 m/s',number:212}");
        Assert.Contains("M64 86h16l-8 9z", speed);
        Assert.Contains(">200<", speed);
        Assert.Contains(">212 m/s<", speed);
        Assert.NotEqual(speed, Tape("{title:'SPEED',text:'212 m/s',number:230}"));
        // Through north: 350 and 0 either side of the caret, never 360.
        var north = Tape("{title:'HEADING',text:'358°',number:358}");
        Assert.Contains(">0<", north);
        Assert.Contains(">330<", north);
        Assert.DoesNotContain(">360<", north);
        // Nothing to slide: the number alone, as before.
        Assert.DoesNotContain("M64 86h16l-8 9z", Tape("{title:'MODE',text:'SCM'}"));
    }

    [Fact]
    public void Only_what_the_game_blinks_changes_between_beats()
    {
        var page = new Page();
        bool Same(string options) => page.Truth($"QWDeckArt.renderKey({{...{Gear}, {options}, blink:true}}) === QWDeckArt.renderKey({{...{Gear}, {options}, blink:false}})");

        Assert.False(Same("lit:'moving'"));
        Assert.True(Same("lit:'on'"));
        Assert.True(Same("lit:'off'"));
        Assert.True(Same("value:{text:'3/6'}"));
    }

    [Fact]
    public void A_critical_reading_and_a_flashing_lamp_blink_and_a_calm_one_does_not()
    {
        var page = new Page();
        bool Same(string face) => page.Truth($"QWDeckArt.renderLive({{face:{face},style:'bar',status:'live',blink:true}}) === QWDeckArt.renderLive({{face:{face},style:'bar',status:'live',blink:false}})");

        Assert.False(Same("{title:'QT FUEL',text:'8%',ratio:.08,level:'critical'}"));
        Assert.True(Same("{title:'QT FUEL',text:'18%',ratio:.18,level:'low'}"));
        Assert.True(Same("{title:'SPEED',text:'212 m/s',ratio:.8}"));
        Assert.False(Same("{title:'WARNINGS',lamps:[{name:'MISL',state:'major',flash:true}]}"));
        Assert.True(Same("{title:'WARNINGS',lamps:[{name:'MISL',state:'major'}]}"));
        // A stale reading is the last one seen, not an alarm: it never pulses.
        Assert.True(page.Truth("QWDeckArt.renderLive({face:{title:'QT FUEL',text:'8%',ratio:.08,level:'critical'},style:'bar',status:'stale',blink:true}) === QWDeckArt.renderLive({face:{title:'QT FUEL',text:'8%',ratio:.08,level:'critical'},style:'bar',status:'stale',blink:false})"));
    }

    [Fact]
    public void A_held_key_fills_its_bar_with_the_hold()
    {
        var page = new Page();
        // Two rects at y 137: the track, then the fill. The fill is the last.
        string Fill(string progress) => page.Text($"(QWDeckArt.renderKey({{...{Gear}, pressed:true, progress:{progress}}}).match(/y=\"137\" width=\"[\\d.]+\"[^>]*fill=\"#[0-9a-f]+\"/g) || []).slice(-1).join('').replace(/^.*width=\"([\\d.]+)\".*fill=\"(#[0-9a-f]+)\"$/, '$1 $2')");

        Assert.Equal("62.0 #77d8f0", Fill("0.5"));
        Assert.Equal("124.0 #5ef08a", Fill("1"));
        Assert.DoesNotContain("y=\"137\"", page.Text($"QWDeckArt.renderKey({Gear})"));
    }

    /// <summary>
    /// The Stream Deck draws keys with a small SVG renderer: no filters, no
    /// blur, no SMIL. A glow written as a filter shows on the page's preview
    /// and comes out as nothing at all on the device.
    /// </summary>
    [Fact]
    public void Every_key_sticks_to_what_the_device_can_draw()
    {
        var page = new Page();
        var all = page.Text($$$"""
            [QWDeckArt.renderKey({{{Gear}}}), QWDeckArt.renderKey({...{{{Gear}}}, pressed:true, lit:'moving', value:{text:'3/6'}, flash:{kind:'error',text:'no key'}, progress:.4}),
             QWDeckArt.renderFolder({label:'Power',icon:'power',color:'#7be08c'}),
             QWDeckArt.renderLive({face:{title:'WARNINGS',lamps:[{name:'MISL',state:'major',flash:true}],level:'critical'},style:'lamps',status:'live',dead:true,pressed:true,flash:{kind:'game',text:'game'}})].join('\n')
            """);

        foreach (var banned in new[] { "<filter", "filter=", "<animate", "feGaussianBlur", "<foreignObject" })
            Assert.DoesNotContain(banned, all);
    }
}
