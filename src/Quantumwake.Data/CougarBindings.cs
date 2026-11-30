using Quantumwake.Core.Controls;

namespace Quantumwake.Data;

/// <summary>One Cougar MFD button the game itself has an action on.</summary>
/// <param name="Input">The binding exactly as the profile writes it, <c>js6_button16</c>, which is what removing it names.</param>
public sealed record CougarGameButton(int Button, string ActionMap, string Action, string Input = "");

/// <summary>
/// Which Cougar MFD buttons Star Citizen reads for itself (1.2.80).
/// </summary>
/// <remarks>
/// <para>
/// The game sees the two Cougars as joysticks, "F16 MFD 1" and "F16 MFD 2", and
/// a pilot can bind its actions to their buttons. Quantum Wake reads the same
/// buttons for its MFD pages, so a button bound in both does two things at
/// once. Measured on this install, 2026-11-29: MFD 1 had game actions on 12 of
/// its buttons, and 5 of them overlapped Quantum Wake's defaults - Home (13)
/// also cycled the master mode, Back (15) also closed the doors.
/// </para>
/// <para>
/// The device is found by the product name the profile records for each
/// joystick instance, not by the instance number, which moves when devices are
/// plugged in a different order.
/// </para>
/// </remarks>
public static class CougarBindings
{
    public static string DeviceName(int cougar) => $"F16 MFD {cougar}";

    /// <summary>The game's button actions on one Cougar, by button number.</summary>
    public static IReadOnlyList<CougarGameButton> On(ControlProfile? profile, int cougar)
    {
        if (profile is null) return [];
        var name = DeviceName(cougar);
        return [.. profile.Bindings
            .Where(b => b.Input.Kind == InputKind.Button && b.Input.Modifiers.Count == 0)
            .Where(b => profile.DeviceOf(b.Input)?.Product is { } product
                && product.StartsWith(name, StringComparison.OrdinalIgnoreCase)
                // "F16 MFD 1" must not take "F16 MFD 10"'s buttons.
                && (product.Length == name.Length || !char.IsDigit(product[name.Length])))
            .Select(b => new CougarGameButton(b.Input.Index, b.ActionMap, b.Action, b.Input.Raw))
            .OrderBy(b => b.Button)];
    }
}
