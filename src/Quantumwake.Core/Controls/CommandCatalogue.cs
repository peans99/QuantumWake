using System.Text.Json;

namespace Quantumwake.Core.Controls;

/// <summary>A game action as an MFD button shows it.</summary>
/// <param name="Page">The page that has it on an edge button - FLIGHT, POWER - or null for one a pilot can only put on a button himself.</param>
public sealed record MfdFace(string Label, string Caption, string Short, string Icon, string? Page = null);

/// <param name="Id">The game action, <c>actionmap/action</c>, where the game keeps it now.</param>
/// <param name="Was">Action maps the game kept it in before. Decks, MFD buttons and patches outlive the move.</param>
/// <param name="Mfd">Its button on the MFD, or null when the MFD does not offer it.</param>
public sealed record CatalogueCommand(string Id, IReadOnlyList<string>? Was = null, MfdFace? Mfd = null)
{
    public string Name => Id[(Id.IndexOf('/') + 1)..];

    /// <summary>The ids it went by before.</summary>
    public IEnumerable<string> OldIds => (Was ?? []).Select(map => $"{map}/{Name}");
}

/// <summary>
/// Every game action Quantum Wake presses, once, from <c>commands.json</c>.
/// </summary>
/// <remarks>
/// <para>
/// The deck, voice, the MFD, the plugin's own list and the test bench each name
/// actions, and each kept its own copy of the names. When the game moved the
/// doors to another action map in 5.0 the copies were put right one at a time:
/// the deck and the lamps knew, and voice, the MFD and the Keyboard &amp; mouse
/// tab still offered to bind a key where the game no longer looked. Now each
/// says which entry here it means, and a test fails on one that means none.
/// </para>
/// <para>
/// The MFD's buttons are derived: <c>tools/sync-commands.mjs</c> writes them into
/// <c>web/mfd-core.js</c>, rather than the page asking for them, because a
/// tablet's soft keys must not be blank while it waits. A deck key's face stays
/// in <c>presets.json</c>, and a spoken command's wording in
/// <c>VoiceCommands</c>; those are the deck's and voice's own business.
/// </para>
/// </remarks>
public static class CommandCatalogue
{
    public static IReadOnlyList<CatalogueCommand> All { get; } = Read();

    private static readonly Dictionary<string, CatalogueCommand> ById = All
        .SelectMany(c => c.OldIds.Prepend(c.Id).Select(id => (id, c))).ToDictionary(p => p.id, p => p.c, StringComparer.Ordinal);

    /// <summary>The entry for an action, by the id it has now or one it had before.</summary>
    public static CatalogueCommand? Find(string id) => ById.GetValueOrDefault(id);

    /// <summary>The id an action has now; an id not in the catalogue is given back as it is.</summary>
    public static string Current(string id) => Find(id)?.Id ?? id;

    private static List<CatalogueCommand> Read()
    {
        using var stream = typeof(CommandCatalogue).Assembly.GetManifestResourceStream("commands.json")!;
        return JsonSerializer.Deserialize<List<CatalogueCommand>>(stream, new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!;
    }
}
