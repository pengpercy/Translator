namespace Translator.Core.Models;

public sealed record WordSense(string PartOfSpeech, string Meaning);

public sealed record WordExample(int Index, string Sentence, string Translation);

public sealed record WordEntry(
    string Word,
    string? OriginalForm,
    string LanguageLabel,
    string? Phonetic,
    IReadOnlyList<WordSense> Senses,
    IReadOnlyList<WordExample> Examples,
    string? Etymology,
    string? SpellingSuggestion = null,
    string RawText = "");
