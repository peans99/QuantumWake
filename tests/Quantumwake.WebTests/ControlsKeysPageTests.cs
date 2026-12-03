namespace Quantumwake.WebTests;

/// <summary>
/// Controls → Keyboard &amp; mouse (1.2.89): every action the app presses in
/// one list, a key given by pressing it, and the missing ones filled in one go.
/// </summary>
/// <remarks>
/// The Controls model is the one <see cref="ControlsPageTests"/> cuts from
/// this install's profile: <c>n</c> is Light amplification's default there,
/// which is what the clash warning is checked against. The app-keys answer
/// is shaped like the server's: gear with no key on this profile, VTOL with
/// none, eject on the game's default.
/// </remarks>
public class ControlsKeysPageTests
{
    private const string Keys = """
        {"ready":true,"profileFound":true,"gameRunning":false,"deckChosen":false,"rows":[
         {"id":"seat_general/v_eject","actionMap":"seat_general","action":"v_eject","label":"Eject","map":"Seat - General","missing":false,
          "uses":[{"kind":"voice","text":"“eject”"}],"key":"LAlt + U","canPress":true,"why":null,"needsKey":false,"fromProfile":false,"viaMouse":false,
          "keyboard":{"mine":null,"shown":"LAlt + U","cleared":false,"defaultShown":"LAlt + U"},"mouse":{"mine":null,"shown":"","cleared":false,"defaultShown":""},"spare":null},
         {"id":"spaceship_movement/v_toggle_landing_system","actionMap":"spaceship_movement","action":"v_toggle_landing_system","label":"Landing System (Toggle)","map":"Flight - Movement","missing":false,
          "uses":[{"kind":"voice","text":"“gear down”, as a fallback"},{"kind":"mfd","text":"FLIGHT page"}],"key":"","canPress":false,"why":"It has no keyboard key or mouse button, and voice can only press those.","needsKey":true,"fromProfile":false,"viaMouse":false,
          "keyboard":{"mine":null,"shown":"","cleared":false,"defaultShown":""},"mouse":{"mine":null,"shown":"","cleared":false,"defaultShown":""},"spare":{"input":"kb1_rctrl+np_1","shown":"RCtrl + Numpad 1"}},
         {"id":"spaceship_movement/v_vtol_toggle","actionMap":"spaceship_movement","action":"v_vtol_toggle","label":"VTOL","map":"Flight - Movement","missing":false,
          "uses":[{"kind":"mfd","text":"FLIGHT page"}],"key":"","canPress":false,"why":"It has no keyboard key or mouse button, and voice can only press those.","needsKey":true,"fromProfile":false,"viaMouse":false,
          "keyboard":{"mine":null,"shown":"","cleared":false,"defaultShown":""},"mouse":{"mine":null,"shown":"","cleared":false,"defaultShown":""},"spare":{"input":"kb1_rctrl+np_2","shown":"RCtrl + Numpad 2"}}
        ]}
        """;

    private static Page Opened()
    {
        var page = new Page();
        page.Serve("/api/controls", ControlsPageTests.Model);
        page.Serve("/api/controls/backups", "[]");
        page.Serve("/api/controls/app-keys", Keys);
        page.Do("showControlsPane('keys'); await loadControls(); await loadControlsKeys(); controlsPending = []; renderControlsPending();");
        return page;
    }

    private const string Rows = "__dom.node('#controls-keys tbody').children";

    /// <summary>Opens the capture on a row and sends it events: <c>['down','ControlRight']</c>, <c>['mouse',3]</c>.</summary>
    private static void Press(Page page, string label, string events) => page.Do($$"""
        {
          const row = {{Rows}}.find(tr => tr.textContent.includes({{Page.Quote(label)}}));
          row.querySelectorAll('button').find(b => b.textContent === 'Set…').fire('click');
          const box = row.querySelectorAll('.controls-key-box')[0];
          const ev = (o) => Object.assign({ preventDefault() {}, stopPropagation() {} }, o);
          for (const [kind, what] of {{events}}) {
            if (kind === 'mouse') box.fire('mousedown', ev({ button: what }));
            else box.fire(kind === 'down' ? 'keydown' : 'keyup', ev({ code: what }));
          }
        }
        """);

    private static void Stage(Page page, string label, string button = "Stage") => page.Do($$"""
        {{Rows}}.find(tr => tr.textContent.includes({{Page.Quote(label)}}))
          .querySelectorAll('button').find(b => b.textContent === {{Page.Quote(button)}}).fire('click');
        """);

    private static string Staged(Page page) =>
        page.Text("controlsPending.map(c => `${c.actionMap}/${c.action}=${c.input}${c.remove ? ' remove' : ''}`).join(' | ')");

    [Fact]
    public void The_ones_with_no_key_come_first_and_the_count_says_how_many()
    {
        var page = Opened();

        Assert.Contains("Landing System", page.Text($"{Rows}[0].textContent"));
        Assert.Contains("Eject", page.Text($"{Rows}[2].textContent"));
        var count = page.NodeText("#controls-keys-count");
        Assert.Contains("3 actions the app presses", count);
        Assert.Contains("2 have no key yet", count);
        Assert.Contains("Stream Deck keys join the list", count);
    }

    [Fact]
    public void Each_row_says_what_presses_it()
    {
        var gear = Opened().Text($"{Rows}[0].children[1].textContent");

        Assert.Contains("Voice", gear);
        Assert.Contains("MFD", gear);
    }

    [Fact]
    public void One_button_gives_every_missing_action_its_free_key()
    {
        var page = Opened();
        Assert.Equal("Give all 2 a free key", page.NodeText("#controls-keys-fill"));

        page.Do("__dom.node('#controls-keys-fill').fire('click');");

        Assert.Equal("spaceship_movement/v_toggle_landing_system=kb1_rctrl+np_1 | spaceship_movement/v_vtol_toggle=kb1_rctrl+np_2", Staged(page));
        Assert.Contains("Keyboard RCtrl + Numpad 1", page.NodeText("#controls-pending-list"));
        Assert.Equal("true", page.Text("String(__dom.node('#controls-keys-fill').hidden)"));
        Assert.Contains("→ RCtrl + Numpad 1", page.Text($"{Rows}.find(tr => tr.textContent.includes('Landing')).textContent"));
    }

    [Fact]
    public void A_chord_is_taken_by_pressing_it()
    {
        var page = Opened();

        Press(page, "VTOL", "[['down','ControlRight'],['down','Numpad5']]");
        Stage(page, "VTOL");

        Assert.Equal("spaceship_movement/v_vtol_toggle=kb1_rctrl+np_5", Staged(page));
    }

    [Fact]
    public void AltGr_is_the_right_alt_not_left_ctrl_with_it()
    {
        var page = Opened();

        Press(page, "VTOL", "[['down','ControlLeft'],['down','AltRight'],['down','KeyQ']]");
        Stage(page, "VTOL");

        Assert.Equal("spaceship_movement/v_vtol_toggle=kb1_ralt+q", Staged(page));
    }

    [Fact]
    public void A_modifier_let_go_on_its_own_is_the_binding()
    {
        var page = Opened();

        Press(page, "VTOL", "[['down','ShiftRight'],['up','ShiftRight']]");
        Stage(page, "VTOL");

        Assert.Equal("spaceship_movement/v_vtol_toggle=kb1_rshift", Staged(page));
    }

    [Fact]
    public void A_side_mouse_button_is_taken_and_the_left_one_is_not()
    {
        var page = Opened();

        Press(page, "VTOL", "[['mouse',0],['mouse',3]]");
        Stage(page, "VTOL");

        Assert.Equal("spaceship_movement/v_vtol_toggle=mo1_mouse4", Staged(page));
        Assert.Contains("Mouse Mouse 4", page.NodeText("#controls-pending-list"));
    }

    [Fact]
    public void A_key_the_game_already_gives_another_action_is_named_before_it_is_staged()
    {
        var page = Opened();

        Press(page, "VTOL", "[['down','KeyN']]");
        var row = page.Text($"{Rows}.find(tr => tr.textContent.includes('VTOL')).textContent");

        Assert.Contains("Also does: Light amplification (Seat - General)", row);
        Assert.Equal("", Staged(page));
        Stage(page, "VTOL", "Use it anyway");
        Assert.Equal("spaceship_movement/v_vtol_toggle=kb1_n", Staged(page));
    }

    [Fact]
    public void A_key_the_app_cannot_press_is_refused()
    {
        var page = Opened();

        Press(page, "VTOL", "[['down','F13']]");

        Assert.Contains("cannot press that key", page.Text($"{Rows}.find(tr => tr.textContent.includes('VTOL')).textContent"));
        Assert.Equal("", Staged(page));
    }

    [Fact]
    public void The_filter_shows_one_part_of_the_app()
    {
        var page = Opened();

        page.Do("__dom.node('#controls-keys-use').value = 'voice'; renderControlsKeys();");

        Assert.Equal("2", page.Text($"String({Rows}.length)"));
    }
}
