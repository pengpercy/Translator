using Translator.Core.Languages;
using Translator.Core.Models;
using Translator.Core.Prompts;

namespace Translator.Tests;

public class NextAiPromptBuilderTests
{
    [Fact]
    public void TranslateSentence_UsesExactNextAiPrompt()
    {
        var prompt = NextAiPromptBuilder.Build(
            "The best way to explore a new city is to get a little lost.",
            "en",
            "zh-Hans",
            TranslateMode.Translate);

        Assert.False(prompt.IsWordMode);
        Assert.Equal("You are a professional translator.", prompt.RolePrompt);
        Assert.Equal("Please translate to zh-Hans", prompt.RawCommandPrompt);
        Assert.Equal(
            "Only reply the result and nothing else. Please translate to zh-Hans:\n\nThe best way to explore a new city is to get a little lost.",
            prompt.CommandPrompt);
    }

    [Fact]
    public void TranslateSingleWord_ToChinese_UsesExactWordDictionaryPrompt()
    {
        var prompt = NextAiPromptBuilder.Build(
            "explore",
            "en",
            "zh-Hans",
            TranslateMode.Translate);

        Assert.True(prompt.IsWordMode);
        Assert.Contains("你是一个翻译引擎，请翻译给出的文本，只需要翻译不需要解释。", prompt.RolePrompt);
        Assert.Contains("对应的音标或转写、", prompt.RolePrompt);
        Assert.Contains("<Pinyin>", prompt.RolePrompt);
        Assert.Contains("词源：", prompt.RolePrompt);
        Assert.Equal("好的，我明白了，请给我这个单词。", prompt.RawCommandPrompt);
        Assert.Equal(
            "Only reply the result and nothing else. 好的，我明白了，请给我这个单词。:\n\n单词是：explore",
            prompt.CommandPrompt);
    }

    [Fact]
    public void TranslateSingleWord_ToEnglish_UsesExactEnglishDictionaryPrompt()
    {
        var prompt = NextAiPromptBuilder.Build(
            "探索",
            "zh-Hans",
            "en",
            TranslateMode.Translate);

        Assert.True(prompt.IsWordMode);
        Assert.Contains("You are a professional translation engine.", prompt.RolePrompt);
        Assert.Contains("简体中文-English dictionary", prompt.RolePrompt);
        Assert.Contains("<IPA>", prompt.RolePrompt);
        Assert.Equal("I understand. Please give me the word.", prompt.RawCommandPrompt);
        Assert.Contains("The word is: 探索", prompt.CommandPrompt);
    }

    [Fact]
    public void SelectedWordContextMode_UsesExactSemanticSyntaxPrompt()
    {
        var prompt = NextAiPromptBuilder.Build(
            "The best way to explore a new city is to get a little lost.",
            "en",
            "zh-Hans",
            TranslateMode.Translate,
            selectedWord: "explore");

        Assert.Contains("You are an expert in the semantic syntax of the English language", prompt.RolePrompt);
        Assert.Contains("<IPA>", prompt.RolePrompt);
        Assert.Equal("Yes, I understand. Please give me the sentence and the word.", prompt.RawCommandPrompt);
        Assert.Contains("the sentence is: The best way to explore a new city is to get a little lost.\n\nthe word is: explore", prompt.CommandPrompt);
    }

    [Fact]
    public void OtherModes_MatchNextAiVerbatim()
    {
        var polish = NextAiPromptBuilder.Build("hello world", "en", "zh-Hans", TranslateMode.Polishing);
        Assert.Equal("You are an expert translator, translate directly without explanation.", polish.RolePrompt);
        Assert.Contains("Please edit the following sentences in English to improve clarity, conciseness, and coherence", polish.CommandPrompt);

        var summarize = NextAiPromptBuilder.Build("long text", "en", "zh-Hans", TranslateMode.Summarize);
        Assert.Equal("You are a professional text summarizer, you can only summarize the text, don't interpret it.", summarize.RolePrompt);
        Assert.Contains("must use 简体中文 language!", summarize.CommandPrompt);

        var analyze = NextAiPromptBuilder.Build("She had been waiting.", "en", "zh-Hans", TranslateMode.Analyze);
        Assert.Equal("You are a professional translation engine and grammar analyzer.", analyze.RolePrompt);
        Assert.Contains("explain the grammar in the original text using 简体中文.", analyze.CommandPrompt);

        var explain = NextAiPromptBuilder.Build("const x = 1;", "en", "zh-Hans", TranslateMode.ExplainCode);
        Assert.StartsWith("You are a code explanation engine", explain.RolePrompt);
        Assert.Contains("```\nconst x = 1;\n```", explain.CommandPrompt);
    }

    [Fact]
    public void KoreanBanmal_UsesCustomCommandPrompt()
    {
        var prompt = NextAiPromptBuilder.Build("Hello, how are you doing today?", "en", "ko-banmal", TranslateMode.Translate);
        Assert.Contains("Translate from English to Korean banmal. Please use 이다 and 다 endings.", prompt.CommandPrompt);
    }

    [Fact]
    public void PickTranslateAutoTargetLang_AvoidsSameLanguage()
    {
        Assert.Equal("en", LanguageCatalog.PickTranslateAutoTargetLang("zh-Hans", "zh-Hans", "en"));
        Assert.Equal("en", LanguageCatalog.PickTranslateAutoTargetLang("zh-Hant", "zh-Hans", "en"));
        Assert.Equal("zh-Hans", LanguageCatalog.PickTranslateAutoTargetLang("en", "zh-Hans", "en"));
        Assert.Equal("zh-Hans", LanguageCatalog.PickTranslateAutoTargetLang("en", "en", "en"));
        Assert.Equal("zh-Hans", LanguageCatalog.PickTranslateAutoTargetLang("en", "en-US", "en"));
        Assert.Equal("en", LanguageCatalog.PickTranslateAutoTargetLang("ja", "ja", "en"));
    }
}
