using System.Globalization;

namespace Quantumwake.LogSim;

/// <summary><c>--telemetry-mock [--port 2942] [--control-port 2943] [--replay file.bin]</c></summary>
internal static class TelemetryMockCommand
{
    public static async Task<int> Run(string[] args)
    {
        string? Option(string name)
        {
            var i = Array.IndexOf(args, name);
            return i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
        }

        // 2942 is the game's own port. Taking it means the app needs no change
        // of address, and it also means the mock cannot start while the game
        // serves: Kestrel refuses the port, which is the right answer.
        var port = int.TryParse(Option("--port"), CultureInfo.InvariantCulture, out var p) ? p : 2942;
        var controlPort = int.TryParse(Option("--control-port"), CultureInfo.InvariantCulture, out var c) ? c : port + 1;

        ITelemetryScript script = Option("--replay") is { } file ? new TelemetryReplay(file) : new TelemetryFlight();
        await using var mock = new TelemetryMock(script);
        try
        {
            await mock.StartAsync(port, controlPort);
        }
        catch (IOException e)
        {
            Console.Error.WriteLine($"Port {port} or {controlPort} is taken ({e.Message}). Is Star Citizen running? Use --port to pick another.");
            return 1;
        }

        Console.WriteLine($"Telemetry mock: {script.Name}");
        Console.WriteLine($"  stream   {mock.Endpoint}  (the game's address{(port == 2942 ? "" : " is 2942: point Settings at this one")})");
        Console.WriteLine($"  control  {mock.ControlUrl}");
        Console.WriteLine("  Ctrl+C to stop.");

        using var stop = new CancellationTokenSource();
        Console.CancelKeyPress += (_, e) => { e.Cancel = true; stop.Cancel(); };
        try { await Task.Delay(Timeout.Infinite, stop.Token); }
        catch (OperationCanceledException) { }
        return 0;
    }
}
