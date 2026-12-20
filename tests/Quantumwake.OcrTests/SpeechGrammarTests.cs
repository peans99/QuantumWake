using System.Globalization;
using System.Speech.Recognition;
using Quantumwake.Data;
using Quantumwake.Ocr;

namespace Quantumwake.OcrTests;

/// <summary>
/// The copilot's grammar has to load, or the listener throws on every tick
/// and no command is heard at all - which the parser suite cannot see,
/// because the grammar is only compiled by System.Speech on Windows.
/// </summary>
/// <remarks>
/// 1.4.61 found it the hard way: with the scan-screen commands added,
/// GrammarBuilder refused the whole grammar with "'' rule reference not
/// defined in this grammar". Loading it into a recogniser needs one, so that
/// half stands down on a machine without an English speech pack, as the OCR
/// tests do without an OCR engine.
/// </remarks>
public class SpeechGrammarTests
{
    [Fact]
    public void The_whole_copilot_grammar_compiles_and_loads()
    {
        var phrases = VoiceCommands.Grammar();
        var grammar = WindowsSpeechListener.Compile(phrases, CultureInfo.GetCultureInfo("en-US"));
        Assert.Equal("copilot", grammar.Name);

        if (WindowsSpeechListener.Recognizer() is not { } info) return;
        using var engine = new SpeechRecognitionEngine(info);
        engine.LoadGrammar(WindowsSpeechListener.Compile(phrases, info.Culture));
        Assert.Single(engine.Grammars);
    }

    /// <summary>
    /// The three patterns that were enough to break GrammarBuilder, each a
    /// word or two in groups that read alike. Kept as they were so the
    /// builder underneath cannot quietly go back.
    /// </summary>
    [Fact]
    public void Groups_that_read_alike_do_not_break_it()
    {
        string[] phrases = ["[s|t] page", "(s|t) contact", "[s|t] contact"];
        var grammar = WindowsSpeechListener.Compile(phrases, CultureInfo.GetCultureInfo("en-US"));
        Assert.NotNull(grammar);

        if (WindowsSpeechListener.Recognizer() is not { } info) return;
        using var engine = new SpeechRecognitionEngine(info);
        engine.LoadGrammar(WindowsSpeechListener.Compile(phrases, info.Culture));
        Assert.Single(engine.Grammars);
    }
}
