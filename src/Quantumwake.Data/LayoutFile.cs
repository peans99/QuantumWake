namespace Quantumwake.Data;

/// <summary>
/// How the layouts a pilot saves by name are put on disk: the Now page's, the
/// Actions page's and the cockpit display's (1.4.54).
/// </summary>
/// <remarks>
/// Each store keeps one small JSON file and rewrote it in place. A crash or a
/// power cut part-way through leaves half a file; the next start reads half a
/// file as no layouts at all, and the first save after that writes the empty
/// list over what was left. An evening spent arranging a deck is not much
/// data and a good deal of work, so the file is written beside itself and
/// moved over, and one that will not parse is set aside before anything can
/// write over it.
/// </remarks>
internal static class LayoutFile
{
    /// <summary>Writes the file whole or not at all.</summary>
    public static void Write(string path, string json)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var beside = path + ".tmp";
        File.WriteAllText(beside, json);
        File.Move(beside, path, overwrite: true);
    }

    /// <summary>Keeps a copy of a file that would not parse, as <c>name.unreadable</c>; the newest such copy only.</summary>
    public static void SetAside(string path)
    {
        try
        {
            File.Copy(path, path + ".unreadable", overwrite: true);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // Nothing more can be done for it, and the start must not fail over it.
        }
    }
}
