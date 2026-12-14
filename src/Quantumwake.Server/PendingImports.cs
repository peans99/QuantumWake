using System.Collections.Concurrent;
using Quantumwake.Core.Controls;
using Quantumwake.Core.Logging;

namespace Quantumwake.Server;

/// <summary>
/// Keybinding import files the app wrote that Star Citizen has not loaded
/// yet (1.2.143): written after the profile last was. Loading one with
/// <c>pp_rebindkeys</c> makes the game rewrite the profile, which ends the
/// wait; so does any later write of the profile, after which the file is
/// stale whether or not it was loaded.
/// </summary>
/// <remarks>
/// They matter in two places. The free-key offers must count their chords as
/// taken, or the next offer hands the same ones out again. And a page that
/// asks for keys must say that the keys it gave are waiting, rather than ask
/// again: the Stream Deck page offered RCtrl + Numpad + for Mining Operator
/// Mode on every visit, because the import it wrote at 15:03 sat unloaded
/// behind a profile last written at 14:07.
/// </remarks>
internal static class PendingImports
{
    internal sealed record Pending(string File, string Command, DateTime At, ControlProfile Profile);

    private static readonly ConcurrentDictionary<string, (DateTime At, ControlProfile? Profile)> Read = new(StringComparer.OrdinalIgnoreCase);

    public static IReadOnlyList<Pending> For(GameInstall? install) =>
        install is null ? [] : In(ControlsWatchService.ProfilePath(install), ControlsWatchService.MappingsFolder(install));

    /// <summary>The app's own import files newer than the profile, newest first.</summary>
    public static IReadOnlyList<Pending> In(string profilePath, string mappingsFolder)
    {
        try
        {
            if (!Directory.Exists(mappingsFolder)) return [];
            var since = File.Exists(profilePath) ? File.GetLastWriteTimeUtc(profilePath) : DateTime.MinValue;
            var pending = new List<Pending>();
            // Only the app's own: a layout the pilot exported by hand is theirs to load or not.
            foreach (var path in Directory.EnumerateFiles(mappingsFolder, "layout_quantumwake*_exported.xml"))
            {
                var at = File.GetLastWriteTimeUtc(path);
                if (at <= since) continue;
                if (Parsed(path, at) is not { } profile) continue;
                var file = Path.GetFileName(path);
                pending.Add(new Pending(file, $"pp_rebindkeys {file}", at, profile));
            }
            return [.. pending.OrderByDescending(p => p.At)];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return [];
        }
    }

    /// <summary>
    /// The newest waiting file that gives an action a keyboard key, with the
    /// key: an import holds the whole profile, so a binding it shares with the
    /// live one is not news and is skipped.
    /// </summary>
    public static (Pending File, ControlInput Input)? Waiting(IReadOnlyList<Pending> pending, ControlProfile? live, string actionMap, string action)
    {
        var had = (live?.Bindings ?? [])
            .Where(b => b.ActionMap == actionMap && b.Action == action)
            .Select(b => b.Input.Raw)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (var file in pending)
        {
            var given = file.Profile.Bindings.FirstOrDefault(b => b.ActionMap == actionMap && b.Action == action
                && b.Input.Kind != InputKind.None && b.Input.Raw.StartsWith("kb", StringComparison.OrdinalIgnoreCase) && !had.Contains(b.Input.Raw));
            if (given is not null) return (file, given.Input);
        }
        return null;
    }

    private static ControlProfile? Parsed(string path, DateTime at)
    {
        if (Read.TryGetValue(path, out var kept) && kept.At == at) return kept.Profile;
        ControlProfile? profile;
        try { profile = ControlProfile.Parse(File.ReadAllBytes(path)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or System.Xml.XmlException) { profile = null; }
        Read[path] = (at, profile);
        return profile;
    }
}
