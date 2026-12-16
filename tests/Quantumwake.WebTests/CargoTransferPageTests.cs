using Jint;

namespace Quantumwake.WebTests;

/// <summary>
/// 1.2.145: the hangar's cargo transfer clock on the Now page and the MFD -
/// read off the kiosk's confirmation and the Fleet Manager, counted down from
/// the server's seconds.
/// </summary>
public class CargoTransferPageTests
{
    // The evening it was built for: 1,728 SCU of Agricultural Supplies into the
    // Ironclad at Port Tressler, 7m 18s to go when the Fleet Manager was read.
    private const string Loading =
        "transfers:[{endsAt:'2026-12-16T03:22:42Z',left:438,done:false,ship:'Drake Ironclad',place:'Port Tressler',"
        + "source:'fleet',readAt:'2026-12-16T03:15:24Z',reads:2,commodity:'Agricultural Supplies',scu:1728,sell:false}]";

    private const string Ready =
        "transfers:[{endsAt:'2026-12-16T03:22:42Z',left:0,done:true,ship:'Drake Ironclad',place:'Port Tressler',"
        + "source:'kiosk',readAt:'2026-12-16T03:11:50Z',reads:1,commodity:null,scu:null,sell:null}]";

    private static Page Now(string extra)
    {
        var page = new Page();
        page.Serve("/api/briefing", "{}");
        page.Serve("/api/trips", "[]");
        page.Do($"renderNow({{ connected:true, inGame:true, confidence:'None', recentEvents:[], {extra} }});");
        return page;
    }

    [Fact]
    public void The_now_card_counts_down_to_the_ship_being_loaded()
    {
        var page = Now(Loading);

        Assert.False(page.Truth("__dom.node('#now-transfer-card').hidden"));
        Assert.Equal("Ready in 7:18", page.NodeText("#now-transfer"));
        var list = page.NodeText("#now-transfer-list");
        Assert.Contains("Drake Ironclad", list);
        Assert.Contains("loading 1,728 SCU Agricultural Supplies", list);
        Assert.Contains("Port Tressler", list);
        Assert.Contains("2 frames agreeing", page.NodeText("#now-transfer-note"));
    }

    [Fact]
    public void A_clock_that_has_run_out_says_ready_and_a_single_read_says_so()
    {
        var page = Now(Ready);

        Assert.Equal("Ready", page.NodeText("#now-transfer"));
        Assert.Contains("done at", page.NodeText("#now-transfer-list"));
        Assert.Contains("read once, off the kiosk", page.NodeText("#now-transfer-note"));
    }

    [Fact]
    public void With_no_clock_read_there_is_no_card()
    {
        var page = Now("transfers:[]");

        Assert.True(page.Truth("__dom.node('#now-transfer-card').hidden"));
    }

    private static Engine Core()
    {
        var engine = new Engine();
        engine.Execute("var window = globalThis;");
        engine.Execute(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "mfd-core.js")));
        return engine;
    }

    private static string Eval(Engine e, string script) => e.Evaluate(script).AsString();

    [Fact]
    public void The_mfd_header_chip_counts_from_the_snapshot_and_says_ready_at_zero()
    {
        var e = Core();
        e.Execute($"var s = {{{Loading}}}; var r = {{{Ready}}};");

        Assert.Equal("CARGO 7:18", Eval(e, "QwMfd.transferChip(s.transfers, 0).text"));
        // Between snapshots it keeps counting from the server's word.
        Assert.Equal("CARGO 7:08", Eval(e, "QwMfd.transferChip(s.transfers, 10000).text"));
        Assert.Equal("CARGO READY", Eval(e, "QwMfd.transferChip(s.transfers, 500000).text"));
        Assert.Equal("CARGO READY", Eval(e, "QwMfd.transferChip(r.transfers, 0).text"));
        Assert.True(e.Evaluate("QwMfd.transferChip([], 0) === null").AsBoolean());
        Assert.Equal("1:02:03", Eval(e, "QwMfd.transferClock(3723)"));
    }

    [Fact]
    public void The_mfd_cargo_page_leads_with_the_transfer()
    {
        var e = Core();
        var rows = Eval(e, $"JSON.stringify(QwMfd.rows(QwMfd.pageIds.indexOf('cargo'), {{{Loading}}}, {{stops:[]}}))");

        Assert.StartsWith("[[\"CARGO TRANSFER\",\"Drake Ironclad · ready in 7:18 · loading 1,728 SCU Agricultural Supplies · Port Tressler\"", rows);
        Assert.DoesNotContain("CARGO TRANSFER", Eval(e, "JSON.stringify(QwMfd.rows(QwMfd.pageIds.indexOf('cargo'), {}, {stops:[]}))"));
    }
}
