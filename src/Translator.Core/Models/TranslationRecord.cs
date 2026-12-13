namespace Translator.Core.Models;

public sealed class TranslationRecord
{
    public long Id { get; set; }
    public string SourceText { get; set; } = string.Empty;
    public string TranslatedText { get; set; } = string.Empty;
    public string SourceLangCode { get; set; } = "auto";
    public string TargetLangCode { get; set; } = "zh-Hans";
    public string DetectedLangCode { get; set; } = "en";
    public TranslateMode Mode { get; set; } = TranslateMode.Translate;
    public bool IsWordMode { get; set; }
    public string WordSummary { get; set; } = string.Empty;
    public string ModelName { get; set; } = string.Empty;
    public string ProviderName { get; set; } = string.Empty;
    public bool IsFavorite { get; set; }
    public DateTimeOffset CreatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
    public DateTimeOffset UpdatedAtUtc { get; set; } = DateTimeOffset.UtcNow;
}
