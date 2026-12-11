using Quantumwake.Core.Logging;
using Quantumwake.Data;
using Quantumwake.LogSim;

namespace Quantumwake.Tests;

/// <summary>
/// Folders of old logs read besides the install's own.
/// </summary>
/// <remarks>
/// For a pilot whose logs outlived the game folder that wrote them - copied
/// off before a Windows reinstall, left on an old drive. Driven through real
/// folders and real scans, with the simulator's logs, because what matters is
/// what the store ends up holding: each session once, under the id its own
/// backup would have had.
/// </remarks>
public sealed class LogFolderTests : IDisposable
{
    private static readonly DateTimeOffset Start = new(2026, 8, 24, 20, 0, 0, TimeSpan.Zero);

    private readonly string _root = Path.Combine(Path.GetTempPath(), $"qw-logfolders-{Guid.NewGuid():N}");
    private readonly string _install;
    private readonly string _kept;
    private readonly SessionStore _store = new(":memory:");
    private readonly LogLibrary _library;
    private readonly GameInstall _game;
    private readonly string _backup;

    public LogFolderTests()
    {
        _install = Path.Combine(_root, "LIVE");
        _kept = Path.Combine(_root, "kept", "StarCitizen", "LIVE");
        Directory.CreateDirectory(Path.Combine(_install, "logbackups"));
        Directory.CreateDirectory(Path.Combine(_kept, "logbackups"));

        _game = new GameInstall("LIVE", _install);
        _library = new LogLibrary(_store);

        _backup = Backup(Path.Combine(_install, "logbackups"), "cargo-run", Start.AddDays(-1));
        Write(_game.GameLogPath, "contract-complete", Start);
    }

    public void Dispose()
    {
        _store.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        if (Directory.Exists(_root)) Directory.Delete(_root, recursive: true);
    }

    private static void Write(string path, string scenario, DateTimeOffset at)
    {
        using (var writer = new LogWriter(path))
            ScenarioRunner.Run(writer, Assert.IsType<ScenarioDefinition>(ScenarioCatalogue.Find(scenario)), at);
    }

    /// <summary>A rotated log, named as the game names it: "Game" and its first line's attachment.</summary>
    private static string Backup(string folder, string scenario, DateTimeOffset at)
    {
        var loose = Path.Combine(folder, $"{Guid.NewGuid():N}.tmp");
        Write(loose, scenario, at);

        var named = Path.Combine(folder, $"Game{LogLibrary.BackupName(loose)}.log");
        File.Move(loose, named);
        return named;
    }

    [Fact]
    public void Logs_in_a_listed_folder_are_read_with_the_install()
    {
        Backup(Path.Combine(_kept, "logbackups"), "cargo-run", Start.AddDays(-80));
        Backup(Path.Combine(_kept, "logbackups"), "cargo-run", Start.AddDays(-79));
        _store.AddLogFolder(Path.Combine(_root, "kept"), Start);

        Assert.Equal(4, _library.Scan(_game));
        Assert.Equal(4, _store.Count());
    }

    /// <summary>
    /// A folder copied from the game and still listed beside it: the same
    /// backup in both places is one session, and reading it from both would
    /// re-parse it twice every scan for nothing.
    /// </summary>
    [Fact]
    public void A_copy_of_a_backup_the_install_has_is_not_read_again()
    {
        File.Copy(_backup, Path.Combine(_kept, "logbackups", Path.GetFileName(_backup)));
        _store.AddLogFolder(_kept, Start);

        Assert.Equal(2, LogLibrary.LogFiles(_game, _store.LogFolders()).Count);
        Assert.Equal(2, _library.Scan(_game));
        Assert.Equal(0, _library.Scan(_game));
    }

    /// <summary>
    /// The old machine's last session was still Game.log when it was copied.
    /// Filed as "Game" it would overwrite the live session; filed under its
    /// backup name it is the session its backup would have been.
    /// </summary>
    [Fact]
    public void A_loose_Game_log_is_filed_under_the_name_its_backup_would_have()
    {
        var loose = Path.Combine(_kept, "Game.log");
        Write(loose, "cargo-run", new DateTimeOffset(2026, 6, 3, 21, 15, 0, TimeSpan.Zero));
        _store.AddLogFolder(_kept, Start);

        _library.Scan(_game);

        Assert.Equal(3, _store.Count());
        var ids = _store.Ingested().Select(i => i.SessionId).ToList();
        Assert.Contains("Game", ids);
        Assert.Contains(ids, id => id.StartsWith("Game Build(", StringComparison.Ordinal) && id.Contains("03 Jun 26 (21 15 00)"));
    }

    /// <summary>
    /// Explorer's "Game Build(…) - Copy.log" is the same session under another
    /// name; filed by its name it would be counted a second time.
    /// </summary>
    [Fact]
    public void A_renamed_copy_of_a_backup_the_install_has_is_still_one_session()
    {
        File.Copy(_backup, Path.Combine(_kept, Path.GetFileNameWithoutExtension(_backup) + " - Copy.log"));
        _store.AddLogFolder(_kept, Start);

        Assert.Equal(2, LogLibrary.LogFiles(_game, _store.LogFolders()).Count);
        _library.Scan(_game);
        Assert.Equal(2, _store.Count());
    }

    [Fact]
    public void A_log_that_is_not_the_game_s_is_left_alone()
    {
        File.WriteAllText(Path.Combine(_kept, "launcher.log"), "[info] something else entirely\n");
        _store.AddLogFolder(_kept, Start);

        Assert.Empty(LogLibrary.GameLogsIn(_kept));
        Assert.Equal(2, _library.Scan(_game));
    }

    [Fact]
    public void A_folder_that_is_not_there_reads_nothing_and_breaks_nothing()
    {
        _store.AddLogFolder(Path.Combine(_root, "unplugged-drive"), Start);

        Assert.Equal(2, _library.Scan(_game));
    }

    [Fact]
    public void The_scan_record_lists_the_folder_s_logs_with_the_install_s()
    {
        Backup(Path.Combine(_kept, "logbackups"), "cargo-run", Start.AddDays(-80));
        _store.AddLogFolder(_kept, Start);
        _library.Scan(_game);

        var report = ScanHistory.Build(_game, _store);

        Assert.Equal(3, report.Files.Count);
        Assert.All(report.Files, f => Assert.Equal(ScanHistory.Current, f.State));
    }

    [Fact]
    public void A_removed_folder_is_no_longer_walked()
    {
        Backup(Path.Combine(_kept, "logbackups"), "cargo-run", Start.AddDays(-80));
        _store.AddLogFolder(_kept, Start);

        Assert.True(_store.RemoveLogFolder(_kept.ToUpperInvariant()));
        Assert.Equal(2, LogLibrary.LogFiles(_game, _store.LogFolders()).Count);
    }
}
