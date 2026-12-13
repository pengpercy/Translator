using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;
using Translator.Core.Languages;
using Translator.Core.Models;

namespace Translator.Core.Detection;

/// <summary>
/// Port of NextAI Translator's language detection (local + optional Google/Bing/Baidu with local fallback).
/// </summary>
public sealed partial class LanguageDetector
{
    private readonly HttpClient _httpClient;

    // Common Traditional-only CJK characters to distinguish zh-Hant from zh-Hans locally without heavy tables.
    private const string TraditionalChars =
        "體國學為說這會來時們經過發開關門問間題書長車東馬魚鳥風雲電氣龍鳳華臺灣廣東繁簡體義語詞點線面畫圖寫讀聽見觀覺愛樂夢與給從對將把讓被於則而但卻並雖因所為麼哪誰什麼幾萬億這裏裡面邊處樣種號錢銀鐵鋼銅鋁鐘錶鏡門窗房間樓層廳廚衛廁院園林樹葉花草藥醫護療術藝樂舞歌戲劇電影視訊網際網路軟體硬體系統程式設架構資庫訊號傳遞響應請試驗證確錯誤敗功績效優點缺點建議計計劃劃總結析釋碼譯潤";

    private static readonly HashSet<char> TraditionalCharSet = new(TraditionalChars);

    public LanguageDetector(HttpClient? httpClient = null)
    {
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromSeconds(5) };
    }

    public async Task<string> DetectAsync(
        string text,
        LanguageDetectionEngine engine = LanguageDetectionEngine.Local,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "en";

        var sample = text.Length > 1000 ? text[..1000] : text;

        if (engine != LanguageDetectionEngine.Local)
        {
            try
            {
                var remote = engine switch
                {
                    LanguageDetectionEngine.Google => await GoogleDetectAsync(sample, cancellationToken).ConfigureAwait(false),
                    LanguageDetectionEngine.Bing => await BingDetectAsync(sample, cancellationToken).ConfigureAwait(false),
                    LanguageDetectionEngine.Baidu => await BaiduDetectAsync(sample, cancellationToken).ConfigureAwait(false),
                    _ => null
                };
                if (!string.IsNullOrEmpty(remote))
                    return LanguageCatalog.IntoLangCode(remote);
            }
            catch
            {
                // Fall back to local detection on any remote failure (matches upstream #1906)
            }
        }

        return LocalDetect(sample);
    }

    public static string LocalDetect(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return "en";

        if (text.Length > 200)
            text = text[..200];

        var weights = new Dictionary<string, int>(StringComparer.Ordinal)
        {
            ["en"] = 0,
            ["zh"] = 0,
            ["ko"] = 0,
            ["vi"] = 0,
            ["th"] = 0,
            ["hmn"] = 0,
            ["ja"] = 0,
            ["ru"] = 0,
            ["es"] = 0,
            ["fr"] = 0,
            ["de"] = 0,
        };

        foreach (var ch in text)
        {
            if (ch is >= '\u4e00' and <= '\u9fa5')
            {
                weights["zh"] += 1;
                weights["ja"] += 1;
            }
            if (ch is >= '\uAC00' and <= '\uD7A3')
                weights["ko"] += 1;
            if (VietnameseRegex().IsMatch(ch.ToString()))
                weights["vi"] += 1;
            if (ch is >= '\u0E01' and <= '\u0E5B')
                weights["th"] += 1;
            if (ch is >= '\u16F0' and <= '\u16F9')
                weights["hmn"] += 1;
            if (ch is >= '\u3040' and <= '\u30ff')
                weights["ja"] += 1;
            if (ch is >= '\u0400' and <= '\u04FF')
                weights["ru"] += 1;
            if ("áéíóúüñÁÉÍÓÚÜÑ".Contains(ch))
                weights["es"] += 1;
            if ("àâçéèêëîïôûùüÿœæÀÂÇÉÈÊËÎÏÔÛÙÜŸŒÆ".Contains(ch))
                weights["fr"] += 1;
            if ("äöüßÄÖÜ".Contains(ch))
                weights["de"] += 1;
        }

        foreach (var word in text.Split(' '))
        {
            if (AsciiLetterRegex().IsMatch(word))
            {
                weights["en"] += 1;
                weights["es"] += 1;
                weights["fr"] += 1;
                weights["de"] += 1;
            }
        }

        if (weights["zh"] > 0 && weights["zh"] == weights["ja"])
            weights["zh"] += 1;

        if (weights["en"] > 0 &&
            weights["en"] == weights["es"] &&
            weights["en"] == weights["fr"] &&
            weights["en"] == weights["de"])
        {
            weights["en"] += 1;
        }

        var best = weights.OrderByDescending(kv => kv.Value).First();
        if (best.Value == 0)
            return "en";

        if (best.Key == "zh")
            return IsTraditionalChinese(text) ? "zh-Hant" : "zh-Hans";

        return best.Key;
    }

    public static bool IsTraditionalChinese(string text)
    {
        int tradCount = 0;
        int cjkCount = 0;
        foreach (var ch in text)
        {
            if (ch is >= '\u4e00' and <= '\u9fff')
            {
                cjkCount++;
                if (TraditionalCharSet.Contains(ch))
                    tradCount++;
            }
        }
        return cjkCount > 0 && tradCount > 0 && (tradCount * 3 >= cjkCount);
    }

    private async Task<string?> GoogleDetectAsync(string text, CancellationToken ct)
    {
        var url = "https://translate.google.com/translate_a/single?client=gtx&sl=auto&tl=zh-CN&dt=t&q=" + Uri.EscapeDataString(text);
        using var resp = await _httpClient.GetAsync(url, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return null;

        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 2)
        {
            var detected = doc.RootElement[2].GetString();
            return detected switch
            {
                "zh-CN" => "zh-Hans",
                "zh-TW" => "zh-Hant",
                not null => detected,
                _ => null
            };
        }
        return null;
    }

    private async Task<string?> BingDetectAsync(string text, CancellationToken ct)
    {
        using var tokenReq = new HttpRequestMessage(HttpMethod.Get, "https://edge.microsoft.com/translate/auth");
        tokenReq.Headers.TryAddWithoutValidation("User-Agent", "Mozilla/5.0 (Windows NT 10.0; Win64; x64) AppleWebKit/537.36");
        using var tokenResp = await _httpClient.SendAsync(tokenReq, ct).ConfigureAwait(false);
        if (!tokenResp.IsSuccessStatusCode) return null;
        var token = await tokenResp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);

        using var req = new HttpRequestMessage(HttpMethod.Post, "https://api-edge.cognitive.microsofttranslator.com/detect?api-version=3.0");
        req.Headers.TryAddWithoutValidation("Authorization", "Bearer " + token);
        var escaped = JsonEncodedText.Encode(text).ToString();
        req.Content = new StringContent($"[{{\"Text\":\"{escaped}\"}}]", Encoding.UTF8, "application/json");

        using var resp = await _httpClient.SendAsync(req, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return null;

        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        if (doc.RootElement.ValueKind == JsonValueKind.Array && doc.RootElement.GetArrayLength() > 0)
        {
            if (doc.RootElement[0].TryGetProperty("language", out var langEl))
                return langEl.GetString();
        }
        return null;
    }

    private async Task<string?> BaiduDetectAsync(string text, CancellationToken ct)
    {
        var url = "https://fanyi.baidu.com/langdetect?query=" + Uri.EscapeDataString(text);
        using var resp = await _httpClient.PostAsync(url, null, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode) return null;

        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: ct).ConfigureAwait(false);
        if (doc.RootElement.TryGetProperty("lan", out var lanEl))
        {
            return lanEl.GetString() switch
            {
                "zh" => "zh-Hans",
                "cht" => "zh-Hant",
                "jp" => "ja",
                "kor" => "ko",
                "fra" => "fr",
                "spa" => "es",
                "vie" => "vi",
                "per" => "fa",
                var code => code
            };
        }
        return null;
    }

    [GeneratedRegex(@"[\u0103\u00E2\u00EA\u00F4\u01A1\u01B0\u1EA1\u1EB9\u1EC7\u1ED3\u1EDD\u1EF3\u1EA3\u1EBB\u1EC9\u1ED5\u1EDF\u1EF5\u1EA7\u1EBF\u1EC5\u1ED1\u1EDB\u1EF1\u1EA5\u1EBD\u1EC3\u1ECF\u1ED9\u1EE3\u1EF7\u1EA9\u1EC1\u1ED7\u1EE1\u1EF9\u1EAF\u1EB1\u1EB3\u1EB5\u1EB7\u1ECB\u1ECD\u1EE5\u1EE7\u1EE9\u1EEB\u1EED\u1EEF\u1EFB\u1EFD\u1EFF]")]
    private static partial Regex VietnameseRegex();

    [GeneratedRegex(@"[a-zA-Z]")]
    private static partial Regex AsciiLetterRegex();
}
