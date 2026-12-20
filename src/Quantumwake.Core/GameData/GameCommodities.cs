using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Quantumwake.Core.GameData;

/// <summary>
/// Commodity names read from the game's own files, by the id the logs carry.
/// </summary>
/// <remarks>
/// <para>
/// A cargo sale logs a commodity as a GUID that nothing in the app could
/// resolve, which is why naming has needed an opt-in 110 MB community download.
/// It turns out the install already answers it: the GUID is a record id in
/// <c>Data\Game2.dcb</c>, the record carries a <c>displayName</c> localisation
/// key, and <c>global.ini</c> holds the English behind it.
/// </para>
/// <para>
/// Measured against that download on this install: all 203 of its commodities
/// are named, 185 word for word. The rest differ in presentation only — the dump
/// writes "Agricium (Ore)" where the game says "Ore Agricium" — and none
/// disagrees. Of the commodities this install has actually traded, 12 of 13 come
/// from the English table and one, Iron, from the fallback below.
/// </para>
/// <para>
/// The blob is 316 MB decompressed, so it is read once and the answer cached.
/// The cache is stamped with the archive's write time: a patch invalidates it,
/// and nothing else has to notice.
/// </para>
/// </remarks>
public sealed partial class GameCommodities
{
    /// <summary>Bumped when the cached shape changes.</summary>
    // 86 (1.4.22): a vehicle keeps only an icon named for its own hull.
    private const int CacheVersion = 86;

    private const string DataCoreEntry = @"Data\Game2.dcb";
    public const string LocalisationEntry = @"Data\Localization\english\global.ini";

    private static readonly JsonSerializerOptions Json = new() { WriteIndented = false };

    private readonly Dictionary<string, string> _byId;
    private readonly Dictionary<string, string> _itemUuids;
    private readonly Dictionary<string, GameItem> _facts;
    private readonly List<GameBlueprint> _blueprints;
    private readonly List<GameSpawn> _spawns;
    private readonly Dictionary<string, GamePlace> _places;
    private readonly GameWikeloCatalogue _wikelo;
    private readonly Dictionary<string, GameVehicle> _vehicles;
    private readonly List<GamePaint> _paints;
    private readonly Dictionary<string, string> _makerLogos;
    private readonly GameMiningData _mining;
    private readonly GameArmouryData _armoury;
    private readonly List<CargoCrate> _crates;
    private readonly Dictionary<string, InstallCargoHull> _cargoHulls;
    private readonly GameSalvageData _salvage;
    private readonly Quantumwake.Core.Controls.GameControlsData _controls;
    private readonly GameScenarioCatalogue _scenarios;
    private readonly GameReputationCatalogue _reputation;
    private readonly GameLootData _loot;
    private readonly GameClaimRules _claims;

    private GameCommodities(
        Dictionary<string, string> byId,
        Dictionary<string, string> itemUuids,
        Dictionary<string, GameItem> facts,
        List<GameBlueprint> blueprints,
        List<GameSpawn> spawns,
        Dictionary<string, GamePlace> places,
        GameWikeloCatalogue? wikelo = null,
        Dictionary<string, GameVehicle>? vehicles = null,
        List<GamePaint>? paints = null,
        Dictionary<string, string>? makerLogos = null,
        GameMiningData? mining = null,
        GameArmouryData? armoury = null,
        List<CargoCrate>? crates = null,
        GameSalvageData? salvage = null,
        Quantumwake.Core.Controls.GameControlsData? controls = null,
        GameScenarioCatalogue? scenarios = null,
        GameReputationCatalogue? reputation = null,
        GameLootData? loot = null,
        Dictionary<string, InstallCargoHull>? cargoHulls = null,
        GameClaimRules? claims = null)
    {
        _claims = claims ?? GameClaimRules.Empty;
        _reputation = reputation ?? GameReputationCatalogue.Empty;
        _loot = loot ?? GameLootData.Empty;
        _cargoHulls = cargoHulls ?? new Dictionary<string, InstallCargoHull>(StringComparer.OrdinalIgnoreCase);
        _scenarios = scenarios ?? GameScenarioCatalogue.Empty;
        _controls = controls ?? Quantumwake.Core.Controls.GameControlsData.Empty;
        _paints = paints ?? [];
        _makerLogos = makerLogos ?? new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        _mining = mining ?? GameMiningData.Empty;
        _armoury = armoury ?? GameArmouryData.Empty;
        _crates = crates ?? [];
        _salvage = salvage ?? GameSalvageData.Empty;
        _wikelo = wikelo ?? GameWikeloCatalogue.Empty;
        _vehicles = vehicles ?? new Dictionary<string, GameVehicle>(StringComparer.OrdinalIgnoreCase);
        _byId = byId;
        _itemUuids = itemUuids;
        _facts = facts;
        _blueprints = blueprints;
        // The same composition is reached through several presets, so the read
        // repeats itself: 1,308 rows describe 780 distinct deposits. Deduped
        // here rather than where they are used, so the count the Settings page
        // reports and the rows the Mining page lists are the same number.
        _spawns = spawns.Distinct().ToList();
        _places = places;
    }

    /// <summary>What the star map knows about a place, or null.</summary>
    public GamePlace? Place(string? place) =>
        place is { Length: > 0 } && _places.TryGetValue(place, out var found) ? found : null;

    /// <summary>The star map's own paragraph about a place, or null.</summary>
    public string? Lore(string? place) => Place(place)?.Description;

    /// <summary>How many places the install maps.</summary>
    public int PlaceCount => _places.Count;

    /// <summary>Everything the star map knows, for callers wanting all of it.</summary>
    public IReadOnlyDictionary<string, GamePlace> Places => _places;

    /// <summary>Every crafting recipe the install describes.</summary>
    public IReadOnlyList<GameBlueprint> Blueprints => _blueprints;

    /// <summary>What spawns where, as the install's deposit tables state it.</summary>
    public IReadOnlyList<GameSpawn> Spawns => _spawns;

    /// <summary>Wikelo's emporium: every trade, its price and its reward, as the install states them.</summary>
    public GameWikeloCatalogue Wikelo => _wikelo;

    /// <summary>
    /// What the install says a vehicle class is - name, size and silhouette - or null.
    /// A class the patch deleted answers with its <c>_GS</c> rework; see <see cref="GoldStandard"/>.
    /// </summary>
    public GameVehicle? Vehicle(string? vehicleClass) =>
        vehicleClass is not { Length: > 0 } ? null
        : _vehicles.TryGetValue(vehicleClass, out var vehicle) ? vehicle
        : GoldStandard.Successor(vehicleClass, _vehicles.ContainsKey) is { } rework ? _vehicles[rework]
        : null;

    /// <summary>
    /// One hull's cargo grids, or null - with the same stand-in as <see cref="Vehicle"/>
    /// for a class the patch deleted.
    /// </summary>
    public InstallCargoHull? CargoHull(string? vehicleClass) =>
        vehicleClass is not { Length: > 0 } ? null
        : _cargoHulls.TryGetValue(vehicleClass, out var hull) ? hull
        : GoldStandard.Successor(vehicleClass, _cargoHulls.ContainsKey) is { } rework ? _cargoHulls[rework]
        : null;

    /// <summary>Every vehicle the install describes, by class.</summary>
    public IReadOnlyDictionary<string, GameVehicle> Vehicles => _vehicles;

    /// <summary>Every paint the install pictures, for the Fleet page to offer per hull.</summary>
    public IReadOnlyList<GamePaint> Paints => _paints;

    /// <summary>The mining model: constants, minerals, lasers, modules and gadgets, as the install has them.</summary>
    public GameMiningData Mining => _mining;

    /// <summary>Personal weapons and armour, as the install has them.</summary>
    public GameArmouryData Armoury => _armoury;

    /// <summary>The standard cargo crates - 1 to 32 SCU - as the install sizes them; empty until read.</summary>
    public IReadOnlyList<CargoCrate> Crates => _crates;

    /// <summary>Every hull's cargo grids, as its own default loadout places them; see <see cref="GameCargoGrids"/>.</summary>
    public IReadOnlyDictionary<string, InstallCargoHull> CargoHulls => _cargoHulls;

    /// <summary>Salvage as the install has it: the modules, the heads, each hull's controller and the constants.</summary>
    public GameSalvageData Salvage => _salvage;

    /// <summary>The keybinding catalogue and the reference layouts; empty until the archive is read.</summary>
    public Quantumwake.Core.Controls.GameControlsData Controls => _controls;

    /// <summary>Event journals and the contracts that pay into them, as the install states them.</summary>
    public GameScenarioCatalogue Scenarios => _scenarios;

    /// <summary>Every reputation ladder - Hauling, Standing, Barter &amp; Trade - with its ranks' thresholds.</summary>
    public GameReputationCatalogue Reputation => _reputation;

    /// <summary>Each ship's claim wait and the install's claim rules: override groups, repeat claims.</summary>
    public GameClaimRules Claims => _claims;

    /// <summary>Every loot table, container and NPC body, resolved to what each can roll.</summary>
    public GameLootData Loot => _loot;

    /// <summary>The archive entry of a maker's 256-square logo, by code, or null when the game has none.</summary>
    public string? MakerLogo(string? code) =>
        code is { Length: > 0 } && _makerLogos.TryGetValue(code, out var entry) ? entry : null;

    /// <summary>Nothing known, used when the archive is unreadable.</summary>
    public static GameCommodities Empty { get; } =
        new(new(StringComparer.OrdinalIgnoreCase), new(StringComparer.OrdinalIgnoreCase),
            new(StringComparer.OrdinalIgnoreCase), [], [],
            new Dictionary<string, GamePlace>(StringComparer.OrdinalIgnoreCase));

    /// <summary>
    /// What the game says each item is, by class name.
    /// </summary>
    /// <remarks>
    /// Read in the same pass as the names above, because the blob is 316 MB
    /// decompressed and opening it twice would double the only slow part.
    /// </remarks>
    public IReadOnlyDictionary<string, GameItem> ItemFacts => _facts;

    public int Count => _byId.Count;
    public int ItemCount => _itemUuids.Count;
    public int FactCount => _facts.Count;
    public bool IsLoaded => _byId.Count > 0 || _itemUuids.Count > 0;

    /// <summary>What the game says one item class is, or null.</summary>
    public GameItem? Item(string? itemClass) =>
        itemClass is { Length: > 0 } && _facts.TryGetValue(itemClass, out var item) ? item : null;

    /// <summary>
    /// The game's id for an item class, which is what UEX prices are keyed on.
    /// </summary>
    /// <remarks>
    /// Every one of the community dump's 10,843 item ids is a record id in the
    /// install, so this replaces that lookup exactly rather than approximately.
    /// </remarks>
    public string? ItemUuid(string? itemClass) =>
        itemClass is { Length: > 0 } && _itemUuids.TryGetValue(itemClass, out var id) ? id : null;

    /// <summary>The game's name for a logged resource id, or null.</summary>
    public string? Commodity(string? resourceId) =>
        resourceId is { Length: > 0 } && _byId.TryGetValue(resourceId, out var name) ? name : null;

    /// <summary>Everything read, keyed by resource id.</summary>
    public IReadOnlyDictionary<string, string> All => _byId;

    /// <summary>The English table, key to text, as the records' references spell the keys.</summary>
    /// <remarks>
    /// "item_Name_cds_combat_medium_helmet_01_02_01,P" loses its ",P", the
    /// variant suffix <see cref="GameNames"/> has always cut and this table did
    /// not. 181 item names carry it; any of them the catalogue holds, an ORC-mkX
    /// helmet among them, came out under its class instead of its name.
    /// </remarks>
    public static Dictionary<string, string> EnglishText(string ini)
    {
        var text = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var line in ini.Split('\n'))
        {
            var eq = line.IndexOf('=');
            if (eq <= 0) continue;

            var value = line[(eq + 1)..].TrimEnd('\r').Trim();
            if (value.Length == 0) continue;

            var key = line[..eq].TrimStart('﻿').Trim();
            var comma = key.IndexOf(',');
            if (comma > 0) key = key[..comma];

            text.TryAdd(key, value);
        }

        return text;
    }

    /// <summary>
    /// Loads from the install, using the cache when it is current.
    /// </summary>
    public static GameCommodities Load(string? installRoot, string cachePath)
    {
        if (installRoot is null) return Empty;

        var archive = P4kArchive.PathFor(installRoot);
        if (!File.Exists(archive)) return Empty;

        var stamp = $"{CacheVersion}:{new FileInfo(archive).LastWriteTimeUtc.Ticks}";

        if (TryLoadCache(cachePath, stamp) is { } cached) return cached;

        var (commodities, items, facts, blueprints, spawns, places, wikelo, vehicles, paints, makerLogos, mining, armoury, crates, salvage, controls, scenarios, reputation, loot, cargoHulls, claims) = Read(archive);
        if (commodities.Count > 0 || items.Count > 0)
            SaveCache(cachePath, stamp, commodities, items, facts, blueprints, spawns, places, wikelo, vehicles, paints, makerLogos, mining, armoury, crates, salvage, controls, scenarios, reputation, loot, cargoHulls, claims);

        return new GameCommodities(commodities, items, facts, blueprints, spawns, places, wikelo, vehicles, paints, makerLogos, mining, armoury, crates, salvage, controls, scenarios, reputation, loot, cargoHulls, claims);
    }

    private static (Dictionary<string, string> Commodities, Dictionary<string, string> Items,
        Dictionary<string, GameItem> Facts, List<GameBlueprint> Blueprints,
        List<GameSpawn> Spawns, Dictionary<string, GamePlace> Places, GameWikeloCatalogue Wikelo, Dictionary<string, GameVehicle> Vehicles, List<GamePaint> Paints, Dictionary<string, string> MakerLogos, GameMiningData Mining, GameArmouryData Armoury, List<CargoCrate> Crates, GameSalvageData Salvage, Quantumwake.Core.Controls.GameControlsData Controls, GameScenarioCatalogue Scenarios, GameReputationCatalogue Reputation, GameLootData Loot, Dictionary<string, InstallCargoHull> CargoHulls, GameClaimRules Claims) Read(string archivePath)
    {
        var result = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var itemUuids = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var facts = new Dictionary<string, GameItem>(StringComparer.OrdinalIgnoreCase);
        var blueprints = new List<GameBlueprint>();
        var spawns = new List<GameSpawn>();
        var places = new Dictionary<string, GamePlace>(StringComparer.OrdinalIgnoreCase);
        var wikelo = GameWikeloCatalogue.Empty;
        var vehicles = new Dictionary<string, GameVehicle>(StringComparer.OrdinalIgnoreCase);
        var paints = new List<GamePaint>();
        var makerLogos = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var mining = GameMiningData.Empty;
        var armoury = GameArmouryData.Empty;
        var crates = new List<CargoCrate>();
        var salvage = GameSalvageData.Empty;
        var controls = Quantumwake.Core.Controls.GameControlsData.Empty;
        var scenarios = GameScenarioCatalogue.Empty;
        var reputation = GameReputationCatalogue.Empty;
        var loot = GameLootData.Empty;
        var cargoHulls = new Dictionary<string, InstallCargoHull>(StringComparer.OrdinalIgnoreCase);
        var claims = GameClaimRules.Empty;

        try
        {
            var p4k = new P4kArchive(archivePath);

            var blob = p4k.TryRead(DataCoreEntry);
            var ini = p4k.TryRead(LocalisationEntry);

            if (blob is null || ini is null)
                return (result, itemUuids, facts, blueprints, spawns, places, wikelo, vehicles, paints, makerLogos, mining, armoury, crates, salvage, controls, scenarios, reputation, loot, cargoHulls, claims);

            var text = EnglishText(Encoding.UTF8.GetString(ini));

            var core = new DataCore(blob);

            // Only the records that can appear as cargo. Walking all 116,921 and
            // resolving each one's name costs far more than it returns.
            foreach (var record in core.Records())
            {
                var bare = record.Name.Contains('.')
                    ? record.Name[(record.Name.LastIndexOf('.') + 1)..]
                    : record.Name;

                // Several records can share a bare class name; the entity is the
                // one the dump means. Preferring it takes the id match from 96%
                // to every one of the 10,843.
                if (bare.Length > 0)
                {
                    var entity = record.Name.StartsWith("EntityClassDefinition.", StringComparison.OrdinalIgnoreCase);
                    if (entity || !itemUuids.ContainsKey(bare))
                        itemUuids[bare] = record.Hash.ToString();
                }

                if (!record.Name.StartsWith("ResourceType.", StringComparison.OrdinalIgnoreCase)
                    && !record.FileName.Contains("entities/commodities/", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (Name(core, text, record) is { Length: > 0 } name)
                    result.TryAdd(record.Hash.ToString(), name);
            }

            facts = GameItems.Read(core, text);
            blueprints = GameBlueprints.Read(core, text, facts);
            spawns = GameSpawns.Read(core, text, facts);
            places = GamePlaces.Read(core, text);
            wikelo = GameWikelo.Read(core, text, facts);
            vehicles = GameVehicles.Read(core, text);
            // 5.0's ship fabricators craft some categories faster; which ships
            // carry one needs the vehicle names, so it comes after them.
            blueprints = GameBlueprints.WithSpeedups(blueprints, GameCrafters.Read(core, p4k, vehicles));
            paints = GamePaints.Read(core, text);
            // The default liveries are files no record points at: only the
            // archive's own listing knows they exist.
            paints.AddRange(GamePaints.Stock(p4k.List(GamePaints.RenderFolder).Select(e => e.Path), paints));
            makerLogos = GameMakerLogos.Read(core, p4k.List(GameMakerLogos.Folder).Select(e => e.Path));
            mining = GameMining.Read(core, text, facts, result) with { Signatures = GameRockSignatures.Read(core) };
            armoury = GameArmoury.Read(core, text, facts) with { Climate = GameClimates.Read(core, text), Body = GameBody.Read(core), ShipParts = GameShipParts.Read(core, text, facts) };
            // The pictures are the archive's, not the DataCore's: only its
            // listing says which attachments have one.
            GameArmoury.StampIcons(armoury, p4k.List(GameArmoury.AttachmentIconFolder).Select(e => e.Path));
            crates = GameCrates.Read(core);
            salvage = GameSalvage.Read(core, facts, result);
            controls = Quantumwake.Core.Controls.GameControls.Read(p4k, text);
            scenarios = GameScenarios.Read(core, text, facts, paints);
            reputation = GameReputation.Read(core, text, p4k.List(GameMakerLogos.Folder).Select(e => e.Path),
                p4k.List(GameReputation.BannerFolder).Select(e => e.Path));
            cargoHulls = GameCargoGrids.Read(core);
            claims = GameClaims.Read(core);
            loot = GameLootData.Read(core, p4k, text, c => facts.TryGetValue(c, out var fact) ? fact.Type : null, result);
        }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            // A missing or unreadable archive degrades naming, never the app.
            return (result, itemUuids, facts, blueprints, spawns, places, wikelo, vehicles, paints, makerLogos, mining, armoury, crates, salvage, controls, scenarios, reputation, loot, cargoHulls, claims);
        }

        return (result, itemUuids, facts, blueprints, spawns, places, wikelo, vehicles, paints, makerLogos, mining, armoury, crates, salvage, controls, scenarios, reputation, loot, cargoHulls, claims);
    }

    /// <summary>
    /// What the game calls a record.
    /// </summary>
    /// <remarks>
    /// Falls back to the record's own class name, spaced at word boundaries,
    /// when the key has no English behind it. That is not invention: 25 of this
    /// install's commodities have a well-formed key CIG have not filled in —
    /// <c>@items_commodities_iron</c> among them — and the class name is the
    /// game's own word for the thing.
    /// </remarks>
    private static string? Name(DataCore core, Dictionary<string, string> text, DataRecord record)
    {
        if (core.TextProperty(record, "displayName") is { Length: > 0 } key
            && text.TryGetValue(key.TrimStart('@'), out var english))
        {
            return english;
        }

        var bare = record.Name.Contains('.')
            ? record.Name[(record.Name.LastIndexOf('.') + 1)..]
            : record.Name;

        return bare.Length > 0 ? WordBoundary().Replace(bare.Replace('_', ' '), " ").Trim() : null;
    }

    private static GameCommodities? TryLoadCache(string cachePath, string stamp)
    {
        try
        {
            if (!File.Exists(cachePath)) return null;

            var cache = JsonSerializer.Deserialize<Cache>(File.ReadAllText(cachePath));
            if (cache is null || cache.Stamp != stamp) return null;

            return new GameCommodities(
                new Dictionary<string, string>(cache.Commodities, StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, string>(cache.Items, StringComparer.OrdinalIgnoreCase),
                new Dictionary<string, GameItem>(cache.Facts, StringComparer.OrdinalIgnoreCase),
                cache.Blueprints,
                cache.Spawns,
                new Dictionary<string, GamePlace>(cache.Places, StringComparer.OrdinalIgnoreCase),
                cache.Wikelo,
                cache.Vehicles is not null ? new Dictionary<string, GameVehicle>(cache.Vehicles, StringComparer.OrdinalIgnoreCase) : null,
                cache.Paints,
                cache.MakerLogos is not null ? new Dictionary<string, string>(cache.MakerLogos, StringComparer.OrdinalIgnoreCase) : null,
                cache.Mining,
                cache.Armoury,
                cache.Crates,
                cache.Salvage,
                cache.Controls,
                cache.Scenarios,
                cache.Reputation,
                cache.Loot,
                cache.CargoHulls,
                cache.Claims);
        }
        catch (Exception e) when (e is IOException or JsonException)
        {
            return null;
        }
    }

    private static void SaveCache(
        string cachePath, string stamp, Dictionary<string, string> names,
        Dictionary<string, string> items, Dictionary<string, GameItem> facts,
        List<GameBlueprint> blueprints, List<GameSpawn> spawns,
        Dictionary<string, GamePlace> places, GameWikeloCatalogue wikelo,
        Dictionary<string, GameVehicle> vehicles, List<GamePaint> paints, Dictionary<string, string> makerLogos, GameMiningData mining, GameArmouryData armoury, List<CargoCrate> crates, GameSalvageData salvage, Quantumwake.Core.Controls.GameControlsData controls, GameScenarioCatalogue scenarios, GameReputationCatalogue reputation, GameLootData loot, Dictionary<string, InstallCargoHull> cargoHulls, GameClaimRules claims)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(cachePath)!);
            File.WriteAllText(cachePath,
                JsonSerializer.Serialize(
                    new Cache
                    {
                        Stamp = stamp, Commodities = names, Items = items,
                        Facts = facts, Blueprints = blueprints, Spawns = spawns, Places = places,
                        Wikelo = wikelo, Vehicles = vehicles, Paints = paints, MakerLogos = makerLogos, Mining = mining, Armoury = armoury, Crates = crates, Salvage = salvage, Controls = controls, Scenarios = scenarios, Reputation = reputation, Loot = loot, CargoHulls = cargoHulls, Claims = claims
                    },
                    Json));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Losing the cache only costs a slower next start.
        }
    }

    [GeneratedRegex("(?<=[a-z])(?=[A-Z])")]
    private static partial Regex WordBoundary();

    private sealed class Cache
    {
        public string Stamp { get; set; } = string.Empty;
        public Dictionary<string, string> Commodities { get; set; } = [];
        public Dictionary<string, string> Items { get; set; } = [];
        public Dictionary<string, GameItem> Facts { get; set; } = [];
        public List<GameBlueprint> Blueprints { get; set; } = [];
        public List<GameSpawn> Spawns { get; set; } = [];
        public Dictionary<string, GamePlace> Places { get; set; } = [];
        public GameWikeloCatalogue? Wikelo { get; set; }
        public Dictionary<string, GameVehicle>? Vehicles { get; set; }
        public List<GamePaint>? Paints { get; set; }
        public Dictionary<string, string>? MakerLogos { get; set; }
        public GameMiningData? Mining { get; set; }
        public GameArmouryData? Armoury { get; set; }
        public List<CargoCrate>? Crates { get; set; }
        public Dictionary<string, InstallCargoHull>? CargoHulls { get; set; }
        public GameSalvageData? Salvage { get; set; }
        public Quantumwake.Core.Controls.GameControlsData? Controls { get; set; }
        public GameScenarioCatalogue? Scenarios { get; set; }
        public GameReputationCatalogue? Reputation { get; set; }
        public GameLootData? Loot { get; set; }
        public GameClaimRules? Claims { get; set; }
    }
}
