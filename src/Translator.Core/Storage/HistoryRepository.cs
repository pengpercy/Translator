using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Translator.Core.Models;

namespace Translator.Core.Storage;

public sealed record HistoryStats(int TotalCount, int FavoriteCount);

public sealed class HistoryRepository
{
    public string DatabasePath { get; }
    private readonly string _connectionString;

    public HistoryRepository(string? databasePath = null)
    {
        DatabasePath = databasePath ?? Path.Combine(SettingsStore.GetDefaultDataDirectory(), "history.db");
        _connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = DatabasePath,
            Mode = SqliteOpenMode.ReadWriteCreate
        }.ToString();
    }

    public void Initialize()
    {
        var dir = Path.GetDirectoryName(DatabasePath);
        if (!string.IsNullOrEmpty(dir))
            Directory.CreateDirectory(dir);

        using var conn = OpenConnection();
        using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            PRAGMA journal_mode = WAL;
            CREATE TABLE IF NOT EXISTS translations (
                id INTEGER PRIMARY KEY AUTOINCREMENT,
                source_text TEXT NOT NULL,
                translated_text TEXT NOT NULL,
                source_lang_code TEXT NOT NULL,
                target_lang_code TEXT NOT NULL,
                detected_lang_code TEXT NOT NULL,
                mode INTEGER NOT NULL,
                is_word_mode INTEGER NOT NULL,
                word_summary TEXT NOT NULL DEFAULT '',
                model_name TEXT NOT NULL DEFAULT '',
                provider_name TEXT NOT NULL DEFAULT '',
                is_favorite INTEGER NOT NULL DEFAULT 0,
                created_at_utc TEXT NOT NULL,
                updated_at_utc TEXT NOT NULL
            );
            CREATE INDEX IF NOT EXISTS idx_translations_created ON translations(created_at_utc DESC);
            CREATE INDEX IF NOT EXISTS idx_translations_favorite ON translations(is_favorite, created_at_utc DESC);
            CREATE INDEX IF NOT EXISTS idx_translations_dedupe ON translations(source_text, target_lang_code, mode);
            -- Deduplicate any pre-existing records (keep latest id, preserve favorite if any duplicate was favorited)
            UPDATE translations
            SET is_favorite = 1
            WHERE id IN (
                SELECT MAX(id) FROM translations GROUP BY source_text, target_lang_code, mode
                HAVING MAX(is_favorite) = 1
            );
            DELETE FROM translations
            WHERE id NOT IN (
                SELECT MAX(id) FROM translations GROUP BY source_text, target_lang_code, mode
            );
            """;
        cmd.ExecuteNonQuery();
    }

    public async Task<long> AddAsync(TranslationRecord record, CancellationToken ct = default)
    {
        var normalizedSource = record.SourceText.Trim();
        record.SourceText = normalizedSource;

        await using var conn = OpenConnection();

        // Check for existing duplicate (same source text, target language, and mode)
        await using (var findCmd = conn.CreateCommand())
        {
            findCmd.CommandText = """
                SELECT id, is_favorite FROM translations
                WHERE source_text = $source_text AND target_lang_code = $target_lang_code AND mode = $mode
                ORDER BY id DESC LIMIT 1;
                """;
            findCmd.Parameters.AddWithValue("$source_text", normalizedSource);
            findCmd.Parameters.AddWithValue("$target_lang_code", record.TargetLangCode);
            findCmd.Parameters.AddWithValue("$mode", (int)record.Mode);

            await using var reader = await findCmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
            if (await reader.ReadAsync(ct).ConfigureAwait(false))
            {
                var existingId = reader.GetInt64(0);
                var existingFav = reader.GetInt32(1) != 0;
                await reader.DisposeAsync().ConfigureAwait(false);

                await using var updateCmd = conn.CreateCommand();
                updateCmd.CommandText = """
                    UPDATE translations
                    SET translated_text = $translated_text,
                        source_lang_code = $source_lang_code,
                        detected_lang_code = $detected_lang_code,
                        is_word_mode = $is_word_mode,
                        word_summary = $word_summary,
                        model_name = $model_name,
                        provider_name = $provider_name,
                        is_favorite = $is_favorite,
                        created_at_utc = $created_at_utc,
                        updated_at_utc = $updated_at_utc
                    WHERE id = $id;
                    """;
                updateCmd.Parameters.AddWithValue("$translated_text", record.TranslatedText);
                updateCmd.Parameters.AddWithValue("$source_lang_code", record.SourceLangCode);
                updateCmd.Parameters.AddWithValue("$detected_lang_code", record.DetectedLangCode);
                updateCmd.Parameters.AddWithValue("$is_word_mode", record.IsWordMode ? 1 : 0);
                updateCmd.Parameters.AddWithValue("$word_summary", record.WordSummary);
                updateCmd.Parameters.AddWithValue("$model_name", record.ModelName);
                updateCmd.Parameters.AddWithValue("$provider_name", record.ProviderName);
                updateCmd.Parameters.AddWithValue("$is_favorite", (existingFav || record.IsFavorite) ? 1 : 0);
                updateCmd.Parameters.AddWithValue("$created_at_utc", record.CreatedAtUtc.ToString("O"));
                updateCmd.Parameters.AddWithValue("$updated_at_utc", record.UpdatedAtUtc.ToString("O"));
                updateCmd.Parameters.AddWithValue("$id", existingId);
                await updateCmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);

                record.Id = existingId;
                record.IsFavorite = existingFav || record.IsFavorite;
                return existingId;
            }
        }

        await using var cmd = conn.CreateCommand();
        cmd.CommandText = """
            INSERT INTO translations (
                source_text, translated_text, source_lang_code, target_lang_code, detected_lang_code,
                mode, is_word_mode, word_summary, model_name, provider_name, is_favorite,
                created_at_utc, updated_at_utc
            ) VALUES (
                $source_text, $translated_text, $source_lang_code, $target_lang_code, $detected_lang_code,
                $mode, $is_word_mode, $word_summary, $model_name, $provider_name, $is_favorite,
                $created_at_utc, $updated_at_utc
            );
            SELECT last_insert_rowid();
            """;

        cmd.Parameters.AddWithValue("$source_text", record.SourceText);
        cmd.Parameters.AddWithValue("$translated_text", record.TranslatedText);
        cmd.Parameters.AddWithValue("$source_lang_code", record.SourceLangCode);
        cmd.Parameters.AddWithValue("$target_lang_code", record.TargetLangCode);
        cmd.Parameters.AddWithValue("$detected_lang_code", record.DetectedLangCode);
        cmd.Parameters.AddWithValue("$mode", (int)record.Mode);
        cmd.Parameters.AddWithValue("$is_word_mode", record.IsWordMode ? 1 : 0);
        cmd.Parameters.AddWithValue("$word_summary", record.WordSummary);
        cmd.Parameters.AddWithValue("$model_name", record.ModelName);
        cmd.Parameters.AddWithValue("$provider_name", record.ProviderName);
        cmd.Parameters.AddWithValue("$is_favorite", record.IsFavorite ? 1 : 0);
        cmd.Parameters.AddWithValue("$created_at_utc", record.CreatedAtUtc.ToString("O"));
        cmd.Parameters.AddWithValue("$updated_at_utc", record.UpdatedAtUtc.ToString("O"));

        var id = (long)(await cmd.ExecuteScalarAsync(ct).ConfigureAwait(false) ?? 0L);
        record.Id = id;
        return id;
    }

    public async Task UpdateFavoriteAsync(long id, bool isFavorite, CancellationToken ct = default)
    {
        await using var conn = OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "UPDATE translations SET is_favorite = $fav, updated_at_utc = $now WHERE id = $id;";
        cmd.Parameters.AddWithValue("$fav", isFavorite ? 1 : 0);
        cmd.Parameters.AddWithValue("$now", DateTimeOffset.UtcNow.ToString("O"));
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task DeleteAsync(long id, CancellationToken ct = default)
    {
        await using var conn = OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM translations WHERE id = $id;";
        cmd.Parameters.AddWithValue("$id", id);
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task DeleteManyAsync(IEnumerable<long> ids, CancellationToken ct = default)
    {
        var list = ids.ToList();
        if (list.Count == 0) return;

        await using var conn = OpenConnection();
        await using var tx = conn.BeginTransaction();
        await using var cmd = conn.CreateCommand();
        cmd.Transaction = tx;
        cmd.CommandText = "DELETE FROM translations WHERE id = $id;";
        var p = cmd.CreateParameter();
        p.ParameterName = "$id";
        cmd.Parameters.Add(p);

        foreach (var id in list)
        {
            p.Value = id;
            await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
        }

        await tx.CommitAsync(ct).ConfigureAwait(false);
    }

    public async Task ClearUnfavoritedAsync(CancellationToken ct = default)
    {
        await using var conn = OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM translations WHERE is_favorite = 0;";
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task ClearAllAsync(CancellationToken ct = default)
    {
        await using var conn = OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "DELETE FROM translations;";
        await cmd.ExecuteNonQueryAsync(ct).ConfigureAwait(false);
    }

    public async Task<List<TranslationRecord>> QueryAsync(
        string? search = null,
        bool favoritesOnly = false,
        int limit = 200,
        CancellationToken ct = default)
    {
        await using var conn = OpenConnection();
        await using var cmd = conn.CreateCommand();

        var clauses = new List<string>();
        if (favoritesOnly)
            clauses.Add("is_favorite = 1");

        if (!string.IsNullOrWhiteSpace(search))
        {
            clauses.Add("(source_text LIKE $q OR translated_text LIKE $q)");
            cmd.Parameters.AddWithValue("$q", $"%{search.Trim()}%");
        }

        var where = clauses.Count > 0 ? "WHERE " + string.Join(" AND ", clauses) : string.Empty;
        cmd.CommandText = $"""
            SELECT id, source_text, translated_text, source_lang_code, target_lang_code, detected_lang_code,
                   mode, is_word_mode, word_summary, model_name, provider_name, is_favorite,
                   created_at_utc, updated_at_utc
            FROM translations
            {where}
            ORDER BY created_at_utc DESC, id DESC
            LIMIT $limit;
            """;
        cmd.Parameters.AddWithValue("$limit", limit);

        var results = new List<TranslationRecord>();
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        while (await reader.ReadAsync(ct).ConfigureAwait(false))
        {
            results.Add(new TranslationRecord
            {
                Id = reader.GetInt64(0),
                SourceText = reader.GetString(1),
                TranslatedText = reader.GetString(2),
                SourceLangCode = reader.GetString(3),
                TargetLangCode = reader.GetString(4),
                DetectedLangCode = reader.GetString(5),
                Mode = (TranslateMode)reader.GetInt32(6),
                IsWordMode = reader.GetInt32(7) != 0,
                WordSummary = reader.GetString(8),
                ModelName = reader.GetString(9),
                ProviderName = reader.GetString(10),
                IsFavorite = reader.GetInt32(11) != 0,
                CreatedAtUtc = DateTimeOffset.Parse(reader.GetString(12)),
                UpdatedAtUtc = DateTimeOffset.Parse(reader.GetString(13))
            });
        }

        return results;
    }

    public async Task<HistoryStats> GetStatsAsync(CancellationToken ct = default)
    {
        await using var conn = OpenConnection();
        await using var cmd = conn.CreateCommand();
        cmd.CommandText = "SELECT COUNT(*), COALESCE(SUM(CASE WHEN is_favorite = 1 THEN 1 ELSE 0 END), 0) FROM translations;";
        await using var reader = await cmd.ExecuteReaderAsync(ct).ConfigureAwait(false);
        if (await reader.ReadAsync(ct).ConfigureAwait(false))
            return new HistoryStats(reader.GetInt32(0), reader.GetInt32(1));
        return new HistoryStats(0, 0);
    }

    public static string ExportToJson(List<TranslationRecord> records) =>
        JsonSerializer.Serialize(records, AppJsonContext.Default.ListTranslationRecord);

    public static string ExportToMarkdown(IReadOnlyList<TranslationRecord> records)
    {
        var sb = new StringBuilder();
        sb.AppendLine("# Translator History");
        sb.AppendLine();
        foreach (var r in records)
        {
            var star = r.IsFavorite ? " ★" : "";
            sb.AppendLine($"## {r.CreatedAtUtc.ToLocalTime():yyyy-MM-dd HH:mm} · {r.DetectedLangCode} → {r.TargetLangCode}{star}");
            sb.AppendLine();
            sb.AppendLine("**原文**");
            sb.AppendLine();
            sb.AppendLine(r.SourceText);
            sb.AppendLine();
            sb.AppendLine("**译文**");
            sb.AppendLine();
            sb.AppendLine(r.TranslatedText);
            sb.AppendLine();
            sb.AppendLine("---");
            sb.AppendLine();
        }
        return sb.ToString();
    }

    private SqliteConnection OpenConnection()
    {
        var conn = new SqliteConnection(_connectionString);
        conn.Open();
        return conn;
    }
}
