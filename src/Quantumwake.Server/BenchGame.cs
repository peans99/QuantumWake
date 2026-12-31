using System.Net.Http.Json;
using Quantumwake.Data;

namespace Quantumwake.Server;

/// <summary>
/// The test bench standing in for Star Citizen (1.2.108): when the bench
/// starts this app it names itself in <c>QUANTUMWAKE_BENCH_GAME</c>, and the
/// app then counts the game as running and hands every key press to the bench
/// instead of to a window.
/// </summary>
/// <remarks>
/// <para>
/// Without it the MFD could be watched on the bench but not tested: a press
/// needs <c>StarCitizen</c> running and in front, the sandboxed server has no
/// keyboard at all (only the overlay supplies one), and even a key that got
/// through would land in whatever window was in front - the pilot's editor,
/// say. So under the bench no key is ever sent to Windows; the press goes to
/// the bench as the action it is, and the bench moves the made-up ship the way
/// the game would, so the lamp on the MFD answers the button.
/// </para>
/// <para>
/// Only an address on this machine is taken, read each time rather than once,
/// so a test can set and clear it.
/// </para>
/// </remarks>
public static class BenchGame
{
    public const string Variable = "QUANTUMWAKE_BENCH_GAME";

    public static Uri? Url =>
        Environment.GetEnvironmentVariable(Variable) is { Length: > 0 } text
        && Uri.TryCreate(text, UriKind.Absolute, out var url)
        && url.Scheme == Uri.UriSchemeHttp
        && url.IsLoopback
            ? url
            : null;
}

/// <summary>Presses go to the test bench as actions, never to a window. See <see cref="BenchGame"/>.</summary>
public sealed class BenchGameKeyboard(Uri bench) : IGameKeyboard
{
    private readonly HttpClient _http = new() { BaseAddress = bench, Timeout = TimeSpan.FromSeconds(3) };

    public KeyPress Press(KeyPlan plan) => Post(plan, null);

    // A key held under a finger reaches the bench as two halves, and the bench
    // times the hold between them.
    public KeyPress Down(KeyPlan plan) => Post(plan, "down");

    public void Up(KeyPlan plan) => Post(plan, "up");

    private KeyPress Post(KeyPlan plan, string? phase)
    {
        if (!plan.CanPress) return KeyPress.Not(plan.Why ?? "nothing to press");
        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, "game/press")
            {
                Content = JsonContent.Create(new
                {
                    action = plan.Action,
                    keys = plan.Keys,
                    shown = plan.Shown,
                    holdSeconds = plan.HoldSeconds,
                    taps = plan.Taps,
                    phase,
                }),
            };
            using var answer = _http.Send(request);
            return answer.IsSuccessStatusCode ? new KeyPress(true) : KeyPress.Not($"the test bench refused the press ({(int)answer.StatusCode})");
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException)
        {
            return KeyPress.Not("the test bench did not answer");
        }
    }

    /// <summary>No key is held on the bench: push-to-talk on the keyboard never reads as down.</summary>
    public bool IsDown(string key) => false;
}
