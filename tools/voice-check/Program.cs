// Speaks voice commands with the Windows voices into WAV files and recognises
// each one against the copilot's grammar, as the listener builds it. This is
// the measurement docs/voice-commands.md quotes: a closed grammar pulls speech
// that is close to a command onto it, so a larger vocabulary has to be checked
// for commands heard as each other, not assumed to be fine.
//
//   dotnet run --project tools\voice-check -c Release -- --out checks.tsv
//
// Options:
//   --out <file>           the results, one line a wording (default voice-check.tsv)
//   --grammar <file>       recognise against these patterns instead, one a line,
//                          as --dump-grammar wrote them: how a change is compared
//                          with the grammar before it
//   --dump-grammar <file>  write the current grammar and stop
//   --dump-commands <file> write each command's patterns (id, map/action, pattern) and stop:
//                          how tests/Quantumwake.Tests/Fixtures/voice-commands-1.4.59.tsv
//                          was made
//   --only <id,id>         only these commands
//   --examples <n>         wordings a command besides its main phrase (default 3)
//   --say <file>           speak these sentences instead, one a line
//   --prefix <words>       spoken before every wording, e.g. copilot
//   --before, --after <ms> quiet spoken before and after each wording (default 0)
//
// Synthesised speech is clean and evenly paced, so these are upper bounds: a
// real voice through a headset over engine noise scores lower. What the run is
// good for is finding pairs the recogniser cannot tell apart even then.
using System.Globalization;
using System.IO;
using System.Speech.AudioFormat;
using System.Speech.Recognition;
using System.Speech.Synthesis;
using Quantumwake.Data;
using Quantumwake.Ocr;

string Arg(string name, string fallback)
{
    var at = Array.IndexOf(args, name);
    return at >= 0 && at + 1 < args.Length ? args[at + 1] : fallback;
}

var grammarLines = VoiceCommands.Grammar();
if (args.Contains("--dump-grammar"))
{
    File.WriteAllLines(Arg("--dump-grammar", "grammar.txt"), grammarLines);
    Console.WriteLine($"{grammarLines.Count} patterns written");
    return 0;
}
if (args.Contains("--dump-commands"))
{
    // Every command and its patterns, one a line: what a test pins when the
    // wordings a pilot already uses must not change.
    File.WriteAllLines(Arg("--dump-commands", "commands.tsv"),
        VoiceCommands.All.SelectMany(c => c.Phrases.Select(p => $"{c.Id}\t{c.ActionMap}/{c.Action}\t{p}")));
    Console.WriteLine($"{VoiceCommands.All.Count} commands written");
    return 0;
}
if (Arg("--grammar", "") is { Length: > 0 } grammarFile)
    grammarLines = [.. File.ReadAllLines(grammarFile).Where(l => l.Trim().Length > 0)];

if (WindowsSpeechListener.Recognizer() is not { } recogniser)
{
    Console.Error.WriteLine("This machine has no English speech recogniser: nothing can be measured.");
    return 1;
}

var only = Arg("--only", "").Split(',', StringSplitOptions.RemoveEmptyEntries).ToHashSet();
var examples = int.Parse(Arg("--examples", "3"), CultureInfo.InvariantCulture);
var before = int.Parse(Arg("--before", "0"), CultureInfo.InvariantCulture);
var after = int.Parse(Arg("--after", "0"), CultureInfo.InvariantCulture);
// Words spoken ahead of every wording, "copilot" being the one that matters.
// A wording that starts with a nasal ("next target", "nav mode", "mining
// mode") came back as nothing far more often when it was the file's first
// sound: David heard "next target" bare as nothing and "copilot next target"
// at 0.93 (2026-12-20). A pilot's words rarely start a recording, so the
// run with the prefix is the fairer one for those; both are worth having.
var prefix = Arg("--prefix", "").Trim();

// What is said: each command's main phrase and a few of its other wordings,
// then sentences that are no command, which should come back as nothing.
var said = new List<(string Expected, string Text)>();
foreach (var c in VoiceCommands.All.Where(c => only.Count == 0 || only.Contains(c.Id)))
{
    said.Add((c.Id, c.Phrase));
    foreach (var e in c.Examples(examples)) said.Add((c.Id, e));
}
if (only.Count == 0)
{
    foreach (var probe in Probes) said.Add(("", probe));
}
// Or exactly these sentences, one a line, each expected to be what the
// copilot makes of its words: how a wording is tried before it goes in.
if (Arg("--say", "") is { Length: > 0 } sayFile)
    said = [.. File.ReadAllLines(sayFile).Where(l => l.Trim().Length > 0).Select(l => (Id(l), l.Trim()))];

var wavs = Directory.CreateTempSubdirectory("qw-voice-check-").FullName;
using var synth = new SpeechSynthesizer();
var voices = synth.GetInstalledVoices().Where(v => v.Enabled && v.VoiceInfo.Culture.TwoLetterISOLanguageName == "en")
    .Select(v => v.VoiceInfo.Name).ToList();
if (voices.Count == 0)
{
    Console.Error.WriteLine("No English Windows voice is installed to speak the phrases.");
    return 1;
}

using var engine = new SpeechRecognitionEngine(recogniser);
// The recogniser adapts to the voice it hears by default, so the same run
// twice gave different counts (Mark: 151 heard right, then 139). Off, a run
// depends only on the grammar and the audio, which is what is being compared.
// The listener in the app leaves it on: a pilot's own voice is worth adapting to.
engine.UpdateRecognizerSetting("AdaptationOn", 0);
var started = DateTime.UtcNow;
engine.LoadGrammar(WindowsSpeechListener.Compile(grammarLines, recogniser.Culture));
Console.WriteLine($"{grammarLines.Count} patterns loaded in {(DateTime.UtcNow - started).TotalSeconds:0.0} s; {said.Count} wordings x {voices.Count} voices ({string.Join(", ", voices)})");

var format = new SpeechAudioFormatInfo(16000, AudioBitsPerSample.Sixteen, AudioChannel.Mono);
var rows = new List<Row>();
var n = 0;
foreach (var voice in voices)
{
    synth.SelectVoice(voice);
    foreach (var (expected, text) in said)
    {
        var wav = Path.Combine(wavs, $"{n++}.wav");
        synth.SetOutputToWaveFile(wav, format);
        // No quiet either side by default. It seemed the reason short commands
        // ("next target", "mining mode") came back as nothing, but quiet made
        // it worse: on the 48 commands of 1.4.59, David was heard right on 153
        // wordings with none, 117 with 300 ms before, 115 with 150 ms each side
        // (2026-12-20). --before and --after are there to try it again.
        var prompt = new PromptBuilder();
        if (before > 0) prompt.AppendBreak(TimeSpan.FromMilliseconds(before));
        prompt.AppendText(prefix.Length > 0 ? $"{prefix} {text}" : text);
        if (after > 0) prompt.AppendBreak(TimeSpan.FromMilliseconds(after));
        synth.Speak(prompt);
        synth.SetOutputToNull();

        engine.SetInputToWaveFile(wav);
        var result = engine.Recognize(TimeSpan.FromSeconds(10));
        engine.SetInputToNull();
        File.Delete(wav);

        var heard = result?.Text ?? "";
        var heardId = heard.Length == 0 ? "" : Id(heard);
        // The nearest rival: the best alternate the recogniser weighed that
        // would have pressed something else. Its score is how close it came.
        var rival = result?.Alternates.Where(a => Id(a.Text) != heardId).OrderByDescending(a => a.Confidence).FirstOrDefault();
        rows.Add(new Row(Short(voice), expected, text, heard, heardId, result?.Confidence ?? 0,
            rival?.Text ?? "", rival is null ? "" : Id(rival.Text), rival?.Confidence ?? 0));
        if (rows.Count % 100 == 0) Console.WriteLine($"  {rows.Count} of {said.Count * voices.Count}");
    }
}
Directory.Delete(wavs, true);

using (var output = new StreamWriter(Arg("--out", "voice-check.tsv")))
{
    output.WriteLine("voice\texpected\tsaid\theard\theard_id\tconfidence\tverdict\trival\trival_id\trival_confidence");
    foreach (var r in rows)
        output.WriteLine(string.Join('\t', r.Voice, r.Expected, r.Said, r.Heard, r.HeardId, r.Confidence.ToString("0.000", CultureInfo.InvariantCulture),
            r.Verdict, r.Rival, r.RivalId, r.RivalConfidence.ToString("0.000", CultureInfo.InvariantCulture)));
}

var commands = rows.Where(r => r.Expected.Length > 0).ToList();
Console.WriteLine();
Console.WriteLine($"{commands.Count} command wordings: {commands.Count(r => r.Verdict == "ok")} ok, {commands.Count(r => r.Verdict == "low")} under {Bar}, " +
    $"{commands.Count(r => r.Verdict == "none")} not heard, {commands.Count(r => r.Verdict == "WRONG")} heard as another command");
foreach (var r in commands.Where(r => r.Verdict == "WRONG"))
    Console.WriteLine($"  ! WRONG  {r.Voice,-5} '{r.Said}' ({r.Expected}) heard '{r.Heard}' ({r.HeardId}) {r.Confidence:0.00}");
foreach (var r in commands.Where(r => r.Verdict is "none" or "low"))
    Console.WriteLine($"  ! {r.Verdict,-5}  {r.Voice,-5} '{r.Said}' ({r.Expected}) heard '{r.Heard}' {r.Confidence:0.00}");
Console.WriteLine("Lowest scores heard right:");
foreach (var r in commands.Where(r => r.Verdict is "ok" or "low").OrderBy(r => r.Confidence).Take(15))
    Console.WriteLine($"  {r.Confidence:0.00}  {r.Voice,-5} '{r.Said}' ({r.Expected})");
Console.WriteLine("Closest rivals (another command's wording among the recogniser's alternates):");
foreach (var r in commands.Where(r => r.RivalId.Length > 0).OrderByDescending(r => r.RivalConfidence).Take(15))
    Console.WriteLine($"  {r.RivalConfidence:0.00}  {r.Voice,-5} '{r.Said}' ({r.Expected}) could be '{r.Rival}' ({r.RivalId})");
var probes = rows.Where(r => r.Expected.Length == 0).ToList();
Console.WriteLine($"{probes.Count} sentences that are no command: {probes.Count(r => r.Heard.Length == 0)} heard as nothing, " +
    $"{probes.Count(r => r.HeardId.Length > 0 && r.Confidence < Bar)} as a command under {Bar}, {probes.Count(r => r.HeardId.Length > 0 && r.Confidence >= Bar)} as a command over it");
foreach (var r in probes.Where(r => r.HeardId.Length > 0).OrderByDescending(r => r.Confidence))
    Console.WriteLine($"  {(r.Confidence >= Bar ? "!" : " ")} {r.Confidence:0.00}  {r.Voice,-5} '{r.Said}' heard '{r.Heard}' ({r.HeardId})");
return 0;

// The heard words as the copilot reads them: a command id, or the control
// word itself, or "" for nothing it acts on.
static string Id(string heard)
{
    var text = PhrasePattern.Normalise(heard);
    if (text is VoiceCommands.WakePhrase or VoiceCommands.SleepPhrase or VoiceCommands.SleepShort or VoiceCommands.ConfirmPhrase or VoiceCommands.CancelPhrase)
        return text;
    return VoiceCommands.ForPhrase(text)?.Id ?? "";
}

static string Short(string voice) => voice.Replace("Microsoft ", "").Replace(" Desktop", "-SAPI");

partial class Program
{
    /// <summary>The copilot's default bar (<see cref="VoiceCommandSettings.MinConfidence"/>).</summary>
    const double Bar = 0.7;

    /// <summary>
    /// Things a pilot says that are no command: chatter on comms, half a
    /// command, and the near misses the 1.2.5 measurement found.
    /// </summary>
    static readonly string[] Probes =
    [
        "what a lovely day", "shields to the side", "nice shot", "where are we going", "I need a drink",
        "contact on the scope", "is anyone there", "let's go mining tonight", "how much is that worth",
        "the lights are pretty", "power", "shields", "doors", "target", "mode", "copilot", "please",
        "land at the station", "open the cargo bay", "next", "fire", "stop", "go", "jump", "back off",
        "watch your six", "missile lock", "gear", "beam me up", "lock and load",
    ];
}

sealed record Row(string Voice, string Expected, string Said, string Heard, string HeardId, float Confidence,
    string Rival, string RivalId, float RivalConfidence)
{
    public string Verdict => Expected.Length == 0 ? (HeardId.Length == 0 ? "none" : "probe")
        : HeardId.Length == 0 ? "none"
        : HeardId != Expected ? "WRONG"
        : Confidence < 0.7 ? "low" : "ok";
}
