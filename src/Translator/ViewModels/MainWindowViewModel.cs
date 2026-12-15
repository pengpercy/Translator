using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Translator.Core.Languages;
using Translator.Core.Models;
using Translator.Core.Parsing;
using Translator.Core.Prompts;
using Translator.Helpers;
using Translator.Services;

namespace Translator.ViewModels;

public sealed partial class MainWindowViewModel : ObservableObject, IDisposable
{
    private readonly AppServices? _services;
    private CancellationTokenSource? _translateCts;
    private CancellationTokenSource? _detectDebounceCts;
    private long? _currentRecordId;
    private bool _suppressAutoDetect;
    private bool _isSyncingSettings;
    private string? _lastTranslatedKey;

    public AppServices? Services => _services;

    // Platform & Chrome
    public bool IsMacOS => OperatingSystem.IsMacOS();
    public bool IsWindows => OperatingSystem.IsWindows();
    public bool IsLinux => OperatingSystem.IsLinux();
    public bool ButtonsOnLeft => DesktopWindowChrome.ButtonsOnLeft;
    public double LeftCaptionInset => DesktopWindowChrome.LeftCaptionInset;
    public double RightCaptionInset => OperatingSystem.IsWindows() ? 140 : (DesktopWindowChrome.LinuxButtonSide == CaptionButtonSide.Right ? 105 : 0);
    public string TranslateShortcutBadge => OperatingSystem.IsMacOS() ? "⌘↩" : "Ctrl↩";
    public string SettingsShortcutHint => OperatingSystem.IsMacOS() ? "⌘ ," : "Ctrl + ,";

    // Sidebar
    [ObservableProperty] private bool _isSidebarOpen = true;
    [ObservableProperty] private double _sidebarWidth = 240;
    public double EffectiveSidebarWidth => IsSidebarOpen ? SidebarWidth : 0;
    [ObservableProperty] private string _sidebarSearchText = string.Empty;
    [ObservableProperty] private HistoryItemViewModel? _selectedHistoryItem;
    public ObservableCollection<HistoryGroupViewModel> RecentGroups { get; } = [];

    // Titlebar & Modes
    [ObservableProperty] private TranslateMode _selectedMode = TranslateMode.Translate;
    [ObservableProperty] private bool _isAlwaysOnTop;
    public bool IsTranslateMode => SelectedMode == TranslateMode.Translate;
    public bool IsPolishingMode => SelectedMode == TranslateMode.Polishing;
    public bool IsSummarizeMode => SelectedMode == TranslateMode.Summarize;
    public bool IsAnalyzeMode => SelectedMode == TranslateMode.Analyze;
    public bool IsExplainCodeMode => SelectedMode == TranslateMode.ExplainCode;

    // Language bar
    public ObservableCollection<LanguageItem> SourceLanguages { get; } = [];
    public ObservableCollection<LanguageItem> TargetLanguages { get; } = [];
    public ObservableCollection<LanguageItem> FilteredSourceLanguages { get; } = [];
    public ObservableCollection<LanguageItem> FilteredTargetLanguages { get; } = [];
    [ObservableProperty] private string _sourceLanguageSearch = string.Empty;
    [ObservableProperty] private string _targetLanguageSearch = string.Empty;
    [ObservableProperty] private LanguageItem? _selectedSourceLanguage;
    [ObservableProperty] private LanguageItem? _selectedTargetLanguage;
    [ObservableProperty] private string _detectedLanguageName = "英语";
    [ObservableProperty] private string _detectedLanguageCode = "en";
    public bool IsAutoDetect => SelectedSourceLanguage?.Code == "auto";

    // Source input
    [ObservableProperty] private string _sourceText = string.Empty;
    [ObservableProperty] private double _bodyFontSize = 15;
    public string CharacterCountText => $"{SourceText.Length} 个字符";
    public bool HasSourceText => !string.IsNullOrEmpty(SourceText);

    // Translation state & Result
    [ObservableProperty] private bool _isTranslating;
    [ObservableProperty] private string _translatedText = string.Empty;
    [ObservableProperty] private bool _isWordMode;
    [ObservableProperty] private WordEntry? _wordEntry;
    [ObservableProperty] private string _errorMessage = string.Empty;
    [ObservableProperty] private bool _isCurrentFavorite;
    [ObservableProperty] private bool _isSpeakingSource;
    [ObservableProperty] private bool _isSpeakingTarget;
    public bool HasError => !string.IsNullOrWhiteSpace(ErrorMessage);
    public bool HasResult => !string.IsNullOrWhiteSpace(TranslatedText) || WordEntry is not null;
    public bool ShowWordResult => IsWordMode && WordEntry is not null;
    public bool ShowTextResult => !ShowWordResult && !string.IsNullOrWhiteSpace(TranslatedText);
    public bool ShowTranslatingPlaceholder => IsTranslating && !HasResult;
    public string ResultSectionHeader => SelectedMode switch
    {
        TranslateMode.Translate => "译文",
        TranslateMode.Polishing => "润色结果",
        TranslateMode.Summarize => "总结",
        TranslateMode.Analyze => "语法分析",
        TranslateMode.ExplainCode => "代码解释",
        _ => "译文"
    };

    // Status bar
    [ObservableProperty] private string _currentModelName = "gpt-4o-mini";
    public ObservableCollection<string> AvailableModels { get; } =
    [
        "gpt-4o-mini",
        "gpt-4o",
        "gpt-4.1-mini",
        "deepseek-chat",
        "claude-3-5-sonnet-latest",
        "gemini-2.5-flash"
    ];
    [ObservableProperty] private string _saveStatusText = "已保存到本机";
    [ObservableProperty] private bool _canManualSave;
    [ObservableProperty] private bool _isSavedToHistory;

    // Window navigation callbacks
    public Action? ShowMainWindowRequested { get; set; }
    public Action? QuitAppRequested { get; set; }
    public Action? OpenAboutRequested { get; set; }
    public Action? CheckForUpdatesRequested { get; set; }
    public Action? OpenSettingsRequested { get; set; }
    public Action? OpenHistoryRequested { get; set; }
    public Action<string>? ShowToastRequested { get; set; }
    public Action<PopupWindowViewModel>? ShowPopupRequested { get; set; }
    public Action<MacPermissionKind>? RequestPermissionGuidanceRequested { get; set; }

    public MainWindowViewModel() : this(null)
    {
    }

    public MainWindowViewModel(AppServices? services)
    {
        _services = services;
        PopulateLanguages();

        if (_services is null)
        {
            LoadDesignTimeFallback();
            return;
        }

        ApplySettingsFromStore();
        SyncGlobalHotkeys();
        _services.SettingsChanged += OnExternalSettingsChanged;
        _services.HistoryChanged += OnExternalHistoryChanged;
        _ = RefreshRecentHistoryAsync();
    }

    private void PopulateLanguages()
    {
        SourceLanguages.Clear();
        TargetLanguages.Clear();
        foreach (var lang in LanguageCatalog.GetSourceLanguages(preferChinese: true))
            SourceLanguages.Add(lang);
        foreach (var lang in LanguageCatalog.GetTargetLanguages(preferChinese: true))
            TargetLanguages.Add(lang);
        RefreshFilteredSourceLanguages();
        RefreshFilteredTargetLanguages();
    }

    partial void OnSourceLanguageSearchChanged(string value) => RefreshFilteredSourceLanguages();
    partial void OnTargetLanguageSearchChanged(string value) => RefreshFilteredTargetLanguages();

    private void RefreshFilteredSourceLanguages()
    {
        var q = SourceLanguageSearch.Trim();
        FilteredSourceLanguages.Clear();
        foreach (var lang in SourceLanguages)
        {
            if (MatchesLanguageQuery(lang, q))
                FilteredSourceLanguages.Add(lang);
        }
    }

    private void RefreshFilteredTargetLanguages()
    {
        var q = TargetLanguageSearch.Trim();
        FilteredTargetLanguages.Clear();
        foreach (var lang in TargetLanguages)
        {
            if (MatchesLanguageQuery(lang, q))
                FilteredTargetLanguages.Add(lang);
        }
    }

    private static bool MatchesLanguageQuery(LanguageItem lang, string query)
    {
        if (string.IsNullOrEmpty(query)) return true;
        return lang.DisplayName.Contains(query, StringComparison.OrdinalIgnoreCase)
               || lang.NameEn.Contains(query, StringComparison.OrdinalIgnoreCase)
               || lang.Code.Contains(query, StringComparison.OrdinalIgnoreCase);
    }

    [RelayCommand]
    private void SelectSourceLanguage(LanguageItem? lang)
    {
        if (lang is null) return;
        SelectedSourceLanguage = lang;
        SourceLanguageSearch = string.Empty;

        if (lang.Code != "auto" &&
            SelectedTargetLanguage is not null &&
            LanguageCatalog.IsSameLanguageFamily(lang.Code, SelectedTargetLanguage.Code))
        {
            SwitchTargetToDistinctLanguage(lang.Code);
        }
    }

    [RelayCommand]
    private void SelectTargetLanguage(LanguageItem? lang)
    {
        if (lang is null) return;
        var previousTarget = SelectedTargetLanguage;
        SelectedTargetLanguage = lang;
        TargetLanguageSearch = string.Empty;

        if (SelectedSourceLanguage is { Code: not "auto" } src &&
            LanguageCatalog.IsSameLanguageFamily(src.Code, lang.Code))
        {
            var swappedSource = previousTarget is not null && !LanguageCatalog.IsSameLanguageFamily(previousTarget.Code, lang.Code)
                ? SourceLanguages.FirstOrDefault(l => l.Code == previousTarget.Code)
                : null;
            SelectedSourceLanguage = swappedSource ?? SourceLanguages.FirstOrDefault(l => l.Code == "auto");
        }
    }

    private string PickDistinctTargetCode(string sourceCode, string? preferredTargetCode = null)
    {
        var defaultTarget = preferredTargetCode ?? _services?.Settings.DefaultTargetLang;
        var writingTarget = _services?.Settings.WritingTargetLang;
        var picked = LanguageCatalog.PickTranslateAutoTargetLang(sourceCode, defaultTarget, writingTarget);
        if (LanguageCatalog.IsSameLanguageFamily(sourceCode, picked))
            picked = LanguageCatalog.PickTranslateAutoTargetLang(sourceCode, _services?.Settings.DefaultTargetLang, writingTarget);
        return picked;
    }

    private void SwitchTargetToDistinctLanguage(string sourceCode)
    {
        var targetCode = PickDistinctTargetCode(sourceCode, _services?.Settings.DefaultTargetLang);
        var matching = TargetLanguages.FirstOrDefault(l => l.Code == targetCode);
        if (matching is not null)
            SelectedTargetLanguage = matching;
    }

    private void ApplySettingsFromStore()
    {
        if (_services is null) return;
        var s = _services.Settings;
        AppServices.ApplyTheme(s.Theme);
        BodyFontSize = s.BodyFontSize;
        SidebarWidth = Math.Clamp(s.SidebarWidth, 180, 420);
        IsSidebarOpen = s.IsSidebarOpen;
        IsAlwaysOnTop = s.IsAlwaysOnTop;
        SyncModelsFromSettings(s);

        SelectedSourceLanguage ??= SourceLanguages.FirstOrDefault(l => l.Code == s.DefaultSourceLang) ?? SourceLanguages.FirstOrDefault();
        SelectedTargetLanguage ??= TargetLanguages.FirstOrDefault(l => l.Code == s.DefaultTargetLang) ?? TargetLanguages.FirstOrDefault();
        SaveStatusText = s.AutoSaveHistory ? "自动保存已开启" : "手动保存模式";
    }

    private void OnExternalSettingsChanged()
    {
        Dispatcher.UIThread.Post(() =>
        {
            if (_services is null) return;
            var s = _services.Settings;
            BodyFontSize = s.BodyFontSize;
            SyncModelsFromSettings(s);

            if (!HasResult)
                SaveStatusText = s.AutoSaveHistory ? "自动保存已开启" : "手动保存模式";

            SyncGlobalHotkeys();
        });
    }

    private void SyncModelsFromSettings(AppSettings s)
    {
        _isSyncingSettings = true;
        try
        {
            var desired = s.CachedModels is { Count: > 0 }
                ? new List<string>(s.CachedModels)
                : ["gpt-4o-mini", "gpt-4o", "gpt-4.1-mini", "deepseek-chat", "claude-3-5-sonnet-latest", "gemini-2.5-flash"];

            if (!string.IsNullOrWhiteSpace(s.Model) && !desired.Contains(s.Model))
                desired.Insert(0, s.Model);

            if (!AvailableModels.SequenceEqual(desired))
            {
                AvailableModels.Clear();
                foreach (var m in desired)
                    AvailableModels.Add(m);
            }

            if (!string.IsNullOrWhiteSpace(s.Model))
                CurrentModelName = s.Model;
        }
        finally
        {
            _isSyncingSettings = false;
        }
    }

    private void SyncGlobalHotkeys()
    {
        if (_services is null) return;
        var s = _services.Settings;

        if (s.ScreenshotTranslateEnabled)
            _services.Hotkeys.TryRegister(GlobalHotkeyAction.ScreenshotTranslate, s.ScreenshotShortcut, () => _ = CaptureScreenshotTranslateAsync(), out _);
        else
            _services.Hotkeys.Unregister(GlobalHotkeyAction.ScreenshotTranslate);

        if (s.SelectionTranslateEnabled)
            _services.Hotkeys.TryRegister(GlobalHotkeyAction.SelectionTranslate, s.SelectionShortcut, () => _ = CaptureSelectionTranslateAsync(), out _);
        else
            _services.Hotkeys.Unregister(GlobalHotkeyAction.SelectionTranslate);
    }

    private void OnExternalHistoryChanged()
    {
        Dispatcher.UIThread.Post(() => _ = RefreshRecentHistoryAsync());
    }

    public async Task RefreshRecentHistoryAsync()
    {
        if (_services is null) return;
        var records = await _services.History.QueryAsync(search: SidebarSearchText, favoritesOnly: false, limit: 80);
        var grouped = BuildGroupedItems(records);

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            RecentGroups.Clear();
            foreach (var g in grouped)
                RecentGroups.Add(g);

            if (_currentRecordId is { } id)
            {
                SelectedHistoryItem = RecentGroups.SelectMany(g => g.Items).FirstOrDefault(i => i.Id == id);
            }
        });
    }

    internal static List<HistoryGroupViewModel> BuildGroupedItems(IReadOnlyList<TranslationRecord> records)
    {
        var today = DateTime.Today;
        var yesterday = today.AddDays(-1);
        var groups = new Dictionary<string, HistoryGroupViewModel>(StringComparer.Ordinal);
        var order = new List<string>();

        foreach (var record in records)
        {
            var localDate = record.CreatedAtUtc.ToLocalTime().Date;
            var key = localDate == today ? "今天" : localDate == yesterday ? "昨天" : "更早";
            if (!groups.TryGetValue(key, out var group))
            {
                group = new HistoryGroupViewModel { Title = key };
                groups[key] = group;
                order.Add(key);
            }

            var srcName = LanguageCatalog.GetDisplayName(record.DetectedLangCode);
            var dstName = LanguageCatalog.GetDisplayName(record.TargetLangCode);
            var item = HistoryItemViewModel.FromRecord(record, srcName, dstName);
            if (item.IsWordMode)
                item.WordEntry = WordEntryParser.TryParse(record.TranslatedText, record.SourceText, srcName);
            group.Items.Add(item);
        }

        return order.Select(k => groups[k]).ToList();
    }

    partial void OnSidebarSearchTextChanged(string value)
    {
        if (_services is not null)
            _ = RefreshRecentHistoryAsync();
    }

    partial void OnIsSidebarOpenChanged(bool value)
    {
        OnPropertyChanged(nameof(EffectiveSidebarWidth));
        if (_services is not null && _services.Settings.IsSidebarOpen != value)
        {
            _services.Settings.IsSidebarOpen = value;
            _services.SaveSettings();
        }
    }

    partial void OnSidebarWidthChanged(double value)
    {
        OnPropertyChanged(nameof(EffectiveSidebarWidth));
    }

    public void SaveSidebarWidth()
    {
        if (_services is not null)
        {
            _services.Settings.SidebarWidth = SidebarWidth;
            _services.SaveSettings();
        }
    }

    partial void OnIsAlwaysOnTopChanged(bool value)
    {
        if (_services is not null && _services.Settings.IsAlwaysOnTop != value)
        {
            _services.Settings.IsAlwaysOnTop = value;
            _services.SaveSettings();
        }
    }

    partial void OnSelectedModeChanged(TranslateMode value)
    {
        OnPropertyChanged(nameof(IsTranslateMode));
        OnPropertyChanged(nameof(IsPolishingMode));
        OnPropertyChanged(nameof(IsSummarizeMode));
        OnPropertyChanged(nameof(IsAnalyzeMode));
        OnPropertyChanged(nameof(IsExplainCodeMode));
        OnPropertyChanged(nameof(ResultSectionHeader));
        TranslateCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedSourceLanguageChanged(LanguageItem? value)
    {
        OnPropertyChanged(nameof(IsAutoDetect));
        TranslateCommand.NotifyCanExecuteChanged();
    }

    partial void OnSelectedTargetLanguageChanged(LanguageItem? value)
    {
        TranslateCommand.NotifyCanExecuteChanged();
    }

    partial void OnCurrentModelNameChanged(string value)
    {
        TranslateCommand.NotifyCanExecuteChanged();
        if (!_isSyncingSettings && _services is not null && !string.IsNullOrWhiteSpace(value) && _services.Settings.Model != value)
        {
            _services.Settings.Model = value;
            _services.SaveSettings();
        }
    }

    partial void OnIsTranslatingChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowTranslatingPlaceholder));
        TranslateCommand.NotifyCanExecuteChanged();
    }

    partial void OnSourceTextChanged(string value)
    {
        OnPropertyChanged(nameof(CharacterCountText));
        OnPropertyChanged(nameof(HasSourceText));
        TranslateCommand.NotifyCanExecuteChanged();

        if (_services is null || _suppressAutoDetect)
            return;

        ScheduleLiveDetectionAndAutoTranslate(value);
    }

    private void ScheduleLiveDetectionAndAutoTranslate(string text)
    {
        _detectDebounceCts?.Cancel();
        _detectDebounceCts?.Dispose();
        _detectDebounceCts = new CancellationTokenSource();
        var ct = _detectDebounceCts.Token;

        _ = Task.Run(async () =>
        {
            try
            {
                await Task.Delay(320, ct).ConfigureAwait(false);
                if (string.IsNullOrWhiteSpace(text))
                    return;

                var detected = Core.Detection.LanguageDetector.LocalDetect(text);
                var display = LanguageCatalog.GetDisplayName(detected);
                await Dispatcher.UIThread.InvokeAsync(() =>
                {
                    DetectedLanguageCode = detected;
                    DetectedLanguageName = display;
                    if (IsAutoDetect &&
                        SelectedMode == TranslateMode.Translate &&
                        SelectedTargetLanguage is not null &&
                        LanguageCatalog.IsSameLanguageFamily(detected, SelectedTargetLanguage.Code))
                    {
                        SwitchTargetToDistinctLanguage(detected);
                    }
                });

                if (_services?.Settings.AutoTranslateOnInput == true)
                {
                    await Task.Delay(450, ct).ConfigureAwait(false);
                    await Dispatcher.UIThread.InvokeAsync(() => _ = TranslateAsync());
                }
            }
            catch (OperationCanceledException)
            {
            }
        }, ct);
    }

    partial void OnTranslatedTextChanged(string value)
    {
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(ShowWordResult));
        OnPropertyChanged(nameof(ShowTextResult));
        OnPropertyChanged(nameof(ShowTranslatingPlaceholder));
    }

    partial void OnIsWordModeChanged(bool value)
    {
        OnPropertyChanged(nameof(ShowWordResult));
        OnPropertyChanged(nameof(ShowTextResult));
    }

    partial void OnWordEntryChanged(WordEntry? value)
    {
        OnPropertyChanged(nameof(HasResult));
        OnPropertyChanged(nameof(ShowWordResult));
        OnPropertyChanged(nameof(ShowTextResult));
    }

    partial void OnErrorMessageChanged(string value)
    {
        OnPropertyChanged(nameof(HasError));
        TranslateCommand.NotifyCanExecuteChanged();
    }

    private string BuildTranslationKey() =>
        $"{SourceText.Trim()}\u001F{SelectedSourceLanguage?.Code ?? "auto"}\u001F{SelectedTargetLanguage?.Code ?? ""}\u001F{(int)SelectedMode}\u001F{CurrentModelName}";

    private bool CanTranslate()
    {
        if (IsTranslating || string.IsNullOrWhiteSpace(SourceText))
            return false;
        if (HasError || !HasResult)
            return true;
        return !string.Equals(BuildTranslationKey(), _lastTranslatedKey, StringComparison.Ordinal);
    }

    [RelayCommand]
    private void ToggleSidebar() => IsSidebarOpen = !IsSidebarOpen;

    [RelayCommand]
    private void ToggleAlwaysOnTop() => IsAlwaysOnTop = !IsAlwaysOnTop;

    [RelayCommand]
    private void SelectMode(TranslateMode mode) => SelectedMode = mode;

    [RelayCommand]
    private void SelectModeByName(string modeName)
    {
        if (Enum.TryParse<TranslateMode>(modeName, true, out var mode))
            SelectedMode = mode;
    }

    [RelayCommand]
    private void SwapLanguages()
    {
        if (SelectedTargetLanguage is null) return;
        var currentSourceCode = IsAutoDetect ? DetectedLanguageCode : SelectedSourceLanguage?.Code;
        var targetCode = SelectedTargetLanguage.Code;

        var newSource = SourceLanguages.FirstOrDefault(l => l.Code == targetCode);
        var newTarget = TargetLanguages.FirstOrDefault(l => l.Code == currentSourceCode);
        if (newSource is not null) SelectedSourceLanguage = newSource;
        if (newTarget is not null) SelectedTargetLanguage = newTarget;
    }

    [RelayCommand]
    private void ClearInput()
    {
        CancelTranslate();
        _services?.Speech.Stop();
        IsSpeakingSource = false;
        IsSpeakingTarget = false;
        SourceText = string.Empty;
        TranslatedText = string.Empty;
        WordEntry = null;
        IsWordMode = false;
        ErrorMessage = string.Empty;
        IsCurrentFavorite = false;
        _currentRecordId = null;
        _lastTranslatedKey = null;
        SelectedHistoryItem = null;
        CanManualSave = false;
        IsSavedToHistory = false;
        SaveStatusText = _services?.Settings.AutoSaveHistory == false ? "手动保存模式" : "自动保存已开启";
        TranslateCommand.NotifyCanExecuteChanged();
    }

    [RelayCommand]
    private void NewTranslation()
    {
        ClearInput();
        ShowMainWindowRequested?.Invoke();
    }

    [RelayCommand(CanExecute = nameof(CanTranslate))]
    private Task TranslateAsync() => ExecuteTranslateAsync(force: false);

    private async Task ExecuteTranslateAsync(bool force)
    {
        if (_services is null || string.IsNullOrWhiteSpace(SourceText))
            return;

        if (!force && !CanTranslate())
            return;

        CancelTranslate();
        _translateCts = new CancellationTokenSource();
        var ct = _translateCts.Token;

        var input = SourceText.Trim();
        IsTranslating = true;
        ErrorMessage = string.Empty;
        TranslatedText = string.Empty;
        WordEntry = null;
        IsWordMode = false;
        IsCurrentFavorite = false;
        _currentRecordId = null;
        CanManualSave = false;
        IsSavedToHistory = false;
        SaveStatusText = "正在翻译...";

        try
        {
            var sourceCode = SelectedSourceLanguage?.Code ?? "auto";
            var detectedCode = sourceCode == "auto"
                ? await _services.Detector.DetectAsync(input, _services.Settings.DetectionEngine, ct)
                : sourceCode;

            DetectedLanguageCode = detectedCode;
            DetectedLanguageName = LanguageCatalog.GetDisplayName(detectedCode);

            var targetCode = SelectedTargetLanguage?.Code ?? _services.Settings.DefaultTargetLang;
            if (SelectedMode == TranslateMode.Translate &&
                (sourceCode == "auto" || LanguageCatalog.IsSameLanguageFamily(detectedCode, targetCode)))
            {
                var preferred = LanguageCatalog.IsSameLanguageFamily(detectedCode, targetCode)
                    ? _services.Settings.DefaultTargetLang
                    : targetCode;
                var autoTarget = PickDistinctTargetCode(detectedCode, preferred);
                if (!string.Equals(autoTarget, targetCode, StringComparison.Ordinal))
                {
                    targetCode = autoTarget;
                    var matchingTarget = TargetLanguages.FirstOrDefault(l => l.Code == targetCode);
                    if (matchingTarget is not null)
                        SelectedTargetLanguage = matchingTarget;
                }
            }

            var prompt = NextAiPromptBuilder.Build(
                input,
                detectedCode,
                targetCode,
                SelectedMode);

            IsWordMode = prompt.IsWordMode;

            var fullText = await _services.Llm.StreamPromptAsync(
                _services.Settings,
                prompt,
                async delta =>
                {
                    await Dispatcher.UIThread.InvokeAsync(() =>
                    {
                        TranslatedText += delta;
                    });
                },
                ct);

            if (ct.IsCancellationRequested)
                return;

            TranslatedText = fullText.Trim();

            if (IsWordMode)
            {
                WordEntry = WordEntryParser.TryParse(
                    TranslatedText,
                    input,
                    LanguageCatalog.GetDisplayName(detectedCode));
            }

            if (_services.Settings.AutoCopyResult && !string.IsNullOrWhiteSpace(TranslatedText))
            {
                await AppServices.CopyTextAsync(TranslatedText);
            }

            _lastTranslatedKey = BuildTranslationKey();
            TranslateCommand.NotifyCanExecuteChanged();

            if (_services.Settings.AutoSaveHistory)
            {
                await SaveCurrentRecordAsync(input, TranslatedText, sourceCode, targetCode, detectedCode);
            }
            else
            {
                CanManualSave = true;
                IsSavedToHistory = false;
                SaveStatusText = "未保存 · 点击保存";
            }
        }
        catch (OperationCanceledException)
        {
            SaveStatusText = "已取消";
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
            SaveStatusText = "翻译失败";
        }
        finally
        {
            IsTranslating = false;
        }
    }

    private async Task SaveCurrentRecordAsync(
        string sourceText,
        string translatedText,
        string sourceLangCode,
        string targetLangCode,
        string detectedLangCode)
    {
        if (_services is null) return;
        var summary = WordEntry is not null ? WordEntryParser.BuildSummary(WordEntry) : string.Empty;
        var record = new TranslationRecord
        {
            SourceText = sourceText,
            TranslatedText = translatedText,
            SourceLangCode = sourceLangCode,
            TargetLangCode = targetLangCode,
            DetectedLangCode = detectedLangCode,
            Mode = SelectedMode,
            IsWordMode = IsWordMode,
            WordSummary = summary,
            ModelName = _services.Settings.Model,
            ProviderName = _services.Settings.Provider.ToString(),
            IsFavorite = IsCurrentFavorite,
            CreatedAtUtc = DateTimeOffset.UtcNow,
            UpdatedAtUtc = DateTimeOffset.UtcNow
        };

        _currentRecordId = await _services.History.AddAsync(record);
        CanManualSave = false;
        IsSavedToHistory = true;
        SaveStatusText = "已保存到本机";
        _services.NotifyHistoryChanged();
    }

    [RelayCommand]
    private void CancelTranslate()
    {
        _translateCts?.Cancel();
        _translateCts?.Dispose();
        _translateCts = null;
        IsTranslating = false;
    }

    [RelayCommand]
    private Task RetryTranslateAsync() => ExecuteTranslateAsync(force: true);

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        IsCurrentFavorite = !IsCurrentFavorite;
        if (_services is not null && _currentRecordId is { } id)
        {
            await _services.History.UpdateFavoriteAsync(id, IsCurrentFavorite);
            if (SelectedHistoryItem is not null && SelectedHistoryItem.Id == id)
                SelectedHistoryItem.IsFavorite = IsCurrentFavorite;
            _services.NotifyHistoryChanged();
        }
    }

    [RelayCommand]
    private async Task ToggleItemFavoriteAsync(HistoryItemViewModel? item)
    {
        if (item is null) return;
        item.IsFavorite = !item.IsFavorite;
        if (_currentRecordId == item.Id || ReferenceEquals(SelectedHistoryItem, item))
            IsCurrentFavorite = item.IsFavorite;
        if (_services is not null)
        {
            await _services.History.UpdateFavoriteAsync(item.Id, item.IsFavorite);
            _services.NotifyHistoryChanged();
        }
    }

    [RelayCommand]
    private async Task SpeakSourceAsync()
    {
        if (_services is null || string.IsNullOrWhiteSpace(SourceText)) return;
        if (IsSpeakingSource)
        {
            _services.Speech.Stop();
            IsSpeakingSource = false;
            return;
        }
        IsSpeakingTarget = false;
        IsSpeakingSource = true;
        var lang = IsAutoDetect ? DetectedLanguageCode : (SelectedSourceLanguage?.Code ?? "en");
        await _services.Speech.SpeakAsync(SourceText, lang);
        IsSpeakingSource = false;
    }

    [RelayCommand]
    private async Task SpeakTargetAsync()
    {
        if (_services is null) return;
        var textToSpeak = ShowWordResult && WordEntry is not null ? WordEntry.Word : TranslatedText;
        if (string.IsNullOrWhiteSpace(textToSpeak)) return;
        if (IsSpeakingTarget)
        {
            _services.Speech.Stop();
            IsSpeakingTarget = false;
            return;
        }
        IsSpeakingSource = false;
        IsSpeakingTarget = true;
        var lang = ShowWordResult ? DetectedLanguageCode : (SelectedTargetLanguage?.Code ?? "zh-Hans");
        await _services.Speech.SpeakAsync(textToSpeak, lang);
        IsSpeakingTarget = false;
    }

    [RelayCommand]
    private async Task SpeakExampleAsync(string? sentence)
    {
        if (_services is null || string.IsNullOrWhiteSpace(sentence)) return;
        IsSpeakingSource = false;
        IsSpeakingTarget = false;
        await _services.Speech.SpeakAsync(sentence, DetectedLanguageCode);
    }

    [RelayCommand]
    private Task CopySourceAsync() => AppServices.CopyTextAsync(SourceText);

    [RelayCommand]
    private Task CopyTargetAsync() => AppServices.CopyTextAsync(TranslatedText);

    [RelayCommand]
    private async Task PasteAsync()
    {
        var text = await AppServices.GetClipboardTextAsync();
        if (!string.IsNullOrWhiteSpace(text))
            SourceText = text;
    }

    [RelayCommand]
    private async Task ManualSaveAsync()
    {
        if (_services is null || string.IsNullOrWhiteSpace(SourceText) || string.IsNullOrWhiteSpace(TranslatedText))
            return;

        await SaveCurrentRecordAsync(
            SourceText.Trim(),
            TranslatedText.Trim(),
            SelectedSourceLanguage?.Code ?? "auto",
            SelectedTargetLanguage?.Code ?? _services.Settings.DefaultTargetLang,
            DetectedLanguageCode);
    }

    [RelayCommand]
    private void SelectModel(string? model)
    {
        if (string.IsNullOrWhiteSpace(model)) return;
        CurrentModelName = model;
        if (_services is not null && _services.Settings.Model != model)
        {
            _services.Settings.Model = model;
            _services.SaveSettings();
        }
    }

    [RelayCommand]
    private void ShowMainWindow() => ShowMainWindowRequested?.Invoke();

    [RelayCommand]
    private void OpenAbout() => OpenAboutRequested?.Invoke();

    [RelayCommand]
    private void QuitApp() => QuitAppRequested?.Invoke();

    [RelayCommand]
    private void CheckForUpdates() => CheckForUpdatesRequested?.Invoke();

    [RelayCommand]
    private void OpenSettings() => OpenSettingsRequested?.Invoke();

    [RelayCommand]
    private void OpenAllHistory() => OpenHistoryRequested?.Invoke();

    [RelayCommand]
    public async Task CaptureScreenshotTranslateAsync()
    {
        if (_services is null) return;
        if (!MacPermissionService.HasScreenRecordingPermission())
        {
            RequestPermissionGuidanceRequested?.Invoke(MacPermissionKind.ScreenRecording);
            return;
        }
        var outcome = await _services.Screenshot.CaptureAndRecognizeAsync();
        if (outcome.Cancelled) return;

        if (!string.IsNullOrWhiteSpace(outcome.ErrorMessage))
        {
            ErrorMessage = outcome.ErrorMessage;
            return;
        }

        if (string.IsNullOrWhiteSpace(outcome.Text))
            return;

        if (_services.Settings.ShowResultInPopup && ShowPopupRequested is not null)
        {
            var popupVm = new PopupWindowViewModel(_services)
            {
                IsSelectionPopup = false,
                IsWordMode = false,
                PopupKindTitle = "截图翻译",
                SourceText = outcome.Text,
                TranslatedText = string.Empty,
                IsTranslating = true
            };
            popupVm.OpenInMainWindowRequested = () =>
            {
                SourceText = popupVm.SourceText;
                TranslatedText = popupVm.TranslatedText;
                IsWordMode = popupVm.IsWordMode;
                popupVm.CloseRequested?.Invoke();
                ShowMainWindowRequested?.Invoke();
            };
            ShowPopupRequested(popupVm);
            await popupVm.TranslateTextAsync(outcome.Text, SelectedTargetLanguage?.Code ?? _services.Settings.DefaultTargetLang);
        }
        else
        {
            ShowMainWindowRequested?.Invoke();
            SourceText = outcome.Text;
            await TranslateAsync();
        }
    }

    [RelayCommand]
    public async Task CaptureSelectionTranslateAsync()
    {
        if (_services is null) return;
        if (!MacPermissionService.HasAccessibilityPermission())
        {
            RequestPermissionGuidanceRequested?.Invoke(MacPermissionKind.Accessibility);
            return;
        }
        var selectedText = await _services.Selection.CaptureSelectedTextAsync();
        if (string.IsNullOrWhiteSpace(selectedText))
            return;

        if (_services.Settings.ShowResultInPopup && ShowPopupRequested is not null)
        {
            var popupVm = new PopupWindowViewModel(_services)
            {
                IsSelectionPopup = true,
                IsWordMode = false,
                PopupKindTitle = "划词翻译",
                SourceText = selectedText,
                TranslatedText = string.Empty,
                IsTranslating = true
            };
            popupVm.OpenInMainWindowRequested = () =>
            {
                SourceText = popupVm.SourceText;
                TranslatedText = popupVm.TranslatedText;
                IsWordMode = popupVm.IsWordMode;
                popupVm.CloseRequested?.Invoke();
                ShowMainWindowRequested?.Invoke();
            };
            ShowPopupRequested(popupVm);
            await popupVm.TranslateTextAsync(selectedText, SelectedTargetLanguage?.Code ?? _services.Settings.DefaultTargetLang);
        }
        else
        {
            ShowMainWindowRequested?.Invoke();
            SourceText = selectedText;
            await TranslateAsync();
        }
    }

    [RelayCommand]
    private void SelectHistoryItem(HistoryItemViewModel? item)
    {
        if (item is null) return;
        _suppressAutoDetect = true;
        try
        {
            SelectedHistoryItem = item;
            _currentRecordId = item.Id;
            SourceText = item.SourceText;
            TranslatedText = item.TranslatedText;
            DetectedLanguageCode = item.DetectedLangCode;
            DetectedLanguageName = LanguageCatalog.GetDisplayName(item.DetectedLangCode);
            IsWordMode = item.IsWordMode;
            WordEntry = item.WordEntry ?? (item.IsWordMode
                ? WordEntryParser.TryParse(item.TranslatedText, item.SourceText, DetectedLanguageName)
                : null);
            IsCurrentFavorite = item.IsFavorite;
            SelectedMode = item.Mode;
            ErrorMessage = string.Empty;
            CanManualSave = false;
            IsSavedToHistory = true;
            SaveStatusText = "已保存到本机";
            _lastTranslatedKey = BuildTranslationKey();
            TranslateCommand.NotifyCanExecuteChanged();
        }
        finally
        {
            _suppressAutoDetect = false;
        }
    }

    private void LoadDesignTimeFallback()
    {
        SelectedSourceLanguage = SourceLanguages.FirstOrDefault();
        SelectedTargetLanguage = TargetLanguages.FirstOrDefault(l => l.Code == "zh-Hans") ?? TargetLanguages.FirstOrDefault();
        SourceText = "The best way to explore a new city is to get a little lost.";
        TranslatedText = "想好好逛一座陌生的城市，不妨先迷个路。";
    }

    public void Dispose()
    {
        if (_services is not null)
        {
            _services.SettingsChanged -= OnExternalSettingsChanged;
            _services.HistoryChanged -= OnExternalHistoryChanged;
        }
        _translateCts?.Cancel();
        _translateCts?.Dispose();
        _detectDebounceCts?.Cancel();
        _detectDebounceCts?.Dispose();
    }
}
