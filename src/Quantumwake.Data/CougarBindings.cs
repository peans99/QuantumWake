using Quantumwake.Core.Controls;

namespace Quantumwake.Data;

/// <summary>One Cougar MFD button the game itself has an action on.</summary>
/// <param name="Input">The binding exactly as the profile writes it, <c>js6_button16</c>, which is what removing it names.</param>
/// <param name="ActivationMode">The profile's mode on that binding - <c>hold</c> - kept so a binding given back presses the same way.</param>
public sealed record CougarGameButton(int Button, string ActionMap, string Action, string Input = "", string? ActivationMode = null);

/// <summary>
/// A Cougar binding Quantum Wake took off the game (1.2.104), kept so it can
/// be given back. By Cougar and button rather than by input: <c>js6</c> is
/// whatever the game enumerated sixth, and by the time the pilot hands the
/// buttons back the Cougar may be <c>js5</c>.
/// </summary>
public sealed record CougarHandedOver(int Cougar, int Button, string ActionMap, string Action, string? ActivationMode = null);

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
            .Where(b => IsCougar(profile.DeviceOf(b.Input)?.Product, cougar))
            .Select(b => new CougarGameButton(b.Input.Index, b.ActionMap, b.Action, b.Input.Raw, b.ActivationMode))
            .OrderBy(b => b.Button)];
    }

    private static bool IsCougar(string? product, int cougar)
    {
        var name = DeviceName(cougar);
        return product is not null
            && product.StartsWith(name, StringComparison.OrdinalIgnoreCase)
            // "F16 MFD 1" must not take "F16 MFD 10"'s buttons.
            && (product.Length == name.Length || !char.IsDigit(product[name.Length]));
    }

    /// <summary>Every game binding on both Cougars, in the form kept when they are handed to the app.</summary>
    public static IReadOnlyList<CougarHandedOver> Both(ControlProfile? profile) =>
        [.. new[] { 1, 2 }.SelectMany(c => On(profile, c).Select(b => new CougarHandedOver(c, b.Button, b.ActionMap, b.Action, b.ActivationMode)))];

    /// <summary>
    /// The changes that put handed-over bindings back on the Cougars, on
    /// whichever joystick number each Cougar has in the profile now. A binding
    /// already back is left out, and one on a Cougar the profile has no line
    /// for - unplugged when the game last wrote it - comes back as unplugged
    /// rather than guessed onto another stick.
    /// </summary>
    public static (IReadOnlyList<BindingChange> Changes, IReadOnlyList<CougarHandedOver> Unplugged) GiveBack(
        ControlProfile? profile, IEnumerable<CougarHandedOver> handedOver)
    {
        var changes = new List<BindingChange>();
        var unplugged = new List<CougarHandedOver>();
        var present = Both(profile).Select(b => (b.Cougar, b.Button, b.ActionMap, b.Action)).ToHashSet();
        foreach (var b in handedOver.DistinctBy(b => (b.Cougar, b.Button, b.ActionMap, b.Action)))
        {
            if (present.Contains((b.Cougar, b.Button, b.ActionMap, b.Action))) continue;
            var device = profile?.Joysticks.FirstOrDefault(d => IsCougar(d.Product, b.Cougar));
            if (device is null) { unplugged.Add(b); continue; }
            // Alongside: one button can carry two actions (Back carried both
            // door actions on this install), and the ordinary change moves an
            // input off every other action, so the second would take it from
            // the first.
            changes.Add(new BindingChange(b.ActionMap, b.Action, $"{device.Key}_button{b.Button}", ActivationMode: b.ActivationMode, Alongside: true));
        }
        return (changes, unplugged);
    }
}
