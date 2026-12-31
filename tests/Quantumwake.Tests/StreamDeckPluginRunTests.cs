using System.ComponentModel;
using System.Diagnostics;

namespace Quantumwake.Tests;

/// <summary>
/// The plugin's own code, run in Node against a stand-in app (plugin-run.mjs,
/// which says what each step is). Until 1.4.79 this was done by hand when the
/// plugin changed; it holds a key down in the game, which is too much to leave
/// to remembering.
/// </summary>
/// <remarks>
/// Stands down on a machine without Node, as the screen-reading tests do without
/// Windows' reader: that is nothing to do with the code.
/// </remarks>
public class StreamDeckPluginRunTests
{
    [Fact]
    public async Task The_plugin_holds_a_key_with_the_finger_and_says_every_no_on_the_key()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "Directory.Build.props"))) dir = dir.Parent;
        var scratch = Directory.CreateTempSubdirectory("qw-plugin-");
        try
        {
            var start = new ProcessStartInfo("node")
            {
                RedirectStandardOutput = true, RedirectStandardError = true, UseShellExecute = false, CreateNoWindow = true,
            };
            start.ArgumentList.Add(Path.Combine(dir!.FullName, "tests", "Quantumwake.Tests", "plugin-run.mjs"));
            start.ArgumentList.Add(Path.Combine(dir.FullName, "integrations", "streamdeck", "com.nlebel.starcitizen.sdPlugin"));
            start.ArgumentList.Add(scratch.FullName);
            Process? node;
            try { node = Process.Start(start); }
            catch (Win32Exception) { return; }
            using (node)
            {
                var said = node!.StandardOutput.ReadToEndAsync();
                var wrong = node.StandardError.ReadToEndAsync();
                using var limit = new CancellationTokenSource(TimeSpan.FromMinutes(1));
                try { await node.WaitForExitAsync(limit.Token); }
                catch (OperationCanceledException) { node.Kill(entireProcessTree: true); }
                Assert.True(node.ExitCode == 0, $"{await said}\n{await wrong}");
                Assert.Contains("ok a key is down while the finger is", await said);
            }
        }
        finally
        {
            try { scratch.Delete(recursive: true); } catch (IOException) { }
        }
    }
}
