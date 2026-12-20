namespace Quantumwake.Server;

/// <summary>
/// Which ships the priced fleet holds besides the ones the logs saw flown.
/// </summary>
internal static class FleetAssets
{
    /// <summary>
    /// The ships a photographed loadout names that no flight log does, each
    /// once, as the photograph wrote them. Names are compared without case,
    /// as the Fleet page does when it joins the two lists: the screen reader
    /// and the log do not always agree on capitals.
    /// </summary>
    public static IReadOnlyList<string> PhotographedOnly(IEnumerable<string> flown, IEnumerable<string?> photographed)
    {
        var seen = new HashSet<string>(flown, StringComparer.OrdinalIgnoreCase);
        var only = new List<string>();
        foreach (var name in photographed)
            if (!string.IsNullOrWhiteSpace(name) && seen.Add(name))
                only.Add(name);
        return only;
    }
}
