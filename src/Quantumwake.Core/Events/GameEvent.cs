using System.Text.RegularExpressions;

namespace Quantumwake.Core.Events;

/// <summary>
/// Base type for every semantic event extracted from Game.log.
/// </summary>
/// <remarks>
/// Events are deliberately small records rather than one wide type: CIG removes
/// log events patch over patch (quantum travel in 4.0.1, death scope in 4.0.2,
/// inter-system jumps in 4.1.0, combat entirely by 4.9), so a feature must be
/// able to lose one event family without taking the rest down with it.
/// </remarks>
public abstract record GameEvent(DateTimeOffset Timestamp)
{
    /// <summary>Stable name used for parser-health reporting and storage.</summary>
    public abstract string Kind { get; }
}

/// <summary>Session header: game build and version, from the top of each log file.</summary>
public sealed record SessionStartEvent(
    DateTimeOffset Timestamp,
    string? BuildTag,
    string? FileVersion) : GameEvent(Timestamp)
{
    public override string Kind => "session.start";
}

/// <summary>Account handle resolved at login. Appears once per session.</summary>
public sealed record LoginEvent(DateTimeOffset Timestamp, string Handle) : GameEvent(Timestamp)
{
    public override string Kind => "session.login";
}

/// <summary>Character record, carrying the persistent GEID.</summary>
public sealed record CharacterEvent(
    DateTimeOffset Timestamp,
    string Name,
    string Geid,
    string? AccountId,
    string? State) : GameEvent(Timestamp)
{
    public override string Kind => "session.character";
}

/// <summary>
/// A loading screen completing. The <paramref name="GameRules"/> value is the
/// cleanest signal for separating menu time from actual play.
/// </summary>
public sealed record LoadingScreenEvent(
    DateTimeOffset Timestamp,
    string Screen,
    string GameRules,
    double DurationSeconds) : GameEvent(Timestamp)
{
    public override string Kind => "session.loading";
}

/// <summary>Context establisher completion, carrying map, gamerules and shard session id.</summary>
public sealed record ContextEvent(
    DateTimeOffset Timestamp,
    string Establisher,
    string Map,
    string GameRules,
    string SessionId) : GameEvent(Timestamp)
{
    public override string Kind => "session.context";
}

/// <summary>Whether the local client took or released a vehicle's control token.</summary>
public enum SeatChange
{
    Entered,
    Left
}

/// <summary>
/// Local client taking or releasing control of a vehicle. Pairing
/// <see cref="SeatChange.Entered"/> with <see cref="SeatChange.Left"/> gives
/// time-in-seat per ship.
/// </summary>
public sealed record VehicleControlEvent(
    DateTimeOffset Timestamp,
    string VehicleId,
    string Model,
    string? Manufacturer,
    string EntityId,
    SeatChange Change) : GameEvent(Timestamp)
{
    public override string Kind => "vehicle.control";
}

/// <summary>
/// Player opened a location's inventory. The strongest discrete signal that the
/// player is physically at a given location.
/// </summary>
public sealed record LocationInventoryEvent(
    DateTimeOffset Timestamp,
    string Player,
    string LocationId) : GameEvent(Timestamp)
{
    public override string Kind => "location.inventory";
}

/// <summary>
/// A quantum route calculation. <paramref name="Origin"/> is null for the
/// shorter confirmation form, which names only the destination.
/// </summary>
public sealed record QuantumRouteEvent(
    DateTimeOffset Timestamp,
    string? Vehicle,
    string? Origin,
    string Destination) : GameEvent(Timestamp)
{
    public override string Kind => "quantum.route";
}

/// <summary>
/// A party member's map marker streaming in on this client. On SC 5.0 a
/// quantum route names its target by entity id alone, and a jump to a party
/// member is a jump to this marker's id: this line is the only one in the log
/// that says what that number is. Two such jumps on 2026-12-19.
/// </summary>
public sealed record PartyMarkerEvent(DateTimeOffset Timestamp, string MarkerId) : GameEvent(Timestamp)
{
    public override string Kind => "party.marker";
}

/// <summary>Player selected a quantum destination.</summary>
public sealed record QuantumTargetEvent(
    DateTimeOffset Timestamp,
    string? Vehicle,
    string Destination) : GameEvent(Timestamp)
{
    public override string Kind => "quantum.target";
}

/// <summary>A mission objective marker, identifying the contract behind it.</summary>
public sealed record ContractEvent(
    DateTimeOffset Timestamp,
    string MissionId,
    string? GeneratorName,
    string Contract,
    string? ContractDefinitionId) : GameEvent(Timestamp)
{
    public override string Kind => "contract.marker";
}

/// <summary>
/// A HUD notification. <paramref name="NotificationId"/> is the bracketed number
/// and is essential for deduplication: each notification fires 3-5 times with
/// differing Action values (Next, StartFade, Remove).
/// </summary>
public sealed partial record NotificationEvent(
    DateTimeOffset Timestamp,
    string Text,
    string NotificationId,
    string? MissionId) : GameEvent(Timestamp)
{
    public override string Kind => "hud.notification";

    /// <summary>True when this notification reports the player being downed.</summary>
    public bool IsIncapacitation =>
        Text.StartsWith("Incapacitated", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when this notification reports a contract being accepted.</summary>
    public bool IsContractAccepted =>
        Text.StartsWith("Contract Accepted", StringComparison.OrdinalIgnoreCase);

    /// <summary>True when this notification reports a contract finishing.</summary>
    public bool IsContractComplete =>
        Text.StartsWith("Contract Complete", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The payout a contract just made, or null when this toast is not one.
    /// </summary>
    /// <remarks>
    /// <para>
    /// The only place the logs ever state a sum of money earned. It arrives as
    /// its own toast - <c>Awarded 50250 aUEC:</c> - carrying no contract, no
    /// mission id (the field is present and always zeroed) and no shop, which
    /// is why <see cref="State.SessionBuilder"/> has to pair it with the
    /// completion toast in front of it.
    /// </para>
    /// <para>
    /// It is also rare. Across this install's 179 backups there are 14 of these
    /// against 230 completions, and every one of the 14 follows a cargo haul -
    /// the 90 Combat Gauntlet completions pay nothing the log admits to. So
    /// anything built on this is a floor over hauling, not earnings, and has to
    /// say so.
    /// </para>
    /// </remarks>
    public decimal? Awarded =>
        AwardRegex.Match(Text) is { Success: true } m
        && decimal.TryParse(m.Groups["amount"].Value, out var amount)
            ? amount
            : null;

    /// <summary><c>Awarded 50250 aUEC:</c>, the whole of the money signal.</summary>
    [GeneratedRegex(@"^Awarded\s+(?<amount>\d{1,12})\s+aUEC", RegexOptions.IgnoreCase)]
    private static partial Regex AwardRegex { get; }

    /// <summary>
    /// True when the player used a medical bed. The game reports that the bed
    /// healed them, and separately explains how a regen location is reset -
    /// but never states where regen now is. This marks the act, nothing more.
    /// </summary>
    public bool IsMedicalBed =>
        Text.StartsWith("Medical Bed", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// True when this came off the party channel - the only notification that
    /// names another player. See <see cref="State.Party"/> for what can and
    /// cannot be read out of one.
    /// </summary>
    public bool IsParty => State.Party.IsParty(Text);

    /// <summary>
    /// The station a refinery work order just completed at, or null when this
    /// toast is not one.
    /// </summary>
    /// <remarks>
    /// <c>A Refinery Work Order has been Completed at MIC-L5 Modern Icarus
    /// Station: </c> - the whole of it, the trailing colon included, as every
    /// toast carries one. Once in this install's 234 logs.
    /// </remarks>
    public string? RefineryStation =>
        RefineryRegex.Match(Text) is { Success: true } m && m.Groups["station"].Value.Trim() is { Length: > 0 } station
            ? station
            : null;

    [GeneratedRegex(@"^A Refinery Work Order has been Completed at\s+(?<station>.+?)\s*:?\s*$", RegexOptions.IgnoreCase)]
    private static partial Regex RefineryRegex { get; }
}

/// <summary>
/// A ship being retrieved at a hangar or landing pad.
/// </summary>
/// <remarks>
/// The only signal that a ship was taken out. SC 4.9 and 4.10 log no boarding event, so
/// without this a ship swap goes unrecorded until the player leaves the vehicle.
/// The line carries only an entity id - the model name arrives separately, on
/// quantum-navigation lines - so <see cref="VehicleIdentifiedEvent"/> is what
/// puts a name to it.
/// </remarks>
public sealed record VehicleSpawnEvent(
    DateTimeOffset Timestamp,
    string EntityId,
    string? LandingArea) : GameEvent(Timestamp)
{
    public override string Kind => "vehicle.spawn";
}

/// <summary>
/// Ties a vehicle entity id to its model, seen incidentally on another line.
/// </summary>
/// <remarks>
/// Ship names appear embedded in unrelated chatter as
/// <c>DRAK_Corsair_771478242932[771478242932]</c>. Harvesting them builds an
/// id-to-name registry, which is the only way to name a retrieved ship before
/// the player gets out of it.
/// </remarks>
public sealed record VehicleIdentifiedEvent(
    DateTimeOffset Timestamp,
    string EntityId,
    string VehicleId,
    string Model,
    string? Manufacturer) : GameEvent(Timestamp)
{
    public override string Kind => "vehicle.identified";
}

/// <summary>Local client spawned into the world.</summary>
public sealed record ClientSpawnedEvent(DateTimeOffset Timestamp) : GameEvent(Timestamp)
{
    public override string Kind => "session.spawned";
}

/// <summary>
/// Network channel disconnect. Note <c>reason="Nub destroyed"</c> is routine
/// teardown, not a crash, and should not be surfaced as an error.
/// </summary>
public sealed record DisconnectEvent(
    DateTimeOffset Timestamp,
    string Cause,
    string Reason,
    bool IsRemote,
    // Defaulted so fixtures written before it was read still compile; a missing
    // value reads as "not the menu", which is what every real line also says.
    string? GameRules = null) : GameEvent(Timestamp)
{
    public override string Kind => "net.disconnect";

    public bool IsRoutineTeardown =>
        Reason.Equals("Nub destroyed", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The menu's own channel going down. Not a way of leaving a shard: the
    /// menu channel is torn down twenty milliseconds after every join, and the
    /// only reason this is checked rather than assumed is that 241 of 241
    /// non-routine disconnects on this install carrying SC_Default is evidence,
    /// not a guarantee.
    /// </summary>
    public bool IsFrontend =>
        string.Equals(GameRules, "SC_Frontend", StringComparison.OrdinalIgnoreCase);

    /// <summary>The server dropped an idle client - the one leave the pilot did not choose.</summary>
    public bool IsIdleKick =>
        Reason.Contains("player inactive", StringComparison.OrdinalIgnoreCase);
}

/// <summary>
/// Matchmaking placed the client on a shard.
/// </summary>
/// <remarks>
/// The one line that names the server: <c>&lt;Join PU&gt; address[…] port[…]
/// shard[pub_use1b_12545750_150] locationId[…]</c>. It is written once per
/// placement, so a session that went back to the menu and in again carries two.
/// The <c>sessionId</c> on the context establisher is <em>not</em> this - that
/// is the local client's own id, the same on every shard it visits.
/// </remarks>
public sealed record ShardJoinEvent(
    DateTimeOffset Timestamp,
    string Shard,
    string Address,
    int Port,
    string LocationId) : GameEvent(Timestamp)
{
    public override string Kind => "net.shard";
}

/// <summary>
/// The client shutting down, and why. "User closed the app" is the window's
/// close button from inside the game; "Quit via console command" is the menu's
/// quit; a back-end services cause is the client giving up on its own.
/// </summary>
public sealed record SystemQuitEvent(
    DateTimeOffset Timestamp,
    string Cause,
    string Reason) : GameEvent(Timestamp)
{
    public override string Kind => "session.quit";

    public bool IsBackendFailure =>
        Reason.Contains("Back-end services", StringComparison.OrdinalIgnoreCase);
}
