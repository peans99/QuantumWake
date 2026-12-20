using System.Globalization;
using System.Speech.Recognition;
using System.Speech.Recognition.SrgsGrammar;
using Quantumwake.Data;

namespace Quantumwake.Ocr;

/// <summary>
/// Listens for the copilot's phrases with the speech recogniser Windows
/// carries on the machine (SAPI, "Microsoft Speech Recognizer 8.0").
/// </summary>
/// <remarks>
/// <para>
/// The desktop recogniser rather than Windows.Media.SpeechRecognition: it
/// runs on the machine with no network and no "online speech recognition"
/// switch, it is what VoiceAttack listens with, and a grammar of a few dozen
/// fixed phrases is the job it is best at. Found on this PC as MS-1033-80-DESK
/// (en-US) on 2026-11-07. A Windows install with no English speech pack has
/// none, and <see cref="Available"/> says so.
/// </para>
/// <para>
/// Audio never leaves the recogniser: nothing is recorded or kept, and the app
/// sees only the phrase matched and its score.
/// </para>
/// </remarks>
public sealed class WindowsSpeechListener : ISpeechListener, IDisposable
{
    private readonly Lock _gate = new();
    private SpeechRecognitionEngine? _engine;
    private Action<HeardPhrase>? _heard;
    private IReadOnlyList<string> _phrases = [];
    private string? _trouble;

    public bool Available { get; } = Recognizer() is not null;

    public string? Trouble
    {
        get { lock (_gate) return _trouble; }
    }

    public void Listen(IReadOnlyList<string> phrases, Action<HeardPhrase> heard)
    {
        lock (_gate)
        {
            _heard = heard;
            if (_engine is not null && phrases.SequenceEqual(_phrases)) return;
            StopLocked();
            if (Recognizer() is not { } info)
            {
                _trouble = "Windows has no English speech recogniser installed";
                return;
            }
            try
            {
                var engine = new SpeechRecognitionEngine(info);
                engine.LoadGrammar(Compile(phrases, info.Culture));
                engine.SpeechRecognized += OnRecognized;
                engine.SetInputToDefaultAudioDevice();
                engine.RecognizeAsync(RecognizeMode.Multiple);
                _engine = engine;
                _phrases = [.. phrases];
                _trouble = null;
            }
            catch (InvalidOperationException)
            {
                // SetInputToDefaultAudioDevice throws this with no recording
                // device, and also when Windows' microphone privacy switch
                // keeps desktop apps away from it.
                _trouble = "no microphone could be opened - check one is plugged in, and that Windows Settings → Privacy → Microphone lets desktop apps use it";
            }
            catch (Exception e) when (e is UnauthorizedAccessException or System.Runtime.InteropServices.COMException)
            {
                _trouble = "Windows would not start the speech recogniser";
            }
        }
    }

    public void Stop()
    {
        lock (_gate) StopLocked();
    }

    private void StopLocked()
    {
        if (_engine is not { } engine) return;
        _engine = null;
        _phrases = [];
        engine.SpeechRecognized -= OnRecognized;
        try { engine.RecognizeAsyncCancel(); } catch (InvalidOperationException) { /* already stopped */ }
        engine.Dispose();
    }

    private void OnRecognized(object? sender, SpeechRecognizedEventArgs e)
    {
        Action<HeardPhrase>? heard;
        lock (_gate) heard = _heard;
        heard?.Invoke(new HeardPhrase(e.Result.Text, e.Result.Confidence, DateTimeOffset.UtcNow));
    }

    /// <summary>
    /// The phrases as one grammar, the way the listener loads them. Public so
    /// tools/voice-check measures recognition against exactly this grammar
    /// rather than a copy of how it is built (1.4.61).
    /// </summary>
    /// <remarks>
    /// Written as an SRGS document rather than with GrammarBuilder since
    /// 1.4.61. GrammarBuilder merges parts that read alike, and three of the
    /// scan-screen commands as first written - "(previous|last) [scan|scanning]
    /// page", "next (scan|scanning) contact", "(previous|last) [scan|scanning]
    /// contact" - were enough for it to refuse the whole grammar with "'' rule reference
    /// not defined in this grammar"; the same three words as "[s|t] page",
    /// "(s|t) contact", "[s|t] contact" failed alike. An SRGS document is
    /// compiled as written. It is not recognised identically: the 1.4.59
    /// grammar, spoken by five Windows voices (880 wordings), came back right
    /// 654 times as SRGS against 657 as GrammarBuilder, and wrong 38 times
    /// against 39. David's "maximum power to the shields", heard as "less
    /// power to the shields" at 0.999 before, is heard right at 0.93; Mark's
    /// "more power to engines" now loses its "more" (0.82). docs/voice-commands.md
    /// has the rest.
    /// </remarks>
    public static Grammar Compile(IReadOnlyList<string> phrases, CultureInfo culture)
    {
        // Each phrase is a pattern, handed over as its structure rather
        // than every sentence it allows (1.2.5): the shields alone run to
        // thousands of wordings.
        var root = new SrgsRule("copilot") { Scope = SrgsRuleScope.Public };
        root.Add(new SrgsOneOf([.. phrases.Select(p => Item(PhrasePattern.Parse(p).Parts))]));
        var document = new SrgsDocument { Culture = culture, Mode = SrgsGrammarMode.Voice, Root = root };
        document.Rules.Add(root);
        return new Grammar(document) { Name = "copilot" };
    }

    /// <summary>A pattern as SRGS: words in order, a group as one-of, optional when it may be left out.</summary>
    private static SrgsItem Item(IReadOnlyList<PhrasePattern.Part> run)
    {
        var item = new SrgsItem();
        foreach (var part in run)
        {
            switch (part)
            {
                case PhrasePattern.Word word:
                    item.Add(new SrgsItem(word.Text));
                    break;
                case PhrasePattern.Group group:
                    var choice = new SrgsItem(group.Optional ? 0 : 1, 1);
                    choice.Add(new SrgsOneOf([.. group.Choices.Select(Item)]));
                    item.Add(choice);
                    break;
            }
        }
        return item;
    }

    /// <summary>The English recogniser, US first, or null when the machine has none.</summary>
    public static RecognizerInfo? Recognizer()
    {
        try
        {
            var installed = SpeechRecognitionEngine.InstalledRecognizers();
            return installed.FirstOrDefault(r => r.Culture.Name == "en-US")
                ?? installed.FirstOrDefault(r => r.Culture.TwoLetterISOLanguageName == "en");
        }
        catch (Exception e) when (e is PlatformNotSupportedException or System.Runtime.InteropServices.COMException or CultureNotFoundException)
        {
            return null;
        }
    }

    public void Dispose() => Stop();
}
