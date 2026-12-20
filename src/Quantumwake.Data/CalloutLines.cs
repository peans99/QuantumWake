namespace Quantumwake.Data;

/// <summary>
/// What the 1.4.9 telemetry callouts say, in one place so the lines can be
/// edited without reading the code that decides when to say them.
/// </summary>
/// <remarks>
/// <para>
/// Nicolas, 2026-12-19: "make some of those callout funny, specially like
/// crime stats". Each callout has a plain line, said when Settings →
/// Callouts → <i>Playful lines</i> is off, and playful ones, one picked each
/// time and never the same one twice running.
/// </para>
/// <para>
/// The fact comes first and the joke fits in the same breath: a callout is
/// heard mid-flight, and "Crime stat two" has to land before the punchline
/// does. The danger calls - hull, missile, hits, countermeasures, oxygen -
/// are not here and stay as they are.
/// </para>
/// <para>
/// <b>Editing a line.</b> Each line is a recorded clip in the voice pack
/// (src/Quantumwake.Ocr/Voices/af_bella). A line without a clip is said in
/// the Windows voice instead, and <c>TelemetryWatchTests</c> fails until it
/// is recorded: add the new text to <c>tools/voice-pack/make-pack.mjs</c> and
/// run it (docs/telemetry.md, "Callouts with a sense of humour").
/// </para>
/// </remarks>
public static class CalloutLines
{
    /// <summary>One callout's words: the plain line, and the playful ones to pick from.</summary>
    public sealed record Lines(string Plain, string[] Playful);

    /// <summary>
    /// Crime stat going up, by the level it went to: a wink at one, mock
    /// alarm at four and five. A level above five, should the game ever send
    /// one, is said as five.
    /// </summary>
    public static readonly IReadOnlyDictionary<int, Lines> CrimeUp = new Dictionary<int, Lines>
    {
        [1] = new("Crime stat one.",
        [
            "Crime stat one. Somebody noticed. Act natural.",
            "Crime stat one. Just a little paperwork, nothing to worry about.",
            "Crime stat one. A small smudge on a spotless record.",
        ]),
        [2] = new("Crime stat two.",
        [
            "Crime stat two. That is no longer a misunderstanding.",
            "Crime stat two. Security has learned how to spell your name.",
            "Crime stat two. Maybe stop doing whatever that was.",
        ]),
        [3] = new("Crime stat three.",
        [
            "Crime stat three. Your face is on a poster now. Not a flattering one.",
            "Crime stat three. You are officially somebody's paycheck.",
            "Crime stat three. Landing at a city is now a bold choice.",
        ]),
        [4] = new("Crime stat four.",
        [
            "Crime stat four. This is the part where the sirens start.",
            "Crime stat four. Bounty hunters are clearing their calendars for you.",
            "Crime stat four. Your mother would be very disappointed.",
        ]),
        [5] = new("Crime stat five.",
        [
            "Crime stat five. Alarm, alarm. Certified menace on board.",
            "Crime stat five. Every gun in the system would like a word.",
            "Crime stat five. Congratulations, you are the main event.",
        ]),
    };

    /// <summary>Crime stat back to zero.</summary>
    public static readonly Lines CrimeCleared = new("Crime stat cleared.",
    [
        "Crime stat cleared. Nobody needs to know about any of that.",
        "Crime stat cleared. Welcome back to polite society.",
        "Crime stat cleared. Your record is spotless. Officially.",
    ]);

    public static readonly Lines Armistice = new("Entering armistice zone.",
    [
        "Entering armistice zone. Weapons are now strictly decorative.",
        "Entering armistice zone. Play nice, everyone is watching.",
        "Entering armistice zone. Holster the attitude, pilot.",
    ]);

    public static readonly Lines QuantumArrival = new("Quantum arrival.",
    [
        "Quantum arrival. Please keep your limbs inside the ship.",
        "Quantum arrival. Hope you enjoyed the light show.",
        "Quantum arrival. Wake up, pilot, we are here.",
    ]);

    public static readonly Lines QuantumFuelLow = new("Quantum fuel low.",
    [
        "Quantum fuel low. Long jumps are now a matter of faith.",
        "Quantum fuel low. Refuel before it becomes a very long walk.",
        "Quantum fuel low. The next jump may be a short one.",
    ]);

    public static readonly Lines ContractEnding = new("Contract ends in under ten minutes.",
    [
        "Contract ends in under ten minutes. The client is tapping their watch.",
        "Contract ends in under ten minutes. Less sightseeing, more delivering.",
        "Contract ends in under ten minutes. Clock is ticking, pilot.",
    ]);

    /// <summary>Every line in the table, plain and playful, for the voice pack and its test.</summary>
    public static IEnumerable<string> All()
    {
        foreach (var lines in CrimeUp.Values.Append(CrimeCleared).Append(Armistice).Append(QuantumArrival).Append(QuantumFuelLow).Append(ContractEnding))
        {
            yield return lines.Plain;
            foreach (var line in lines.Playful) yield return line;
        }
    }
}

/// <summary>
/// Picks a playful line at random, never the one said last time, so a
/// callout heard twice in an evening does not sound like a recording. One
/// per callout kind; a pool of one has nothing else to pick.
/// </summary>
public sealed class LinePicker(Random? random = null)
{
    private readonly Random _random = random ?? Random.Shared;
    private string? _last;

    public string Pick(CalloutLines.Lines lines, bool playful)
    {
        if (!playful || lines.Playful.Length == 0) return lines.Plain;
        var pool = lines.Playful.Length > 1 ? lines.Playful.Where(l => l != _last).ToArray() : lines.Playful;
        return _last = pool[_random.Next(pool.Length)];
    }
}
