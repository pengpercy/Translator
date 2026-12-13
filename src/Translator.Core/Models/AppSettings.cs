using System.Text.Json.Serialization;

namespace Translator.Core.Models;

public sealed class AppSettings
{
    // General
    public string UiLanguage { get; set; } = "system"; // system, zh-Hans, en
    public string DefaultSourceLang { get; set; } = "auto";
    public string DefaultTargetLang { get; set; } = "zh-Hans";
    public string WritingTargetLang { get; set; } = "en";
    public bool AutoTranslateOnInput { get; set; }
    public bool AutoCopyResult { get; set; }
    public string TranslateShortcut { get; set; } = OperatingSystem.IsMacOS() ? "⌘ ↩" : "Ctrl + Enter";
    public AppThemeMode Theme { get; set; } = AppThemeMode.System;
    public int BodyFontSize { get; set; } = 15;

    // Service
    public ProviderKind Provider { get; set; } = ProviderKind.OpenAi;
    public string ApiBaseUrl { get; set; } = "https://api.openai.com/v1";
    public string ApiKey { get; set; } = string.Empty;
    public string Model { get; set; } = "gpt-4o-mini";
    public List<string> CachedModels { get; set; } = [];
    public LanguageDetectionEngine DetectionEngine { get; set; } = LanguageDetectionEngine.Local;

    // History
    public bool AutoSaveHistory { get; set; } = true;
    public int MaxHistoryCount { get; set; } = 1000;

    // Shortcuts
    public bool ScreenshotTranslateEnabled { get; set; } = true;
    public string ScreenshotShortcut { get; set; } = OperatingSystem.IsMacOS() ? "⌃ ⌥ S" : "Ctrl + Alt + S";
    public bool SelectionTranslateEnabled { get; set; } = true;
    public string SelectionShortcut { get; set; } = OperatingSystem.IsMacOS() ? "⌃ ⌥ W" : "Ctrl + Alt + W";
    public bool ShowResultInPopup { get; set; } = true;

    // Window state
    public bool IsSidebarOpen { get; set; } = true;
    public double SidebarWidth { get; set; } = 240;
    public double WindowWidth { get; set; } = 980;
    public double WindowHeight { get; set; } = 640;
    public bool IsAlwaysOnTop { get; set; }

    // Updates
    public bool AutoInstallUpdates { get; set; }
    public string SkipVersion { get; set; } = string.Empty;
}

[JsonSourceGenerationOptions(WriteIndented = true, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(AppSettings))]
[JsonSerializable(typeof(List<TranslationRecord>))]
[JsonSerializable(typeof(TranslationRecord))]
public partial class AppJsonContext : JsonSerializerContext
{
}
