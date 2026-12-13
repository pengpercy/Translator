using System.Text.RegularExpressions;
using Translator.Core.Models;

namespace Translator.Core.Parsing;

/// <summary>
/// Parses NextAI Translator's word-mode LLM output into a structured WordEntry
/// for rendering the native macOS dictionary card.
/// </summary>
public static partial class WordEntryParser
{
    public static WordEntry? TryParse(string rawText, string fallbackWord, string fallbackLanguageLabel)
    {
        if (string.IsNullOrWhiteSpace(rawText))
            return null;

        var lines = rawText
            .Replace("\r\n", "\n")
            .Split('\n')
            .Select(l => l.Trim())
            .Where(l => l.Length > 0)
            .ToList();

        if (lines.Count == 0)
            return null;

        string word = fallbackWord.Trim();
        string? originalForm = null;
        string languageLabel = fallbackLanguageLabel;
        string? phonetic = null;
        var senses = new List<WordSense>();
        var examples = new List<WordExample>();
        string? etymology = null;

        var section = 0; // 0 = header/senses, 1 = examples, 2 = etymology
        int lineIdx = 0;

        // First line: <word> or <word> (<original form>)
        var firstLine = lines[0];
        if (!firstLine.StartsWith('[') && !firstLine.StartsWith("例句") && !firstLine.StartsWith("Examples", StringComparison.OrdinalIgnoreCase))
        {
            var parenMatch = WordWithOriginalRegex().Match(firstLine);
            if (parenMatch.Success)
            {
                word = parenMatch.Groups[1].Value.Trim();
                var orig = parenMatch.Groups[2].Value.Trim();
                if (!string.IsNullOrWhiteSpace(orig) && !string.Equals(orig, word, StringComparison.OrdinalIgnoreCase))
                    originalForm = orig;
            }
            else if (firstLine.Length <= 60)
            {
                word = firstLine.Trim('*', '`', ' ');
            }
            lineIdx = 1;
        }

        for (; lineIdx < lines.Count; lineIdx++)
        {
            var line = lines[lineIdx];

            if (line.StartsWith("例句", StringComparison.Ordinal) ||
                line.StartsWith("Examples", StringComparison.OrdinalIgnoreCase))
            {
                section = 1;
                var afterColon = StripHeading(line);
                if (!string.IsNullOrWhiteSpace(afterColon))
                    TryAddExample(afterColon, examples);
                continue;
            }

            if (line.StartsWith("词源", StringComparison.Ordinal) ||
                line.StartsWith("Etymology", StringComparison.OrdinalIgnoreCase))
            {
                section = 2;
                var afterColon = StripHeading(line);
                if (!string.IsNullOrWhiteSpace(afterColon))
                    etymology = afterColon;
                continue;
            }

            if (section == 2)
            {
                etymology = string.IsNullOrWhiteSpace(etymology) ? line : $"{etymology} {line}";
                continue;
            }

            if (section == 1)
            {
                TryAddExample(line, examples);
                continue;
            }

            // Section 0: language + phonetic line e.g. "[英语]· / /ɪkˈsplɔːr/" or "[English] · /ɪkˈsplɔːr/"
            var langPhonetic = LangPhoneticRegex().Match(line);
            if (langPhonetic.Success && phonetic is null)
            {
                var lang = langPhonetic.Groups[1].Value.Trim();
                if (!string.IsNullOrWhiteSpace(lang))
                    languageLabel = lang;
                var rawPhonetic = langPhonetic.Groups[2].Value.Trim().Trim('/');
                if (!string.IsNullOrWhiteSpace(rawPhonetic) && rawPhonetic != "false")
                    phonetic = $"/{rawPhonetic}/";
                continue;
            }

            // Sense line: "[v.] 探索，探测" or "v. 探索，探测"
            var bracketSense = BracketSenseRegex().Match(line);
            if (bracketSense.Success)
            {
                var pos = bracketSense.Groups[1].Value.Trim();
                var meaning = bracketSense.Groups[2].Value.Trim().TrimEnd(']');
                if (!string.IsNullOrWhiteSpace(meaning))
                {
                    senses.Add(new WordSense(pos, meaning));
                    continue;
                }
            }

            var plainSense = PlainSenseRegex().Match(line);
            if (plainSense.Success)
            {
                senses.Add(new WordSense(plainSense.Groups[1].Value.Trim(), plainSense.Groups[2].Value.Trim()));
                continue;
            }

            // If we haven't found phonetic yet and the line contains /.../
            if (phonetic is null)
            {
                var slashMatch = SlashPhoneticRegex().Match(line);
                if (slashMatch.Success)
                {
                    phonetic = $"/{slashMatch.Groups[1].Value.Trim()}/";
                    continue;
                }
            }
        }

        if (senses.Count == 0 && examples.Count == 0 && phonetic is null)
            return null;

        return new WordEntry(
            Word: word,
            OriginalForm: originalForm,
            LanguageLabel: languageLabel,
            Phonetic: phonetic,
            Senses: senses,
            Examples: examples,
            Etymology: etymology,
            RawText: rawText);
    }

    public static string BuildSummary(WordEntry entry)
    {
        if (entry.Senses.Count > 0)
        {
            var first = entry.Senses[0];
            return $"{first.PartOfSpeech} {first.Meaning}";
        }
        return entry.RawText;
    }

    private static string StripHeading(string line)
    {
        var idx = line.IndexOfAny([':', '：']);
        return idx >= 0 ? line[(idx + 1)..].Trim() : string.Empty;
    }

    private static void TryAddExample(string line, List<WordExample> examples)
    {
        var cleaned = NumberPrefixRegex().Replace(line, string.Empty).Trim();
        if (string.IsNullOrWhiteSpace(cleaned))
            return;

        // Match trailing (translation) or （translation）
        var match = ExampleTranslationRegex().Match(cleaned);
        if (match.Success)
        {
            examples.Add(new WordExample(
                examples.Count + 1,
                match.Groups[1].Value.Trim(),
                match.Groups[2].Value.Trim()));
            return;
        }

        // If previous example had no translation and this line looks like a standalone translation
        if (examples.Count > 0 && string.IsNullOrEmpty(examples[^1].Translation) && !NumberPrefixRegex().IsMatch(line))
        {
            var prev = examples[^1];
            examples[^1] = prev with { Translation = cleaned };
            return;
        }

        examples.Add(new WordExample(examples.Count + 1, cleaned, string.Empty));
    }

    [GeneratedRegex(@"^([^\(\（]+?)[\(\（]([^\)\）]+)[\)\）]$")]
    private static partial Regex WordWithOriginalRegex();

    [GeneratedRegex(@"^\[([^\]]+)\]\s*[·•・]?\s*/\s*(.+)$")]
    private static partial Regex LangPhoneticRegex();

    [GeneratedRegex(@"^\[([^\]]+)\]\s*(.+)$")]
    private static partial Regex BracketSenseRegex();

    [GeneratedRegex(@"^([a-zA-Z]{1,6}\.)\s+(.+)$")]
    private static partial Regex PlainSenseRegex();

    [GeneratedRegex(@"/([^/]{2,40})/")]
    private static partial Regex SlashPhoneticRegex();

    [GeneratedRegex(@"^\d+[\.\)\、\s]+")]
    private static partial Regex NumberPrefixRegex();

    [GeneratedRegex(@"^(.+?)\s*[\(\（]([^\)\）]+)[\)\）]\s*$")]
    private static partial Regex ExampleTranslationRegex();
}
