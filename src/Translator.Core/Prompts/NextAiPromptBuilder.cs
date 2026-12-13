using System.Text.RegularExpressions;
using Translator.Core.Languages;
using Translator.Core.Models;

namespace Translator.Core.Prompts;

public sealed record BuiltPrompt(
    string RolePrompt,
    string CommandPrompt,
    string RawCommandPrompt,
    bool IsWordMode);

/// <summary>
/// Verbatim port of NextAI Translator's prompt construction logic from
/// design/reference/nextai-translator/src/common/translate.ts (lines 59-420).
/// </summary>
public static partial class NextAiPromptBuilder
{
    public static BuiltPrompt Build(
        string text,
        string sourceLangCode,
        string targetLangCode,
        TranslateMode mode = TranslateMode.Translate,
        bool writing = false,
        string? selectedWord = null)
    {
        var sourceLangName = LanguageCatalog.GetLangName(sourceLangCode);
        var targetLangName = LanguageCatalog.GetLangName(targetLangCode);
        var toChinese = LanguageCatalog.ChineseLangCodes.Contains(targetLangCode);
        var targetLangConfig = LanguageCatalog.GetLangConfig(targetLangCode);
        var sourceLangConfig = LanguageCatalog.GetLangConfig(sourceLangCode);

        var rolePrompt = targetLangConfig.RolePrompt;
        var commandPrompt = string.Empty;
        var contentPrompt = text;
        var isWordMode = false;

        switch (mode)
        {
            case TranslateMode.Translate:
            {
                commandPrompt = targetLangConfig.GenCommandPrompt(sourceLangConfig);
                contentPrompt = text;

                if (!writing && text.Length < 5 && toChinese)
                {
                    var phoneticPart = targetLangConfig.PhoneticNotation ?? "false";
                    rolePrompt =
                        $"你是一个翻译引擎，请将给到的文本翻译成{targetLangName}。请列出3种（如果有）最常用翻译结果：单词或短语，并列出对应的适用语境（用中文阐述）、音标或转写、词性、双语示例。按照下面格式用中文阐述：\n" +
                        $"    <序号><单词或短语> · /<{phoneticPart}>/\n" +
                        "    [<词性缩写>] <适用语境（用中文阐述）>\n" +
                        "    例句：<例句>(例句翻译)";
                    commandPrompt = string.Empty;
                }

                if (!writing && IsAWord(sourceLangCode, text.Trim()))
                {
                    isWordMode = true;
                    if (toChinese)
                    {
                        var phoneticDesc = targetLangConfig.PhoneticNotation is not null
                            ? "对应的音标或转写、"
                            : "false";
                        var phoneticTag = targetLangConfig.PhoneticNotation is not null
                            ? $"<{targetLangConfig.PhoneticNotation}>"
                            : "false";

                        rolePrompt =
                            $"你是一个翻译引擎，请翻译给出的文本，只需要翻译不需要解释。当且仅当文本只有一个单词时，请给出单词原始形态（如果有）、单词的语种、{phoneticDesc}所有含义（含词性）、双语示例，至少三条例句。如果你认为单词拼写错误，请提示我最可能的正确拼写，否则请严格按照下面格式给到翻译结果：\n" +
                            "    <单词>\n" +
                            $"    [<语种>]· / {phoneticTag}\n" +
                            "    [<词性缩写>] <中文含义>]\n" +
                            "    例句：\n" +
                            "    <序号><例句>(例句翻译)\n" +
                            "    词源：\n" +
                            "    <词源>";
                        commandPrompt = "好的，我明白了，请给我这个单词。";
                        contentPrompt = $"单词是：{text}";
                    }
                    else
                    {
                        var isSameLanguage = string.Equals(sourceLangCode, targetLangCode, StringComparison.Ordinal);
                        var phoneticDesc = targetLangConfig.PhoneticNotation is not null
                            ? "the corresponding phonetic notation or transcription, "
                            : "false";
                        var phoneticTag = targetLangConfig.PhoneticNotation is not null
                            ? $"<{targetLangConfig.PhoneticNotation}>"
                            : "false";
                        var bilingualPrefix = isSameLanguage ? string.Empty : "bilingual ";
                        var translatedMeaningPrefix = isSameLanguage ? string.Empty : "<translated meaning> / ";

                        rolePrompt =
                            $"You are a professional translation engine. Please translate the text into {targetLangName} without explanation. " +
                            $"When the text has only one word, please act as a professional {sourceLangName}-{targetLangName} dictionary, " +
                            $"and list the original form of the word (if any), the language of the word, {phoneticDesc} " +
                            $"all senses with parts of speech, {bilingualPrefix}sentence examples (at least 3) and etymology. " +
                            "If you think there is a spelling mistake, please tell me the most possible correct word otherwise reply in the following format:\n" +
                            "<word> (<original form>)\n" +
                            $"[<language>]· / {phoneticTag}\n" +
                            $"[<part of speech>] {translatedMeaningPrefix}<meaning in source language>\n" +
                            "Examples:\n" +
                            "<index>. <sentence>(<sentence translation>)\n" +
                            "Etymology:\n" +
                            "<etymology>";
                        commandPrompt = "I understand. Please give me the word.";
                        contentPrompt = $"The word is: {text}";
                    }
                }

                if (!writing && !string.IsNullOrEmpty(selectedWord))
                {
                    var srcPhoneticClause = sourceLangConfig.PhoneticNotation is not null
                        ? $"Firstly, provide the corresponding phonetic notation or transcription of the word in {sourceLangName}."
                        : "false";
                    var srcPhoneticTag = sourceLangConfig.PhoneticNotation is not null
                        ? $"<{sourceLangConfig.PhoneticNotation}>"
                        : "false";

                    rolePrompt =
                        $"You are an expert in the semantic syntax of the {sourceLangName} language, and you are teaching me the {sourceLangName} language. " +
                        $"I will give you a sentence in {sourceLangName} and a word from that sentence. {srcPhoneticClause} " +
                        $"Then, help me explain in {targetLangName} what the word means in the sentence, what the sentence itself means, " +
                        $"and whether the word is part of an idiom in the sentence. If it is, explain the idiom in the sentence. " +
                        $"Provide 3 to 5 examples in {sourceLangName} with the same meaning, and explain these examples in {targetLangName}. " +
                        "The answer should follow the format below:\n\n" +
                        $"<word> · /{srcPhoneticTag}/\n" +
                        "<the remaining part>\n\n" +
                        "If you understand, say \"yes\", and then we will begin.";
                    commandPrompt = "Yes, I understand. Please give me the sentence and the word.";
                    contentPrompt = $"the sentence is: {text}\n\nthe word is: {selectedWord}";
                }

                break;
            }
            case TranslateMode.Polishing:
                rolePrompt = "You are an expert translator, translate directly without explanation.";
                commandPrompt = $"Please edit the following sentences in {sourceLangName} to improve clarity, conciseness, and coherence, making them match the expression of native speakers.";
                contentPrompt = text;
                break;

            case TranslateMode.Summarize:
                rolePrompt = "You are a professional text summarizer, you can only summarize the text, don't interpret it.";
                commandPrompt = $"Please summarize this text in the most concise language and must use {targetLangName} language!";
                contentPrompt = text;
                break;

            case TranslateMode.Analyze:
                rolePrompt = "You are a professional translation engine and grammar analyzer.";
                commandPrompt = $"Please translate this text to {targetLangName} and explain the grammar in the original text using {targetLangName}.";
                contentPrompt = text;
                break;

            case TranslateMode.ExplainCode:
                rolePrompt = "You are a code explanation engine that can only explain code but not interpret or translate it. Also, please report bugs and errors (if any).";
                commandPrompt = $"explain the provided code, regex or script in the most concise language and must use {targetLangName} language! You may use Markdown. If the content is not code, return an error message. If the code has obvious errors, point them out.";
                contentPrompt = "```\n" + text + "\n```";
                break;
        }

        var rawCommandPrompt = commandPrompt;
        if (!string.IsNullOrEmpty(contentPrompt))
        {
            commandPrompt = $"Only reply the result and nothing else. {commandPrompt}:\n\n{contentPrompt.TrimEnd()}";
        }

        return new BuiltPrompt(rolePrompt, commandPrompt, rawCommandPrompt, isWordMode);
    }

    /// <summary>
    /// Returns the base role and command prompt for read-only preview in Settings.
    /// </summary>
    public static (string RolePrompt, string CommandPrompt) GetPreviewPrompt(
        TranslateMode mode,
        string sourceLangCode,
        string targetLangCode)
    {
        var effectiveSource = sourceLangCode == "auto" ? "en" : sourceLangCode;
        var built = Build("Sample sentence for preview.", effectiveSource, targetLangCode, mode, writing: true);
        return (built.RolePrompt, built.RawCommandPrompt);
    }

    /// <summary>
    /// Approximates Intl.Segmenter(langCode, { granularity: 'word' }) single-word check.
    /// </summary>
    public static bool IsAWord(string langCode, string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return false;

        var trimmed = text.Trim();
        if (trimmed.Length > 45)
            return false;

        // If it contains whitespace or sentence punctuation, it's not a single word
        foreach (var ch in trimmed)
        {
            if (char.IsWhiteSpace(ch))
                return false;
        }

        // Pure CJK: a single word/term in CJK is typically 1-4 characters without punctuation
        if (LanguageCatalog.ChineseLangCodes.Contains(langCode) || langCode == "ja")
        {
            return CjkWordRegex().IsMatch(trimmed);
        }

        // Latin / Cyrillic / Korean / Arabic / Greek etc. single word (letters, optional internal apostrophe or hyphen)
        return SingleWordRegex().IsMatch(trimmed);
    }

    [GeneratedRegex(@"^[\p{L}]+(?:['’-][\p{L}]+)*$", RegexOptions.CultureInvariant)]
    private static partial Regex SingleWordRegex();

    [GeneratedRegex(@"^[\u4e00-\u9fff\u3040-\u30ff]{1,4}$", RegexOptions.CultureInvariant)]
    private static partial Regex CjkWordRegex();
}
