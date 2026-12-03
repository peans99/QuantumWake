namespace Quantumwake.WebTests;

/// <summary>The air and the worn suit on the Now page (1.2.78).</summary>
public class NowEnvironmentTests
{
    // The pilot's own outfit on 2026-11-29: Arden-SL over an Odyssey II
    // undersuit, -30 to 60 °C from the undersuit.
    private const string Suit = "{name:'Arden-SL',min:-30,max:60,mixed:true,pieces:[]}";

    private static string Line(string env)
    {
        var page = new Page();
        page.Do($"renderNowEnvironment({env});");
        return page.NodeText("#now-env");
    }

    [Fact]
    public void Inside_the_range_it_says_the_suit_copes_and_that_mixed_is_a_guess()
    {
        var line = Line($"{{outside:22,breathable:true,radiation:0,body:36.5,suit:{Suit},verdict:'ok',by:null}}");

        Assert.Equal("Outside 22 °C · Arden-SL copes (-30 °C to 60 °C) · mixed outfit: a guess from its narrowest piece · body 36.5 °C", line);
    }

    [Fact]
    public void Out_of_range_says_by_how_much_and_is_marked()
    {
        var page = new Page();
        page.Do($"renderNowEnvironment({{outside:-73.1,breathable:false,radiation:0.4,body:35.2,suit:{Suit},verdict:'cold',by:43.1}});");

        var line = page.NodeText("#now-env");
        Assert.Contains("Outside -73.1 °C · not breathable · radiation 0.4", line);
        Assert.Contains("43.1 °C colder than Arden-SL copes with (-30 °C to 60 °C)", line);
        Assert.True(page.Truth("__dom.node('#now-env').classList.contains('warn')"));
    }

    [Fact]
    public void No_reading_hides_the_line()
    {
        var page = new Page();
        page.Do("renderNowEnvironment(null);");

        Assert.True(page.Truth("__dom.node('#now-env').hidden"));
    }
}
