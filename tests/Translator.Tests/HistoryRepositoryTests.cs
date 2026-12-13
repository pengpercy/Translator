using Translator.Core.Models;
using Translator.Core.Storage;

namespace Translator.Tests;

public class HistoryRepositoryTests : IDisposable
{
    private readonly string _tempDir;
    private readonly HistoryRepository _repo;

    public HistoryRepositoryTests()
    {
        _tempDir = Path.Combine(Path.GetTempPath(), "translator-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDir);
        _repo = new HistoryRepository(Path.Combine(_tempDir, "history.db"));
        _repo.Initialize();
    }

    [Fact]
    public async Task AddQueryFavoriteAndDelete_WorksEndToEnd()
    {
        var id1 = await _repo.AddAsync(new TranslationRecord
        {
            SourceText = "explore",
            TranslatedText = "探索",
            SourceLangCode = "auto",
            TargetLangCode = "zh-Hans",
            DetectedLangCode = "en",
            IsWordMode = true,
            WordSummary = "v. 探索",
            ModelName = "gpt-4o-mini"
        });

        var id2 = await _repo.AddAsync(new TranslationRecord
        {
            SourceText = "A quiet afternoon",
            TranslatedText = "一个安静的下午",
            SourceLangCode = "en",
            TargetLangCode = "zh-Hans",
            DetectedLangCode = "en",
            IsFavorite = true,
            ModelName = "gpt-4o-mini"
        });

        Assert.True(id1 > 0 && id2 > id1);

        var stats = await _repo.GetStatsAsync();
        Assert.Equal(2, stats.TotalCount);
        Assert.Equal(1, stats.FavoriteCount);

        var searched = await _repo.QueryAsync(search: "explore");
        Assert.Single(searched);
        Assert.Equal(id1, searched[0].Id);

        await _repo.UpdateFavoriteAsync(id1, true);
        var favs = await _repo.QueryAsync(favoritesOnly: true);
        Assert.Equal(2, favs.Count);

        await _repo.DeleteManyAsync([id1]);
        var remaining = await _repo.QueryAsync();
        Assert.Single(remaining);
        Assert.Equal(id2, remaining[0].Id);

        var json = HistoryRepository.ExportToJson(remaining);
        Assert.Contains("A quiet afternoon", json);
    }

    [Fact]
    public async Task AddAsync_DeduplicatesMatchingSourceTargetAndMode_PreservingFavorite()
    {
        var firstId = await _repo.AddAsync(new TranslationRecord
        {
            SourceText = "explore",
            TranslatedText = "旧译文",
            SourceLangCode = "auto",
            TargetLangCode = "zh-Hans",
            DetectedLangCode = "en",
            Mode = TranslateMode.Translate,
            IsFavorite = true
        });

        var secondId = await _repo.AddAsync(new TranslationRecord
        {
            SourceText = " explore ",
            TranslatedText = "新译文",
            SourceLangCode = "auto",
            TargetLangCode = "zh-Hans",
            DetectedLangCode = "en",
            Mode = TranslateMode.Translate,
            IsFavorite = false
        });

        Assert.Equal(firstId, secondId);
        var all = await _repo.QueryAsync();
        Assert.Single(all);
        Assert.Equal("新译文", all[0].TranslatedText);
        Assert.True(all[0].IsFavorite);
    }

    [Fact]
    public void SettingsStore_SavesAndLoadsWithSourceGenJson()
    {
        var store = new SettingsStore(_tempDir);
        var settings = new AppSettings
        {
            Provider = ProviderKind.DeepSeek,
            ApiBaseUrl = "https://api.deepseek.com/v1",
            Model = "deepseek-chat",
            AutoSaveHistory = false,
            BodyFontSize = 18
        };

        store.Save(settings);
        var loaded = store.Load();

        Assert.Equal(ProviderKind.DeepSeek, loaded.Provider);
        Assert.Equal("https://api.deepseek.com/v1", loaded.ApiBaseUrl);
        Assert.Equal("deepseek-chat", loaded.Model);
        Assert.False(loaded.AutoSaveHistory);
        Assert.Equal(18, loaded.BodyFontSize);
    }

    public void Dispose()
    {
        try
        {
            if (Directory.Exists(_tempDir))
                Directory.Delete(_tempDir, recursive: true);
        }
        catch
        {
        }
    }
}
