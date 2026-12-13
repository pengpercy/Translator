using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Translator.Core.Models;

namespace Translator.ViewModels;

public sealed partial class HistoryItemViewModel : ObservableObject
{
    public long Id { get; init; }

    [ObservableProperty] private string _sourceText = string.Empty;
    [ObservableProperty] private string _translatedText = string.Empty;
    [ObservableProperty] private string _previewTitle = string.Empty;
    [ObservableProperty] private string _previewSubtitle = string.Empty;
    [ObservableProperty] private string _sourceLangCode = "auto";
    [ObservableProperty] private string _targetLangCode = "zh-Hans";
    [ObservableProperty] private string _detectedLangCode = "en";
    [ObservableProperty] private string _languagePairDisplay = "英语 → 简体中文";
    [ObservableProperty] private string _timeDisplay = string.Empty;
    [ObservableProperty] private string _dateTimeDisplay = string.Empty;
    [ObservableProperty] private TranslateMode _mode = TranslateMode.Translate;
    [ObservableProperty] private string _modeDisplay = "翻译";
    [ObservableProperty] private bool _isWordMode;
    [ObservableProperty] private WordEntry? _wordEntry;
    [ObservableProperty] private string _modelName = "GPT-4o mini";
    [ObservableProperty] private bool _isFavorite;
    [ObservableProperty] private bool _isSelected;
    [ObservableProperty] private DateTimeOffset _createdAtUtc = DateTimeOffset.UtcNow;

    public static HistoryItemViewModel FromRecord(TranslationRecord record, string sourceLangName, string targetLangName)
    {
        var local = record.CreatedAtUtc.ToLocalTime();
        var title = record.SourceText.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (title.Length > 32) title = title[..32] + "...";

        var subtitleSource = !string.IsNullOrWhiteSpace(record.WordSummary)
            ? record.WordSummary
            : record.TranslatedText.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (subtitleSource.Length > 36) subtitleSource = subtitleSource[..36] + "...";

        var datePrefix = local.Date == DateTime.Today
            ? "今天"
            : local.Date == DateTime.Today.AddDays(-1)
                ? "昨天"
                : local.ToString("yyyy-MM-dd");

        return new HistoryItemViewModel
        {
            Id = record.Id,
            SourceText = record.SourceText,
            TranslatedText = record.TranslatedText,
            PreviewTitle = title,
            PreviewSubtitle = subtitleSource,
            SourceLangCode = record.SourceLangCode,
            TargetLangCode = record.TargetLangCode,
            DetectedLangCode = record.DetectedLangCode,
            LanguagePairDisplay = $"{sourceLangName} → {targetLangName}",
            TimeDisplay = local.ToString("HH:mm"),
            DateTimeDisplay = $"{datePrefix} {local:HH:mm}",
            Mode = record.Mode,
            ModeDisplay = record.IsWordMode ? "单词翻译" : GetModeLabel(record.Mode),
            IsWordMode = record.IsWordMode,
            ModelName = string.IsNullOrWhiteSpace(record.ModelName) ? "GPT-4o mini" : record.ModelName,
            IsFavorite = record.IsFavorite,
            CreatedAtUtc = record.CreatedAtUtc
        };
    }

    public static string GetModeLabel(TranslateMode mode) => mode switch
    {
        TranslateMode.Translate => "翻译",
        TranslateMode.Polishing => "润色",
        TranslateMode.Summarize => "总结",
        TranslateMode.Analyze => "分析",
        TranslateMode.ExplainCode => "解释代码",
        _ => "翻译"
    };
}

public sealed partial class HistoryGroupViewModel : ObservableObject
{
    [ObservableProperty] private string _title = string.Empty;
    public ObservableCollection<HistoryItemViewModel> Items { get; } = [];
}

public sealed record OptionItem(string Value, string Label)
{
    public override string ToString() => Label;
}
