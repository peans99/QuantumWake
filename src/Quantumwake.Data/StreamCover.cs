using Quantumwake.Core.State;
using Quantumwake.Core.Telemetry;

namespace Quantumwake.Data;

/// <summary>
/// What the game's telemetry was already saying as a frame was taken, so the
/// screen is not read, or not checked, for the same thing.
/// </summary>
/// <param name="Balance">
/// The balance: no second look for it, and no figure taken off the mobiGlas
/// bar, a kiosk or a refinery.
/// </param>
/// <param name="Place">The place: the log's guess is not set against the map's footer.</param>
public sealed record StreamCover(bool Balance, bool Place)
{
    public static readonly StreamCover None = new(false, false);

    /// <summary>
    /// How old a picture may be and still be of the moment the stream is
    /// describing. A screenshot is read seconds after it was taken - the
    /// folder is listed every two, five files to a tick - while one out of the
    /// archive is about its own evening, which this frame says nothing about.
    /// </summary>
    public static readonly TimeSpan JustTaken = TimeSpan.FromSeconds(30);

    /// <summary>What a wallet reading says when the figure was left to the game.</summary>
    public const string BalanceLeft = "not read off the screen: the game's telemetry was giving the balance";

    /// <param name="fresh">From <c>TelemetryService.Fresh</c>, or null: this does not judge a frame's age.</param>
    public static StreamCover Of(TelemetryFrame? fresh, DateTimeOffset shotAt, DateTimeOffset now) =>
        fresh is null || now - shotAt > JustTaken ? None : new StreamCover(CarriesBalance(fresh), NamesPlace(fresh));

    /// <summary>
    /// Whether this frame holds the balance. Not every one does: the main menu
    /// sends none, nor did 1,602 of 1,662 loading frames on 2026-12-20, and a
    /// wallet at exactly zero never arrives, so the reader stays on for those.
    /// </summary>
    public static bool CarriesBalance(TelemetryFrame? frame) => frame?.Long(BalancePath) is not null;

    /// <summary>Whether the game names a place, by the rule every surface shows it by.</summary>
    public static bool NamesPlace(TelemetryFrame? frame) =>
        NowWhere.Resolve(GameSays.From(frame), GamePhase.Of(frame), PlayerLocation.Unknown)?.Source == NowWhere.FromGame;

    public const string BalancePath = "actor.state.uec_balance";

    /// <summary>
    /// The frame with its balance left to the game. The kiosk's printed figure
    /// goes as well, since a full one is a balance by another name; its rows,
    /// and a refinery's lots, stay.
    /// </summary>
    public ScreenFrame Leave(ScreenFrame frame) => !Balance ? frame : frame with
    {
        Wallet = frame.Wallet is null ? null : new WalletReading(null, BalanceLeft),
        Kiosk = frame.Kiosk is { } kiosk ? kiosk with { BalanceRead = null } : null,
    };
}
