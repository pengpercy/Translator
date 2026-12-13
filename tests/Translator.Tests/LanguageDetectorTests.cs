using Translator.Core.Detection;

namespace Translator.Tests;

public class LanguageDetectorTests
{
    [Theory]
    [InlineData("The best way to explore a new city is to get a little lost.", "en")]
    [InlineData("想好好逛一座陌生的城市，不妨先迷个路。", "zh-Hans")]
    [InlineData("這是一個繁體中文的測試句子，用來驗證語言檢測功能。", "zh-Hant")]
    [InlineData("余白の美しさは日本のデザインにおいて重要です。", "ja")]
    [InlineData("안녕하세요, 오늘 날씨가 정말 좋네요.", "ko")]
    [InlineData("La lumière du matin était très douce à Paris.", "fr")]
    [InlineData("Über die Straße gehen wir zur Bäckerei.", "de")]
    [InlineData("Привет, как дела сегодня?", "ru")]
    public void LocalDetect_IdentifiesCommonLanguages(string text, string expected)
    {
        Assert.Equal(expected, LanguageDetector.LocalDetect(text));
    }
}
