using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.Styling;
using Translator.Core.Detection;
using Translator.Core.Models;
using Translator.Core.Services;
using Translator.Core.Storage;

namespace Translator.Services;

public sealed class AppServices : IDisposable
{
    public SettingsStore SettingsStore { get; }
    public AppSettings Settings { get; }
    public HistoryRepository History { get; }
    public LanguageDetector Detector { get; }
    public LlmTranslationService Llm { get; }
    public SpeechService Speech { get; }
    public ScreenshotCaptureService Screenshot { get; }
    public SelectionCaptureService Selection { get; }
    public GlobalHotkeyService Hotkeys { get; }

    public event Action? SettingsChanged;
    public event Action? HistoryChanged;

    public AppServices()
    {
        SettingsStore = new SettingsStore();
        Settings = SettingsStore.Load();
        History = new HistoryRepository(Path.Combine(SettingsStore.DataDirectory, "history.db"));
        History.Initialize();
        Detector = new LanguageDetector();
        Llm = new LlmTranslationService();
        Speech = new SpeechService();
        Screenshot = new ScreenshotCaptureService();
        Selection = new SelectionCaptureService();
        Hotkeys = new GlobalHotkeyService();
    }

    public void SaveSettings()
    {
        SettingsStore.Save(Settings);
        ApplyTheme(Settings.Theme);
        SettingsChanged?.Invoke();
    }

    public void NotifyHistoryChanged() => HistoryChanged?.Invoke();

    public static void ApplyTheme(AppThemeMode theme)
    {
        if (Application.Current is null) return;
        Application.Current.RequestedThemeVariant = theme switch
        {
            AppThemeMode.Light => ThemeVariant.Light,
            AppThemeMode.Dark => ThemeVariant.Dark,
            _ => ThemeVariant.Default
        };
    }

    public static TopLevel? GetActiveTopLevel()
    {
        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var active = desktop.Windows.FirstOrDefault(w => w.IsActive);
            return active ?? desktop.MainWindow;
        }
        return null;
    }

    public static async Task CopyTextAsync(string? text)
    {
        if (string.IsNullOrEmpty(text)) return;
        var clipboard = GetActiveTopLevel()?.Clipboard;
        if (clipboard is not null)
            await clipboard.SetTextAsync(text);
    }

    public static async Task<string?> GetClipboardTextAsync()
    {
        var clipboard = GetActiveTopLevel()?.Clipboard;
        if (clipboard is null) return null;
        return await clipboard.TryGetTextAsync();
    }

    public async Task<bool> ExportHistoryWithDialogAsync(IReadOnlyList<TranslationRecord>? subset = null)
    {
        var topLevel = GetActiveTopLevel();
        if (topLevel?.StorageProvider is not { } storage)
            return false;

        var file = await storage.SaveFilePickerAsync(new FilePickerSaveOptions
        {
            Title = "导出翻译历史",
            SuggestedFileName = $"translator-history-{DateTime.Now:yyyyMMdd}",
            DefaultExtension = "json",
            FileTypeChoices =
            [
                new FilePickerFileType("JSON 文件") { Patterns = ["*.json"] },
                new FilePickerFileType("Markdown 文件") { Patterns = ["*.md"] }
            ]
        });

        if (file is null)
            return false;

        var records = subset is not null ? subset.ToList() : await History.QueryAsync(limit: 10000);
        var path = file.Path.LocalPath;
        var content = path.EndsWith(".md", StringComparison.OrdinalIgnoreCase)
            ? HistoryRepository.ExportToMarkdown(records)
            : HistoryRepository.ExportToJson(records);

        await using var stream = await file.OpenWriteAsync();
        await using var writer = new StreamWriter(stream);
        await writer.WriteAsync(content);
        return true;
    }

    public void Dispose()
    {
        Hotkeys.Dispose();
        Speech.Dispose();
        Llm.Dispose();
    }
}
