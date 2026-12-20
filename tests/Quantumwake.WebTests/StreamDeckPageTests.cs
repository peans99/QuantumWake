namespace Quantumwake.WebTests;
public class StreamDeckPageTests
{
    /// <summary>
    /// The harness strips <c>boot()</c>, so it cannot replay the load order that
    /// broke: boot opens the fragment's view before its first await, and the
    /// Stream Deck's state was declared below the call. Opening the app on
    /// #streamdeck threw on <c>deckRestored</c> and left the page blank. Keeping
    /// the call as the file's last statement is what prevents the whole class.
    /// </summary>
    [Fact]
    public void Boot_runs_after_every_top_level_declaration()
    {
        var source = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "app.js")).TrimEnd();
        Assert.EndsWith("\nboot();", source.Replace("\r\n", "\n"));
        Assert.Equal(1, System.Text.RegularExpressions.Regex.Matches(source, @"^boot\(\);", System.Text.RegularExpressions.RegexOptions.Multiline).Count);
    }

    [Theory]
    [InlineData("f5+lalt", "Alt + F5")]
    [InlineData("rctrl+np_8", "R Ctrl + Num 8")]
    [InlineData("lalt+mwheel_up", "Alt + Wheel ↑")]
    public void Key_hints_put_modifiers_first_and_distinguish_right_hand_and_mouse_inputs(string binding, string expected)
    {
        var page = new Page();
        Assert.Equal(expected, page.Text("QWDeckArt.prettyKey(" + System.Text.Json.JsonSerializer.Serialize(binding) + ")"));
    }
    [Fact] public void Page_explains_missing_profiles_and_refuses_empty_exports()
    {
        var page = new Page();
        page.Serve("/api/streamdeck?defaults=false", "{\"ready\":true,\"profileFound\":false,\"commands\":[]}");
        page.Do("await loadStreamDeck();");
        Assert.Contains("No saved keybinding profile", page.NodeText("#deck-status"));
        Assert.True(page.Truth("__dom.node('#deck-download').disabled && __dom.node('#deck-open').disabled"));
    }
    [Fact] public void Existing_categories_start_selected_and_extended_is_optional()
    {
        var page = new Page();
        page.Serve("/api/streamdeck?defaults=false", "{\"ready\":true,\"profileFound\":true,\"commands\":[{\"id\":\"preset/flight\",\"group\":\"Flight\",\"label\":\"Gear\",\"key\":\"n\",\"preset\":true},{\"id\":\"preset/extra\",\"group\":\"Extended\",\"label\":\"Pins\",\"key\":\"0\",\"preset\":true}]}");
        page.Do("await loadStreamDeck();");
        Assert.True(page.Truth("deckSelection.has('preset/flight') && !deckSelection.has('preset/extra')"));
        Assert.Contains("Flight",page.NodeText("#deck-categories"));
        Assert.Contains("Extended",page.NodeText("#deck-categories"));
    }
    /// <summary>
    /// Live keys (1.3.55) are a folder nobody's deck should grow by itself, and
    /// their preview is the key's own drawing of the app's sample reading.
    /// </summary>
    [Fact] public void Live_keys_are_opt_in_and_preview_with_their_reading()
    {
        var page = new Page();
        page.Serve("/api/streamdeck?defaults=false", """
            {"ready":true,"profileFound":true,"version":"1.3.55","commands":[
             {"id":"preset/gear","group":"Flight","label":"Gear","key":"n","preset":true},
             {"id":"live/speed","group":"Live Flight","label":"Speed","key":"","preset":true,"since":"1.3.55","live":"speed","style":"bar"}],
             "parents":{"Live Flight":"Live"}}
            """);
        page.Serve("/api/streamdeck/live", """
            {"items":[],"samples":{"speed":{"title":"SPEED","text":"212 m/s","ratio":0.85}}}
            """);
        page.Do("await loadStreamDeck();");
        Assert.True(page.Truth("deckSelection.has('preset/gear') && !deckSelection.has('live/speed')"));
        page.Do("applyDeckChoice({model:'15',source:'current',actions:['preset/gear'],version:'1.3.54'}); await loadStreamDeck();");
        Assert.False(page.Truth("deckSelection.has('live/speed')"));

        var svg = page.Text("QWDeckArt.renderLive({ face: deckLiveSamples.speed, status: 'live', style: 'bar' })");
        Assert.Contains("212 m/s", svg);
        Assert.Contains("SPEED", svg);
        Assert.Contains("OFFLINE", page.Text("QWDeckArt.renderLive({ status: 'offline', title: 'Speed' })"));
        Assert.Contains("STALE", page.Text("QWDeckArt.renderLive({ face: deckLiveSamples.speed, status: 'stale', style: 'bar' })"));
    }
    /// <summary>
    /// A remembered choice is exactly what was ticked, so without this the Scan
    /// and Tractor Beam folders (1.2.66) stayed unticked for everyone who had
    /// opened the page before they existed. What the pilot unticked stays off.
    /// </summary>
    [Theory]
    [InlineData("null", true)]        // saved before choices carried a version
    [InlineData("'1.2.65'", true)]
    [InlineData("'1.2.66'", false)]   // saved after the folder arrived: left out on purpose
    public void A_restored_choice_takes_up_presets_added_since_it_was_saved(string version, bool ticked)
    {
        var page = new Page();
        page.Serve("/api/streamdeck?defaults=false", """
            {"ready":true,"profileFound":true,"version":"1.2.66","commands":[
             {"id":"preset/gear","group":"Flight","label":"Gear","key":"n","preset":true},
             {"id":"preset/pins","group":"Flight","label":"Pins","key":"p","preset":true},
             {"id":"preset/scan","group":"Scan","label":"Scan","key":"v","preset":true,"since":"1.2.66"},
             {"id":"preset/nav","group":"Flight","label":"NAV","key":"","preset":true,"since":"1.2.66","problem":"Unbound"},
             {"id":"preset/extra","group":"Extended","label":"More","key":"x","preset":true,"since":"1.2.66"}]}
            """);
        page.Do($"applyDeckChoice({{model:'15',source:'current',actions:['preset/gear']{(version == "null" ? "" : ",version:" + version)}}}); await loadStreamDeck();");
        Assert.Equal(ticked, page.Truth("deckSelection.has('preset/scan')"));
        Assert.True(page.Truth("deckSelection.has('preset/gear') && !deckSelection.has('preset/pins')"));
        Assert.True(page.Truth("!deckSelection.has('preset/nav') && !deckSelection.has('preset/extra')"));
        Assert.Equal("1.2.66", page.Text("deckChoice().version"));
    }
    [Fact] public void Search_matches_commands_and_unbound_actions_are_not_selected_for_export()
    {
        var page=new Page();
        page.Do("deckCommands = [{id:'gear',group:'Flight',label:'Landing Gear',key:'n',problem:null},{id:'door',group:'Flight',label:'Door',key:'',problem:'Unbound'}]; deckSelection = new Set(['gear','door']);");
        Assert.True(page.Truth("deckSelected().length === 1 && deckSelected()[0].id === 'gear'"));
        page.Do("__dom.node('#deck-search').value = 'landing';");
        Assert.True(page.Truth("deckShown().length === 1 && deckShown()[0].id === 'gear'"));
    }
    [Fact] public void Commands_the_game_fires_late_say_how_long_to_hold()
    {
        var page = new Page();
        page.Serve("/api/streamdeck?defaults=false", "{\"ready\":true,\"profileFound\":true,\"commands\":["
            + "{\"id\":\"destruct\",\"group\":\"Ship\",\"label\":\"Self Destruct\",\"key\":\"backspace\",\"activation\":\"delayed_press_medium\",\"holdFor\":0.5,\"tapOrHold\":false},"
            + "{\"id\":\"decoy\",\"group\":\"Ship\",\"label\":\"Decoy\",\"key\":\"h\",\"activation\":\"\",\"holdFor\":0.25,\"tapOrHold\":true},"
            + "{\"id\":\"boost\",\"group\":\"Ship\",\"label\":\"Boost\",\"key\":\"lshift\",\"activation\":\"hold\",\"holdFor\":0},"
            + "{\"id\":\"gear\",\"group\":\"Ship\",\"label\":\"Gear\",\"key\":\"n\",\"activation\":\"\"}]}");
        page.Do("__dom.node('#deck-scope').value = 'all'; await loadStreamDeck();");
        var list = page.NodeText("#deck-commands");
        Assert.Contains("Bksp", list);
        Assert.Contains("Hold 0.5 s before it fires", list);
        Assert.Contains("Tap, or hold 0.25 s for its hold action", list);
        Assert.Contains("Shift", list);
        Assert.Contains("Hold the button", list);

    }

    [Theory]
    [InlineData("15", 15)]
    [InlineData("xl", 32)]
    public void Preview_keys_use_the_plugin_art_and_expose_the_full_label_and_binding(string model, int count)
    {
        var page = new Page();
        page.Do($$$"""
            deckCommands = [{id:'gear',group:'Flight',label:'Landing\nGear',key:'rctrl+n',appearance:{icon:'gear',color:'#77d8f0'}}];
            deckSelection = new Set(['gear']); deckPreviewGroup = 'Flight';
            __dom.node('#deck-model').value = '{{{model}}}'; renderDeckPreview();
            """);

        Assert.Equal(count.ToString(), page.Text("String(__dom.node('#deck-preview').children.length)"));
        Assert.Equal("Landing Gear · R Ctrl + N", page.Text("__dom.node('#deck-preview').children[1].getAttribute('aria-label')"));
        Assert.True(page.Truth("__dom.node('#deck-preview').children[1].children[0].src === QWDeckArt.svgDataUrl(QWDeckArt.renderKey(deckArt(deckCommands[0])))"));
        page.Do("__dom.node('#deck-preview').children[1].click();");
        Assert.Contains("Landing Gear", page.NodeText("#deck-key-detail"));
        Assert.Contains("R Ctrl + N", page.NodeText("#deck-key-detail"));
    }

    /// <summary>
    /// The preview follows the same layout as the profile (1.2.115), so what
    /// the page shows is where the keys land on the device.
    /// </summary>
    [Fact]
    public void A_laid_out_folder_previews_its_keys_in_place_with_the_gaps_kept()
    {
        var page = new Page();
        page.Do("""
            deckLayouts = { Shields: { '15': [['<','','Shields/front','','Shields/top'],['','Shields/left','Shields/reset','Shields/right',''],['Flight/power_shields','','Shields/back','','Shields/bottom']] } };
            deckCommands = ['front','back','left','right','top','bottom','reset'].map(f => ({id:'preset/Shields/'+f,group:'Shields',label:f,key:'n',preset:true}))
              .concat([{id:'preset/Flight/power_shields',group:'Flight',label:'Shield Power',key:'o',preset:true}]);
            deckSelection = new Set(deckCommands.map(c => c.id));
            __dom.node('#deck-model').value = '15'; deckPreviewGroup = 'Shields'; renderDeckPreview();
            """);
        string Label(int i) => page.Text($"__dom.node('#deck-preview').children[{i}].getAttribute('aria-label') || ''");

        Assert.Equal("Back", Label(0));
        Assert.StartsWith("front ·", Label(2));
        Assert.StartsWith("left ·", Label(6));
        Assert.StartsWith("reset ·", Label(7));
        Assert.StartsWith("right ·", Label(8));
        Assert.StartsWith("Shield Power ·", Label(10));
        Assert.StartsWith("back ·", Label(12));
        Assert.True(page.Truth("__dom.node('#deck-preview').children[1].className.includes('deck-key-empty')"));

        // A key the layout has no place for: the folder goes back to a list.
        page.Do("deckCommands.push({id:'x/other',group:'Shields',label:'Other',key:'p'}); deckSelection.add('x/other'); renderDeckPreview();");
        Assert.StartsWith("front ·", Label(1));
    }

    [Fact]
    public void More_and_back_return_to_the_previous_page_of_the_same_folder()
    {
        var page = new Page();
        page.Do("""
            deckCommands = Array.from({length:30}, (_,i) => ({id:'action'+i,group:'Flight',label:'Action '+i,key:'n'}));
            deckSelection = new Set(deckCommands.map(c => c.id));
            __dom.node('#deck-model').value = '15'; deckPreviewGroup = 'Flight'; renderDeckPreview();
            __dom.node('#deck-preview').children[14].click();
            """);
        // The offset counts pages since 1.2.127, which the preview draws from.
        Assert.Equal("1", page.Text("String(deckPreviewOffset)"));
        page.Do("__dom.node('#deck-preview').children[0].click();");
        Assert.Equal("Flight", page.Text("deckPreviewGroup"));
        Assert.Equal("0", page.Text("String(deckPreviewOffset)"));
    }

    private static Page OperatorModes()
    {
        var page = new Page();
        page.Do("""
            deckCommands = ['Toggle Mining Operator Mode','Toggle Salvage Operator Mode','Set Mining Operator Mode','Set Salvage Operator Mode',
              'Cycle Industrial Operator Modes','Next Operator Mode','Previous Operator Mode']
              .map((label, i) => ({id:'seat/' + i, group:'Seats', label, key:'n'}));
            deckSelection = new Set(deckCommands.map(c => c.id));
            __dom.node('#deck-model').value = '15'; deckPreviewGroup = 'Seats'; renderDeckPreview();
            """);
        return page;
    }

    private static string Label(Page page, int i) => page.Text($"(__dom.node('#deck-preview').children[{i}].getAttribute('aria-label') || '').split(' · ')[0]");

    /// <summary>
    /// "a better alignment and grid, or it gets confusing with each key there
    /// one by one" (1.2.127): keys that differ only by their verb stand in a
    /// column, the first verb above the second.
    /// </summary>
    [Fact]
    public void Keys_that_differ_only_by_their_verb_stand_in_one_column()
    {
        var page = OperatorModes();
        // Back takes the first column's top, so Mining starts below it.
        Assert.Equal("Back", Label(page, 0));
        Assert.Equal("Toggle Mining Operator Mode", Label(page, 5));
        Assert.Equal("Set Mining Operator Mode", Label(page, 10));
        Assert.Equal("Toggle Salvage Operator Mode", Label(page, 1));
        Assert.Equal("Set Salvage Operator Mode", Label(page, 6));
        // Next above Previous, whatever order they came in.
        var next = page.Text("String(deckFolderPages('Seats', deckSelected(), '15')[0].indexOf('seat/5'))");
        var previous = page.Text("String(deckFolderPages('Seats', deckSelected(), '15')[0].indexOf('seat/6'))");
        Assert.Equal(int.Parse(next) + 5, int.Parse(previous));
    }

    [Fact]
    public void A_key_dragged_onto_another_swaps_with_it_and_is_remembered_and_exported()
    {
        var page = OperatorModes();
        page.Do("deckMoveKey('Seats', 5, 1);");
        Assert.Equal("Toggle Mining Operator Mode", Label(page, 1));
        Assert.Equal("Toggle Salvage Operator Mode", Label(page, 5));
        Assert.True(page.Truth("deckChoice().arrangement['15'].Seats[1] === 'seat/0'"));
        Assert.True(page.Truth("deckExportPages().Seats[0][1] === 'seat/0' && deckExportPages().Seats[0][0] === '<'"));
        Assert.False(page.Truth("__dom.node('#deck-preview-arrange').hidden"));

        // Onto an empty cell: it moves and leaves a gap where it was.
        page.Do("deckMoveKey('Seats', 1, 14);");
        Assert.Equal("Toggle Mining Operator Mode", Label(page, 14));
        Assert.True(page.Truth("__dom.node('#deck-preview').children[1].className.includes('deck-key-empty')"));

        // A key unticked leaves its gap; one ticked takes the first free cell.
        page.Do("deckSelection.delete('seat/0'); deckCommands.push({id:'seat/9',group:'Seats',label:'Flight Ready',key:'r'}); deckSelection.add('seat/9'); renderDeckPreview();");
        Assert.Equal("Flight Ready", Label(page, 1));
        Assert.True(page.Truth("__dom.node('#deck-preview').children[14].className.includes('deck-key-empty')"));

        // Arrange for me puts the app's layout back.
        page.Do("deckArrangeForMe();");
        Assert.True(page.Truth("!deckArrangement['15'].Seats && __dom.node('#deck-preview-arrange').hidden"));
    }

    [Fact]
    public void Dropped_on_More_a_key_goes_to_the_next_page_and_Back_and_More_stay_put()
    {
        var page = new Page();
        page.Do("""
            deckCommands = Array.from({length:20}, (_,i) => ({id:'action'+i,group:'Flight',label:'Action '+i,key:'n'}));
            deckSelection = new Set(deckCommands.map(c => c.id));
            __dom.node('#deck-model').value = '15'; deckPreviewGroup = 'Flight'; renderDeckPreview();
            """);
        Assert.Equal("Action 0", Label(page, 1));
        page.Do("deckMoveKey('Flight', 1, 14);");
        Assert.True(page.Truth("deckFolderPages('Flight', deckSelected(), '15')[1].includes('action0')"));
        Assert.True(page.Truth("deckFolderPages('Flight', deckSelected(), '15')[0][0] === '<' && deckFolderPages('Flight', deckSelected(), '15')[0][14] === '>'"));
        // Back and More are the app's: they cannot be picked up.
        Assert.False(page.Truth("deckMoveKey('Flight', 14, 2)"));
        Assert.False(page.Truth("deckMoveKey('Flight', 0, 2)"));
        Assert.Equal("Page 1 of 2", page.NodeText("#deck-preview-page"));
    }

    /// <summary>
    /// "drag and place the icon for the streamdeck" (1.2.129): a command
    /// dragged from the list is ticked and put on the key it was dropped on,
    /// and what was there moves to the first free key.
    /// </summary>
    [Fact]
    public void A_command_dragged_from_the_list_lands_on_the_key_it_was_dropped_on()
    {
        var page = OperatorModes();
        page.Do("deckCommands.push({id:'seat/9',group:'Seats',label:'Flight Ready',key:'r'}); renderStreamDeck();");
        Assert.False(page.Truth("deckSelection.has('seat/9')"));
        // Mining's toggle is on key 5; dropping there takes it, and the toggle moves to the first free key.
        page.Do("deckPlaceKey('Seats', 'seat/9', 5);");
        Assert.True(page.Truth("deckSelection.has('seat/9')"));
        Assert.Equal("Flight Ready", Label(page, 5));
        Assert.True(page.Truth("deckFolderPages('Seats', deckSelected(), '15')[0].includes('seat/0')"));
        // Not into another folder's page, and not onto Back.
        page.Do("deckCommands.push({id:'gear',group:'Flight',label:'Gear',key:'n'}); renderStreamDeck();");
        Assert.False(page.Truth("deckPlaceKey('Seats', 'gear', 7)"));
        Assert.False(page.Truth("deckSelection.has('gear')"));
        // Dragging it back onto the list takes it off the deck.
        page.Do("deckTakeOff('Seats', 5);");
        Assert.False(page.Truth("deckSelection.has('seat/9')"));
    }

    [Fact]
    public void A_command_whose_folder_is_new_places_its_folder_on_the_first_page()
    {
        var page = OperatorModes();
        page.Do("""
            deckCommands.push({id:'gear',group:'Flight',label:'Gear',key:'n'}); renderStreamDeck();
            deckDragCommand(deckCommands.find(c => c.id === 'gear'));
            """);
        // The drag turns the preview home, since Flight is not on the deck yet.
        Assert.True(page.Truth("deckPreviewGroup === null"));
        page.Do("deckPlaceKey('', 'gear', 9);");
        Assert.True(page.Truth("deckSelection.has('gear') && deckExportPages()[''][0][9] === 'Flight'"));
        // Dragging the next Flight command turns the preview to that folder.
        page.Do("deckCommands.push({id:'lights',group:'Flight',label:'Lights',key:'l'}); renderStreamDeck(); deckDragCommand(deckCommands.find(c => c.id === 'lights'));");
        Assert.Equal("Flight", page.Text("deckPreviewGroup"));
        Assert.True(page.Truth("[...__dom.node('#deck-commands').children].some(n => n.draggable === true)"));
    }

    [Fact]
    public void Folders_on_the_first_page_can_be_dragged_too()
    {
        var page = new Page();
        page.Do("""
            deckCommands = [{id:'a',group:'Flight',label:'A',key:'n'},{id:'b',group:'Mining',label:'B',key:'m'}];
            deckSelection = new Set(['a','b']); __dom.node('#deck-model').value = '15'; deckPreviewGroup = null; renderDeckPreview();
            deckMoveKey('', 1, 7);
            """);
        Assert.True(page.Truth("deckExportPages()[''][0][0] === 'Flight' && deckExportPages()[''][0][7] === 'Mining'"));
    }

    [Fact]
    public void Key_art_escapes_labels_and_preserves_the_original_text_for_long_labels()
    {
        var page = new Page();
        var art = page.Text("QWDeckArt.renderKey({label:'<Shield> & Supercalifragilisticexpialidocious',keyText:'R Ctrl + R Alt + Num 8',icon:'shield',color:'red\" onload=\"bad'})");
        var xml = System.Xml.Linq.XDocument.Parse(art);
        System.Xml.Linq.XNamespace svg = "http://www.w3.org/2000/svg";
        Assert.Contains("<Shield> & Supercalifragilisticexpialidocious", xml.Root!.Element(svg + "title")!.Value);
        Assert.DoesNotContain("onload=", art);
        Assert.DoesNotContain("<Shield>", art);
        Assert.All(xml.Descendants(svg + "text"), text => Assert.NotEmpty(text.Value));
    }

    [Fact]
    public void Short_words_shrink_to_fit_before_being_broken_into_fragments()
    {
        var page = new Page();
        var xml = System.Xml.Linq.XDocument.Parse(page.Text("QWDeckArt.renderKey({label:'Decouple',keyText:'C',icon:'flight'})"));
        System.Xml.Linq.XNamespace svg = "http://www.w3.org/2000/svg";
        Assert.Equal(new[] { "Decouple", "C" }, xml.Descendants(svg + "text").Select(text => text.Value));
    }

    // Each label is drawn without a key hint, so every text line is the label.
    private static string[] Lines(Page page, string label)
    {
        var xml = System.Xml.Linq.XDocument.Parse(page.Text("QWDeckArt.renderKey({label:" + System.Text.Json.JsonSerializer.Serialize(label) + ",icon:'flight'})"));
        System.Xml.Linq.XNamespace svg = "http://www.w3.org/2000/svg";
        return xml.Descendants(svg + "text").Select(text => text.Value).ToArray();
    }

    [Theory]
    // Words that do not fit even at the smallest size: a size smaller, not cut.
    [InlineData("IFCS - Gravity Compensation - Toggle", "Compensation")]
    [InlineData("Focus Disintegration tool", "Disintegration")]
    [InlineData("Countermeasure Launch Decoy", "Countermeasure")]
    [InlineData("[Experimental] VR - Recenter Device", "[Experimental]")]
    public void A_word_too_long_for_the_key_is_kept_whole(string label, string word)
    {
        Assert.Contains(Lines(new Page(), label), line => line.Split(' ').Contains(word));
    }

    [Theory]
    // Untranslated game ids have no spaces: they break where the id itself does.
    [InlineData("character_customizer_yaw_left", new[] { "character_", "customizer_", "yaw_left" })]
    [InlineData("remote_moveForward", new[] { "remote_move", "Forward" })]
    public void Identifiers_break_at_underscores_and_capitals(string label, string[] expected)
    {
        Assert.Equal(expected, Lines(new Page(), label));
    }

    [Fact]
    public void A_word_with_nowhere_to_break_is_hyphenated_and_loses_no_letters()
    {
        var lines = Lines(new Page(), "togglepdrawhelpers");
        Assert.True(lines.Length > 1);
        Assert.All(lines[..^1], line => Assert.EndsWith("-", line));
        Assert.Equal("togglepdrawhelpers", string.Concat(lines.Select(line => line.TrimEnd('-'))));
    }
    [Fact] public void Stream_deck_is_a_settings_tab_beside_controls()
    {
        // The stub seeds attributes, not nesting, so the placement is read from the markup.
        var markup = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "index.html")).Replace("\r\n", "\n");
        var menu = markup[markup.IndexOf("data-glyph=\"✥\">Settings", StringComparison.Ordinal)..markup.IndexOf("</nav>", StringComparison.Ordinal)];
        Assert.Contains("<button data-view=\"controls\">Controls</button>\n        <button data-view=\"streamdeck\">Stream Deck</button>", menu);
        // One way in: the General group that led here, and its Back button, are gone.
        Assert.DoesNotContain("settings-streamdeck", markup);
        Assert.DoesNotContain("deck-back", markup);
        Assert.Contains("settings-group-index\">04</span>\n        <span class=\"settings-group-copy\"><strong>Log maintenance", markup);
        // No special case left in the router: as a menu tab it routes and
        // lights like Controls. The stub has no menu to walk, so this is read
        // from the source; NavigationTests holds every tab to its section.
        var script = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "app.js"));
        Assert.DoesNotContain("name === 'streamdeck' ? 'settings'", script);
        Assert.DoesNotContain("name === 'streamdeck') return name", script);
    }

    private static string Telemetry(bool enabled, bool cfgOn, bool available = true) =>
        "{\"available\":" + (available ? "true" : "false") + ",\"enabled\":" + (enabled ? "true" : "false")
        + ",\"userCfg\":{\"found\":true,\"on\":" + (cfgOn ? "true" : "false") + ",\"serves\":" + (cfgOn ? "true" : "false") + "}}";

    private static Page DeckWithTelemetry(string telemetry)
    {
        var page = new Page();
        page.Serve("/api/telemetry", telemetry);
        page.Serve("/api/streamdeck?defaults=false", "{\"ready\":true,\"profileFound\":true,\"commands\":[{\"id\":\"preset/Flight/gear\",\"group\":\"Flight\",\"label\":\"Gear\",\"key\":\"n\",\"preset\":true}]}");
        page.Do("await loadStreamDeck();");
        return page;
    }

    /// <summary>
    /// Telemetry on the keys is the pilot's choice (1.2.116). It starts where
    /// the app's own switch is, and a profile built with it unticked says so,
    /// so the server leaves the plugin nothing to ask.
    /// </summary>
    [Fact]
    public void The_lamp_choice_follows_the_telemetry_switch_and_goes_with_the_export()
    {
        var off = DeckWithTelemetry(Telemetry(enabled: false, cfgOn: false));
        Assert.False(off.Truth("__dom.node('#deck-lamps-row').hidden"));
        Assert.False(off.Truth("__dom.node('#deck-lamps').checked"));

        var on = DeckWithTelemetry(Telemetry(enabled: true, cfgOn: true));
        Assert.True(on.Truth("__dom.node('#deck-lamps').checked"));
        Assert.Contains("Ready", on.NodeText("#deck-lamps-state"));
        on.Serve("/api/streamdeck/open", "{\"message\":\"ok\"}");
        on.Do("""
            __dom.node('#deck-lamps').checked = false;
            await __dom.node('#deck-lamps').fire('change', { target: __dom.node('#deck-lamps') });
            await __dom.node('#deck-open').fire('click', { currentTarget: __dom.node('#deck-open') });
            """);
        Assert.Contains("\"lamps\":false", on.BodyOf("/api/streamdeck/open"));
        Assert.Equal("false", on.Text("String(deckChoice().lamps)"));
    }

    /// <summary>
    /// Ticked with nothing set up, one button does both halves: the app's
    /// switch and the game's user.cfg lines. Nothing changes before it.
    /// </summary>
    [Fact]
    public void Wanting_lamps_with_telemetry_off_offers_one_button_that_sets_it_up()
    {
        var page = DeckWithTelemetry(Telemetry(enabled: false, cfgOn: false));
        page.Do("""
            __dom.node('#deck-lamps').checked = true;
            await __dom.node('#deck-lamps').fire('change', { target: __dom.node('#deck-lamps') });
            """);
        Assert.Contains("user.cfg", page.NodeText("#deck-lamps-state"));
        Assert.DoesNotContain("POST /api/telemetry", string.Join(" ", page.Fetched()));

        page.Serve("/api/telemetry", Telemetry(enabled: true, cfgOn: false));
        page.Serve("/api/telemetry/user-cfg", Telemetry(enabled: true, cfgOn: true));
        page.Do("await setUpDeckLamps();");

        Assert.Equal("""{"enabled":true}""", page.BodyOf("/api/telemetry"));
        Assert.Contains("POST /api/telemetry/user-cfg", page.Fetched());
        Assert.Contains("Ready", page.NodeText("#deck-lamps-state"));
    }

    [Fact]
    public void A_build_without_telemetry_has_no_lamp_choice_and_exports_none()
    {
        var page = DeckWithTelemetry(Telemetry(enabled: false, cfgOn: false, available: false));
        Assert.True(page.Truth("__dom.node('#deck-lamps-row').hidden"));
        Assert.False(page.Truth("deckLampsOn()"));
    }

    private static Page FollowDeck(bool telemetry = true)
    {
        var page = new Page();
        page.Serve("/api/telemetry", Telemetry(enabled: telemetry, cfgOn: telemetry));
        page.Serve("/api/streamdeck?defaults=false", """
            {"ready":true,"profileFound":true,"commands":[
             {"id":"preset/Flight/gear","group":"Flight","label":"Gear","key":"n","preset":true,"appearance":{"icon":"gear","color":"#5ec8ff"}},
             {"id":"preset/Flight/atc","group":"Flight","label":"ATC","key":"lalt+n","preset":true,"appearance":{"icon":"flight","color":"#5ec8ff"}},
             {"id":"preset/Mining/mining_fire","group":"Mining","label":"Fire","key":"mouse1","preset":true,"appearance":{"icon":"mining","color":"#ffbf3c"}},
             {"id":"preset/Mining/x","group":"Mining","label":"X","key":"","preset":true,"problem":"No supported keyboard or mouse binding."}],
             "situations":[
              {"id":"flight","title":"Flying","tag":"FLY","defaults":["preset/Flight/gear","preset/Flight/atc"]},
              {"id":"mining","title":"Mining","tag":"MINE","defaults":["preset/Mining/x","preset/Mining/mining_fire"]}],
             "followSlots":{"fifteen":14,"xl":31}}
            """);
        page.Do("await loadStreamDeck();");
        return page;
    }

    /// <summary>
    /// Follow Me (1.3.71): a folder whose keys change with the situation. It
    /// reads telemetry, so it waits on the lamp choice, and it goes out with
    /// the export only when ticked.
    /// </summary>
    [Fact]
    public void Follow_me_needs_telemetry_on_the_keys_and_goes_with_the_export_when_ticked()
    {
        var off = FollowDeck(telemetry: false);
        Assert.False(off.Truth("__dom.node('#deck-follow-row').hidden"));
        Assert.True(off.Truth("__dom.node('#deck-follow').disabled"));
        Assert.Contains("Light keys", off.Text("__dom.node('#deck-follow').title"));

        var page = FollowDeck();
        Assert.False(page.Truth("__dom.node('#deck-follow').disabled"));
        Assert.True(page.Truth("__dom.node('#deck-follow-edit').hidden"));
        page.Serve("/api/streamdeck/open", "{\"message\":\"ok\"}");
        page.Do("""
            __dom.node('#deck-follow').checked = true;
            await __dom.node('#deck-follow').fire('change', { target: __dom.node('#deck-follow') });
            await __dom.node('#deck-open').fire('click', { currentTarget: __dom.node('#deck-open') });
            """);
        Assert.False(page.Truth("__dom.node('#deck-follow-edit').hidden"));
        var body = page.BodyOf("/api/streamdeck/open");
        Assert.Contains("\"follow\":true", body);
        Assert.Equal("true", page.Text("String(deckChoice().follow)"));
        // It leads the first page, as the profile builds it.
        Assert.Equal("Follow Me", page.Text("deckExportPages()[''][0][0]"));
    }

    /// <summary>
    /// Each situation's keys start as the app's defaults, closed up over a key
    /// with no binding, and a slot the pilot changes keeps its place - only the
    /// changed situation is stored.
    /// </summary>
    [Fact]
    public void A_situation_starts_from_its_defaults_and_keeps_the_pilot_s_change_in_place()
    {
        var page = FollowDeck();
        page.Do("deckFollow = true; deckFollowSituation = 'mining'; renderStreamDeck();");
        Assert.Equal("preset/Mining/mining_fire", page.Text("deckSituationKeys('mining', '15')[0]"));
        Assert.Equal(14, page.Count("deckSituationKeys('mining', '15').length"));
        Assert.Equal(14, page.Count("__dom.node('#deck-follow-slots').children.length"));

        page.Do("""
            const second = __dom.node('#deck-follow-slots').children[1].children[0];
            second.value = 'preset/Flight/gear';
            await second.fire('change', { target: second });
            """);
        Assert.Equal("preset/Mining/mining_fire,preset/Flight/gear", page.Text("deckSituations.mining.filter(Boolean).join(',')"));
        Assert.Equal("preset/Flight/gear", page.Text("deckSituationKeys('mining', '15')[1]"));
        Assert.Equal("undefined", page.Text("typeof deckSituations.flight"));
        Assert.False(page.Truth("__dom.node('#deck-follow-reset').disabled"));

        page.Do("await __dom.node('#deck-follow-reset').fire('click');");
        Assert.Equal("undefined", page.Text("typeof deckSituations.mining"));
    }

    /// <summary>The preview opens Follow Me on the situation being edited, each key tagged with it.</summary>
    [Fact]
    public void The_preview_shows_follow_me_as_the_situation_being_edited()
    {
        var page = FollowDeck();
        page.Do("deckFollow = true; deckFollowSituation = 'mining'; renderStreamDeck(); deckPreviewGo('Follow Me', 0);");
        Assert.Equal("Follow Me", page.NodeText("#deck-preview-location"));
        Assert.Equal("<", page.Text("deckFolderPages('Follow Me', deckSelected(), '15')[0][0]"));
        Assert.Contains("Fire", page.Text("__dom.node('#deck-preview').children[1].title"));
        Assert.Contains("MINE", page.Text("__dom.node('#deck-preview').children[1].children[0].src"));
    }

    private const string DoorsDeck = """
        {"ready":true,"profileFound":true,"commands":[
         {"id":"preset/Doors/toggle","action":"spaceship_general/v_toggle_all_doors","group":"Doors","label":"Doors","key":"ralt+f1","preset":true},
         {"id":"preset/Doors/lock","action":"spaceship_general/v_lock_all_doors","group":"Doors","label":"Lock\nDoors","key":"","preset":true,"problem":"No supported keyboard or mouse binding."},
         {"id":"preset/Mining/x","action":"spaceship_mining/v_x","group":"Mining","label":"X","key":"","preset":true,"problem":"No supported keyboard or mouse binding."},
         {"id":"spaceship_general/v_unlock_all_doors","group":"Vehicles - General","label":"Unlock All Doors","key":"","problem":"No supported keyboard or mouse binding."}]}
        """;

    /// <summary>
    /// A command with no key in a folder the pilot picked is offered a free one
    /// (1.2.117), from the same finder MFD setup uses; a folder nobody picked is
    /// left alone. Bound only on the second, confirming click.
    /// </summary>
    [Fact]
    public void Unbound_commands_in_picked_folders_are_offered_free_keys_and_bound_on_confirm()
    {
        var page = new Page();
        page.Serve("/api/telemetry", "{\"available\":false}");
        page.Serve("/api/streamdeck?defaults=false", DoorsDeck);
        page.Serve("/api/mfd/free-keys?source=deck&ids=spaceship_general%2Fv_lock_all_doors&keep=spaceship_general%2Fv_toggle_all_doors",
            "{\"moves\":[{\"id\":\"spaceship_general/v_lock_all_doors\",\"label\":\"Lock All Doors\",\"key\":\"RCtrl + Numpad 1\"}],\"changes\":[{\"actionMap\":\"spaceship_general\",\"action\":\"v_lock_all_doors\",\"input\":\"kb1_rctrl+np_1\"}],\"name\":\"quantumwake-deck\"}");
        page.Do("applyDeckChoice({model:'15',source:'current',actions:['preset/Doors/toggle']}); await loadStreamDeck(); await loadDeckKeys(true);");

        Assert.False(page.Truth("__dom.node('#deck-keys').hidden"));
        Assert.Contains("Lock All Doors → new key RCtrl + Numpad 1", page.NodeText("#deck-keys-list"));

        page.Serve("/api/controls/bindings", "{\"how\":\"live\"}");
        page.Do("await giveDeckKeys();");
        Assert.DoesNotContain("POST /api/controls/bindings", page.Fetched());
        page.Do("await giveDeckKeys();");
        Assert.Contains("quantumwake-deck", page.BodyOf("/api/controls/bindings"));
        Assert.Contains("kb1_rctrl+np_1", page.BodyOf("/api/controls/bindings"));
        Assert.True(page.Truth("deckKeysPending.has('preset/Doors/lock') || deckSelection.has('preset/Doors/lock')"));
    }

    /// <summary>
    /// Keys written while the game runs go to an import file, and the page
    /// shows how to load it with the console command, step by step (1.3.69):
    /// one line in the note was missed, and reloading from the game's menu
    /// loads the profile the game already has.
    /// </summary>
    [Fact]
    public void Keys_saved_as_an_import_file_show_the_console_steps_until_refreshed()
    {
        var page = new Page();
        page.Serve("/api/telemetry", "{\"available\":false}");
        page.Serve("/api/streamdeck?defaults=false", DoorsDeck);
        page.Serve("/api/mfd/free-keys?source=deck&ids=spaceship_general%2Fv_lock_all_doors&keep=spaceship_general%2Fv_toggle_all_doors",
            "{\"moves\":[{\"id\":\"spaceship_general/v_lock_all_doors\",\"label\":\"Lock All Doors\",\"key\":\"RCtrl + Numpad 1\"}],\"changes\":[{\"actionMap\":\"spaceship_general\",\"action\":\"v_lock_all_doors\",\"input\":\"kb1_rctrl+np_1\"}],\"name\":\"quantumwake-deck\"}");
        page.Do("applyDeckChoice({model:'15',source:'current',actions:['preset/Doors/toggle']}); await loadStreamDeck(); await loadDeckKeys(true);");
        Assert.True(page.Truth("__dom.node('#deck-reload').hidden"));

        page.Serve("/api/controls/bindings", "{\"how\":\"export\",\"command\":\"pp_rebindkeys layout_quantumwake-deck_exported.xml\"}");
        page.Do("await giveDeckKeys(); await giveDeckKeys();");
        Assert.False(page.Truth("__dom.node('#deck-reload').hidden"));
        Assert.Equal("pp_rebindkeys layout_quantumwake-deck_exported.xml", page.NodeText("#deck-reload-command"));
        var html = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "web", "index.html"));
        Assert.Contains("open the console with the <kbd>~</kbd> key", html);
        Assert.Contains("id=\"deck-reload-copy\"", html);
        Assert.Contains("console command below", page.NodeText("#deck-keys-note"));

        page.Do("await __dom.node('#deck-reload-refresh').fire('click');");
        Assert.True(page.Truth("__dom.node('#deck-reload').hidden"));
    }

    /// <summary>
    /// A key given while the game ran sits in an import file until the game
    /// loads it (1.2.143). The page says so, with the console command, and
    /// offers nothing to click: it used to offer the same key again on every
    /// visit, and each yes wrote the same file again.
    /// </summary>
    [Fact]
    public void Keys_waiting_in_an_import_file_are_named_with_the_command_not_offered_again()
    {
        var page = new Page();
        page.Serve("/api/telemetry", "{\"available\":false}");
        page.Serve("/api/streamdeck?defaults=false", DoorsDeck);
        page.Serve("/api/mfd/free-keys?source=deck&ids=spaceship_general%2Fv_lock_all_doors&keep=spaceship_general%2Fv_toggle_all_doors",
            "{\"moves\":[],\"changes\":[],\"waiting\":[{\"id\":\"spaceship_general/v_lock_all_doors\",\"label\":\"Lock All Doors\",\"key\":\"RCtrl + Numpad 1\",\"command\":\"pp_rebindkeys layout_quantumwake-deck_exported.xml\"}],\"name\":\"quantumwake-deck\"}");
        page.Do("applyDeckChoice({model:'15',source:'current',actions:['preset/Doors/toggle']}); await loadStreamDeck(); await loadDeckKeys(true);");

        Assert.False(page.Truth("__dom.node('#deck-keys').hidden"));
        Assert.Contains("waiting for Star Citizen to load them", page.NodeText("#deck-keys-state"));
        // The console steps, with the command to copy (1.3.69).
        Assert.False(page.Truth("__dom.node('#deck-reload').hidden"));
        Assert.Equal("pp_rebindkeys layout_quantumwake-deck_exported.xml", page.NodeText("#deck-reload-command"));
        Assert.Contains("Lock All Doors → RCtrl + Numpad 1, waiting", page.NodeText("#deck-keys-list"));
        Assert.DoesNotContain("no key in Star Citizen", page.NodeText("#deck-keys-state"));
        Assert.True(page.Truth("__dom.node('#deck-keys-go').hidden"));
    }

    /// <summary>
    /// A key the app gave to two actions is listed apart from a missing one,
    /// keeps the action on the deck, and moves the other (1.2.143).
    /// </summary>
    [Fact]
    public void A_key_given_twice_is_offered_a_move_for_the_action_off_the_deck()
    {
        var page = new Page();
        page.Serve("/api/telemetry", "{\"available\":false}");
        page.Serve("/api/streamdeck?defaults=false", DoorsDeck);
        page.Serve("/api/mfd/free-keys?source=deck&ids=spaceship_general%2Fv_lock_all_doors&keep=spaceship_general%2Fv_toggle_all_doors",
            "{\"moves\":[{\"id\":\"spaceship_scanning/v_scanning_trigger_scan\",\"label\":\"Scan\",\"key\":\"RCtrl + Insert\",\"also\":\"Toggle All Doors, RAlt + F1\"}],"
            + "\"changes\":[{\"actionMap\":\"spaceship_scanning\",\"action\":\"v_scanning_trigger_scan\",\"input\":\"kb1_rctrl+insert\"}],\"waiting\":[],\"name\":\"quantumwake-deck\"}");
        page.Do("applyDeckChoice({model:'15',source:'current',actions:['preset/Doors/toggle']}); await loadStreamDeck(); await loadDeckKeys(true);");

        Assert.Contains("1 key does two things", page.NodeText("#deck-keys-state"));
        Assert.DoesNotContain("no key in Star Citizen", page.NodeText("#deck-keys-state"));
        Assert.Contains("Scan shares Toggle All Doors, RAlt + F1 → new key RCtrl + Insert", page.NodeText("#deck-keys-list"));
        Assert.Contains("Give them their own keys", page.NodeText("#deck-keys-go"));

        page.Serve("/api/controls/bindings", "{\"how\":\"live\"}");
        page.Do("await giveDeckKeys(); await giveDeckKeys();");
        Assert.Contains("kb1_rctrl+insert", page.BodyOf("/api/controls/bindings"));
        Assert.Contains("download and install the profile again", page.NodeText("#deck-keys-note"));
    }

    /// <summary>
    /// A folder none of whose keys has a binding can be ticked (1.3.69). On
    /// 5.0 every door key was unbound - the game moved the actions to
    /// seat_general and the pilot's keys stayed behind - so Doors could not be
    /// ticked, an unticked folder is never offered keys, and reloading the
    /// bindings in the game changed nothing.
    /// </summary>
    [Fact]
    public void A_folder_with_no_key_bound_can_be_ticked_to_ask_for_its_keys()
    {
        var page = new Page();
        page.Serve("/api/telemetry", "{\"available\":false}");
        page.Serve("/api/streamdeck?defaults=false", DoorsDeck);
        page.Do("applyDeckChoice({model:'15',source:'current',actions:['preset/Doors/toggle']}); await loadStreamDeck();");

        Assert.False(page.Truth("deckUnbound().some(c => c.id === 'preset/Mining/x')"));
        const string mining = "[...__dom.node('#deck-categories').children].find(r => r.textContent.includes('Mining'))";
        Assert.False(page.Truth(mining + ".children[0].disabled"));
        Assert.Contains("no keys", page.Text(mining + ".textContent"));

        page.Do(mining + ".children[0].checked = true; " + mining + ".children[0].fire('change');");
        Assert.True(page.Truth("deckUnbound().some(c => c.id === 'preset/Mining/x')"));
        // Asked for, not placed: it has no key to press until the game has one.
        Assert.False(page.Truth("deckSelection.has('preset/Mining/x')"));
    }

    [Fact]
    public void Any_unbound_command_can_be_asked_for_a_key_by_name()
    {
        var page = new Page();
        page.Serve("/api/telemetry", "{\"available\":false}");
        page.Serve("/api/streamdeck?defaults=false", DoorsDeck);
        page.Do("__dom.node('#deck-scope').value = 'all'; applyDeckChoice({model:'15',source:'current',actions:['preset/Doors/toggle']}); await loadStreamDeck();");

        Assert.False(page.Truth("deckUnbound().some(c => c.id === 'spaceship_general/v_unlock_all_doors')"));
        Assert.False(page.Truth("deckUnbound().some(c => c.id === 'preset/Mining/x')"));
        Assert.Contains("Give it a key", page.NodeText("#deck-commands"));

        page.Do("deckKeysWanted.add('spaceship_general/v_unlock_all_doors');");
        Assert.True(page.Truth("deckUnbound().some(c => c.id === 'spaceship_general/v_unlock_all_doors')"));
    }

    /// <summary>
    /// Folders inside folders (1.2.144): Power and Shields open from Ship
    /// Systems rather than standing on the first page beside it, the parent's
    /// page carries its own keys and then the folders, and every folder still
    /// goes out with the export. A child picked alone stands on the first page.
    /// </summary>
    [Fact]
    public void Small_folders_open_from_their_parent_and_a_lone_child_stands_on_the_first_page()
    {
        var page = new Page();
        page.Do("""
            deckParents = { Power: 'Ship Systems', Shields: 'Ship Systems', Scan: 'Ship Systems' };
            deckCommands = [{id:'gear',group:'Flight',label:'Gear',key:'n'},
              {id:'all',group:'Ship Systems',label:'Power All',key:'u'},
              {id:'pip',group:'Power',label:'WPN MAX',key:'1'},
              {id:'front',group:'Shields',label:'Shield Front',key:'2'},
              {id:'ping',group:'Scan',label:'Ping',key:'tab'}];
            deckSelection = new Set(['gear','all','pip','front']); __dom.node('#deck-model').value = '15'; deckPreviewGroup = null; renderDeckPreview();
            """);
        Assert.Equal("Flight,Ship Systems", page.Text("deckExportPages()[''][0].filter(Boolean).join()"));
        Assert.Equal("<,all,Power,Shields", page.Text("deckExportPages()['Ship Systems'][0].filter(Boolean).join()"));
        Assert.True(page.Truth("deckExportPages().Power[0].includes('pip') && deckExportPages().Shields[0].includes('front')"));
        Assert.Contains("4 folders", page.NodeText("#deck-count"));
        // Opening Ship Systems, then Power, and Back returns to Ship Systems.
        page.Do("deckPreviewGo('Ship Systems', 0); deckPreviewGo('Power', 0);");
        Assert.Equal("Ship Systems › Power", page.NodeText("#deck-preview-location"));
        page.Do("deckPreviewBack();");
        Assert.Equal("Ship Systems", page.Text("deckPreviewGroup"));
        // Dragging a Shields command from the list opens Shields with Ship Systems behind it.
        page.Do("deckDragCommand(deckCommands.find(c => c.id === 'front'));");
        Assert.Equal("Shields|Ship Systems", page.Text("deckPreviewGroup + '|' + deckPreviewTrail[1].group"));
        // A parent with no keys of its own and one child steps aside.
        page.Do("deckSelection = new Set(['gear','ping']); deckPreviewGroup = null; renderDeckPreview();");
        Assert.Equal("Flight,Scan", page.Text("deckExportPages()[''][0].filter(Boolean).join()"));
        // Taking a parent off the deck takes everything in it.
        page.Do("deckSelection = new Set(['gear','all','pip','front']); renderDeckPreview(); deckTakeOff('', deckExportPages()[''][0].indexOf('Ship Systems'));");
        Assert.Equal("gear", page.Text("[...deckSelection].join()"));
    }

    /// <summary>
    /// A command picked from the whole catalogue stands in the preset folder
    /// the server names for it (1.2.144), not a folder for its action map; and
    /// one a preset already presses becomes that preset when the choice is read.
    /// </summary>
    [Fact]
    public void A_catalogue_pick_joins_its_presets_folder_and_one_a_preset_presses_becomes_it()
    {
        var page = new Page();
        page.Serve("/api/streamdeck?defaults=false", """
            {"ready":true,"profileFound":true,"version":"1.2.144","parents":{},"commands":[
             {"id":"preset/Doors/lock","group":"Doors","label":"Lock\nDoors","key":"l","preset":true,"action":"spaceship_general/v_lock_all_doors"},
             {"id":"spaceship_general/v_lock_all_doors","group":"Vehicles - Cockpit","folder":"Doors","label":"Lock All Doors","key":"l"},
             {"id":"spaceship_movement/v_transform_deploy","group":"Flight - Movement","folder":"Utilities","label":"Transform Deploy","key":"k"}]}
            """);
        page.Do("applyDeckChoice({model:'15',source:'current',actions:['spaceship_general/v_lock_all_doors','spaceship_movement/v_transform_deploy'],version:'1.2.144'}); await loadStreamDeck();");
        Assert.True(page.Truth("deckSelection.has('preset/Doors/lock') && !deckSelection.has('spaceship_general/v_lock_all_doors')"));
        Assert.Equal("Doors,Utilities", page.Text("deckExportPages()[''][0].filter(Boolean).join()"));
        // The list of every command keeps the game's own headings.
        page.Do("__dom.node('#deck-scope').value = 'all'; renderStreamDeck();");
        Assert.Contains("Flight - Movement", page.NodeText("#deck-commands"));
    }
}
