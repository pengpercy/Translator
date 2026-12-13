using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Translator.Core.Languages;
using Translator.Core.Models;
using Translator.Core.Parsing;
using Translator.Core.Prompts;
using Translator.Services;

namespace Translator.ViewModels;

public sealed partial class PopupWindowViewModel : ObservableObject
{
    private readonly AppServices? _services;
    private long? _savedRecordId;
    private string _detectedLangCode = "en";
    private string _targetLangCode = "zh-Hans";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSourceSection))]
    private bool _isSelectionPopup;

    [ObservableProperty] private string _popupKindTitle = "划词翻译";
    [ObservableProperty] private string _languagePairText = "英语 → 简体中文";
    [ObservableProperty] private bool _isWordMode = true;
    [ObservableProperty] private string _wordText = "explore";
    [ObservableProperty] private string _phonetic = "/ɪkˈsplɔːr/";
    [ObservableProperty] private string _partOfSpeech = "动词";
    [ObservableProperty] private string _definition = "探索，探寻；游览，探访";
    [ObservableProperty] private string _contextExplanation = "在这句话里，explore 指走走看看，了解一座城市。";
    [ObservableProperty] private string _translatedText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowSourceSection))]
    private string _sourceText = string.Empty;

    [ObservableProperty] private bool _isTranslating;
    [ObservableProperty] private bool _isFavorite;
    [ObservableProperty] private string _saveStatusText = "已保存到本机";

    public bool ShowSourceSection => !IsSelectionPopup && !string.IsNullOrWhiteSpace(SourceText);

    public Action? OpenInMainWindowRequested { get; set; }
    public Action? CloseRequested { get; set; }

    public PopupWindowViewModel() : this(null)
    {
    }

    public PopupWindowViewModel(AppServices? services)
    {
        _services = services;
    }

    public async Task TranslateTextAsync(string text, string targetLangCode, string? selectedWord = null)
    {
        if (_services is null || string.IsNullOrWhiteSpace(text)) return;

        SourceText = text.Trim();
        IsTranslating = true;
        TranslatedText = string.Empty;
        SaveStatusText = "正在翻译...";

        try
        {
            _detectedLangCode = await _services.Detector.DetectAsync(SourceText, _services.Settings.DetectionEngine);
            _targetLangCode = LanguageCatalog.PickTranslateAutoTargetLang(
                _detectedLangCode,
                targetLangCode,
                _services.Settings.WritingTargetLang);

            LanguagePairText = $"{LanguageCatalog.GetDisplayName(_detectedLangCode)} → {LanguageCatalog.GetDisplayName(_targetLangCode)}";

            var prompt = NextAiPromptBuilder.Build(
                SourceText,
                _detectedLangCode,
                _targetLangCode,
                TranslateMode.Translate,
                selectedWord: selectedWord);

            IsWordMode = prompt.IsWordMode;

            var full = await _services.Llm.StreamPromptAsync(
                _services.Settings,
                prompt,
                async delta => await Dispatcher.UIThread.InvokeAsync(() => TranslatedText += delta));

            TranslatedText = full.Trim();

            if (IsWordMode && WordEntryParser.TryParse(TranslatedText, SourceText, LanguageCatalog.GetDisplayName(_detectedLangCode)) is { } entry)
            {
                WordText = entry.Word;
                Phonetic = entry.Phonetic ?? string.Empty;
                if (entry.Senses.Count > 0)
                {
                    PartOfSpeech = entry.Senses[0].PartOfSpeech;
                    Definition = entry.Senses[0].Meaning;
                }
                ContextExplanation = entry.Etymology ?? string.Empty;
            }

            if (_services.Settings.AutoSaveHistory)
            {
                _savedRecordId = await _services.History.AddAsync(new TranslationRecord
                {
                    SourceText = SourceText,
                    TranslatedText = TranslatedText,
                    SourceLangCode = "auto",
                    TargetLangCode = _targetLangCode,
                    DetectedLangCode = _detectedLangCode,
                    Mode = TranslateMode.Translate,
                    IsWordMode = IsWordMode,
                    ModelName = _services.Settings.Model,
                    ProviderName = _services.Settings.Provider.ToString()
                });
                _services.NotifyHistoryChanged();
                SaveStatusText = "已保存到本机";
            }
            else
            {
                SaveStatusText = "未保存";
            }
        }
        catch (Exception ex)
        {
            TranslatedText = $"翻译失败：{ex.Message}";
            SaveStatusText = "翻译失败";
        }
        finally
        {
            IsTranslating = false;
        }
    }

    [RelayCommand]
    private void OpenInMainWindow() => OpenInMainWindowRequested?.Invoke();

    [RelayCommand]
    private void Close() => CloseRequested?.Invoke();

    [RelayCommand]
    private async Task SpeakAsync()
    {
        if (_services is null) return;
        var text = IsWordMode ? WordText : TranslatedText;
        var lang = IsWordMode ? _detectedLangCode : _targetLangCode;
        await _services.Speech.SpeakAsync(text, lang);
    }

    [RelayCommand]
    private Task CopySourceAsync() => AppServices.CopyTextAsync(SourceText);

    [RelayCommand]
    private Task CopyAsync() => AppServices.CopyTextAsync(IsWordMode ? Definition : TranslatedText);

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        IsFavorite = !IsFavorite;
        if (_services is not null && _savedRecordId is { } id)
        {
            await _services.History.UpdateFavoriteAsync(id, IsFavorite);
            _services.NotifyHistoryChanged();
        }
    }
}
