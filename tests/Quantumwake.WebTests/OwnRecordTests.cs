namespace Quantumwake.WebTests;

/// <summary>
/// Putting back what a reinstall took: blueprints marked by hand on the
/// Crafting page, and folders of old logs listed under Settings.
/// </summary>
/// <remarks>
/// A pilot reinstalled Windows, lost the logs that said which blueprints he
/// had been given, and had no way to tell the app. Both ways back are here.
/// </remarks>
public class OwnRecordTests
{
    private static string Recipe(bool owned, bool byHand = false) => $$"""
        [{"output":"Arclight Pistol","outputClass":null,"type":"WeaponPersonal","grade":2,"kind":"creation",
          "craftSeconds":90,"materials":["Iron 1 SCU"],"default":false,"rewardPools":["Hathor"],
          "shopPrice":null,"owned":{{(owned ? "true" : "false")}},"receivedAt":{{(owned ? "\"2026-12-11T09:00:00Z\"" : "null")}},
          "byHand":{{(byHand ? "true" : "false")}},"source":"install"}]
        """;

    private static Page Crafting(string body)
    {
        var page = new Page();
        page.Serve("/api/reference/blueprints", body);
        page.Do("await loadCraftingRef();");
        return page;
    }

    [Fact]
    public void A_blueprint_not_yet_yours_offers_I_have_it_and_says_so_to_the_server()
    {
        var page = Crafting(Recipe(owned: false));
        page.Serve("/api/blueprints/mine", "{\"owned\":true}");

        var button = "__dom.node('#crafting-table tbody').byClass('crafting-mine')[0]";
        Assert.Equal("I have it", page.Text($"{button}.textContent"));

        page.Do($"await {button}.fire('click');");

        Assert.Contains("\"output\":\"Arclight Pistol\"", page.BodyOf("/api/blueprints/mine"));
        Assert.Contains("\"owned\":true", page.BodyOf("/api/blueprints/mine"));
        // Reloaded rather than patched: the server knows which rows moved.
        Assert.Equal(2, page.Fetched().Count(f => f == "GET /api/reference/blueprints"));
    }

    [Fact]
    public void One_of_yours_offers_Not_mine()
    {
        var page = Crafting(Recipe(owned: true));
        page.Serve("/api/blueprints/mine", "{\"owned\":false}");

        var button = "__dom.node('#crafting-table tbody').byClass('crafting-mine')[0]";
        Assert.Equal("Not mine", page.Text($"{button}.textContent"));

        page.Do($"await {button}.fire('click');");
        Assert.Contains("\"owned\":false", page.BodyOf("/api/blueprints/mine"));
    }

    /// <summary>"The log saw it" and "you said so" are different kinds of knowing.</summary>
    [Fact]
    public void A_hand_marked_blueprint_says_it_was_marked_by_hand()
    {
        Assert.Contains("yours · by hand", Crafting(Recipe(owned: true, byHand: true)).NodeText("#crafting-table tbody"));
        Assert.DoesNotContain("by hand", Crafting(Recipe(owned: true)).NodeText("#crafting-table tbody"));
    }

    [Fact]
    public void Listed_folders_show_their_logs_and_one_that_is_not_there_says_what_stays()
    {
        var page = new Page();
        page.Serve("/api/logs/folders", """
            [{"path":"E:\\Backup\\LIVE\\logbackups","exists":true,"logs":148},
             {"path":"F:\\old","exists":false,"logs":0}]
            """);
        page.Do("await loadLogFolders();");

        var text = page.NodeText("#log-folders");
        Assert.Contains(@"E:\Backup\LIVE\logbackups", text);
        Assert.Contains("148 game logs", text);
        Assert.Contains("what was read from it stays", text);
    }

    [Fact]
    public void Removing_a_folder_asks_the_server_with_its_path()
    {
        var page = new Page();
        page.Serve("/api/logs/folders", """[{"path":"E:\\old","exists":true,"logs":3}]""");
        page.Serve("/api/logs/folders?path=E%3A%5Cold", "{\"removed\":\"E:\\\\old\"}");
        page.Do("await loadLogFolders();");

        page.Do("await __dom.node('#log-folders').byClass('ghost')[0].fire('click');");

        Assert.Contains("DELETE /api/logs/folders?path=E%3A%5Cold", page.Fetched());
    }

    [Fact]
    public void A_folder_the_server_refuses_shows_the_server_s_reason()
    {
        var page = new Page();
        page.Fail("/api/logs/folders", 400, "{\"message\":\"No Star Citizen logs in that folder, or in the three below it.\"}");
        page.Do("document.querySelector('#log-folder-path').value = 'C:\\\\Users\\\\me\\\\Pictures';");

        page.Do("await __dom.node('#log-folder-add').fire('click');");

        Assert.Contains("No Star Citizen logs in that folder", page.NodeText("#log-folder-status"));
        Assert.Contains("Pictures", page.BodyOf("/api/logs/folders"));
    }

    /// <summary>
    /// A folder holding only logs the game still has adds nothing. Saying so
    /// keeps that from reading as a scan that silently failed.
    /// </summary>
    [Fact]
    public void A_folder_of_logs_the_install_already_has_says_so_and_does_not_scan()
    {
        var page = new Page();
        page.Serve("/api/logs/folders", "{\"path\":\"E:\\\\copy\",\"logs\":3,\"added\":0}");
        page.Do("document.querySelector('#log-folder-path').value = 'E:\\\\copy';");

        page.Do("await __dom.node('#log-folder-add').fire('click');");

        Assert.Contains("already has", page.NodeText("#log-folder-status"));
        Assert.DoesNotContain(page.Fetched(), f => f.StartsWith("POST /api/scan", StringComparison.Ordinal));
    }
}
