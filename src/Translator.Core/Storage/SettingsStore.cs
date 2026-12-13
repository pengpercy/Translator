using System.Text.Json;
using Translator.Core.Models;

namespace Translator.Core.Storage;

public sealed class SettingsStore
{
    public string DataDirectory { get; }
    public string SettingsFilePath { get; }

    public SettingsStore(string? customDataDirectory = null)
    {
        DataDirectory = customDataDirectory ?? GetDefaultDataDirectory();
        SettingsFilePath = Path.Combine(DataDirectory, "settings.json");
    }

    public static string GetDefaultDataDirectory()
    {
        var baseDir = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        return Path.Combine(baseDir, "Translator");
    }

    public AppSettings Load()
    {
        try
        {
            if (File.Exists(SettingsFilePath))
            {
                var json = File.ReadAllText(SettingsFilePath);
                var settings = JsonSerializer.Deserialize(json, AppJsonContext.Default.AppSettings);
                if (settings is not null)
                    return settings;
            }
        }
        catch
        {
            // Corrupted settings file falls back to defaults
        }

        return new AppSettings();
    }

    public void Save(AppSettings settings)
    {
        Directory.CreateDirectory(DataDirectory);
        var json = JsonSerializer.Serialize(settings, AppJsonContext.Default.AppSettings);
        var tempPath = SettingsFilePath + ".tmp";
        File.WriteAllText(tempPath, json);
        File.Move(tempPath, SettingsFilePath, overwrite: true);
    }
}
