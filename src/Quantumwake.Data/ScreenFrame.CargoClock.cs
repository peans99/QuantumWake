using System.Text.RegularExpressions;

namespace Quantumwake.Data;

/// <summary>
/// The hangar's cargo transfer clock as one frame showed it.
/// </summary>
/// <param name="Pending">
/// What is left on the kiosk's "items pending transfer" confirmation, shown
/// once the trade has gone through; null when that dialog is not on the frame.
/// </param>
/// <param name="Estimate">
/// The kiosk's "EST. LOADING TIME" or "EST. UNLOADING TIME" beside the button,
/// before anything is confirmed; null when it is not on the frame.
/// </param>
/// <param name="Unloading">True when the estimate said UNLOADING - a sale - and false for LOADING.</param>
/// <param name="Ship">The ship the kiosk had selected, when the frame read as a kiosk.</param>
public sealed record CargoClockReading(TimeSpan? Pending, TimeSpan? Estimate, bool? Unloading, string? Ship);

public static partial class ScreenFrames
{
    /// <summary>The cargo transfer clock on a frame, or null when there is none.</summary>
    /// <remarks>
    /// <para>
    /// Two places on a commodity kiosk carry it. Before a trade is confirmed
    /// the panel beside the button gives an estimate: on 15 Dec 2026 at
    /// 22:44:14, selling 1,728 SCU from the Ironclad, Windows' engine read
    /// <c>EST.</c> / <c>UNLOADING TINE 00:</c> / <c>10:55</c> - the clock split
    /// across two lines, and the M read as N. The log wrote the sale at
    /// 22:44:48, and the confirmation at 22:44:51 read 00:10:53 (ONNX), so
    /// the estimate is the clock to the second: both end at 22:55:43-44.
    /// </para>
    /// <para>
    /// After the trade, the confirmation: TRANSACTION COMPLETE / SUCCESS /
    /// ITEMS PENDING TRANSFER / the clock / ACCEPT, over a dimmed kiosk. ONNX
    /// read the clock under the heading on all three confirmations of that
    /// evening. Windows' engine read the heading ("ITEns" and "ITENS") and
    /// none of the three clocks, nor anything of the kiosk behind - hence
    /// <see cref="CargoClockSecondLook"/>, and hence this is asked of every
    /// frame rather than of kiosks only.
    /// </para>
    /// </remarks>
    internal static CargoClockReading? ReadCargoClock(IReadOnlyList<ScreenTextLine> lines, KioskReading? kiosk)
    {
        TimeSpan? pending = null, estimate = null;
        bool? unloading = null;

        if (lines.FirstOrDefault(line => PendingHeading(line.Text)) is { } heading)
        {
            pending = lines
                .Where(line => line.Top > heading.Top && line.Top < heading.Top + heading.Height * 4)
                .Where(line => line.Left >= heading.Left - heading.Height * 4 && line.Left <= heading.Left + heading.Height * 16)
                .OrderBy(line => line.Top)
                .Select(line => ClockFigure(line.Text))
                .FirstOrDefault(left => left is not null);
        }

        foreach (var label in lines)
        {
            var m = EstimateLabel().Match(ScreenInsight.Plain(label.Text).ToUpperInvariant());
            if (!m.Success) continue;

            // The clock follows the label, on its own line or the same one:
            // "UNLOADING TINE 00:" then "10:55". Everything on the label's row
            // to its right, and failing that the line under it, read as one.
            var row = lines
                .Where(line => !ReferenceEquals(line, label))
                .Where(line => Math.Abs(line.Top - label.Top) <= label.Height * 0.7 && line.Left > label.Left)
                .OrderBy(line => line.Left)
                .Select(line => line.Text);
            var below = lines
                .Where(line => line.Top > label.Top + label.Height * 0.7 && line.Top < label.Top + label.Height * 2.5)
                .Where(line => Math.Abs(line.Left - label.Left) <= label.Height * 12)
                .OrderBy(line => line.Top)
                .Select(line => line.Text)
                .Take(1);
            var tail = TailAfterLabel().Replace(label.Text, "");

            estimate = ClockIn(tail + string.Concat(row)) ?? ClockIn(tail + string.Concat(below));
            if (estimate is not null)
            {
                unloading = m.Groups["un"].Success;
                break;
            }
        }

        if (pending is null && estimate is null) return null;
        return new CargoClockReading(pending, estimate, unloading, kiosk?.Ship ?? kiosk?.ShipRead);
    }

    /// <summary>"ITEMS PENDING TRANSFER", however the M came out.</summary>
    private static bool PendingHeading(string text) =>
        ScreenInsight.Plain(text).ToUpperInvariant().Contains("PENDINGTRANSFER", StringComparison.Ordinal);

    /// <summary>The first hh:mm:ss anywhere in a run of text, spaces dropped and letters for digits folded.</summary>
    private static TimeSpan? ClockIn(string text)
    {
        var folded = text.Replace(" ", "").Replace('O', '0').Replace('o', '0').Replace('I', '1').Replace('l', '1');
        var m = ClockAnywhere().Match(folded);
        return m.Success ? ClockFigure(m.Value) : null;
    }

    [GeneratedRegex(@"(?<un>UN)?LOADINGTI[MN]E")]
    private static partial Regex EstimateLabel();

    [GeneratedRegex(@"^.*?TI[MN]E", RegexOptions.IgnoreCase)]
    private static partial Regex TailAfterLabel();

    [GeneratedRegex(@"\d{1,2}:\d{2}:\d{2}")]
    private static partial Regex ClockAnywhere();
}

/// <summary>
/// The kiosk confirmation's clock, read again up close when the whole read
/// had its heading and not the clock under it.
/// </summary>
/// <remarks>
/// Windows' engine did that on all three confirmations of 15 Dec 2026; ONNX
/// read all three from the whole frame. The patch is the heading's width and
/// four of its line heights below it, at twice the size.
/// </remarks>
public static class CargoClockSecondLook
{
    private static readonly ScreenTreatment Closer = new(Scale: 2, Shear: 0);

    public static async Task<IReadOnlyList<ScreenTextLine>> TakeAsync(
        IReadOnlyList<ScreenTextLine> lines, WalletSecondLook.PatchReader read, CancellationToken token = default)
    {
        var heading = lines.FirstOrDefault(line =>
            ScreenInsight.Plain(line.Text).ToUpperInvariant().Contains("PENDINGTRANSFER", StringComparison.Ordinal));
        if (heading is null) return lines;

        var h = heading.Height;
        bool Under(ScreenTextLine line) =>
            line.Top > heading.Top && line.Top < heading.Top + h * 4
            && line.Left >= heading.Left - h * 4 && line.Left <= heading.Left + h * 16;

        if (lines.Any(line => Under(line) && ScreenFrames.ClockFigure(line.Text) is not null)) return lines;

        try
        {
            var patch = new ScreenPatch(heading.Left - h * 4, heading.Top + h * 0.8, h * 22, h * 3.5);
            var clocks = (await read(patch, Closer, token))
                .Where(line => ScreenFrames.ClockFigure(line.Text) is not null)
                .Where(Under)
                .ToList();
            return clocks.Count == 0 ? lines : [.. lines, .. clocks];
        }
        catch (Exception) when (!token.IsCancellationRequested)
        {
            // Not read again: the estimate and the Fleet Manager are still there.
            return lines;
        }
    }
}
