using System.Collections.ObjectModel;
using System.Runtime.InteropServices;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Translator.Core.Languages;
using Translator.Core.Models;
using Translator.Core.Prompts;
using Translator.Helpers;
using Translator.Services;

namespace Translator.ViewModels;

public sealed partial class SettingsWindowViewModel : ObservableObject
{
    private readonly AppServices? _services;
    private bool _isLoading;

    public bool IsMacOS => OperatingSystem.IsMacOS();
    public bool IsWindows => OperatingSystem.IsWindows();
    public bool IsLinux => OperatingSystem.IsLinux();
    public bool ButtonsOnLeft => DesktopWindowChrome.ButtonsOnLeft;
    public double LeftCaptionInset => DesktopWindowChrome.LeftCaptionInset;

    [ObservableProperty] private int _selectedTabIndex;
    public bool IsGeneralTab => SelectedTabIndex == 0;
    public bool IsServiceTab => SelectedTabIndex == 1;
    public bool IsHistoryTab => SelectedTabIndex == 2;
    public bool IsShortcutsTab => SelectedTabIndex == 3;
    public bool IsAboutTab => SelectedTabIndex == 4;
    public string WindowTitle => SelectedTabIndex switch
    {
        0 => "通用",
        1 => "翻译服务",
        2 => "历史记录",
        3 => "快捷键",
        4 => "关于",
        _ => "设置"
    };
    public string RuntimeInfoText
    {
        get
        {
            var os = OperatingSystem.IsMacOS() ? "macOS"
                : OperatingSystem.IsWindows() ? "Windows"
                : OperatingSystem.IsLinux() ? "Linux"
                : "Desktop";
            var arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
            return $"{os} ({arch}) · .NET {Environment.Version.Major}.{Environment.Version.Minor} · Avalonia 12";
        }
    }

    // General tab
    public ObservableCollection<OptionItem> UiLanguageOptions { get; } =
    [
        new("system", "跟随系统"),
        new("zh-Hans", "简体中文"),
        new("en", "English")
    ];
    [ObservableProperty] private OptionItem? _selectedUiLanguage;

    public ObservableCollection<LanguageItem> SourceLanguageOptions { get; } = [];
    [ObservableProperty] private LanguageItem? _selectedDefaultSourceLang;

    public ObservableCollection<LanguageItem> TargetLanguageOptions { get; } = [];
    [ObservableProperty] private LanguageItem? _selectedDefaultTargetLang;

    [ObservableProperty] private bool _autoTranslateOnInput;
    [ObservableProperty] private bool _autoCopyResult;
    [ObservableProperty] private string _translateShortcut = OperatingSystem.IsMacOS() ? "⌘ ↩" : "Ctrl + Enter";

    public ObservableCollection<OptionItem> ThemeOptions { get; } =
    [
        new("System", "跟随系统"),
        new("Light", "浅色"),
        new("Dark", "深色")
    ];
    [ObservableProperty] private OptionItem? _selectedTheme;

    public ObservableCollection<OptionItem> FontSizeOptions { get; } =
    [
        new("13", "13 磅"),
        new("14", "14 磅"),
        new("15", "15 磅"),
        new("16", "16 磅"),
        new("18", "18 磅")
    ];
    [ObservableProperty] private OptionItem? _selectedFontSize;
    [ObservableProperty] private bool _autoInstallUpdates;
    public string CurrentVersionText => $"v{UpdateService.GetCurrentVersion()}";

    // Service tab
    public ObservableCollection<OptionItem> ProviderOptions { get; } =
    [
        new("OpenAi", "OpenAI"),
        new("OpenAiCompatible", "OpenAI 兼容接口"),
        new("Anthropic", "Anthropic Claude"),
        new("Gemini", "Google Gemini"),
        new("DeepSeek", "DeepSeek"),
        new("Ollama", "Ollama (本地)")
    ];
    [ObservableProperty] private OptionItem? _selectedProvider;
    [ObservableProperty] private string _apiBaseUrl = "https://api.openai.com/v1";
    [ObservableProperty] private string _apiKey = string.Empty;
    public ObservableCollection<string> ModelOptions { get; } =
    [
        "gpt-4o-mini",
        "gpt-4o",
        "gpt-4.1-mini",
        "deepseek-chat",
        "claude-3-5-sonnet-latest",
        "gemini-2.5-flash"
    ];
    [ObservableProperty] private string _selectedModel = "gpt-4o-mini";

    public ObservableCollection<OptionItem> DetectionEngineOptions { get; } =
    [
        new("Local", "本地检测（离线）"),
        new("Google", "Google 语种检测"),
        new("Bing", "Bing 语种检测"),
        new("Baidu", "百度语种检测")
    ];
    [ObservableProperty] private OptionItem? _selectedDetectionEngine;

    [ObservableProperty] private bool _isTestingConnection;
    [ObservableProperty] private bool _isFetchingModels;
    [ObservableProperty] private string _connectionStatusText = string.Empty;
    [ObservableProperty] private bool? _connectionStatusSuccess;

    public ObservableCollection<OptionItem> PromptPreviewModeOptions { get; } =
    [
        new("Translate", "翻译"),
        new("Polishing", "润色"),
        new("Summarize", "总结"),
        new("Analyze", "分析"),
        new("ExplainCode", "解释代码")
    ];
    [ObservableProperty] private OptionItem? _selectedPromptPreviewMode;
    [ObservableProperty] private string _promptPreviewRole = "You are a professional translator.";
    [ObservableProperty] private string _promptPreviewCommand = "Please translate to zh-Hans";
    [ObservableProperty] private string _promptPreviewSubtitle = "只读预览 · 英语 → 简体中文";

    // History tab
    [ObservableProperty] private bool _autoSaveHistory = true;
    [ObservableProperty] private int _totalHistoryCount;
    [ObservableProperty] private int _favoriteCount;
    [ObservableProperty] private string _storagePathText = string.Empty;

    // Shortcuts tab
    [ObservableProperty] private bool _screenshotTranslateEnabled = true;
    [ObservableProperty] private string _screenshotShortcut = OperatingSystem.IsMacOS() ? "⌃ ⌥ S" : "Ctrl + Alt + S";
    [ObservableProperty] private bool _selectionTranslateEnabled = true;
    [ObservableProperty] private string _selectionShortcut = OperatingSystem.IsMacOS() ? "⌃ ⌥ W" : "Ctrl + Alt + W";
    [ObservableProperty] private bool _showResultInPopup = true;
    [ObservableProperty] private bool _hasScreenRecordingPermission = true;
    [ObservableProperty] private bool _hasAccessibilityPermission = true;
    public string ScreenRecordingStatusText => HasScreenRecordingPermission ? "已授权" : "未授权";
    public string AccessibilityStatusText => HasAccessibilityPermission ? "已授权" : "未授权";

    public Action? PreviewScreenshotPopupRequested { get; set; }
    public Action? PreviewSelectionPopupRequested { get; set; }
    public Action? CheckForUpdatesRequested { get; set; }

    public SettingsWindowViewModel() : this(null)
    {
    }

    public SettingsWindowViewModel(AppServices? services)
    {
        _services = services;
        foreach (var lang in LanguageCatalog.GetSourceLanguages(preferChinese: true))
            SourceLanguageOptions.Add(lang);
        foreach (var lang in LanguageCatalog.GetTargetLanguages(preferChinese: true))
            TargetLanguageOptions.Add(lang);

        _isLoading = true;
        try
        {
            var s = _services?.Settings ?? new AppSettings();
            SelectedUiLanguage = UiLanguageOptions.FirstOrDefault(o => o.Value == s.UiLanguage) ?? UiLanguageOptions[0];
            SelectedDefaultSourceLang = SourceLanguageOptions.FirstOrDefault(l => l.Code == s.DefaultSourceLang) ?? SourceLanguageOptions[0];
            SelectedDefaultTargetLang = TargetLanguageOptions.FirstOrDefault(l => l.Code == s.DefaultTargetLang) ?? TargetLanguageOptions[0];
            AutoTranslateOnInput = s.AutoTranslateOnInput;
            AutoCopyResult = s.AutoCopyResult;
            TranslateShortcut = s.TranslateShortcut;
            SelectedTheme = ThemeOptions.FirstOrDefault(o => o.Value == s.Theme.ToString()) ?? ThemeOptions[0];
            SelectedFontSize = FontSizeOptions.FirstOrDefault(o => o.Value == s.BodyFontSize.ToString()) ?? FontSizeOptions[2];
            AutoInstallUpdates = s.AutoInstallUpdates;

            SelectedProvider = ProviderOptions.FirstOrDefault(o => o.Value == s.Provider.ToString()) ?? ProviderOptions[0];
            ApiBaseUrl = s.ApiBaseUrl;
            ApiKey = s.ApiKey;
            if (s.CachedModels is { Count: > 0 })
            {
                ModelOptions.Clear();
                foreach (var m in s.CachedModels)
                    ModelOptions.Add(m);
            }
            SelectedModel = s.Model;
            if (!string.IsNullOrWhiteSpace(s.Model) && !ModelOptions.Contains(s.Model))
                ModelOptions.Insert(0, s.Model);
            SelectedDetectionEngine = DetectionEngineOptions.FirstOrDefault(o => o.Value == s.DetectionEngine.ToString()) ?? DetectionEngineOptions[0];
            SelectedPromptPreviewMode = PromptPreviewModeOptions[0];

            AutoSaveHistory = s.AutoSaveHistory;
            StoragePathText = _services?.History.DatabasePath ?? "~/Library/Application Support/Translator/history.db";

            ScreenshotTranslateEnabled = s.ScreenshotTranslateEnabled;
            ScreenshotShortcut = s.ScreenshotShortcut;
            SelectionTranslateEnabled = s.SelectionTranslateEnabled;
            SelectionShortcut = s.SelectionShortcut;
            ShowResultInPopup = s.ShowResultInPopup;
        }
        finally
        {
            _isLoading = false;
        }

        UpdatePromptPreview();
        RefreshMacPermissions();
        _ = RefreshHistoryStatsAsync();
    }

    partial void OnHasScreenRecordingPermissionChanged(bool value) => OnPropertyChanged(nameof(ScreenRecordingStatusText));
    partial void OnHasAccessibilityPermissionChanged(bool value) => OnPropertyChanged(nameof(AccessibilityStatusText));

    [RelayCommand]
    private void RefreshMacPermissions()
    {
        HasScreenRecordingPermission = MacPermissionService.HasScreenRecordingPermission();
        HasAccessibilityPermission = MacPermissionService.HasAccessibilityPermission();
    }

    [RelayCommand]
    private void OpenScreenRecordingPermission()
    {
        MacPermissionService.OpenScreenRecordingSettings();
        RefreshMacPermissions();
    }

    [RelayCommand]
    private void OpenAccessibilityPermission()
    {
        MacPermissionService.OpenAccessibilitySettings();
        RefreshMacPermissions();
    }

    private async Task RefreshHistoryStatsAsync()
    {
        if (_services is null) return;
        var stats = await _services.History.GetStatsAsync();
        TotalHistoryCount = stats.TotalCount;
        FavoriteCount = stats.FavoriteCount;
    }

    private void Persist()
    {
        if (_isLoading || _services is null) return;
        var s = _services.Settings;
        s.UiLanguage = SelectedUiLanguage?.Value ?? "system";
        s.DefaultSourceLang = SelectedDefaultSourceLang?.Code ?? "auto";
        s.DefaultTargetLang = SelectedDefaultTargetLang?.Code ?? "zh-Hans";
        s.AutoTranslateOnInput = AutoTranslateOnInput;
        s.AutoCopyResult = AutoCopyResult;
        s.TranslateShortcut = TranslateShortcut;
        if (Enum.TryParse<AppThemeMode>(SelectedTheme?.Value, out var theme))
            s.Theme = theme;
        if (int.TryParse(SelectedFontSize?.Value, out var fontSize))
            s.BodyFontSize = fontSize;

        if (Enum.TryParse<ProviderKind>(SelectedProvider?.Value, out var provider))
            s.Provider = provider;
        s.ApiBaseUrl = ApiBaseUrl.Trim();
        s.ApiKey = ApiKey;
        if (!string.IsNullOrWhiteSpace(SelectedModel))
            s.Model = SelectedModel.Trim();
        if (Enum.TryParse<LanguageDetectionEngine>(SelectedDetectionEngine?.Value, out var engine))
            s.DetectionEngine = engine;

        s.AutoSaveHistory = AutoSaveHistory;
        s.ScreenshotTranslateEnabled = ScreenshotTranslateEnabled;
        s.ScreenshotShortcut = ScreenshotShortcut;
        s.SelectionTranslateEnabled = SelectionTranslateEnabled;
        s.SelectionShortcut = SelectionShortcut;
        s.ShowResultInPopup = ShowResultInPopup;
        s.AutoInstallUpdates = AutoInstallUpdates;

        _services.SaveSettings();
    }

    private void UpdatePromptPreview()
    {
        var mode = Enum.TryParse<TranslateMode>(SelectedPromptPreviewMode?.Value, out var parsed)
            ? parsed
            : TranslateMode.Translate;
        var srcCode = SelectedDefaultSourceLang?.Code is { } sc && sc != "auto" ? sc : "en";
        var dstCode = SelectedDefaultTargetLang?.Code ?? "zh-Hans";

        var (role, cmd) = NextAiPromptBuilder.GetPreviewPrompt(mode, srcCode, dstCode);
        PromptPreviewRole = role;
        PromptPreviewCommand = cmd;
        PromptPreviewSubtitle = $"只读预览 · {LanguageCatalog.GetDisplayName(srcCode)} → {LanguageCatalog.GetDisplayName(dstCode)}";
    }

    partial void OnSelectedTabIndexChanged(int value)
    {
        OnPropertyChanged(nameof(IsGeneralTab));
        OnPropertyChanged(nameof(IsServiceTab));
        OnPropertyChanged(nameof(IsHistoryTab));
        OnPropertyChanged(nameof(IsShortcutsTab));
        OnPropertyChanged(nameof(IsAboutTab));
        OnPropertyChanged(nameof(WindowTitle));
        if (value == 2) _ = RefreshHistoryStatsAsync();
        if (value == 3) RefreshMacPermissions();
    }

    partial void OnSelectedUiLanguageChanged(OptionItem? value) => Persist();
    partial void OnSelectedDefaultSourceLangChanged(LanguageItem? value) { UpdatePromptPreview(); Persist(); }
    partial void OnSelectedDefaultTargetLangChanged(LanguageItem? value) { UpdatePromptPreview(); Persist(); }
    partial void OnAutoTranslateOnInputChanged(bool value) => Persist();
    partial void OnAutoCopyResultChanged(bool value) => Persist();
    partial void OnTranslateShortcutChanged(string value) => Persist();
    partial void OnSelectedThemeChanged(OptionItem? value) => Persist();
    partial void OnSelectedFontSizeChanged(OptionItem? value) => Persist();
    partial void OnAutoInstallUpdatesChanged(bool value) => Persist();

    partial void OnSelectedProviderChanged(OptionItem? value)
    {
        if (!_isLoading && Enum.TryParse<ProviderKind>(value?.Value, out var kind))
        {
            (ApiBaseUrl, SelectedModel) = kind switch
            {
                ProviderKind.OpenAi => ("https://api.openai.com/v1", "gpt-4o-mini"),
                ProviderKind.DeepSeek => ("https://api.deepseek.com/v1", "deepseek-chat"),
                ProviderKind.Anthropic => ("https://api.anthropic.com/v1", "claude-3-5-sonnet-latest"),
                ProviderKind.Gemini => ("https://generativelanguage.googleapis.com/v1beta", "gemini-2.5-flash"),
                ProviderKind.Ollama => ("http://localhost:11434/v1", "qwen2.5:7b"),
                _ => (ApiBaseUrl, SelectedModel)
            };
        }
        Persist();
    }

    partial void OnApiBaseUrlChanged(string value) => Persist();
    partial void OnApiKeyChanged(string value) => Persist();
    partial void OnSelectedModelChanged(string value) => Persist();
    partial void OnSelectedDetectionEngineChanged(OptionItem? value) => Persist();
    partial void OnSelectedPromptPreviewModeChanged(OptionItem? value) => UpdatePromptPreview();
    partial void OnAutoSaveHistoryChanged(bool value) => Persist();
    partial void OnScreenshotTranslateEnabledChanged(bool value) => Persist();
    partial void OnScreenshotShortcutChanged(string value) => Persist();
    partial void OnSelectionTranslateEnabledChanged(bool value) => Persist();
    partial void OnSelectionShortcutChanged(string value) => Persist();
    partial void OnShowResultInPopupChanged(bool value) => Persist();

    [RelayCommand]
    private void SelectTab(string indexText)
    {
        if (int.TryParse(indexText, out var idx))
            SelectedTabIndex = idx;
    }

    [RelayCommand]
    private async Task FetchModelsAsync()
    {
        if (_services is null) return;
        Persist();
        IsFetchingModels = true;
        ConnectionStatusText = "正在获取模型列表...";
        ConnectionStatusSuccess = null;

        try
        {
            var (ok, models, msg) = await _services.Llm.FetchModelsAsync(_services.Settings);
            ConnectionStatusSuccess = ok;
            ConnectionStatusText = msg;

            if (ok && models.Count > 0)
            {
                var current = SelectedModel;
                ModelOptions.Clear();
                foreach (var m in models)
                    ModelOptions.Add(m);

                if (!string.IsNullOrWhiteSpace(current) && !ModelOptions.Contains(current))
                    ModelOptions.Insert(0, current);
                else if (string.IsNullOrWhiteSpace(current))
                    SelectedModel = models[0];

                _services.Settings.CachedModels = models;
                _services.SaveSettings();
            }
        }
        finally
        {
            IsFetchingModels = false;
        }
    }

    [RelayCommand]
    private async Task TestConnectionAsync()
    {
        if (_services is null) return;
        Persist();
        IsTestingConnection = true;
        ConnectionStatusText = "正在测试连接...";
        ConnectionStatusSuccess = null;

        try
        {
            var (ok, msg) = await _services.Llm.TestConnectionAsync(_services.Settings);
            ConnectionStatusSuccess = ok;
            ConnectionStatusText = msg;

            if (ok && _services.Settings.CachedModels.Count == 0)
            {
                var (fetched, models, _) = await _services.Llm.FetchModelsAsync(_services.Settings);
                if (fetched && models.Count > 0)
                {
                    var current = SelectedModel;
                    ModelOptions.Clear();
                    foreach (var m in models)
                        ModelOptions.Add(m);
                    if (!string.IsNullOrWhiteSpace(current) && !ModelOptions.Contains(current))
                        ModelOptions.Insert(0, current);
                    _services.Settings.CachedModels = models;
                    _services.SaveSettings();
                }
            }
        }
        finally
        {
            IsTestingConnection = false;
        }
    }

    [RelayCommand]
    private async Task ExportHistoryAsync()
    {
        if (_services is null) return;
        await _services.ExportHistoryWithDialogAsync();
    }

    [RelayCommand]
    private async Task ClearUnfavoritedHistoryAsync()
    {
        if (_services is null) return;
        await _services.History.ClearUnfavoritedAsync();
        _services.NotifyHistoryChanged();
        await RefreshHistoryStatsAsync();
    }

    [RelayCommand]
    private async Task ClearAllHistoryAsync()
    {
        if (_services is null) return;
        await _services.History.ClearAllAsync();
        _services.NotifyHistoryChanged();
        await RefreshHistoryStatsAsync();
    }

    [RelayCommand]
    private void PreviewScreenshotPopup() => PreviewScreenshotPopupRequested?.Invoke();

    [RelayCommand]
    private void PreviewSelectionPopup() => PreviewSelectionPopupRequested?.Invoke();

    [RelayCommand]
    private void CheckForUpdates() => CheckForUpdatesRequested?.Invoke();

    [RelayCommand]
    private void OpenGitHub() => Views.AboutWindow.OpenExternalUrl(Views.AboutWindow.RepositoryUrl);

    [RelayCommand]
    private void OpenIssues() => Views.AboutWindow.OpenExternalUrl(Views.AboutWindow.IssuesUrl);
}
