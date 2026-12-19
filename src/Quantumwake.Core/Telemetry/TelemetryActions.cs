using System.Text;

namespace Quantumwake.Core.Telemetry;

/// <summary>One entry of <c>ListTriggerableActions</c>: an action the game will run for us.</summary>
/// <param name="Name">The engine's action id, the same one <c>actionmaps.xml</c> binds (<c>v_deploy_landing_system</c>).</param>
/// <param name="Category">The action map it belongs to (<c>spaceship_movement</c>), which is what the game groups by.</param>
/// <param name="Holdable">Whether a trigger may carry <c>hold_ms</c>.</param>
public sealed record TriggerableAction(string Name, string Category, bool Holdable);

/// <summary>What <c>TriggerGameAction</c> answered. Numbers are the proto's (api.proto, SDK 5.0.4).</summary>
public enum TriggerStatus
{
    Unspecified = 0,
    Ok = 1,
    /// <summary>No action by that name.</summary>
    UnknownAction = 2,
    /// <summary>The action exists but not where the player is now: a ship action on foot.</summary>
    MapInactive = 3,
    /// <summary>Triggered too recently, or a hold of it is still pending.</summary>
    RateLimited = 4,
    Failed = 5,
    /// <summary><c>hold_ms</c> was set on an action that is not holdable.</summary>
    HoldNotAllowed = 6,
    /// <summary>The game is blocking it for now: a cutscene, a menu, the pilot incapacitated.</summary>
    Filtered = 7,
}

public sealed record TriggerResult(TriggerStatus Status, string Message)
{
    public bool Ok => Status == TriggerStatus.Ok;
}

/// <summary>
/// The request and response bodies of the two action calls, by hand for the
/// same reason as <see cref="ProtoReader"/>: three tiny messages do not earn
/// generated code that has to be regenerated every game release.
/// </summary>
/// <remarks>
/// Field numbers from api.proto (SDK 5.0.4, Perforce 13359035):
/// <c>TriggerGameActionRequest { string action_name = 1; optional uint32 hold_ms = 2; }</c>,
/// <c>TriggerGameActionResponse { TriggerGameActionStatus status = 1; string message = 2; }</c>,
/// <c>ListTriggerableActionsResponse { repeated TriggerableAction actions = 1; }</c>,
/// <c>TriggerableAction { string action_name = 1; string category = 2; bool holdable = 3; }</c>.
/// </remarks>
public static class TelemetryActions
{
    public const string ListMethod = "ListTriggerableActions";
    public const string TriggerMethod = "TriggerGameAction";

    /// <summary>The game clamps a hold to ten seconds; asking for more only hides that.</summary>
    public const uint MaxHoldMs = 10_000;

    public static byte[] EncodeTrigger(string action, uint? holdMs)
    {
        using var output = new MemoryStream();
        var name = Encoding.UTF8.GetBytes(action);
        Varint(output, 1 << 3 | 2);
        Varint(output, (ulong)name.Length);
        output.Write(name);
        // proto3 `optional`: sending 0 would be a present zero, which the game
        // reads as "a hold of 0 ms" on an action that may not be holdable.
        if (holdMs is > 0)
        {
            Varint(output, 2 << 3 | 0);
            Varint(output, Math.Min(holdMs.Value, MaxHoldMs));
        }
        return output.ToArray();
    }

    public static TriggerResult DecodeTrigger(ReadOnlyMemory<byte> message)
    {
        var status = TriggerStatus.Unspecified;
        var text = "";
        foreach (var field in ProtoReader.Fields(message))
        {
            if (field.Number == 1 && field.WireType == ProtoField.VarintType)
                status = (TriggerStatus)(int)field.Varint;
            else if (field.Number == 2 && field.WireType == ProtoField.LengthType)
                text = field.AsString();
        }
        return new TriggerResult(status, text);
    }

    public static IReadOnlyList<TriggerableAction> DecodeList(ReadOnlyMemory<byte> message)
    {
        var actions = new List<TriggerableAction>();
        foreach (var entry in ProtoReader.Fields(message))
        {
            if (entry.Number != 1 || entry.WireType != ProtoField.LengthType)
                continue;
            string name = "", category = "";
            var holdable = false;
            foreach (var field in ProtoReader.Fields(entry.Bytes))
            {
                switch (field.Number)
                {
                    case 1 when field.WireType == ProtoField.LengthType: name = field.AsString(); break;
                    case 2 when field.WireType == ProtoField.LengthType: category = field.AsString(); break;
                    case 3 when field.WireType == ProtoField.VarintType: holdable = field.Varint != 0; break;
                }
            }
            if (name.Length > 0)
                actions.Add(new TriggerableAction(name, category, holdable));
        }
        return actions;
    }

    /// <summary>For tests and the stand-in game: the list as the game would send it.</summary>
    public static byte[] EncodeList(IEnumerable<TriggerableAction> actions)
    {
        using var output = new MemoryStream();
        foreach (var action in actions)
        {
            using var entry = new MemoryStream();
            Text(entry, 1, action.Name);
            Text(entry, 2, action.Category);
            if (action.Holdable)
            {
                Varint(entry, 3 << 3 | 0);
                Varint(entry, 1);
            }
            Varint(output, 1 << 3 | 2);
            Varint(output, (ulong)entry.Length);
            entry.Position = 0;
            entry.CopyTo(output);
        }
        return output.ToArray();
    }

    /// <summary>For tests and the stand-in game: an answer to a trigger.</summary>
    public static byte[] EncodeTriggerResult(TriggerStatus status, string message = "")
    {
        using var output = new MemoryStream();
        if (status != TriggerStatus.Unspecified)
        {
            Varint(output, 1 << 3 | 0);
            Varint(output, (ulong)status);
        }
        if (message.Length > 0)
            Text(output, 2, message);
        return output.ToArray();
    }

    /// <summary>For the stand-in game: the action a request names, and its hold.</summary>
    public static (string Action, uint? HoldMs) DecodeTriggerRequest(ReadOnlyMemory<byte> message)
    {
        var action = "";
        uint? hold = null;
        foreach (var field in ProtoReader.Fields(message))
        {
            if (field.Number == 1 && field.WireType == ProtoField.LengthType)
                action = field.AsString();
            else if (field.Number == 2 && field.WireType == ProtoField.VarintType)
                hold = (uint)field.Varint;
        }
        return (action, hold);
    }

    private static void Text(Stream output, int number, string value)
    {
        var bytes = Encoding.UTF8.GetBytes(value);
        Varint(output, (ulong)(number << 3 | 2));
        Varint(output, (ulong)bytes.Length);
        output.Write(bytes);
    }

    private static void Varint(Stream output, ulong value)
    {
        while (value >= 0x80)
        {
            output.WriteByte((byte)(value | 0x80));
            value >>= 7;
        }
        output.WriteByte((byte)value);
    }
}
