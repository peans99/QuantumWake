using Quantumwake.Core.GameData;
using Quantumwake.Core.Parsing;
using Quantumwake.Core.Locations;
using Quantumwake.Core.Logging;
using Quantumwake.Core.State;

namespace Quantumwake.Data;

/// <summary>Progress from a library scan.</summary>
public sealed record ScanProgress(int Done, int Total, string CurrentFile, bool WasCached);

/// <summary>Totals across every stored session.</summary>
public sealed record LibraryStats
{
    public required int Sessions { get; init; }
    public required TimeSpan TotalTime { get; init; }
    public required TimeSpan InGameTime { get; init; }
    public required TimeSpan MenuTime { get; init; }
    public required DateTimeOffset? FirstSession { get; init; }
    public required DateTimeOffset? LastSession { get; init; }
    public required int Incapacitations { get; init; }
    public required int Disconnects { get; init; }
    public required int Kills { get; init; }

    public IReadOnlyList<ShipTotal> Ships { get; init; } = [];
    public IReadOnlyList<PlaceTotal> Locations { get; init; } = [];
    public IReadOnlyList<PlaceTotal> Destinations { get; init; } = [];
    public IReadOnlyList<FacetTotal> ContractIssuers { get; init; } = [];
    public IReadOnlyList<FacetTotal> ContractTypes { get; init; } = [];

    // ---- commerce ----

    /// <summary>Confirmed spend across every session.</summary>
    public decimal Spend { get; init; }

    public int PurchaseCount { get; init; }
    public IReadOnlyList<FacetTotal> Shops { get; init; } = [];
    public IReadOnlyList<SpendTotal> Items { get; init; } = [];

    /// <summary>Commodity sales - the only income the logs record.</summary>
    public decimal Income { get; init; }

    public decimal CommoditySpend { get; init; }
    public int TradeCount { get; init; }

    /// <summary>Income less all outgoings.</summary>
    public decimal Net { get; init; }

    public IReadOnlyList<SpendTotal> TradeShops { get; init; } = [];

    // ---- contracts ----

    public int ContractsCompleted { get; init; }
    public int ContractsAbandoned { get; init; }

    /// <summary>
    /// Contracts lost rather than dropped, counted apart from abandonments.
    /// </summary>
    /// <remarks>
    /// A small number and worth its own: 5 against 64 in this install. Rolled
    /// into abandonment it reads as a decision the player made.
    /// </remarks>
    public int ContractsFailed { get; init; }

    public int ContractsSeen { get; init; }

    // ---- fleet, loadout, stash ----

    /// <summary>Largest owned-vehicle count ever reported.</summary>
    public int? FleetSize { get; init; }

    /// <summary>Owned-vehicle count over time, for the fleet chart.</summary>
    public IReadOnlyList<FleetPoint> FleetHistory { get; init; } = [];

    public IReadOnlyList<LoadoutSlot> Loadout { get; init; } = [];

    /// <summary>When the kit shown in <see cref="Loadout"/> was worn.</summary>
    public DateTimeOffset? LoadoutAsOf { get; init; }
    public IReadOnlyList<StashLocation> Stash { get; init; } = [];
}

/// <param name="Total">Confirmed spend on this item across all sessions.</param>
public sealed record SpendTotal(string Name, decimal Total, int Quantity);

/// <summary>One cargo trade.</summary>
/// <param name="UnitPrice">aUEC per SCU, worked out from amount and quantity.</param>
/// <param name="Place">
/// Where the sale happened, back-tracked from the last arrival before it. Cargo
/// terminals all share a single kiosk id, so their own name says nothing.
/// </param>
/// <param name="PlaceId">
/// The same place as an engine id, so the map can put a receipt on the node it
/// already draws instead of matching on a display name two places can share.
/// </param>
/// <param name="Commodity">
/// What was in the boxes — resolved from the opt-in community dataset, null
/// when it is disabled or the id is unknown to it.
/// </param>
/// <param name="ResourceId">
/// The <c>resourceGUID</c> the log actually carried. <see cref="Commodity"/> is
/// this id run through a dataset that may be off, may be a different version, or
/// may not know the id; the id itself is the part the game wrote down. Kept so a
/// reader with a different catalogue can resolve a name this install could not.
/// </param>
public sealed record TradeRecord(
    DateTimeOffset At,
    bool IsSell,
    string Place,
    string PlaceId,
    int Scu,
    decimal Amount,
    decimal UnitPrice,
    string? Mode,
    string? Commodity = null,
    string? ResourceId = null);

/// <summary>An item observed entering the player's inventories.</summary>
/// <remarks>
/// A signal, not a certainty: the source event fires when the inventory UI
/// pages in an item it has not shown before, which covers looting but also
/// buying and receiving, and only while the inventory is open.
/// </remarks>
/// <param name="Category">
/// What kind of thing it is, from the same reading of the item class the Stash
/// page groups by - so a filter here and a heading there cannot disagree.
/// </param>
public sealed record PickupRecord(
    DateTimeOffset At,
    string Item,
    string ItemClass,
    string Place,
    string Category = ItemCategories.Other);

/// <summary>What this install has actually been charged for one item.</summary>
/// <param name="UnitPrice">Median of what the game quoted per unit.</param>
/// <param name="Times">How many confirmed purchases stand behind it.</param>
/// <param name="Last">When it was last bought.</param>
/// <param name="Shop">The shop id of the latest purchase, for saying where it was bought.</param>
public sealed record ReceiptPrice(decimal UnitPrice, int Times, DateTimeOffset Last, string? Shop = null);

/// <summary>One contract as the logbook can tell it, newest first.</summary>
/// <param name="Steps">Journal-visible objectives, and how many finished.</param>
/// <param name="Rep">
/// The reputation finishing it pays, from the installed game's own figure for
/// this contract, or from a StarStrings title tag when the install does not
/// know it - see <see cref="ContractPay"/>. Null means nothing says, which is
/// not the same as zero.
/// </param>
/// <param name="Blueprint">Whether it can award a blueprint.</param>
/// <param name="RepSource"><c>game</c> or <c>tag</c>: where <paramref name="Rep"/> came from.</param>
/// <param name="BlueprintChance">The chance of that blueprint, 0 to 1, when the install says.</param>
/// <param name="Pickup">Where the cargo is collected, when the title says - "from Port Tressler".</param>
/// <param name="Delivery">Where it goes, when the title says - "to Stanton Gateway".</param>
/// <param name="Commodity">The cargo, when the archetype id spells it.</param>
/// <param name="Pickups">Journal pickup steps, and how many finished; likewise deliveries.</param>
/// <param name="EventPoints">
/// What the installed game says the contract pays into an event journal, when
/// it pays into one - the number the journal itself only ever shows as a
/// percentage. <paramref name="Event"/> names the journal and
/// <paramref name="EventTracks"/> the bars it counts on.
/// </param>
public sealed record ContractLine(
    DateTimeOffset At,
    string Name,
    string Issuer,
    string? Type,
    string? System,
    string? Difficulty,
    string Outcome,
    int Steps,
    int StepsDone,
    double? Minutes,
    int? Rep = null,
    bool Blueprint = false,
    bool Hauling = false,
    string? Pickup = null,
    string? Delivery = null,
    string? Commodity = null,
    int Pickups = 0,
    int PickupsDone = 0,
    int Deliveries = 0,
    int DeliveriesDone = 0,
    int? EventPoints = null,
    string? Event = null,
    IReadOnlyList<string>? EventTracks = null,
    string? RepSource = null,
    double? BlueprintChance = null,
    // Which contract of the installed game this was, so a page can open its
    // mission window: the marker's id, and the debug name for one without.
    string? DefinitionId = null,
    string? Contract = null);

/// <summary>
/// How much work this install has done for one faction.
/// </summary>
/// <remarks>
/// Not reputation: the logs carry none, and the value lives on a server this
/// app never talks to. This is the countable thing underneath it - contracts
/// taken, finished and walked away from, per issuer, over time - which is what
/// actually moves standing. <paramref name="Rep"/> is what the finished ones
/// paid by the installed game's figures - a StarStrings tag standing in where
/// the install does not know a contract - and <paramref name="RepFrom"/> says
/// how many of them that number came from, so it can never be mistaken for a
/// total. <paramref name="RepTagged"/> says how many of those were tags.
/// </remarks>
public sealed record Standing(
    string Issuer,
    int Contracts,
    int Completed,
    int Abandoned,
    int Failed,
    DateTimeOffset First,
    DateTimeOffset Last,
    int Rep,
    int RepFrom,
    int RepTagged = 0);

/// <summary>
/// Whether one kind of thing is still arriving in the logs.
/// </summary>
/// <remarks>
/// The point is the date, not the count. CIG has removed telemetry patch by
/// patch - quantum detail in 4.0.1, inter-system jumps in 4.1.0, combat
/// entirely by 4.9 - and every removal looked, from inside the app, exactly
/// like a quiet evening. A signal that stopped six weeks ago has stopped; a
/// signal nobody has ever seen may simply be one this player does not do.
/// </remarks>
/// <param name="Sessions">Sessions carrying at least one, which dates the signal.</param>
/// <param name="Note">Why it reads zero, when the reason is known.</param>
public sealed record SignalHealth(
    string Name,
    string Group,
    int Total,
    int Sessions,
    DateTimeOffset? LastSeen,
    string? Note);

/// <summary>
/// Somebody this install has flown with, as far as the logs can tell.
/// </summary>
/// <remarks>
/// The party channel announces that a player connected or dropped while you were
/// grouped with them; there is no roster event, so presence is inferred from
/// those announcements and nothing else. That makes every field here a floor
/// rather than a total: a friend who was already online when you grouped up, and
/// who stayed until you logged off, produces no notification at all and so does
/// not appear. What the numbers can be trusted to say is that these people were
/// there - never that nobody else was.
/// </remarks>
/// <param name="Sessions">Sessions in which they were named at least once.</param>
/// <summary>
/// A ship you and somebody else were both aboard.
/// </summary>
/// <param name="Owner">Whose it is - possibly you, possibly them, possibly neither.</param>
/// <param name="Times">
/// Boardings seen, not hours flown. There is no leave line for the reader, so
/// time aboard is not recoverable; a channel opens on boarding rather than on
/// flying, so a parked ship counts the same as a crossing.
/// </param>
public sealed record SharedShip(
    string Handle,
    string Ship,
    string Owner,
    int Times,
    DateTimeOffset First,
    DateTimeOffset Last);

/// <param name="Connected">Times they came online while partied with you.</param>
/// <param name="Dropped">Times they went offline the same way.</param>
/// <param name="LedParty">Times party lead passed to them.</param>
/// <param name="Joined">
/// Times they joined the party - a different fact from coming online, and the
/// only one of these that means somebody was not there a moment before.
/// </param>
/// <param name="Left">Times they left it, as opposed to merely dropping.</param>
public sealed record Wingman(
    string Handle,
    int Sessions,
    int Connected,
    int Dropped,
    int LedParty,
    DateTimeOffset First,
    DateTimeOffset Last,
    int Joined = 0,
    int Left = 0);

/// <summary>
/// One server this install has been placed on, across every session.
/// </summary>
/// <param name="Region">Read off the name - see <see cref="ShardName"/>.</param>
/// <param name="Current">
/// Whether the shard belongs to the newest deployment this install has joined.
/// A shard from an older one is gone, and a note on it is history rather than
/// advice. Judged against joins, never the client's version, because the two
/// numbers are not the same thing.
/// </param>
/// <param name="Time">
/// Time on the shard, summed over stays. A floor: a stay the log never closed
/// is counted to its last line, not to whenever the client actually went.
/// </param>
/// <param name="Endings">How each stay ended, by <see cref="ShardLeave"/> name.</param>
/// <param name="LastEnding">How the most recent stay ended - the one thing a pilot remembers about a server.</param>
/// <param name="Places">
/// Where the pilot went while on this shard, most recent first. Arrivals
/// whose timestamp falls inside one of the stays - so a place reached in the
/// menu, or on the previous shard of the same session, is not credited here.
/// </param>
public sealed record ShardRecord(
    string Shard,
    string Region,
    string RegionCode,
    string Deployment,
    string Number,
    bool Current,
    int Visits,
    int Sessions,
    TimeSpan Time,
    DateTimeOffset First,
    DateTimeOffset Last,
    IReadOnlyDictionary<string, int> Endings,
    ShardLeave LastEnding,
    string? LastSession,
    IReadOnlyList<ShardPlace> Places,
    TimeSpan LastDuration);

/// <summary>A place reached while on a shard, how many separate arrivals, and the latest.</summary>
public sealed record ShardPlace(string Name, string? System, int Visits, DateTimeOffset Last);

/// <summary>One commodity in the community catalogue, with this install's own trade record against it.</summary>
/// <param name="Sold">Facility keys where kiosks accept it.</param>
/// <param name="Bought">Facility keys where kiosks stock it.</param>
public sealed record MarketEntry(
    string Id,
    string Name,
    IReadOnlyList<string> Groups,
    IReadOnlyList<string> Sold,
    IReadOnlyList<string> Bought,
    int MyScuSold,
    int MyScuBought,
    decimal MyRevenue,
    int MyTrades,
    string Source = "dataset");

/// <summary>One item in the reference catalogue, and where it came from.</summary>
/// <param name="Source">
/// <c>install</c> or <c>dataset</c>. They agree - all 10,843 of the dataset's
/// items match the install on type, sub-type, size and grade - but the install
/// knows 26,028, so which one is answering changes how much is listed.
/// </param>
public sealed record ItemReference(
    string ClassName,
    string? Name,
    string? Type,
    string? SubType,
    int Size,
    int Grade,
    string? Manufacturer,
    string? Uuid,
    string Source,
    string? Description = null,
    string? Tags = null,
    long MicroScu = 0);

/// <summary>One money movement.</summary>
/// <param name="Amount">Negative for money out, positive for money in.</param>
/// <param name="Confirmed">
/// Item purchases are confirmed by a server response; commodity trades are not,
/// so those are amounts requested at the kiosk.
/// </param>
/// <param name="Running">Cumulative net at this point, oldest movement first.</param>
/// <param name="Where">
/// Where the player was standing, back-tracked from the log. The kiosk id is no
/// use for this - every cargo terminal in the game reports itself as
/// <c>SCShop_Admin_lt_base_g</c> - so the place comes from the most recent
/// arrival before the transaction instead.
/// </param>
/// <param name="Shop">The vendor, resolved to its brand where the game names one.</param>
public sealed record LedgerEntry(
    DateTimeOffset At,
    string Kind,
    string What,
    string Where,
    string Shop,
    decimal Amount,
    int Quantity,
    bool Confirmed,
    decimal Running,
    string? Item = null);

public sealed record FleetPoint(DateTimeOffset At, int Vehicles);

/// <summary>What occupies one character slot.</summary>
/// <param name="Category">Grouping for display, from <see cref="LoadoutCategories"/>.</param>
/// <param name="Label">Readable slot name.</param>
/// <param name="Current">Most recently seen occupant - the kit actually in use.</param>
/// <param name="CurrentSeen">When that occupant was last seen.</param>
/// <param name="History">
/// Everything else the slot has held, most recent first. Useful as background,
/// but it is a record of churn rather than a loadout: a hand slot accumulates
/// every weapon, tool and drink ever picked up.
/// </param>
/// <param name="SlotCount">How many ports in this family, e.g. 9 magazine slots.</param>
/// <param name="Items">What currently occupies them, with how many hold each.</param>
/// <remarks>
/// Deliberately carries no history. Everything a slot has ever held is a record
/// of churn, not a loadout, and showing it alongside the current occupant only
/// made the page harder to read.
/// </remarks>
public sealed record LoadoutSlot(
    string Port,
    string Category,
    string Label,
    int SlotCount,
    IReadOnlyList<LoadoutEntry> Items,
    DateTimeOffset? CurrentSeen);

/// <param name="Count">Number of slots in the family holding this item.</param>
public sealed record LoadoutEntry(
    string Name,
    int Count,
    DateTimeOffset LastSeen,
    ItemInfo? Reference = null,
    double? Mass = null);

/// <summary>
/// Groups character item ports into something a person would recognise.
/// </summary>
/// <remarks>
/// Ports are engine-side names - <c>wep_stocked_3</c>, <c>helmethook_attach</c>,
/// <c>Eyedetail_ItemPort</c> - and there are 57 of them on a single character.
/// Listed flat they are unreadable, so they are bucketed by what the slot is
/// for. Matching is by prefix and keyword rather than an exhaustive list, so
/// ports added in future patches still land somewhere sensible.
/// </remarks>
public static class LoadoutCategories
{
    public const string Armour = "Armour";
    public const string Weapons = "Weapons";
    public const string Attachments = "Weapon attachments";
    public const string Throwables = "Throwables";
    public const string Medical = "Medical";
    public const string Utility = "Utility";
    public const string Carried = "Carried";
    public const string Appearance = "Appearance";
    public const string Other = "Other";

    /// <summary>Display order, most useful first. Appearance is cosmetic, so last.</summary>
    public static readonly IReadOnlyList<string> Order =
    [
        Weapons, Attachments, Throwables, Armour, Medical, Utility, Carried, Appearance, Other
    ];

    /// <summary>Sort key for a category; unknown ones fall to the end.</summary>
    public static int Rank(string category)
    {
        for (var i = 0; i < Order.Count; i++)
        {
            if (Order[i].Equals(category, StringComparison.Ordinal))
                return i;
        }

        return Order.Count;
    }

    public static string Of(string port)
    {
        if (string.IsNullOrWhiteSpace(port))
            return Other;

        // Appearance ports are the character model itself, not equipment.
        if (port.EndsWith("_ItemPort", StringComparison.OrdinalIgnoreCase))
            return Appearance;

        if (Has(port, "grenade")) return Throwables;
        if (Has(port, "medpen") || Has(port, "oxypen")) return Medical;

        // Checked before "weapon" so magazines and optics do not land there.
        if (Has(port, "magazine") || Has(port, "optics") || Has(port, "barrel") || Has(port, "module"))
            return Attachments;

        if (Has(port, "weapon") || port.StartsWith("wep_", StringComparison.OrdinalIgnoreCase))
            return Weapons;

        if (Has(port, "armor") || Has(port, "armour") || Has(port, "helmet")
            || Has(port, "backpack") || Has(port, "necksock")
            || port.Equals("Core", StringComparison.OrdinalIgnoreCase)
            || port.Equals("Extra", StringComparison.OrdinalIgnoreCase))
        {
            return Armour;
        }

        if (Has(port, "inventory_pocket") || port.StartsWith("$slot", StringComparison.OrdinalIgnoreCase))
            return Carried;

        if (Has(port, "utility") || Has(port, "mobiglas") || Has(port, "radar") || Has(port, "lens"))
            return Utility;

        return Other;
    }

    /// <summary>
    /// Collapses numbered sibling ports onto one family.
    /// </summary>
    /// <remarks>
    /// <c>magazine_attach</c>, <c>magazine_attach_1</c> … <c>magazine_attach_8</c>
    /// are nine copies of the same thing. Treating them separately produced nine
    /// near-identical rows; the family is what a player thinks of as "magazines".
    /// </remarks>
    public static string Family(string port) =>
        string.IsNullOrEmpty(port) ? port : TrailingNumberRegex.Replace(port, string.Empty);

    private static readonly System.Text.RegularExpressions.Regex TrailingNumberRegex =
        new(@"_\d+$", System.Text.RegularExpressions.RegexOptions.Compiled);

    /// <summary>Turns a port name into something readable.</summary>
    public static string Label(string port)
    {
        var text = port
            .Replace("_ItemPort", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("_attach", string.Empty, StringComparison.OrdinalIgnoreCase)
            .TrimStart('$')
            .Replace('_', ' ')
            .Trim();

        if (text.Length == 0)
            return port;

        return char.ToUpperInvariant(text[0]) + text[1..];
    }

    private static bool Has(string port, string token) =>
        port.Contains(token, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True for slots a player would call equipment.
    /// </summary>
    /// <remarks>
    /// A character carries 57 attachment ports and most are not gear. Eleven are
    /// the character model itself - teeth, eyelashes, eyebrows, scalp, head, body
    /// mesh - and several more are fixtures everyone has and nobody chooses: the
    /// three mobiGlas ports, the default radar lens, the built-in visor, the
    /// necksocks. Listing them buries the handful of slots that answer "what am I
    /// carrying".
    /// </remarks>
    public static bool IsEquipment(string port)
    {
        if (string.IsNullOrWhiteSpace(port))
            return false;

        // The character model, not equipment.
        if (port.EndsWith("_ItemPort", StringComparison.OrdinalIgnoreCase))
            return false;

        // Hands hold things transiently - a tool, a drink, a helmet being taken
        // off - which is handling, not equipment. They churned harder than any
        // other slot: 88 distinct items in the right hand alone.
        if (Has(port, "weapon_attach_hand"))
            return false;

        // Fixtures with exactly one possible occupant. light_1 and light_2 hold
        // the beams inside a fitted flashlight - weapon_underbarrel_light_narrow
        // and _wide, and nothing else in 273 logs - which the game names nowhere
        // because nobody ever holds one.
        return !Has(port, "mobiglas")
            && !Has(port, "necksock")
            && !port.Equals("radar", StringComparison.OrdinalIgnoreCase)
            && !port.Equals("helmet_visor", StringComparison.OrdinalIgnoreCase)
            && !port.Equals("Lens_ItemPort", StringComparison.OrdinalIgnoreCase)
            && !(port.StartsWith("light_", StringComparison.OrdinalIgnoreCase)
                && port.Length > "light_".Length
                && port["light_".Length..].All(char.IsDigit));
    }
}

/// <summary>One item in a stash, with when it was last seen there.</summary>
/// <param name="ItemClass">Engine class, kept so prices can join precisely.</param>
/// <param name="MicroScu">
/// The room it takes up, in millionths of an SCU, or 0 where the install says
/// nothing worth saying.
/// </param>
public sealed record StashItem(
    string Name, DateTimeOffset LastSeen, string? ItemClass = null, long MicroScu = 0);

/// <summary>Items of one kind, within a stash or elsewhere.</summary>
public sealed record ItemGroup(string Category, IReadOnlyList<StashItem> Items);

/// <summary>Items seen stored at one location, grouped by kind.</summary>
/// <param name="MicroScu">
/// What the whole stash takes up. A count of items answers "how much stuff";
/// this answers "will it fit", which is the question a hold asks.
/// </param>
public sealed record StashLocation(
    string LocationId,
    string Name,
    DateTimeOffset LastSeen,
    int ItemCount,
    IReadOnlyList<ItemGroup> Groups,
    long MicroScu = 0);

/// <summary>
/// Sorts item class names into recognisable kinds.
/// </summary>
/// <remarks>
/// Item classes are engine names built from a manufacturer prefix and a
/// descriptor - <c>behr_rifle_ballistic_01_white02</c>,
/// <c>crlf_consumable_healing_01</c>, <c>arma_barrel_supp_s1</c>. The descriptor
/// is consistent enough to classify on, which turns a flat wall of forty item
/// codes into something scannable. Order matters: magazines and barrels are
/// matched before weapons, or every <c>_mag</c> would read as a rifle.
/// </remarks>
public static class ItemCategories
{
    public const string Weapons = "Weapons";
    public const string Attachments = "Attachments";
    public const string Ammo = "Ammo";
    public const string Throwables = "Throwables";
    public const string Armour = "Armour";
    public const string Medical = "Medical";
    public const string Consumables = "Food & drink";
    public const string Tools = "Tools";
    public const string Containers = "Containers";
    public const string Other = "Other";

    public static readonly IReadOnlyList<string> Order =
    [
        Weapons, Ammo, Attachments, Throwables, Armour, Medical, Tools, Consumables, Containers, Other
    ];

    /// <summary>Sort key for a category; unknown ones fall to the end.</summary>
    public static int Rank(string category)
    {
        for (var i = 0; i < Order.Count; i++)
        {
            if (Order[i].Equals(category, StringComparison.Ordinal))
                return i;
        }

        return Order.Count;
    }

    public static string Of(string itemClass)
    {
        if (string.IsNullOrWhiteSpace(itemClass))
            return Other;

        var c = itemClass;

        if (Has(c, "_mag") || Has(c, "ammobox") || Has(c, "ammo")) return Ammo;
        if (Has(c, "gren")) return Throwables;

        if (Has(c, "barrel") || Has(c, "optics") || Has(c, "supp") || Has(c, "scope")
            || Has(c, "iron_sight") || Has(c, "underbarrel") || Has(c, "_stab_"))
        {
            return Attachments;
        }

        if (Has(c, "rifle") || Has(c, "pistol") || Has(c, "smg") || Has(c, "lmg")
            || Has(c, "sniper") || Has(c, "shotgun") || Has(c, "cannon") || Has(c, "melee"))
        {
            return Weapons;
        }

        if (Has(c, "medgun") || Has(c, "healing") || Has(c, "medpen") || Has(c, "oxypen")
            || Has(c, "vial") || Has(c, "consumable_"))
        {
            return Medical;
        }

        if (Has(c, "armor") || Has(c, "armour") || Has(c, "undersuit") || Has(c, "helmet")
            || Has(c, "backpack") || Has(c, "flightsuit") || Has(c, "necksock") || Has(c, "legs")
            || Has(c, "arms") || Has(c, "torso") || Has(c, "_core_"))
        {
            return Armour;
        }

        if (Has(c, "multitool") || Has(c, "tractor") || Has(c, "utility") || Has(c, "light")
            || Has(c, "salvage") || Has(c, "mining"))
        {
            return Tools;
        }

        if (Has(c, "drink") || Has(c, "food") || Has(c, "bottle") || Has(c, "_can_")
            || Has(c, "mug") || Has(c, "snack"))
        {
            return Consumables;
        }

        if (Has(c, "container") || Has(c, "carryable") || Has(c, "scu") || Has(c, "box"))
            return Containers;

        return Other;
    }

    private static bool Has(string value, string token) =>
        value.Contains(token, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Buckets and orders a set of item classes.
    /// </summary>
    /// <param name="display">
    /// Turns a class into its display name. Classification always uses the raw
    /// class, since the engine name is what carries the type information -
    /// "P4-AR Boneyard Rifle" does not contain the word "rifle" reliably, but
    /// <c>behr_rifle_ballistic_01</c> does.
    /// </param>
    /// <param name="volume">
    /// How much room a class takes up, in millionths of an SCU. Optional, since
    /// only an install can answer it and callers without one still want groups.
    /// </param>
    public static IReadOnlyList<ItemGroup> Group(
        IEnumerable<(string ItemClass, DateTimeOffset SeenAt)> items,
        Func<string, string>? display = null,
        Func<string, long>? volume = null)
    {
        display ??= x => x;
        volume ??= _ => 0;

        return [.. items
            .GroupBy(x => Of(x.ItemClass), StringComparer.Ordinal)
            .Select(g => new ItemGroup(
                g.Key,
                [.. g.GroupBy(x => display(x.ItemClass), StringComparer.OrdinalIgnoreCase)
                     .Select(i => new StashItem(
                         i.Key, i.Max(x => x.SeenAt), i.First().ItemClass,
                         i.Sum(x => volume(x.ItemClass))))
                     .OrderBy(i => i.Name, StringComparer.OrdinalIgnoreCase)]))
            .OrderBy(g => Rank(g.Category))];
    }
}

/// <param name="Sorties">Flights - the reliable metric.</param>
/// <param name="EstimatedTime">Inferred time aboard; see <see cref="ShipUsage"/>.</param>
/// <param name="FirstFlown">Start of the earliest session this ship appears in.</param>
/// <param name="LastFlown">Start of the most recent session this ship appears in.</param>
/// <param name="Reference">Community ship data - role, crew, claim costs - when the dataset is enabled and the name matched.</param>
/// <param name="ClassName">
/// The game's own name for this ship (<c>DRAK_Corsair</c>), which is what the
/// reference data is keyed by. <see cref="Name"/> is for reading - "Drake
/// Corsair" - and cannot be turned back into the key, because the display
/// manufacturer is a word and the class carries a code: Drake is DRAK, Anvil
/// is ANVL, and "Mk II" is Mk2. Anything asking the reference data a question
/// about this ship has to carry this along.
/// </param>
public sealed record ShipTotal(
    string Name,
    TimeSpan EstimatedTime,
    int Sorties,
    int Sessions,
    DateTimeOffset FirstFlown,
    DateTimeOffset LastFlown,
    ShipInfo? Reference = null,
    string ClassName = "");
/// <summary>When a game version was first seen in this install's logs.</summary>
public sealed record PatchArrival(string Patch, DateTimeOffset At);

public sealed record PlaceTotal(

    string RawId,
    string Name,
    string? System,
    string? Body,
    string Kind,
    int Visits,
    DateTimeOffset? LastVisit = null);
public sealed record FacetTotal(string Name, int Count);

/// <summary>
/// Scans a Star Citizen install, keeps parsed sessions cached, and answers
/// aggregate questions about them.
/// </summary>
/// <remarks>
/// Rotated backups never change once written, so a file already ingested at the
/// same fingerprint is skipped entirely. Only the live Game.log is re-read on
/// each scan. That turns a ~30 s cold backfill into a near-instant warm start.
/// </remarks>
public sealed class LogLibrary : IDisposable
{
    private readonly SessionStore _store;
    private readonly bool _ownsStore;

    /// <summary>
    /// Engine id to display name, read from the game's own localisation table.
    /// Empty when Data.p4k is unavailable, in which case raw ids are shown.
    /// </summary>
    public GameNames Names { get; private set; } = GameNames.Empty;

    /// <summary>
    /// The opt-in community dataset, following the same pattern as
    /// <see cref="Names"/>: empty means every lookup quietly returns null and
    /// the views say nothing rather than guessing.
    /// </summary>
    public CommunityData Community { get; set; } = new();

    /// <summary>
    /// Commodity names read from the install itself, needing no download.
    /// </summary>
    public GameCommodities GameCommodities { get; private set; } = GameCommodities.Empty;

    /// <summary>What to call an item class on screen.</summary>
    /// <remarks>
    /// <para>
    /// Two sources know item names and they do not know the same items, so
    /// both are asked. <see cref="Names"/> is the game's localisation table;
    /// <see cref="GameCommodities"/> is the item catalogue read out of the
    /// install, and it is the one that knows the awkward classes. Before this
    /// existed, the lists showing purchases, pickups and stash asked only the
    /// localisation table, which hands a class straight back when it does not
    /// recognise it - so 11 of one pilot's 124 bought lines read
    /// <c>slaver_undersuit_01_01_01</c> and <c>behr_gren_frag_01</c> while the
    /// catalogue had "Stoneskin Undersuit" and "MK-4 Frag Grenade" all along.
    /// </para>
    /// <para>
    /// The <c>_SCItem</c> retry is not decoration: some classes are catalogued
    /// under that suffix and logged without it.
    /// </para>
    /// <para>
    /// An empty catalogue name is passed over rather than returned. Some 8,149
    /// of the install's items resolve to CIG's own placeholder and come back
    /// unnamed, and a blank line is worse than the class with its underscores
    /// opened out, which is what the last resort gives.
    /// </para>
    /// <para>
    /// Nor is a catalogue "name" that is only the class again: the catalogue
    /// keeps the class when the game wrote no name, and taking that as an answer
    /// meant the name table - which knows <c>volt_ubarrel_flsh_s1_Sniperglint</c>
    /// is a variant of the Lux Flashlight - was never asked.
    /// </para>
    /// </remarks>
    public string ItemName(string itemClass) =>
        Catalogued(itemClass) ?? Catalogued($"{itemClass}_SCItem") ?? Names.Item(itemClass);

    private string? Catalogued(string itemClass) =>
        GameCommodities.Item(itemClass)?.Name is { Length: > 0 } named
            && !named.Equals(itemClass, StringComparison.OrdinalIgnoreCase)
            ? named
            : null;

    /// <summary>
    /// What the game calls a logged resource id.
    /// </summary>
    /// <remarks>
    /// The install is asked first and the dataset second, because the install is
    /// the patch actually being played while a dump is as old as whenever it was
    /// built. They agree in practice - 185 of the dataset's 203 word for word,
    /// with no disagreements - and where the wording differs the game's own is
    /// the one to show.
    /// </remarks>
    public string? CommodityName(string? resourceId) =>
        GameCommodities.Commodity(resourceId) ?? Community.Commodity(resourceId);

    /// <summary>
    /// The id UEX prices an item class under.
    /// </summary>
    /// <remarks>
    /// Every one of the community dump's 10,843 item ids turns out to be a
    /// record id in the install, so the install answers this exactly. The dump
    /// stays as a fallback for anyone whose archive cannot be read.
    /// </remarks>
    public string? ItemUuid(string? itemClass) =>
        GameCommodities.ItemUuid(itemClass) ?? Community.Item(itemClass ?? "")?.Uuid;

    /// <summary>
    /// Loads display names for an install. Safe to skip - every lookup falls
    /// back to the raw identifier.
    /// </summary>
    public void LoadNames(string installRoot)
    {
        // Per channel: LIVE and PTU are different builds, and one shared file
        // would be rebuilt from scratch on every switch between them.
        var cache = Path.Combine(Quantumwake.Core.AppPaths.ForChannel(installRoot), "names.json");

        Names = GameNames.Load(installRoot, cache);

        // The blob is 316 MB and takes a few seconds cold, so the answer is
        // cached beside the names and stamped with the archive's write time.
        GameCommodities = GameCommodities.Load(
            installRoot,
            Path.Combine(Path.GetDirectoryName(cache)!, "commodities.json"));

        // Let the resolver prefer the game's own place names, and drop anything
        // resolved before they were available.
        LocationResolver.NameLookup = Names.Place;
        LocationResolver.ClearCache();
    }

    public LogLibrary(SessionStore store, bool ownsStore = false)
    {
        _store = store;
        _ownsStore = ownsStore;
    }

    public LogLibrary(string? databasePath = null)
        : this(new SessionStore(databasePath ?? SessionStore.DefaultDatabasePath), ownsStore: true)
    {
    }

    public SessionStore Store => _store;

    private readonly Dictionary<string, (int Count, string Sample)> _unread = new(StringComparer.Ordinal);

    /// <summary>
    /// What the parser could not read, over the files this run actually parsed.
    /// </summary>
    /// <remarks>
    /// Empty after a start that read everything from cache, which is the honest
    /// answer rather than a stale one: nothing was parsed, so nothing was found
    /// unreadable. A forced rescan fills it.
    /// </remarks>
    public ParserHealth Health(IEnumerable<string> known, bool samples = false)
    {
        lock (_unread)
            return Diagnostics.Health(_unread.Values.Sum(v => v.Count), _unread, known, samples);
    }


    /// <summary>
    /// The line a wipe draws, and how deep it goes.
    /// </summary>
    /// <remarks>
    /// Null means count everything. Set from <see cref="WipeStore"/> at startup
    /// and whenever the player changes it, so one assignment moves every total
    /// the wipe actually touched - and leaves the rest alone.
    /// </remarks>
    public Wipe? Wipe { get; set; }

    /// <summary>The date, when there is one to apply.</summary>
    private DateTimeOffset? WipedAt =>
        Wipe is { At: var at } && at > DateTimeOffset.MinValue ? at : null;

    /// <summary>
    /// Every session that counts towards one kind of total, newest first.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The single door onto the store, because a total that reaches past a wipe
    /// is answering about an account the player no longer has. One filter here
    /// rather than at each question means a view added later cannot forget it.
    /// </para>
    /// <para>
    /// Which totals it applies to is the player's own answer, because wipes
    /// come at different depths: a patch that resets aUEC and leaves the hangar
    /// alone should not blank the fleet, and one that clears inventories should
    /// not blank the ledger. Asking for the wrong category is the one way to
    /// get this wrong, so every caller names what it is counting.
    /// </para>
    /// <para>
    /// Nothing is deleted either way - the sessions are still stored, still
    /// parsed, and come back the moment the date moves.
    /// </para>
    /// </remarks>
    private IReadOnlyList<SessionSummary> Counted(WipeScope counting) =>
        Narrow(_store.All(), counting);

    /// <summary>The same rule applied to a list already in hand.</summary>
    private IReadOnlyList<SessionSummary> Narrow(
        IReadOnlyList<SessionSummary> sessions, WipeScope counting) =>
        WipedAt is { } since && Wipe!.Scope.HasFlag(counting)
            ? [.. sessions.Where(s => s.StartedAt >= since)]
            : sessions;

    /// <summary>
    /// When each game version first appears in the logs, oldest first.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A wipe cannot be read out of the logs - nothing says "your account was
    /// reset". What can be read is when a patch arrived, and wipes arrive with
    /// patches, so the app offers the date and lets the player say whether it
    /// wiped. That is the honest shape of this: evidence for the question, not
    /// an answer invented to look clever.
    /// </para>
    /// <para>
    /// Grouped by major.minor, because 4.9.188 and 4.9.190 are the same patch to
    /// a player and only the first of them is a date worth offering. Reads every
    /// stored session rather than the counted ones: the whole point is to notice
    /// a patch that arrived after the line currently drawn.
    /// </para>
    /// </remarks>
    public IReadOnlyList<PatchArrival> PatchArrivals() =>
    [
        .. _store.All()
            .Where(s => !string.IsNullOrWhiteSpace(s.GameVersion))
            .Select(s => (Patch: MajorMinor(s.GameVersion!), s.StartedAt))
            .Where(x => x.Patch is not null)
            .GroupBy(x => x.Patch!, StringComparer.Ordinal)
            .Select(g => new PatchArrival(g.Key, g.Min(x => x.StartedAt)))
            .OrderBy(a => a.At)
    ];

    /// <summary>"4.9.188.23497" to "4.9", or null when it is not a version.</summary>
    private static string? MajorMinor(string version)
    {
        var parts = version.Split('.');

        return parts.Length >= 2 && int.TryParse(parts[0], out _) && int.TryParse(parts[1], out _)
            ? $"{parts[0]}.{parts[1]}"
            : null;
    }

    /// <summary>
    /// The newest patch that arrived after the line currently drawn, if any.
    /// </summary>
    /// <remarks>
    /// Offered, never applied: only the player knows whether that patch wiped.
    /// A patch on the same day as the current wipe is the wipe already recorded,
    /// so it is not offered back.
    /// </remarks>
    public PatchArrival? PatchSinceWipe()
    {
        var since = WipedAt ?? DateTimeOffset.MinValue;

        return PatchArrivals()
            .Where(a => a.At > since.AddHours(12))
            .OrderByDescending(a => a.At)
            .FirstOrDefault();
    }

    /// <summary>How many stored sessions started before the wipe.</summary>
    public int SessionsBeforeWipe() =>
        WipedAt is { } since ? _store.All().Count(s => s.StartedAt < since) : 0;

    /// <summary>
    /// Ingests every log file for an install, skipping unchanged ones.
    /// </summary>
    /// <returns>How many files were parsed (as opposed to served from cache).</returns>
    public int Scan(GameInstall install, IProgress<ScanProgress>? progress = null, bool force = false)
    {
        var startedAt = DateTimeOffset.UtcNow;
        var listed = LogFileList(install, _store.LogFolders());
        var files = listed.Select(f => f.Path).ToList();
        var parsed = 0;
        var pending = new List<(SessionSummary, string)>();

        for (var i = 0; i < files.Count; i++)
        {
            var file = files[i];
            var info = new FileInfo(file);
            if (!info.Exists)
                continue;

            var fingerprint = SessionStore.Fingerprint(info);
            var cached = !force && _store.IsCurrent(file, fingerprint);

            progress?.Report(new ScanProgress(i + 1, files.Count, Path.GetFileName(file), cached));

            if (cached)
                continue;

            var summary = BuildSession(file, _unread);
            if (listed[i].SessionId is { } id)
                summary = summary with { Id = id };

            pending.Add((summary, fingerprint));
            parsed++;

            // Commit in batches so a long scan is not one giant transaction.
            if (pending.Count >= 25)
            {
                _store.SaveAll(pending);
                pending.Clear();
            }
        }

        if (pending.Count > 0)
            _store.SaveAll(pending);

        // Kept even when nothing was parsed: a warm start that read nothing is
        // the normal case, and the page needs it to say "checked, unchanged"
        // rather than showing the last cold backfill as the latest news.
        _store.RecordScan(new ScanRun(startedAt, DateTimeOffset.UtcNow, files.Count, parsed, force));

        return parsed;
    }

    /// <summary>The files a scan walks, in the order it walks them: backups oldest first, then the live log.</summary>
    public static List<string> LogFiles(GameInstall install)
    {
        var files = new List<string>(install.BackupLogs());
        if (install.HasGameLog)
            files.Add(install.GameLogPath);
        return files;
    }

    /// <summary>
    /// The install's own logs, then every game log in the extra folders that is
    /// not already one of them.
    /// </summary>
    public static List<string> LogFiles(GameInstall install, IReadOnlyList<string> folders) =>
        [.. LogFileList(install, folders).Select(f => f.Path)];

    /// <summary>
    /// The files a scan walks, each with the session id to file it under when
    /// its own name would not do.
    /// </summary>
    /// <remarks>
    /// <para>
    /// A session's id is its file name, which is what makes a copied log safe:
    /// the same backup found in the install and in a folder of old copies is
    /// one session, saved over itself, not two. So a copy whose name the
    /// install already has is left out here rather than read twice a scan.
    /// </para>
    /// <para>
    /// A file's name is not always its session's, though. A loose Game.log is
    /// called "Game" like the live one, and a copy may have picked up " -
    /// Copy" on the way. Every log's first line carries the name the game
    /// gives its backup (<c>BackupNameAttachment=" Build(13220821) 10 Dec 26
    /// (20 46 26)"</c>), and 340 of the 342 backups on this machine are named
    /// exactly "Game" and that. So a file whose name does not end in its own
    /// attachment is filed under "Game" and the attachment - the id its backup
    /// has, wherever that turns up. The other two are PSOCacheGen logs, which
    /// share a game log's attachment under a name of their own, and keep it.
    /// </para>
    /// <para>
    /// Only files that open the way a game log does are taken. A folder a
    /// pilot points at may hold anything, and a stranger's .log parsed here
    /// would be an empty session dated whenever it was written.
    /// </para>
    /// </remarks>
    internal static List<(string Path, string? SessionId)> LogFileList(GameInstall install, IReadOnlyList<string> folders)
    {
        var own = LogFiles(install);
        var files = own.Select(f => (f, (string?)null)).ToList();

        if (folders.Count == 0)
            return files;

        var seenPaths = new HashSet<string>(own.Select(Path.GetFullPath), StringComparer.OrdinalIgnoreCase);
        var seenIds = new HashSet<string>(own.Select(Path.GetFileNameWithoutExtension)!, StringComparer.OrdinalIgnoreCase);
        var extra = new List<(string Path, string? SessionId, DateTime Written)>();

        foreach (var folder in folders)
        {
            foreach (var path in GameLogsIn(folder))
            {
                if (!seenPaths.Add(Path.GetFullPath(path)))
                    continue;

                var name = Path.GetFileNameWithoutExtension(path);
                var id = BackupName(path) switch
                {
                    { } backup when name.EndsWith(backup, StringComparison.OrdinalIgnoreCase) => name,
                    { } backup => "Game" + backup,
                    // No attachment to go by: its own name, unless that is the live log's.
                    null when name.Equals("Game", StringComparison.OrdinalIgnoreCase) => $"Game {Path.GetFullPath(path)}",
                    null => name,
                };

                if (!seenIds.Add(id))
                    continue;

                extra.Add((path, id == name ? null : id, SafeWriteTime(path)));
            }
        }

        // Old copies before the install's own, oldest first, as a scan of a
        // single folder runs: a session read later overwrites nothing earlier.
        return [.. extra.OrderBy(e => e.Written).Select(e => (e.Path, e.SessionId)), .. files];
    }

    /// <summary>
    /// The game logs in one folder, a few levels down: a pilot may point at
    /// the copied logbackups, the channel folder that held it, or the
    /// StarCitizen folder above that.
    /// </summary>
    public static IReadOnlyList<string> GameLogsIn(string folder)
    {
        if (!Directory.Exists(folder))
            return [];

        try
        {
            var options = new EnumerationOptions
            {
                RecurseSubdirectories = true,
                MaxRecursionDepth = 3,
                IgnoreInaccessible = true,
                MatchCasing = MatchCasing.CaseInsensitive,
            };

            return [.. Directory.EnumerateFiles(folder, "*.log", options).Where(LooksLikeGameLog)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>Whether a file opens the way every Game.log and its backups do.</summary>
    internal static bool LooksLikeGameLog(string path)
    {
        try
        {
            foreach (var line in File.ReadLines(path).Take(6))
                if (line.Contains("BackupNameAttachment=", StringComparison.Ordinal)
                    || line.Contains("> Log started on ", StringComparison.Ordinal))
                    return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        return false;
    }

    /// <summary>
    /// The " Build(…) dd Mon yy (hh mm ss)" the game appends to a log's name
    /// when it rotates it, read from the log's first lines.
    /// </summary>
    internal static string? BackupName(string path)
    {
        try
        {
            foreach (var line in File.ReadLines(path).Take(6))
            {
                const string marker = "BackupNameAttachment=\"";
                var start = line.IndexOf(marker, StringComparison.Ordinal);
                if (start < 0)
                    continue;

                start += marker.Length;
                var end = line.IndexOf('"', start);
                if (end > start)
                    return line[start..end];
            }
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
        }

        return null;
    }

    private static DateTime SafeWriteTime(string path)
    {
        try { return File.GetLastWriteTimeUtc(path); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return DateTime.MinValue; }
    }

    /// <summary>Parses one log file into a summary.</summary>
    public static SessionSummary BuildSession(string path) => BuildSession(path, null);

    /// <summary>
    /// Parses one log file, and reports what it could not read.
    /// </summary>
    /// <param name="unread">
    /// Collects the tags this file defeated the parser with. A fresh parser per
    /// file rather than one shared across the scan: it carries a half-read
    /// session header between lines, and that state belongs to the file it came
    /// from.
    /// </param>
    public static SessionSummary BuildSession(
        string path, Dictionary<string, (int Count, string Sample)>? unread)
    {
        var builder = new SessionBuilder(path);
        var parser = new LogEventParser();

        foreach (var ev in LogFileReader.ReadEvents(path, parser))
            builder.Add(ev);

        if (unread is not null)
        {
            lock (unread)
                unread.Merge(parser);
        }

        return builder.Build();
    }

    /// <summary>
    /// What has been bought and when, by the name a person would write down.
    /// </summary>
    /// <remarks>
    /// Purchases are logged by class - <c>behr_rifle_ballistic_01_mag</c> - and
    /// a shopping list is written in names. Going through the install's own
    /// naming is what lets a line saying "P4-AR Magazine" know it has been
    /// bought. Only confirmed purchases count: the game logs a request before it
    /// logs a sale, and a request is somebody looking at a price.
    /// </remarks>
    public IReadOnlyDictionary<string, DateTimeOffset> Bought()
    {
        var latest = new Dictionary<string, DateTimeOffset>(StringComparer.OrdinalIgnoreCase);

        foreach (var session in Counted(WipeScope.Money))
        {
            foreach (var purchase in session.Purchases)
            {
                if (!purchase.Confirmed || purchase.Item is not { Length: > 0 } itemClass)
                    continue;

                var name = GameCommodities.Item(itemClass)?.Name
                    ?? GameCommodities.Item($"{itemClass}_SCItem")?.Name
                    ?? Names.Item(itemClass);

                if (name is not { Length: > 0 }) continue;

                if (!latest.TryGetValue(name, out var seen) || purchase.At > seen)
                    latest[name] = purchase.At;
            }

            // Cargo is bought at a commodity terminal, not a kiosk, so it never
            // reaches Purchases - and a shopping line naming an ore or a good
            // could not be crossed off however many SCU of it you carried home.
            foreach (var trade in session.Trades)
            {
                if (trade.IsSell) continue;

                var name = CommodityName(trade.ResourceId);
                if (name is not { Length: > 0 }) continue;

                if (!latest.TryGetValue(name, out var seen) || trade.At > seen)
                    latest[name] = trade.At;
            }
        }

        return latest;
    }

    /// <summary>
    /// Every item class this install has been charged for, with what the game
    /// quoted per unit.
    /// </summary>
    /// <remarks>
    /// <para>
    /// First-party and exact: the price comes off the kiosk line the game wrote,
    /// so unlike a crowd-sourced table it cannot be wrong about whether the thing
    /// is sold at all. Its weakness is the opposite one - it only ever covers
    /// what this player personally bought, which is a floor and nothing more.
    /// </para>
    /// <para>
    /// Per unit, not per line. The logged price is the whole transaction, so a
    /// stack of 41 MedPens reads as 10,865 rather than 265, and taking it as a
    /// unit price puts an item forty times over its worth. The median across
    /// purchases absorbs a one-off discount without being dragged by it.
    /// </para>
    /// </remarks>
    public IReadOnlyDictionary<string, ReceiptPrice> Receipts()
    {
        var byClass = new Dictionary<string, List<PurchaseRecord>>(StringComparer.OrdinalIgnoreCase);

        foreach (var session in Counted(WipeScope.Money))
        {
            foreach (var purchase in session.Purchases)
            {
                if (!purchase.Confirmed || purchase.Item is not { Length: > 0 } item)
                    continue;

                if (!byClass.TryGetValue(item, out var list))
                    byClass[item] = list = [];

                list.Add(purchase);
            }
        }

        var result = new Dictionary<string, ReceiptPrice>(StringComparer.OrdinalIgnoreCase);

        foreach (var (item, records) in byClass)
        {
            var units = records.Select(r => r.UnitPrice).Where(p => p > 0).Order().ToArray();
            if (units.Length == 0)
                continue;

            var middle = units.Length / 2;

            result[item] = new ReceiptPrice(
                units.Length % 2 == 1 ? units[middle] : (units[middle - 1] + units[middle]) / 2,
                records.Count,
                records.Max(r => r.At),
                records.MaxBy(r => r.At)!.Shop);
        }

        return result;
    }

    /// <summary>
    /// Every money movement, newest first, with a running net.
    /// </summary>
    /// <remarks>
    /// Item purchases and commodity trades are the only transactions the logs
    /// record. There is no wallet event, so this is a movement ledger rather than
    /// a balance: it says what went out and came in, not what is left.
    /// </remarks>
    public IReadOnlyList<LedgerEntry> Ledger(int days = 0)
    {
        var sessions = Counted(WipeScope.Money);

        if (days > 0)
        {
            var cutoff = DateTimeOffset.UtcNow.AddDays(-days);
            sessions = [.. sessions.Where(s => s.StartedAt >= cutoff)];
        }

        // Item is the engine class behind an "Item bought" row, so the page can
        // open the item's Reference card from the ledger as it does from every
        // other table; What stays the display name the row reads as.
        var movements = new List<(DateTimeOffset At, string Kind, string What, string Where, string Shop, decimal Amount, int Quantity, bool Confirmed, string? Item)>();

        foreach (var session in sessions)
        {
            foreach (var purchase in session.Purchases)
            {
                movements.Add((purchase.At, "Item bought", ItemName(purchase.Item),
                    PlaceAt(session, purchase.At), ShopLabel(purchase.Shop),
                    -purchase.Total, purchase.Quantity, purchase.Confirmed, purchase.Item));
            }

            foreach (var payout in session.Payouts)
            {
                // The only income in the ledger that is not a sale. Titles keep
                // the game's own wording but lose StarStrings' annotations -
                // "[150 Rep]" on a money row is noise, and the rep it names is
                // not what was paid.
                var what = ContractTags.Clean(payout.Contract) is { Length: > 0 } title
                    ? title
                    : "Contract payout";

                movements.Add((payout.At, "Contract paid", what,
                    PlaceAt(session, payout.At), string.Empty,
                    payout.Amount, 0,

                    // The game stated the sum outright; nothing needs confirming.
                    true, null));
            }

            foreach (var trade in session.Trades)
            {
                // "Waste · 304 SCU" with the community dataset, "304 SCU" without.
                var what = CommodityName(trade.ResourceId) is { } commodity
                    ? $"{commodity} · {trade.Quantity} SCU"
                    : $"{trade.Quantity} SCU";

                movements.Add((
                    trade.At,
                    trade.IsSell ? "Cargo sold" : "Cargo bought",
                    what,
                    PlaceAt(session, trade.At),
                    ShopLabel(trade.Shop),
                    trade.IsSell ? trade.Amount : -trade.Amount,
                    trade.Quantity,

                    // Commodity trades carry no server confirmation.
                    false, null));
            }
        }

        // Running total is computed oldest-first, then the list is reversed so the
        // newest movement leads.
        var ordered = movements.OrderBy(m => m.At).ToList();
        var entries = new List<LedgerEntry>(ordered.Count);
        decimal running = 0;

        foreach (var m in ordered)
        {
            running += m.Amount;
            entries.Add(new LedgerEntry(
                m.At, m.Kind, m.What, m.Where, m.Shop, m.Amount, m.Quantity, m.Confirmed, running, m.Item));
        }

        entries.Reverse();
        return entries;
    }

    /// <summary>
    /// Where the player was at a given moment in a session.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Transactions name a kiosk, not a place, and the cargo terminals all share
    /// one id - <c>SCShop_Admin_lt_base_g</c> - so a ledger built on shop names
    /// reads "Admin lt base g" for every sale ever made. The player's position is
    /// recoverable anyway: arrivals and quantum jumps are both logged with
    /// timestamps, so the last one before the transaction says where it happened.
    /// </para>
    /// <para>
    /// Jumps count as well as arrivals because a sale can follow a jump before
    /// anything asks for a location inventory. Whichever signal is more recent
    /// wins. Both lists are already in order, so this walks backwards and stops
    /// at the first hit.
    /// </para>
    /// </remarks>
    private static string PlaceAt(SessionSummary session, DateTimeOffset at) =>
        PlaceRefAt(session, at).Name;

    /// <summary>
    /// The same back-track as <see cref="PlaceAt"/>, keeping the engine id.
    /// </summary>
    /// <remarks>
    /// The map draws its nodes from engine ids, so a receipt carrying only a
    /// display name cannot be placed on one exactly. Carrying the id through
    /// costs nothing and makes the join certain.
    /// </remarks>
    private static (string Id, string Name) PlaceRefAt(SessionSummary session, DateTimeOffset at)
    {
        DateTimeOffset? bestAt = null;
        string? bestId = null;
        string? best = null;

        for (var i = session.Locations.Count - 1; i >= 0; i--)
        {
            if (session.Locations[i].At <= at)
            {
                bestAt = session.Locations[i].At;
                bestId = session.Locations[i].RawId;
                best = session.Locations[i].DisplayName;
                break;
            }
        }

        for (var i = session.Jumps.Count - 1; i >= 0; i--)
        {
            var jump = session.Jumps[i];
            if (jump.At > at)
                continue;

            if (bestAt is null || jump.At > bestAt)
            {
                bestId = jump.ToId;
                best = jump.ToName;
            }

            break;
        }

        return (bestId ?? string.Empty, best ?? "Unknown");
    }

    /// <summary>
    /// Every place in the game, with how many times each has been visited.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Visit history alone draws a map of nowhere-else: the places already seen,
    /// floating with no context. The game's own localisation table names roughly
    /// 1,300 locations, and running each id back through the resolver puts a
    /// system, body and kind on it, which is everything the map needs to lay one
    /// out. Places never visited come back with zero visits so the UI can dim
    /// them or hide them behind a toggle.
    /// </para>
    /// <para>
    /// Only places the resolver can put a real category on are added. The table
    /// is mostly interiors - <c>Pyro1_L2_03_Entrance</c> and its 800-odd
    /// siblings are elevator landings inside one building, and drawing them
    /// buries the 240 places that are actually somewhere you fly to. A handful
    /// of keys hold marketing copy rather than a name, so anything with a line
    /// break or a paragraph's worth of text is skipped as well.
    /// </para>
    /// <para>
    /// Visited places are never dropped, whatever their id looks like. Somewhere
    /// the player has actually stood earns its dot.
    /// </para>
    /// </remarks>
    public IReadOnlyList<PlaceTotal> Atlas()
    {
        // Everything the atlas is made of: the stored sessions, the wipe line
        // that decides which of them count, and the names the resolver reads.
        // Terminals asks for it on every lookup, and the map's services resolve
        // every known terminal, so recomputing it each time cost the map a
        // 25-second wait before it drew anything.
        var revision = _store.Revision;
        var wipe = Wipe;
        var names = Names;

        if (_atlas is { } cached && cached.Revision == revision
            && Equals(cached.Wipe, wipe) && ReferenceEquals(cached.Names, names))
            return cached.Places;

        var places = BuildAtlas();
        _atlas = new AtlasSnapshot(revision, wipe, names, places);
        return places;
    }

    /// <summary>One computed atlas and what it was computed from.</summary>
    /// <remarks>A class, so swapping it in is one reference write another request cannot see half of.</remarks>
    private sealed record AtlasSnapshot(
        long Revision, Wipe? Wipe, GameNames Names, IReadOnlyList<PlaceTotal> Places);

    private AtlasSnapshot? _atlas;

    private IReadOnlyList<PlaceTotal> BuildAtlas()
    {
        var visited = Stats().Locations.ToDictionary(p => p.RawId, StringComparer.OrdinalIgnoreCase);
        var atlas = new List<PlaceTotal>(visited.Values);

        foreach (var id in Names.PlaceIds)
        {
            if (visited.ContainsKey(id))
                continue;

            var place = LocationResolver.Resolve(id);

            if (!place.IsResolved || place.System is null || place.Kind == LocationKind.Unknown)
                continue;

            if (place.DisplayName.Length > 44 || place.DisplayName.Contains('\\'))
                continue;

            atlas.Add(new PlaceTotal(
                id, place.DisplayName, place.System, place.Body, place.Kind.ToString(), 0));
        }

        return atlas;
    }

    private TerminalPlaces? _terminalPlaces;

    /// <summary>
    /// Terminal-name to map-place lookup, built from the atlas on first use.
    /// </summary>
    /// <remarks>
    /// Held here because the atlas is here: every caller that needs the join -
    /// the price shading, the flight plan, the trade advisor - then agrees with
    /// every other one, which is the whole point of doing it in a single place.
    /// Rebuilt when the atlas grows, since a place first visited today is a
    /// place a terminal can now be matched to.
    /// </remarks>
    public TerminalPlaces Terminals
    {
        get
        {
            var atlas = Atlas();

            if (_terminalPlaces is null || _terminalCount != atlas.Count)
            {
                _terminalPlaces = new TerminalPlaces(atlas);
                _terminalCount = atlas.Count;
            }

            return _terminalPlaces;
        }
    }

    private int _terminalCount = -1;

    /// <summary>The vendor's brand name where the game publishes one.</summary>
    /// <remarks>
    /// Commodity kiosks, food carts and stalls have no brand, so they get a plain
    /// description from <see cref="ShopNames"/> instead of the mangled id. Public
    /// because the live feed writes the shop into its sentences when they are
    /// stored, as the id, and puts the name in when they are served.
    /// </remarks>
    public string ShopLabel(string shop) =>
        Names.Shop(shop) ?? ShopNames.Describe(shop) ?? shop;

    /// <summary>
    /// Cargo trades, newest first, with unit price worked out.
    /// </summary>
    /// <remarks>
    /// <para>
    /// What was in the boxes is not recoverable. The log names a commodity only
    /// by <c>resourceGUID</c> - <c>b999ef65-35be-45bf-908a-5eac6e06ba12</c> for a
    /// 320 SCU sale - and never repeats that id anywhere a name is attached.
    /// </para>
    /// <para>
    /// The DataCore was the obvious place to look and it is a dead end. All four
    /// ids traded across the backups were searched through the whole 330 MB of
    /// <c>Game2.dcb</c> - as text, and as bytes in both guid orderings - and none
    /// of them appears. The file does hold the commodity catalogue
    /// (<c>records/entities/commodities/minerals/dolivine.xml</c> and friends)
    /// and 24,442 guid strings, so the ids in the log belong to some other
    /// numbering: most likely the shop inventory tables, which ship encrypted.
    /// </para>
    /// <para>
    /// Volume, price, unit price and place are all present and exact, so the view
    /// reports those and stays quiet about the cargo itself.
    /// </para>
    /// </remarks>
    public IReadOnlyList<TradeRecord> Trades(int days = 0)
    {
        var sessions = Counted(WipeScope.Money);

        if (days > 0)
        {
            var cutoff = DateTimeOffset.UtcNow.AddDays(-days);
            sessions = [.. sessions.Where(s => s.StartedAt >= cutoff)];
        }

        return [.. sessions
            .SelectMany(s => s.Trades.Select(t =>
            {
                var place = PlaceRefAt(s, t.At);

                return new TradeRecord(
                    t.At,
                    t.IsSell,
                    place.Name,
                    place.Id,
                    t.Quantity,
                    t.Amount,
                    t.Quantity > 0 ? t.Amount / t.Quantity : 0,
                    t.Mode,
                    CommodityName(t.ResourceId),
                    t.ResourceId);
            }))
            .OrderByDescending(t => t.At)];
    }

    /// <summary>
    /// The handle this install last played under, or null when no session names one.
    /// </summary>
    /// <remarks>
    /// The newest rather than the most frequent: a pilot who renamed wants the
    /// name they answer to now, and the older one is still in the logs for
    /// <see cref="Wingmen"/> to keep out of their own friends list.
    /// </remarks>
    public string? Handle() =>
        Counted(WipeScope.History)
            .OrderByDescending(s => s.StartedAt)
            .Select(s => s.Handle)
            .FirstOrDefault(h => !string.IsNullOrWhiteSpace(h));

    /// <summary>Cargo trades whose own timestamp falls inside the last <paramref name="days"/> days.</summary>
    /// <remarks>
    /// <see cref="Trades(int)"/> takes its window off <see cref="SessionSummary.StartedAt"/>,
    /// which is the right filter for "sessions from this week" and the wrong one
    /// for "trades from this week": a session that began eight days ago and ran
    /// past midnight is dropped whole, taking trades made well inside the window
    /// with it. So fetch two days wider than asked and filter on the trade.
    ///
    /// Two rather than one because a single day only covers a session shorter
    /// than 24 hours, and this is a filter over summaries already in memory - the
    /// wider fetch costs nothing, while the narrower one loses rows in silence.
    /// </remarks>
    public IReadOnlyList<TradeRecord> TradesWithin(int days)
    {
        if (days <= 0)
            return Trades(0);

        var cutoff = DateTimeOffset.UtcNow.AddDays(-days);
        return [.. Trades(days + 2).Where(t => t.At >= cutoff)];
    }

    public IReadOnlyList<SessionSummary> Sessions() => Counted(WipeScope.History);

    /// <summary>
    /// Every stored session, wipe or no wipe - for questions a wipe does not
    /// change the answer to, such as which counter a kiosk frame was taken at.
    /// This install's wipe hides everything before 8 Oct 2026, its only kiosk
    /// frames among it.
    /// </summary>
    public IReadOnlyList<SessionSummary> EverySession() => _store.All();

    public SessionSummary? Session(string id) => _store.Get(id);

    /// <summary>
    /// When each item class was first seen in the player's inventories, newest
    /// first, with the place back-tracked the same way trades are.
    /// </summary>
    /// <remarks>
    /// Deduplicated across the whole history: a class that has ever been seen
    /// before is not news again. The source event is a listing rather than a
    /// transfer, so this is an acquisition <i>signal</i> — first sighting is
    /// roughly when the item entered the player's life, whether looted, bought
    /// or received — and the view says so.
    /// </remarks>
    /// <summary>
    /// Every contract seen, newest first, with the objective progress the game
    /// pushed for it. Contracts are keyed per session, so the same repeatable
    /// mission taken twice is two lines - which is what a logbook wants.
    /// </summary>
    public IReadOnlyList<ContractLine> Contracts(int days = 0)
    {
        var cutoff = days > 0 ? DateTimeOffset.UtcNow.AddDays(-days) : DateTimeOffset.MinValue;
        var events = EventPay.For(GameCommodities.Scenarios);
        var reputation = GameCommodities.Reputation;

        return
        [
            .. Counted(WipeScope.History)
                .SelectMany(s => s.Contracts)
                .Where(c => c.FirstSeen >= cutoff)
                .OrderByDescending(c => c.FirstSeen)
                .Select(c =>
                {
                    // Once: the split runs three regexes over the title, and
                    // asking it for the pickup and then for the delivery ran
                    // all of them twice for every row of every request.
                    var route = HaulingContract.RouteFromTitle(c.Title);

                    return new ContractLine(
                    c.FirstSeen,

                    // The annotations come off the name and become fields: a
                    // contract should still read as its own title.
                    ContractTags.Clean(c.Name),
                    IssuerOf(c),
                    c.Type,
                    c.System,
                    c.Difficulty,
                    c.Outcome.ToString(),
                    c.Steps,
                    c.StepsDone,
                    c.TimeToComplete?.TotalMinutes,
                    ContractPay.Rep(c, reputation),
                    ContractPay.Blueprint(c, reputation),
                    HaulingContract.IsHauling(c.Raw),
                    route?.Pickup,
                    route?.Delivery,
                    HaulingContract.FromArchetype(c.Raw)?.Commodity,
                    c.Pickups,
                    c.PickupsDone,
                    c.Deliveries,
                    c.DeliveriesDone,
                    events.Pay(c.Raw)?.Points,
                    events.Pay(c.Raw)?.Event,
                    events.Pay(c.Raw)?.Tracks,
                    ContractPay.RepSource(c, reputation),
                    ContractPay.BlueprintChance(c, reputation),
                    c.DefinitionId,
                    c.Raw);
                })
        ];
    }

    /// <summary>
    /// Every contract record in the history the wipe leaves counted, for the
    /// event journals to total. Unsorted and unshaped: the totals want the
    /// mission ids and outcomes, not the logbook lines.
    /// </summary>
    public IEnumerable<ContractRecord> ContractRecords() =>
        Counted(WipeScope.History).SelectMany(s => s.Contracts).Select(Issued);

    private ContractorNames? _contractors;

    /// <summary>
    /// Who the game says offers a contract, else the first word of its id.
    /// Resolved when served rather than stored, so every session already
    /// summarised reads the same without the logs being read again.
    /// </summary>
    public string IssuerOf(ContractRecord contract)
    {
        var rep = GameCommodities.Reputation;
        var names = _contractors;
        if (names is null || !names.IsFor(rep))
            _contractors = names = ContractorNames.From(rep);
        return names.IssuerOf(contract);
    }

    /// <summary>The record with <see cref="IssuerOf"/> as its issuer.</summary>
    public ContractRecord Issued(ContractRecord contract) =>
        IssuerOf(contract) is var issuer && !string.Equals(issuer, contract.Issuer, StringComparison.Ordinal)
            ? contract with { Issuer = issuer } : contract;

    /// <summary>
    /// Work done per faction, most first.
    /// </summary>
    /// <remarks>
    /// The honest answer to "how is my standing with these people": every
    /// contract of theirs this install has taken, how many were finished, and
    /// when. Reputation itself is never logged - the client opens a channel to
    /// a reputation service and the numbers stay on the far side of it - so what
    /// can be counted is the work, and the rep shown beside it is what the
    /// installed game says each finished contract pays.
    /// </remarks>
    public IReadOnlyList<Standing> Standings(int days = 0)
    {
        var cutoff = days > 0 ? DateTimeOffset.UtcNow.AddDays(-days) : DateTimeOffset.MinValue;
        var reputation = GameCommodities.Reputation;

        return
        [
            .. Counted(WipeScope.History)
                .SelectMany(s => s.Contracts)
                .Select(Issued)
                .Where(c => c.FirstSeen >= cutoff && !string.IsNullOrWhiteSpace(c.Issuer))
                .GroupBy(c => ContractTags.IssuerKey(c.Issuer))
                .Select(g =>
                {
                    // Finished ones only: reputation moves when a contract is
                    // handed in, and an abandoned haul paid nothing.
                    var rep = g.Where(c => c.Outcome == ContractOutcome.Completed)
                        .Select(c => (Rep: ContractPay.Rep(c, reputation), Source: ContractPay.RepSource(c, reputation)))
                        .Where(r => r.Rep is not null)
                        .ToList();

                    return new Standing(
                        // The fullest spelling the logs used, so a row reads as
                        // "Bounty Hunters Guild" rather than "BHG".
                        g.Select(c => c.Issuer)
                            .OrderByDescending(name => name.Length)
                            .First(),
                        g.Count(),
                        g.Count(c => c.Outcome == ContractOutcome.Completed),
                        g.Count(c => c.Outcome == ContractOutcome.Abandoned),
                        g.Count(c => c.Outcome == ContractOutcome.Failed),
                        g.Min(c => c.FirstSeen),
                        g.Max(c => c.FirstSeen),
                        rep.Sum(r => r.Rep!.Value),
                        rep.Count,
                        rep.Count(r => r.Source == ContractPay.Tag));
                })
                .OrderByDescending(s => s.Completed)
                .ThenByDescending(s => s.Contracts)
        ];
    }

    /// <summary>
    /// What the logs are still carrying, and when each thing last arrived.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Read from stored sessions rather than from the parser, which matters
    /// more than it sounds: a scan skips every unchanged backup, so parser
    /// counters describe whatever happened to be re-read rather than the
    /// install. Summaries are the whole history, and they are what the pages
    /// draw from - so this answers "is the app still seeing this", which is the
    /// question, rather than "did the parser match something just now".
    /// </para>
    /// <para>
    /// Deliberately unscoped by wipe. A wipe ends an account, not the client's
    /// willingness to log a thing, and drawing the line here would make a
    /// removed event and a fresh start look identical.
    /// </para>
    /// </remarks>
    public IReadOnlyList<SignalHealth> Signals()
    {
        var sessions = _store.All();

        SignalHealth Count(
            string name, string group, Func<SessionSummary, int> howMany, string? note = null)
        {
            var seen = sessions.Where(s => howMany(s) > 0).ToList();

            return new SignalHealth(
                name, group,
                sessions.Sum(howMany),
                seen.Count,
                seen.Count > 0 ? seen.Max(s => s.StartedAt) : null,
                note);
        }

        return
        [
            Count("Sessions", "Flight", _ => 1),
            Count("Places visited", "Flight", s => s.Locations.Count),
            Count("Ships flown", "Flight", s => s.Ships.Count),
            Count("Quantum jumps", "Flight", s => s.Jumps.Count),
            Count("Contracts", "Flight", s => s.Contracts.Count),
            Count("Party mentions", "Flight", s => s.PartyNotes.Count,
                "Only fires when somebody joins or drops while you are grouped."),

            Count("Item purchases", "Economy", s => s.Purchases.Count),
            Count("Commodity sales", "Economy", s => s.Trades.Count(t => t.IsSell)),
            Count("Commodity purchases", "Economy", s => s.Trades.Count(t => !t.IsSell)),

            Count("Loadout attachments", "Gear", s => s.Loadout.Count),
            Count("Stash listings", "Gear", s => s.Stash.Count),
            Count("Items first seen", "Gear", s => s.Pickups.Count),
            Count("Blueprints", "Gear", s => s.Blueprints.Count),

            Count("Beds used", "Casualties", s => s.MedicalBeds.Count),
            Count("Incapacitations", "Casualties", s => s.Incapacitations),
            Count("Deaths", "Casualties", s => s.Deaths,
                "Inferred from corpse item-recovery bursts: 4.9 and 4.10 log no death event."),
            Count("Kills", "Casualties", s => s.Kills,
                "Not logged at all since 4.9. The parser is written and dormant, "
                + "and this fills in by itself if CIG restore the events."),
        ];
    }

    /// <summary>
    /// Everyone the party channel has named, most-flown-with first.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Ranked by sessions rather than by notifications, because a notification
    /// count measures somebody's connection quality more than your time
    /// together: one player who dropped and rejoined nine times in an evening
    /// would otherwise outrank nine people who each flew a whole night with you.
    /// </para>
    /// <para>
    /// Your own handles are dropped. You appear in your own logs whenever party
    /// lead passes to you, and a list of the people you fly with should not have
    /// you at the top of it.
    /// </para>
    /// <para>
    /// Scoped to <see cref="WipeScope.History"/>: who you flew with is play
    /// history, and a wipe takes an account's possessions rather than the memory
    /// of an evening.
    /// </para>
    /// </remarks>
    public IReadOnlyList<Wingman> Wingmen(int days = 0)
    {
        var cutoff = days > 0 ? DateTimeOffset.UtcNow.AddDays(-days) : DateTimeOffset.MinValue;
        var sessions = Counted(WipeScope.History);

        // Every handle this install has played under, so a rename does not put
        // an older self in the list beside your friends.
        var mine = sessions
            .Select(s => s.Handle)
            .Where(h => !string.IsNullOrWhiteSpace(h))
            .ToHashSet(StringComparer.OrdinalIgnoreCase)!;

        return
        [
            .. sessions
                .SelectMany(s => s.PartyNotes.Select(note => (Session: s.Id, Note: note)))
                .Where(x => x.Note.Handle is not null
                            && x.Note.At >= cutoff
                            && !mine.Contains(x.Note.Handle))
                .GroupBy(x => x.Note.Handle!, StringComparer.OrdinalIgnoreCase)
                .Select(g => new Wingman(
                    // The most recent spelling: handles are grouped without
                    // regard to case, and the newest is likeliest to be how they
                    // write it now.
                    g.OrderByDescending(x => x.Note.At).First().Note.Handle!,
                    g.Select(x => x.Session).Distinct().Count(),
                    g.Count(x => x.Note.Moment == PartyMoment.Connected),
                    g.Count(x => x.Note.Moment == PartyMoment.Disconnected),
                    g.Count(x => x.Note.Moment == PartyMoment.BecameLeader),
                    g.Min(x => x.Note.At),
                    g.Max(x => x.Note.At),
                    g.Count(x => x.Note.Moment == PartyMoment.Joined),
                    g.Count(x => x.Note.Moment == PartyMoment.Left)))
                .OrderByDescending(w => w.Sessions)
                .ThenByDescending(w => w.Connected)
                .ThenBy(w => w.Handle, StringComparer.OrdinalIgnoreCase)
        ];
    }

    /// <summary>
    /// Every shard this install has been placed on, most recently joined first.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Unscoped by the wipe line on purpose. A wipe resets the character, not
    /// the servers, and the point of the page is remembering which ones were
    /// worth avoiding - a memory that should survive a fresh start.
    /// </para>
    /// <para>
    /// "Current" is relative to the newest deployment in the joins themselves.
    /// The moment a join on a newer deployment lands, every shard from the older
    /// one flips to history in the same read - which is the truth, since the
    /// old ones stopped existing when the new ones started.
    /// </para>
    /// </remarks>
    /// <param name="live">
    /// The session being played, when there is one. The store holds the copy of
    /// Game.log it summarised at the last scan; a shard joined since then is
    /// nowhere in it, and the page would say "on now" about a row that does not
    /// exist. The live summary replaces the stored copy of the same file, and
    /// its open stay is marked <see cref="ShardLeave.Open"/> rather than left
    /// reading as a log that ended.
    /// </param>
    public IReadOnlyList<ShardRecord> Shards(SessionSummary? live = null)
    {
        if (live is null)
            return Aggregate(_store.All());

        var open = live.CurrentShard is null || live.Shards.Count == 0 ? null : live.Shards[^1];
        var merged = live.Shards
            .Select(stay => ReferenceEquals(stay, open) ? stay with { Ending = ShardLeave.Open } : stay)
            .ToList();

        // Replace the stored copy of this same session, not everything under
        // the file's name: after a restart the store holds the finished session
        // under "Game" while the live builder is a fresh one for the new file,
        // and dropping the former would lose an evening until the next scan.
        return Aggregate([.. _store.All().Where(s => !(s.Id == live.Id && s.StartedAt == live.StartedAt)), live with { Shards = merged }]);
    }

    /// <summary>
    /// How many times this install had been placed on a shard before the
    /// session being played, which is what "you have been here before" means on the
    /// Now page.
    /// </summary>
    /// <remarks>
    /// The live Game.log is summarised into the store like any other file, so
    /// without the exclusion the current stay would count itself and the first
    /// visit anywhere would read as the second.
    /// </remarks>
    public int ShardVisitsBefore(string shard, SessionSummary live) =>
        _store.All()
            // The same session, not the same file name - see Shards(live).
            .Where(s => !(s.Id == live.Id && s.StartedAt == live.StartedAt))
            .Sum(s => s.Shards.Count(stay => stay.Shard == shard));

    private static IReadOnlyList<ShardRecord> Aggregate(IReadOnlyList<SessionSummary> sessions)
    {
        var stays = sessions
            .SelectMany(s => s.Shards.Select(stay => (Session: s.Id, Stay: stay, Places: s.Locations)))
            .Where(x => ShardName.TryParse(x.Stay.Shard, out _))
            .ToList();

        if (stays.Count == 0)
            return [];

        // Newest by the time it was first joined rather than by number: the
        // ids climb over time on this install, but nothing says they must.
        var newest = stays
            .GroupBy(x => ShardName.DeploymentOf(x.Stay.Shard)!)
            .OrderByDescending(g => g.Max(x => x.Stay.JoinedAt))
            .First().Key;

        return
        [
            .. stays
                .GroupBy(x => x.Stay.Shard, StringComparer.Ordinal)
                .Select(g =>
                {
                    ShardName.TryParse(g.Key, out var name);
                    var last = g.OrderByDescending(x => x.Stay.JoinedAt).First();

                    return new ShardRecord(
                        g.Key,
                        name!.Region,
                        name.RegionCode,
                        name.Deployment,
                        name.Number,
                        name.Deployment == newest,
                        g.Count(),
                        g.Select(x => x.Session).Distinct().Count(),
                        TimeSpan.FromTicks(g.Sum(x => x.Stay.Duration.Ticks)),
                        g.Min(x => x.Stay.JoinedAt),
                        last.Stay.LeftAt,
                        g.GroupBy(x => x.Stay.Ending.ToString())
                            .ToDictionary(e => e.Key, e => e.Count(), StringComparer.Ordinal),
                        last.Stay.Ending,
                        last.Session,
                        PlacesOn(g.Select(x => (x.Stay, x.Places))),
                        last.Stay.Duration);
                })
                .OrderByDescending(r => r.Last)
        ];
    }

    /// <summary>
    /// Arrivals inside the stays, tallied by place, newest first, and named by the most recent
    /// spelling - a place is renamed by the resolver now and then, and the
    /// newest is likeliest to be how the map labels it today.
    /// </summary>
    private static IReadOnlyList<ShardPlace> PlacesOn(
        IEnumerable<(ShardStay Stay, IReadOnlyList<LocationVisit> Places)> stays) =>
        [.. stays
            .SelectMany(x => x.Places.Where(p => p.At >= x.Stay.JoinedAt && p.At <= x.Stay.LeftAt))
            .Where(p => p.Kind != LocationKind.Unknown && !string.IsNullOrWhiteSpace(p.DisplayName))
            .GroupBy(p => p.RawId, StringComparer.Ordinal)
            .Select(g =>
            {
                var newest = g.OrderByDescending(p => p.At).First();
                return new ShardPlace(newest.DisplayName, newest.System, g.Count(), newest.At);
            })
            .OrderByDescending(p => p.Last)
            .ThenBy(p => p.Name, StringComparer.OrdinalIgnoreCase)];

    /// <summary>
    /// Blueprints the player has been given, earliest sighting first. The game
    /// announces them once and never mentions them again, so this is the whole
    /// record of what can be crafted.
    /// </summary>
    /// <summary>
    /// The ships you and other people were aboard together.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Built from the ship comms channels, which are the only lines that put a
    /// person inside a vehicle. A pairing is recorded when the reader and
    /// somebody else were both in the same channel: either they boarded a ship
    /// while the reader was in it, or the reader boarded one they own.
    /// </para>
    /// <para>
    /// A floor, like everything else here. The reader sees only channels they
    /// were in themselves, boarding is not flying, and nothing records how long
    /// anybody stayed - so this answers "we were both in this ship" and refuses
    /// the question it looks like it answers, which is how much you flew
    /// together.
    /// </para>
    /// </remarks>
    public IReadOnlyList<SharedShip> SharedShips(int days = 0)
    {
        var cutoff = days > 0 ? DateTimeOffset.UtcNow.AddDays(-days) : DateTimeOffset.MinValue;
        var sessions = Counted(WipeScope.History);

        var mine = sessions
            .Select(s => s.Handle)
            .Where(h => !string.IsNullOrWhiteSpace(h))
            .ToHashSet(StringComparer.OrdinalIgnoreCase)!;

        var pairings = new List<(string Handle, string Ship, string Owner, DateTimeOffset At)>();

        foreach (var note in sessions.SelectMany(s => s.ChannelNotes).Where(n => n.At >= cutoff))
        {
            switch (note.Moment)
            {
                // Somebody came aboard a channel the reader was already in.
                case ChannelMoment.TheyBoarded when note.Handle is { } who && !mine.Contains(who):
                    pairings.Add((who, note.Ship, note.Owner, note.At));
                    break;

                // The reader boarded a ship somebody else owns. Their name is on
                // the berth even when no arrival line ever named them.
                case ChannelMoment.YouBoarded when !mine.Contains(note.Owner):
                    pairings.Add((note.Owner, note.Ship, note.Owner, note.At));
                    break;
            }
        }

        return
        [
            .. pairings
                // One key rather than a tuple comparer: handles and ship names
                // are both matched without regard to case, and the newest
                // spelling of each is taken from the group below.
                .GroupBy(p => $"{p.Handle}|{p.Ship}|{p.Owner}".ToLowerInvariant())
                .Select(g => new SharedShip(
                    g.OrderByDescending(p => p.At).First().Handle,
                    g.OrderByDescending(p => p.At).First().Ship,
                    g.OrderByDescending(p => p.At).First().Owner,
                    g.Count(),
                    g.Min(p => p.At),
                    g.Max(p => p.At)))
                .OrderByDescending(s => s.Times)
                .ThenByDescending(s => s.Last)
        ];
    }

    /// <summary>Every refinery order the game said had completed, oldest first.</summary>
    /// <remarks>
    /// Counted with the inventory, because a refinery holds goods: a wipe that
    /// empties stashes empties its queue too.
    /// </remarks>
    public IReadOnlyList<RefineryCompletion> RefineryCompletions() =>
        [.. Counted(WipeScope.Inventory).SelectMany(s => s.RefineryCompletions).OrderBy(c => c.At)];

    /// <remarks>
    /// The logs' word, corrected by the pilot's own. A log only knows what it
    /// saw, and a pilot whose older logs are gone - Windows reinstalled, the
    /// game moved to a new drive - holds blueprints no log here can name. So a
    /// blueprint marked by hand joins the list, and one the log named but the
    /// pilot says they do not have leaves it. A hand-marked one obeys the wipe
    /// line like any other: it is dated when it was marked.
    /// </remarks>
    public IReadOnlyList<BlueprintReceipt> Blueprints()
    {
        var claims = _store.BlueprintClaims();
        var setAside = claims.Where(c => !c.Owned).Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

        var received = ReceivedBlueprints().Where(b => !setAside.Contains(b.Name)).ToList();

        var since = WipedAt is { } wiped && Wipe!.Scope.HasFlag(WipeScope.Inventory) ? wiped : DateTimeOffset.MinValue;

        foreach (var claim in claims.Where(c => c.Owned && c.At >= since))
            if (!received.Any(r => r.Name.Equals(claim.Name, StringComparison.OrdinalIgnoreCase)))
                received.Add(new BlueprintReceipt(claim.At, claim.Name));

        return [.. received.OrderBy(b => b.At)];
    }

    /// <summary>What the logs alone say was received, before any correction by hand.</summary>
    private IReadOnlyList<BlueprintReceipt> ReceivedBlueprints() =>
    [
        .. Counted(WipeScope.Inventory)
            .SelectMany(s => s.Blueprints)
            .GroupBy(b => b.Name, StringComparer.OrdinalIgnoreCase)
            .Select(g => new BlueprintReceipt(g.Min(b => b.At), g.Key))
            .OrderBy(b => b.At)
    ];

    /// <summary>The names of blueprints the pilot marked as theirs by hand.</summary>
    public IReadOnlySet<string> BlueprintsMarkedByHand() =>
        _store.BlueprintClaims().Where(c => c.Owned).Select(c => c.Name).ToHashSet(StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a received blueprint is the recipe of that name. The toast names
    /// a blueprint loosely ("Defiant"), the catalogue names its output fully
    /// ("Defiant Ballistic Repeater"), so it is a contains either way round.
    /// </summary>
    public static bool BlueprintIs(string output, string received) =>
        output.Contains(received, StringComparison.OrdinalIgnoreCase)
        || received.Contains(output, StringComparison.OrdinalIgnoreCase);

    /// <summary>Every recipe's output, from the install or else the download; empty with neither.</summary>
    private IReadOnlyCollection<string> BlueprintOutputs() =>
        GameCommodities.Blueprints.Count > 0
            ? [.. GameCommodities.Blueprints.Select(b => b.Output)]
            : [.. Community.Blueprints.Select(b => b.Output)];

    /// <summary>The blueprints held, by recipe output: which receipt each came from.</summary>
    public IReadOnlyDictionary<string, BlueprintReceipt> BlueprintsHeld()
    {
        var outputs = BlueprintOutputs();
        var held = new Dictionary<string, BlueprintReceipt>(StringComparer.OrdinalIgnoreCase);
        foreach (var receipt in Blueprints())
            foreach (var output in BlueprintsNamed(receipt.Name, outputs))
                held.TryAdd(output, receipt);
        return held;
    }

    /// <summary>
    /// The recipes one toast stands for (1.4.72). A toast that carries a whole
    /// recipe name means that recipe, the longest if several fit; only one
    /// that is shorter than any recipe is matched loosely.
    /// </summary>
    /// <remarks>
    /// Plain containment was wrong three times in sixteen on one install:
    /// "HeatSink" also held the INK shield, and "Antium Helmet Jet" and
    /// "Antium Core Jet" the undyed pieces as well.
    /// </remarks>
    public static IReadOnlyList<string> BlueprintsNamed(string received, IReadOnlyCollection<string> outputs)
    {
        // A text mod dresses the toast: "<EM3>Antium Helmet Jet [H*]</EM3> [H*]".
        var bare = System.Text.RegularExpressions.Regex.Replace(received, @"<[^>]*>|\[[^\]]*\]", " ").Trim();
        if (bare.Length == 0) bare = received;

        var within = outputs.Where(o => HasWords(bare, o.Trim())).ToList();
        if (within.Count > 0)
        {
            var longest = within.Max(o => o.Trim().Length);
            return [.. within.Where(o => o.Trim().Length == longest)];
        }
        return [.. outputs.Where(o => HasWords(o, bare))];
    }

    /// <summary>Whether the words appear in the text as words, not inside another one.</summary>
    private static bool HasWords(string text, string words)
    {
        if (words.Length == 0) return false;
        for (var at = text.IndexOf(words, StringComparison.OrdinalIgnoreCase); at >= 0;
             at = text.IndexOf(words, at + 1, StringComparison.OrdinalIgnoreCase))
        {
            var end = at + words.Length;
            if ((at == 0 || !char.IsLetterOrDigit(text[at - 1])) && (end == text.Length || !char.IsLetterOrDigit(text[end])))
                return true;
        }
        return false;
    }

    /// <summary>Whether a toast stands for this recipe, by the catalogue when there is one to ask.</summary>
    private static bool ToastNames(string received, string output, IReadOnlyCollection<string> outputs) =>
        outputs.Contains(output, StringComparer.OrdinalIgnoreCase)
            ? BlueprintsNamed(received, outputs).Contains(output, StringComparer.OrdinalIgnoreCase)
            : BlueprintIs(output, received);

    /// <summary>The receipt that says this recipe is held, or null.</summary>
    public BlueprintReceipt? BlueprintReceived(string output)
    {
        var outputs = BlueprintOutputs();
        return Blueprints().FirstOrDefault(r => ToastNames(r.Name, output, outputs));
    }

    /// <summary>
    /// The pilot says they do, or do not, hold the blueprint for one recipe.
    /// </summary>
    /// <param name="output">The recipe's output, as the catalogue names it.</param>
    /// <remarks>
    /// "I have it" first takes back any earlier "I do not" for a toast that
    /// names this recipe, and only marks the recipe itself when no log does -
    /// so a blueprint the logs already know keeps the date they give it.
    /// "I do not" forgets a hand mark and sets aside every toast that names the
    /// recipe. Because the toast names loosely, one toast can stand for two
    /// recipes, and setting it aside takes both; that is the same join the
    /// page draws "yours" with, so the page and the list cannot disagree.
    /// </remarks>
    public void SetBlueprintOwned(string output, bool owned, DateTimeOffset at)
    {
        var claims = _store.BlueprintClaims();
        var outputs = BlueprintOutputs();
        var toasts = ReceivedBlueprints().Where(r => ToastNames(r.Name, output, outputs)).ToList();

        if (owned)
        {
            foreach (var claim in claims.Where(c => !c.Owned && ToastNames(c.Name, output, outputs)))
                _store.ClearBlueprintClaim(claim.Name);

            if (toasts.Count == 0)
                _store.SetBlueprintClaim(output, owned: true, at);

            return;
        }

        foreach (var claim in claims.Where(c => c.Owned && ToastNames(c.Name, output, outputs)))
            _store.ClearBlueprintClaim(claim.Name);

        foreach (var toast in toasts)
            _store.SetBlueprintClaim(toast.Name, owned: false, at);
    }

    /// <summary>
    /// What is stored where.
    /// </summary>
    /// <param name="everSeen">
    /// False keeps only the newest listing per place, which is the honest
    /// answer to "what is there now" - removals are never logged, so older
    /// listings would show things taken away long ago. True unions every
    /// listing instead, which is the honest answer to "what have I left
    /// lying around", and matters because a listing is only ever a page: a
    /// glance at one tab of an inventory replaces a full browse and the place
    /// appears to have emptied.
    /// </param>
    public IReadOnlyList<StashLocation> Stash(bool everSeen = false) =>
        StashView(Counted(WipeScope.Inventory), everSeen);

    private List<StashLocation> StashView(IReadOnlyList<SessionSummary> sessions, bool everSeen) =>
    [
        .. sessions
            .SelectMany(s => s.Stash)
            .GroupBy(e => e.LocationId, StringComparer.Ordinal)
            .Select(g =>
            {
                var latest = g.Max(e => e.SeenAt);

                var items = g
                    .Where(e => everSeen || e.SeenAt == latest)
                    .Select(e => (e.ItemClass, e.SeenAt))

                    // Newest sighting wins, so an item's date is when it was
                    // last actually seen rather than whichever row sorted first.
                    .GroupBy(e => e.ItemClass, StringComparer.OrdinalIgnoreCase)
                    .Select(i => i.MaxBy(e => e.SeenAt))
                    .ToList();

                var groups = ItemCategories.Group(
                    items, ItemName, c => GameCommodities.Item(c)?.MicroScu ?? 0);

                return new StashLocation(
                    g.Key,
                    g.First().LocationName,
                    latest,
                    groups.Sum(x => x.Items.Count),
                    groups,
                    groups.Sum(x => x.Items.Sum(i => i.MicroScu)));
            })
            .OrderByDescending(l => l.ItemCount)
    ];

    /// <summary>
    /// Where the player has woken after dying, newest first. Inferred from the
    /// first place seen after each death, since the game logs no respawn point.
    /// </summary>
    /// <summary>
    /// Beds used, newest first, each labelled with which kind it looks like.
    /// </summary>
    /// <remarks>
    /// The game prints one line for every bed - the clinic bed after a fight
    /// and the hab bed you wake up in at login - so the kind is inferred from
    /// what surrounds it and is honest about being a guess. Regen is only set
    /// at a real medical bed, so a "wake" is not evidence of anything.
    /// </remarks>

    public IReadOnlyList<MedicalBedVisit> MedicalBeds(int days = 0)
    {
        var cutoff = days > 0 ? DateTimeOffset.UtcNow.AddDays(-days) : DateTimeOffset.MinValue;

        // Through the same door as every other question: a bed used on an
        // account that has since been wiped is not a hint about this one.
        return
        [
            .. Counted(WipeScope.History)
                .SelectMany(s => s.MedicalBeds)
                .Where(b => b.At >= cutoff)
                .OrderByDescending(b => b.At)
        ];
    }

    public IReadOnlyList<RespawnRecord> Respawns(int days = 0)
    {
        var cutoff = days > 0 ? DateTimeOffset.UtcNow.AddDays(-days) : DateTimeOffset.MinValue;

        return
        [
            .. Counted(WipeScope.History)
                .SelectMany(s => s.Respawns)
                .Where(r => r.At >= cutoff)
                .OrderByDescending(r => r.At)
        ];
    }

    /// <summary>
    /// When each item was seen in the player's inventories, by the name a
    /// person writes and by its class, oldest first.
    /// </summary>
    /// <remarks>
    /// One sighting per item per session: the first time that session's
    /// inventory listings showed it. It is what lets a checklist line say an
    /// item turned up after it was written - looted, bought or given, which
    /// the listing does not tell apart, and a stash that already held one
    /// lists it again when browsed, so a line also learns whether the item
    /// had been seen before it was written.
    /// </remarks>
    public IReadOnlyDictionary<string, IReadOnlyList<DateTimeOffset>> Sighted()
    {
        var byKey = new Dictionary<string, List<DateTimeOffset>>(StringComparer.OrdinalIgnoreCase);

        void Add(string key, DateTimeOffset at)
        {
            if (!byKey.TryGetValue(key, out var list)) byKey[key] = list = [];
            list.Add(at);
        }

        foreach (var session in Counted(WipeScope.Inventory))
            foreach (var pickup in session.Pickups)
            {
                Add(pickup.ItemClass, pickup.At);
                if (ItemName(pickup.ItemClass) is { Length: > 0 } name
                    && !name.Equals(pickup.ItemClass, StringComparison.OrdinalIgnoreCase))
                    Add(name, pickup.At);
            }

        return byKey.ToDictionary(
            k => k.Key,
            k => (IReadOnlyList<DateTimeOffset>)[.. k.Value.Order()],
            StringComparer.OrdinalIgnoreCase);
    }

    public IReadOnlyList<PickupRecord> Pickups(int days = 0)
    {
        var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var firsts = new List<PickupRecord>();

        // Oldest first, so the first sighting wins and later ones are noise.
        foreach (var session in Counted(WipeScope.Inventory).OrderBy(s => s.StartedAt))
        {
            foreach (var pickup in session.Pickups.OrderBy(p => p.At))
            {
                if (!seen.Add(pickup.ItemClass))
                    continue;

                firsts.Add(new PickupRecord(
                    pickup.At,
                    ItemName(pickup.ItemClass),
                    pickup.ItemClass,
                    PlaceAt(session, pickup.At),
                    ItemCategories.Of(pickup.ItemClass)));
            }
        }

        if (days > 0)
        {
            var cutoff = DateTimeOffset.UtcNow.AddDays(-days);
            firsts = [.. firsts.Where(p => p.At >= cutoff)];
        }

        return [.. firsts.OrderByDescending(p => p.At)];
    }

    /// <summary>
    /// The community commodity catalogue joined onto the player's own trades:
    /// every commodity the dataset knows, with this install's volume and
    /// revenue against each. Empty when the dataset is disabled.
    /// </summary>
    /// <summary>
    /// Every commodity known, with this install's own trading record against
    /// each.
    /// </summary>
    /// <remarks>
    /// Two sources answer this, and they answer differently. The community
    /// dataset lists the economy simulation's own facilities; without it the
    /// game install still names every commodity and UEX still knows which
    /// counters it has seen prices at. The second is a floor rather than a
    /// roster, so each entry carries which one it came from and the page says
    /// so - the alternative is a shorter list that looks like the same list.
    /// </remarks>
    public IReadOnlyList<MarketEntry> Market(UexData? uex = null)
    {
        if (!Community.IsEnabled)
            return uex is { IsEnabled: true } ? FromInstall(uex) : [];

        var trades = Counted(WipeScope.Money)
            .SelectMany(s => s.Trades)
            .Where(t => t.ResourceId is not null)
            .GroupBy(t => t.ResourceId!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        return [.. Community.All
            .Select(pair =>
            {
                var mine = trades.GetValueOrDefault(pair.Key);

                return new MarketEntry(
                    pair.Key,
                    pair.Value.Name,
                    pair.Value.Groups,
                    pair.Value.Sold,
                    pair.Value.Bought,
                    mine?.Where(t => t.IsSell).Sum(t => t.Quantity) ?? 0,
                    mine?.Where(t => !t.IsSell).Sum(t => t.Quantity) ?? 0,
                    mine?.Where(t => t.IsSell).Sum(t => t.Amount) ?? 0m,
                    mine?.Count ?? 0);
            })
            .OrderByDescending(e => e.MyRevenue)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// The install's commodity records, reduced to one row per commodity.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two things the download had already done for us, and the install has not.
    /// The game keeps unfinished rows in the same table as real goods and they
    /// carry their own display name, so a row reading "&lt;= PLACEHOLDER =&gt;"
    /// turns up beside Tin and the page looks broken.
    /// </para>
    /// <para>
    /// And several records display the same name - a resource type and its
    /// commodity entity both say "Agricium" - which listed the commodity twice
    /// with identical numbers. One commodity is one row, and a caller sums the
    /// player's own trades across every id behind the name, because which record
    /// a sale logged against is not a distinction anybody made.
    /// </para>
    /// <para>
    /// Both were found by looking at the rendered page rather than the diff.
    /// </para>
    /// </remarks>
    public static IEnumerable<IGrouping<string, KeyValuePair<string, string>>> TradeableRows(
        IReadOnlyDictionary<string, string> named) =>
        named
            .Where(pair => !Unfinished(pair.Value))
            .GroupBy(pair => pair.Value, StringComparer.OrdinalIgnoreCase);

    /// <summary>
    /// Whether a display name is the game's own marker for unwritten text.
    /// </summary>
    /// <remarks>
    /// Matched on the wrapper rather than the word. The game writes
    /// <c>&lt;= PLACEHOLDER =&gt;</c> and <c>&lt;-=MISSING=-&gt;</c>: different
    /// text inside, both wrapped in angle brackets, and it is the brackets that
    /// mean "nobody filled this in". Matching the word alone would throw away a
    /// real commodity called Placeholder Alloy, which a game about mining could
    /// plausibly ship.
    /// </remarks>
    private static bool Unfinished(string name)
    {
        var trimmed = name.AsSpan().Trim();

        return trimmed.Length > 1 && trimmed[0] == '<' && trimmed[^1] == '>';
    }

    /// <summary>
    /// How fast trading is making money, per hour actually in the game.
    /// </summary>
    /// <remarks>
    /// <para>
    /// Two things about this number have to be said wherever it is shown, or it
    /// is worse than no number.
    /// </para>
    /// <para>
    /// It is trading only. Commodity sales are the sole income the logs record -
    /// no contract pays out in a log line, no bounty, no mission reward - so for
    /// somebody who hauls this is close to their whole rate, and for somebody who
    /// runs contracts it is a fraction of it. It is a floor on earnings, never a
    /// measure of them.
    /// </para>
    /// <para>
    /// It is profit rather than revenue: what the cargo sold for, less what it
    /// cost to buy. Revenue per hour would flatter a trader who buys high, and
    /// the question being asked is how fast money accumulates.
    /// </para>
    /// <para>
    /// The hours are in-game hours. Sitting in the menu is not earning time, and
    /// counting it would quietly halve the rate of anybody who leaves the game
    /// open.
    /// </para>
    /// </remarks>
    /// <param name="days">Only sessions this recent. Zero means all of them.</param>
    public EarningRate Earnings(int days = 0)
    {
        var stats = Stats(days);
        var earned = stats.Income - stats.CommoditySpend;
        var hours = stats.InGameTime.TotalHours;

        // Below a few minutes the division says more about the rounding than
        // about the trading, so it is reported as no rate rather than a wild one.
        var perHour = hours >= 0.1 ? earned / (decimal)hours : 0m;

        return new EarningRate(earned, stats.InGameTime, perHour, days);
    }

    /// <summary>
    /// Every item the reference page can show, from whichever source has them.
    /// </summary>
    /// <remarks>
    /// The install is preferred because it is both larger and current with the
    /// patch, and it needs no download. The dataset stays the fallback for an
    /// install this cannot read - a moved folder, a machine with no game on it.
    /// </remarks>
    public IReadOnlyList<ItemReference> Items()
    {
        if (GameCommodities.ItemFacts.Count > 0)
        {
            return [.. GameCommodities.ItemFacts
                .Select(kv => new ItemReference(
                    kv.Key,
                    kv.Value.Name,
                    kv.Value.Type,
                    kv.Value.SubType,
                    kv.Value.Size,
                    kv.Value.Grade,
                    kv.Value.Manufacturer is { Length: > 0 } maker ? maker : null,
                    ItemUuid(kv.Key),
                    "install",
                    kv.Value.Description is { Length: > 0 } about ? about : null,
                    kv.Value.Tags is { Length: > 0 } tags ? tags : null,
                    kv.Value.MicroScu))
                .OrderBy(i => i.ClassName, StringComparer.OrdinalIgnoreCase)];
        }

        return [.. Community.Items
            .Select(kv => new ItemReference(
                kv.Key, kv.Value.Name, kv.Value.Type, kv.Value.SubType,
                kv.Value.Size, kv.Value.Grade, kv.Value.Manufacturer, kv.Value.Uuid, "dataset"))
            .OrderBy(i => i.ClassName, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// The same list built from the game install and UEX, with no download.
    /// </summary>
    private IReadOnlyList<MarketEntry> FromInstall(UexData uex)
    {
        var trades = Counted(WipeScope.Money)
            .SelectMany(s => s.Trades)
            .Where(t => t.ResourceId is not null)
            .GroupBy(t => t.ResourceId!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.ToList(), StringComparer.OrdinalIgnoreCase);

        return [.. TradeableRows(GameCommodities.All)
            .Select(group =>
            {
                var mine = group
                    .Select(pair => trades.GetValueOrDefault(pair.Key))
                    .Where(list => list is not null)
                    .SelectMany(list => list!)
                    .ToList();

                var (sells, buys) = uex.TradeLocations(group.Key);

                return new MarketEntry(
                    // The id that carries the trades, so opening the row still
                    // finds them; otherwise any of them will do.
                    group.FirstOrDefault(pair => trades.ContainsKey(pair.Key)).Key ?? group.First().Key,
                    group.Key,
                    // The install names a commodity without grouping it, and an
                    // invented grouping would filter worse than none.
                    [],
                    sells,
                    buys,
                    mine.Where(t => t.IsSell).Sum(t => t.Quantity),
                    mine.Where(t => !t.IsSell).Sum(t => t.Quantity),
                    mine.Where(t => t.IsSell).Sum(t => t.Amount),
                    mine.Count,
                    "install");
            })
            .OrderByDescending(e => e.MyRevenue)
            .ThenBy(e => e.Name, StringComparer.OrdinalIgnoreCase)];
    }

    /// <summary>
    /// Rolls stored sessions up into library-wide totals.
    /// </summary>
    /// <param name="days">
    /// Only include sessions started within this many days. Zero means all time.
    /// Filtering here rather than in the browser keeps the payload small and the
    /// arithmetic in one place.
    /// </param>
    public LibraryStats Stats(int days = 0)
    {
        var sessions = Counted(WipeScope.History);

        if (days > 0)
        {
            var cutoff = DateTimeOffset.UtcNow.AddDays(-days);
            sessions = [.. sessions.Where(s => s.StartedAt >= cutoff)];
        }

        // This one method answers for four different kinds of total, and a
        // wipe need not have taken all four. Each aggregate below counts from
        // its own list: after a money-only wipe the ledger starts again while
        // the fleet, the stashes and the places keep their whole history.
        var spending = Narrow(sessions, WipeScope.Money);
        var hangar = Narrow(sessions, WipeScope.Ships);
        var holdings = Narrow(sessions, WipeScope.Inventory);

        if (sessions.Count == 0)
        {
            return new LibraryStats
            {
                Sessions = 0,
                TotalTime = TimeSpan.Zero,
                InGameTime = TimeSpan.Zero,
                MenuTime = TimeSpan.Zero,
                FirstSession = null,
                LastSession = null,
                Incapacitations = 0,
                Disconnects = 0,
                Kills = 0
            };
        }

        var ships = hangar
            .SelectMany(s => s.Ships.Select(ship => (Session: s.Id, s.StartedAt, Ship: ship)))
            .GroupBy(x => ShipName(x.Ship), StringComparer.Ordinal)
            .Select(g => new ShipTotal(
                g.Key,
                TimeSpan.FromTicks(g.Sum(x => x.Ship.EstimatedTime.Ticks)),
                g.Sum(x => x.Ship.Sorties),
                g.Select(x => x.Session).Distinct().Count(),
                g.Min(x => x.StartedAt),
                g.Max(x => x.StartedAt),

                // The raw log tokens ARE the class name (DRAK_Corsair), so try
                // those first; the localised display name only matches when CIG
                // named the class after it.
                g.Select(x => Community.Ship($"{x.Ship.Manufacturer}_{x.Ship.Model}"))
                    .FirstOrDefault(r => r is not null)
                 ?? Community.Ship(g.Key),

                // Kept so later questions - what fits this ship, what does it
                // cost to claim - can be asked of the reference data at all.
                g.Select(x => $"{x.Ship.Manufacturer}_{x.Ship.Model}")
                    .FirstOrDefault(name => Community.Ship(name) is not null)
                 ?? $"{g.First().Ship.Manufacturer}_{g.First().Ship.Model}"))

            // "Unmanned" variants (Cutlass Black Unmanned Salvage and kin) are
            // mission derelicts the player boarded, not ships they own; they
            // must not count as fleet anywhere.
            .Where(s => !s.Name.Contains("Unmanned", StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(s => s.Sorties)
            .ThenByDescending(s => s.EstimatedTime)
            .ToList();

        var locations = sessions
            .SelectMany(s => s.Locations)
            .GroupBy(l => l.RawId, StringComparer.Ordinal)
            .Select(g => new PlaceTotal(
                g.Key,
                g.First().DisplayName,
                g.First().System,
                g.First().Body,
                g.First().Kind.ToString(),
                g.Count(),
                g.Max(x => x.At)))
            .OrderByDescending(l => l.Visits)
            .ToList();

        var destinations = sessions
            .SelectMany(s => s.Jumps)
            // A number never named is not a place, and means another one next session.
            .Where(j => !LocationResolver.IsNumbered(j.ToId))
            .GroupBy(j => j.ToId, StringComparer.Ordinal)
            .Select(g => new PlaceTotal(g.Key, g.First().ToName, null, null, "Destination", g.Count()))
            .OrderByDescending(d => d.Visits)
            .ToList();

        var contracts = sessions.SelectMany(s => s.Contracts).Select(Issued).ToList();
        var purchases = spending.SelectMany(s => s.Purchases).Where(p => p.Confirmed).ToList();

        // Grouped by display name rather than class, so the same weapon bought
        // in two colourways adds up as one line instead of two mystery ids.
        var items = purchases
            .GroupBy(p => ItemName(p.Item), StringComparer.OrdinalIgnoreCase)
            .Select(g => new SpendTotal(g.Key, g.Sum(p => p.Total), g.Sum(p => p.Quantity)))
            .OrderByDescending(i => i.Total)
            .ToList();

        var trades = spending.SelectMany(s => s.Trades).ToList();
        var income = trades.Where(t => t.IsSell).Sum(t => t.Amount);
        var commoditySpend = trades.Where(t => !t.IsSell).Sum(t => t.Amount);

        // Grouped by where the sale happened, not by kiosk. Every commodity
        // terminal in the game shares one shop id, so grouping on that produced
        // a single bar labelled "Admin lt base g" holding every sale ever made.
        var tradeShops = spending
            .SelectMany(s => s.Trades.Where(t => t.IsSell).Select(t => (Place: PlaceAt(s, t.At), t.Amount, t.Quantity)))
            .GroupBy(t => t.Place, StringComparer.OrdinalIgnoreCase)
            .Select(g => new SpendTotal(g.Key, g.Sum(t => t.Amount), g.Sum(t => t.Quantity)))
            .OrderByDescending(s => s.Total)
            .ToList();

        var fleetHistory = hangar
            .Where(s => s.FleetSize is > 0)
            .OrderBy(s => s.StartedAt)
            .Select(s => new FleetPoint(s.StartedAt, s.FleetSize!.Value))
            .ToList();

        // Last equipped per slot, across the whole library. Restricting to a
        // single session looked tidier but lost real gear: the newest session
        // recorded no arms, legs or core, so those slots vanished entirely.
        var allWorn = holdings
            .SelectMany(s => s.Loadout)
            .Where(l => LoadoutCategories.IsEquipment(l.Port))
            .ToList();

        // Merge numbered siblings. A character has nine magazine ports and four
        // grenade ports; listing each as its own row is what made the page
        // unreadable. One "Magazines" row saying what is in them is the answer.
        var loadout = allWorn
            .GroupBy(l => LoadoutCategories.Family(l.Port), StringComparer.Ordinal)
            .Select(g =>
            {
                var slotCount = g.Select(l => l.Port).Distinct(StringComparer.Ordinal).Count();

                // Per port, only its latest occupant counts as equipped.
                var equipped = g
                    .GroupBy(l => l.Port, StringComparer.Ordinal)
                    .Select(p => p.MaxBy(l => l.LastSeen)!)
                    .ToList();

                var items = equipped
                    .GroupBy(l => l.ItemClass, StringComparer.OrdinalIgnoreCase)
                    .Select(i => new LoadoutEntry(
                        ItemName(i.Key), i.Count(), i.Max(l => l.LastSeen),
                        Community.Item(i.Key),
                        // Kilograms from the install, for the suit calculator;
                        // null when the install has not been read or says nothing.
                        GameCommodities.Item(i.Key) is { Mass: > 0 } fact ? fact.Mass : null))
                    .OrderByDescending(i => i.Count)
                    .ThenByDescending(i => i.LastSeen)
                    .ToList();

                return new LoadoutSlot(
                    g.Key,
                    LoadoutCategories.Of(g.Key),
                    LoadoutCategories.Label(g.Key),
                    slotCount,
                    items,
                    items.Count > 0 ? items.Max(i => i.LastSeen) : null);
            })
            // Category order first, then most recently used slot.
            .OrderBy(s => LoadoutCategories.Rank(s.Category))
            .ThenByDescending(s => s.CurrentSeen)
            .ToList();

        // Items are only ever added to the log, never removed, so this is the
        // union of everything seen at each place rather than current contents.
        var stash = StashView(holdings, everSeen: false);

        return new LibraryStats
        {
            Sessions = sessions.Count,
            TotalTime = TimeSpan.FromTicks(sessions.Sum(s => s.Duration.Ticks)),
            InGameTime = TimeSpan.FromTicks(sessions.Sum(s => s.InGameDuration.Ticks)),
            MenuTime = TimeSpan.FromTicks(sessions.Sum(s => s.MenuDuration.Ticks)),
            FirstSession = sessions.Min(s => s.StartedAt),
            LastSession = sessions.Max(s => s.EndedAt),
            Incapacitations = sessions.Sum(s => s.Incapacitations),
            Disconnects = sessions.Sum(s => s.Disconnects),
            Kills = sessions.Sum(s => s.Kills),
            Ships = ships,
            Locations = locations,
            Destinations = destinations,
            ContractIssuers = Facet(contracts.Select(c => c.Issuer)),
            ContractTypes = Facet(contracts.Select(c => c.Type)),

            Spend = purchases.Sum(p => p.Total),
            PurchaseCount = purchases.Count,
            Shops = Facet(purchases.Select(p => ShopLabel(p.Shop))),
            Items = items,

            Income = income,
            CommoditySpend = commoditySpend,
            TradeCount = trades.Count,
            Net = income - purchases.Sum(p => p.Total) - commoditySpend,
            TradeShops = tradeShops,

            ContractsSeen = contracts.Count,
            ContractsCompleted = contracts.Count(c => c.Outcome == ContractOutcome.Completed),
            ContractsAbandoned = contracts.Count(c => c.Outcome == ContractOutcome.Abandoned),
            ContractsFailed = contracts.Count(c => c.Outcome == ContractOutcome.Failed),

            FleetSize = fleetHistory.Count > 0 ? fleetHistory.Max(f => f.Vehicles) : null,
            FleetHistory = fleetHistory,
            Loadout = loadout,
            Stash = stash
        };
    }

    /// <summary>
    /// Prefers the game's own vehicle name over the one built from the log id,
    /// so "DRAK Corsair" reads as "Drake Corsair".
    /// </summary>
    private string ShipName(ShipUsage ship)
    {
        if (ship.Manufacturer is null)
            return Names.Item(ship.Model) is var item && item != ship.Model ? item : ship.DisplayName;

        var vehicleId = $"{ship.Manufacturer}_{ship.Model}";
        var resolved = Names.Vehicle(vehicleId);

        // Vehicle() tidies underscores when it finds nothing, which is not an
        // improvement over the name we already had.
        return resolved.Equals(vehicleId.Replace('_', ' '), StringComparison.Ordinal)
            ? ship.DisplayName
            : resolved;
    }

    private static List<FacetTotal> Facet(IEnumerable<string?> values) =>
        [.. values
            .Where(v => !string.IsNullOrWhiteSpace(v))
            .GroupBy(v => v!, StringComparer.OrdinalIgnoreCase)
            .Select(g => new FacetTotal(g.Key, g.Count()))
            .OrderByDescending(f => f.Count)];

    public void Dispose()
    {
        if (_ownsStore)
            _store.Dispose();
    }
}
