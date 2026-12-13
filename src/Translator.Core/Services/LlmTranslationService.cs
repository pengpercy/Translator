using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Translator.Core.Models;
using Translator.Core.Prompts;

namespace Translator.Core.Services;

public sealed record TranslationResult(
    string TranslatedText,
    bool IsWordMode,
    string DetectedSourceLang,
    string TargetLang);

public sealed class LlmTranslationService : IDisposable
{
    private readonly HttpClient _httpClient;
    private readonly bool _ownsClient;

    public LlmTranslationService(HttpClient? httpClient = null)
    {
        _ownsClient = httpClient is null;
        _httpClient = httpClient ?? new HttpClient { Timeout = TimeSpan.FromMinutes(2) };
    }

    public async Task<string> StreamPromptAsync(
        AppSettings settings,
        BuiltPrompt prompt,
        Func<string, Task> onDelta,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(settings.ApiBaseUrl))
            throw new InvalidOperationException("请先在设置中配置接口地址。");

        if (settings.Provider != ProviderKind.Ollama && string.IsNullOrWhiteSpace(settings.ApiKey))
            throw new InvalidOperationException("请先在设置中配置 API 密钥。");

        return settings.Provider switch
        {
            ProviderKind.Anthropic => await StreamAnthropicAsync(settings, prompt, onDelta, cancellationToken).ConfigureAwait(false),
            ProviderKind.Gemini => await StreamGeminiAsync(settings, prompt, onDelta, cancellationToken).ConfigureAwait(false),
            _ => await StreamOpenAiCompatibleAsync(settings, prompt, onDelta, cancellationToken).ConfigureAwait(false)
        };
    }

    public async Task<(bool Success, string Message)> TestConnectionAsync(
        AppSettings settings,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var testPrompt = new BuiltPrompt(
                "You are a helpful assistant.",
                "Reply with OK.",
                "Reply with OK.",
                false);

            var sb = new StringBuilder();
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(20));

            await StreamPromptAsync(settings, testPrompt, delta =>
            {
                sb.Append(delta);
                return Task.CompletedTask;
            }, cts.Token).ConfigureAwait(false);

            return (true, $"连接成功 ({settings.Model})");
        }
        catch (OperationCanceledException)
        {
            return (false, "连接超时");
        }
        catch (Exception ex)
        {
            return (false, $"连接失败：{ex.Message}");
        }
    }

    public async Task<(bool Success, List<string> Models, string Message)> FetchModelsAsync(
        AppSettings settings,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(settings.ApiBaseUrl))
            return (false, [], "请先配置接口地址");

        if (settings.Provider != ProviderKind.Ollama && string.IsNullOrWhiteSpace(settings.ApiKey))
            return (false, [], "请先配置 API 密钥");

        try
        {
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(15));

            var baseUrl = settings.ApiBaseUrl.Trim().TrimEnd('/');
            if (baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase))
                baseUrl = baseUrl[..^"/chat/completions".Length];
            else if (baseUrl.EndsWith("/messages", StringComparison.OrdinalIgnoreCase))
                baseUrl = baseUrl[..^"/messages".Length];

            string endpoint;
            using var req = new HttpRequestMessage(HttpMethod.Get, string.Empty);

            if (settings.Provider == ProviderKind.Gemini)
            {
                endpoint = $"{baseUrl}/models?key={Uri.EscapeDataString(settings.ApiKey.Trim())}";
            }
            else if (settings.Provider == ProviderKind.Anthropic)
            {
                endpoint = $"{baseUrl}/models";
                req.Headers.TryAddWithoutValidation("x-api-key", settings.ApiKey.Trim());
                req.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");
            }
            else
            {
                endpoint = $"{baseUrl}/models";
                if (!string.IsNullOrWhiteSpace(settings.ApiKey))
                    req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey.Trim());
            }

            req.RequestUri = new Uri(endpoint);
            using var resp = await _httpClient.SendAsync(req, cts.Token).ConfigureAwait(false);
            if (!resp.IsSuccessStatusCode)
            {
                var err = await resp.Content.ReadAsStringAsync(cts.Token).ConfigureAwait(false);
                return (false, [], $"获取失败 HTTP {(int)resp.StatusCode}: {TrimError(err)}");
            }

            await using var stream = await resp.Content.ReadAsStreamAsync(cts.Token).ConfigureAwait(false);
            using var doc = await JsonDocument.ParseAsync(stream, cancellationToken: cts.Token).ConfigureAwait(false);

            var models = new List<string>();
            if (doc.RootElement.TryGetProperty("data", out var dataArr) && dataArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in dataArr.EnumerateArray())
                {
                    if (item.TryGetProperty("id", out var idEl) && idEl.GetString() is { Length: > 0 } id)
                        models.Add(id);
                }
            }
            else if (doc.RootElement.TryGetProperty("models", out var modelsArr) && modelsArr.ValueKind == JsonValueKind.Array)
            {
                foreach (var item in modelsArr.EnumerateArray())
                {
                    var name = item.TryGetProperty("name", out var nameEl) ? nameEl.GetString() : null;
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        if (name.StartsWith("models/", StringComparison.Ordinal))
                            name = name["models/".Length..];
                        models.Add(name);
                    }
                }
            }

            models = models.Distinct(StringComparer.Ordinal).OrderBy(m => m, StringComparer.OrdinalIgnoreCase).ToList();
            return models.Count > 0
                ? (true, models, $"已获取 {models.Count} 个模型")
                : (false, [], "接口未返回可用模型列表");
        }
        catch (OperationCanceledException)
        {
            return (false, [], "获取模型超时");
        }
        catch (Exception ex)
        {
            return (false, [], $"获取模型失败：{ex.Message}");
        }
    }

    private async Task<string> StreamOpenAiCompatibleAsync(
        AppSettings settings,
        BuiltPrompt prompt,
        Func<string, Task> onDelta,
        CancellationToken ct)
    {
        var baseUrl = settings.ApiBaseUrl.TrimEnd('/');
        var endpoint = baseUrl.EndsWith("/chat/completions", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/chat/completions";

        var payload = new OpenAiChatRequest
        {
            Model = settings.Model,
            Stream = true,
            Temperature = 0.2,
            Messages =
            [
                new OpenAiMessage { Role = "system", Content = prompt.RolePrompt },
                new OpenAiMessage { Role = "user", Content = prompt.CommandPrompt }
            ]
        };

        var json = JsonSerializer.Serialize(payload, LlmJsonContext.Default.OpenAiChatRequest);
        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

        if (!string.IsNullOrWhiteSpace(settings.ApiKey))
            req.Headers.Authorization = new AuthenticationHeaderValue("Bearer", settings.ApiKey.Trim());

        using var resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            var errBody = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new HttpRequestException($"HTTP {(int)resp.StatusCode}: {TrimError(errBody)}");
        }

        var full = new StringBuilder();
        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal))
                continue;

            var data = line[5..].Trim();
            if (data == "[DONE]")
                break;

            var chunk = JsonSerializer.Deserialize(data, LlmJsonContext.Default.OpenAiStreamChunk);
            var delta = chunk?.Choices is { Count: > 0 } ? chunk.Choices[0].Delta?.Content : null;
            if (!string.IsNullOrEmpty(delta))
            {
                full.Append(delta);
                await onDelta(delta).ConfigureAwait(false);
            }
        }

        return full.ToString();
    }

    private async Task<string> StreamAnthropicAsync(
        AppSettings settings,
        BuiltPrompt prompt,
        Func<string, Task> onDelta,
        CancellationToken ct)
    {
        var baseUrl = settings.ApiBaseUrl.TrimEnd('/');
        var endpoint = baseUrl.EndsWith("/messages", StringComparison.OrdinalIgnoreCase)
            ? baseUrl
            : $"{baseUrl}/messages";

        var payload = new AnthropicRequest
        {
            Model = settings.Model,
            MaxTokens = 4096,
            Stream = true,
            System = prompt.RolePrompt,
            Messages = [new OpenAiMessage { Role = "user", Content = prompt.CommandPrompt }]
        };

        var json = JsonSerializer.Serialize(payload, LlmJsonContext.Default.AnthropicRequest);
        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };
        req.Headers.TryAddWithoutValidation("x-api-key", settings.ApiKey.Trim());
        req.Headers.TryAddWithoutValidation("anthropic-version", "2023-06-01");

        using var resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            var errBody = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new HttpRequestException($"HTTP {(int)resp.StatusCode}: {TrimError(errBody)}");
        }

        var full = new StringBuilder();
        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal))
                continue;

            var data = line[5..].Trim();
            using var doc = JsonDocument.Parse(data);
            if (doc.RootElement.TryGetProperty("type", out var typeEl) &&
                typeEl.GetString() == "content_block_delta" &&
                doc.RootElement.TryGetProperty("delta", out var deltaEl) &&
                deltaEl.TryGetProperty("text", out var textEl))
            {
                var delta = textEl.GetString();
                if (!string.IsNullOrEmpty(delta))
                {
                    full.Append(delta);
                    await onDelta(delta).ConfigureAwait(false);
                }
            }
        }

        return full.ToString();
    }

    private async Task<string> StreamGeminiAsync(
        AppSettings settings,
        BuiltPrompt prompt,
        Func<string, Task> onDelta,
        CancellationToken ct)
    {
        var baseUrl = settings.ApiBaseUrl.TrimEnd('/');
        var endpoint = $"{baseUrl}/models/{Uri.EscapeDataString(settings.Model)}:streamGenerateContent?alt=sse&key={Uri.EscapeDataString(settings.ApiKey.Trim())}";

        var payload = new GeminiRequest
        {
            SystemInstruction = new GeminiContent
            {
                Parts = [new GeminiPart { Text = prompt.RolePrompt }]
            },
            Contents =
            [
                new GeminiContent
                {
                    Role = "user",
                    Parts = [new GeminiPart { Text = prompt.CommandPrompt }]
                }
            ]
        };

        var json = JsonSerializer.Serialize(payload, LlmJsonContext.Default.GeminiRequest);
        using var req = new HttpRequestMessage(HttpMethod.Post, endpoint)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

        using var resp = await _httpClient.SendAsync(req, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        if (!resp.IsSuccessStatusCode)
        {
            var errBody = await resp.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new HttpRequestException($"HTTP {(int)resp.StatusCode}: {TrimError(errBody)}");
        }

        var full = new StringBuilder();
        await using var stream = await resp.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
        using var reader = new StreamReader(stream, Encoding.UTF8);

        while (await reader.ReadLineAsync(ct).ConfigureAwait(false) is { } line)
        {
            ct.ThrowIfCancellationRequested();
            if (string.IsNullOrWhiteSpace(line) || !line.StartsWith("data:", StringComparison.Ordinal))
                continue;

            var data = line[5..].Trim();
            using var doc = JsonDocument.Parse(data);
            if (doc.RootElement.TryGetProperty("candidates", out var candidates) &&
                candidates.GetArrayLength() > 0 &&
                candidates[0].TryGetProperty("content", out var content) &&
                content.TryGetProperty("parts", out var parts))
            {
                foreach (var part in parts.EnumerateArray())
                {
                    if (part.TryGetProperty("text", out var textEl))
                    {
                        var delta = textEl.GetString();
                        if (!string.IsNullOrEmpty(delta))
                        {
                            full.Append(delta);
                            await onDelta(delta).ConfigureAwait(false);
                        }
                    }
                }
            }
        }

        return full.ToString();
    }

    private static string TrimError(string body)
    {
        if (string.IsNullOrWhiteSpace(body)) return "Empty response";
        var cleaned = body.Replace('\r', ' ').Replace('\n', ' ').Trim();
        return cleaned.Length > 240 ? cleaned[..240] + "..." : cleaned;
    }

    public void Dispose()
    {
        if (_ownsClient)
            _httpClient.Dispose();
    }
}

public sealed class OpenAiChatRequest
{
    [JsonPropertyName("model")] public string Model { get; set; } = string.Empty;
    [JsonPropertyName("stream")] public bool Stream { get; set; }
    [JsonPropertyName("temperature")] public double Temperature { get; set; }
    [JsonPropertyName("messages")] public List<OpenAiMessage> Messages { get; set; } = [];
}

public sealed class OpenAiMessage
{
    [JsonPropertyName("role")] public string Role { get; set; } = string.Empty;
    [JsonPropertyName("content")] public string Content { get; set; } = string.Empty;
}

public sealed class OpenAiStreamChunk
{
    [JsonPropertyName("choices")] public List<OpenAiChoice>? Choices { get; set; }
}

public sealed class OpenAiChoice
{
    [JsonPropertyName("delta")] public OpenAiDelta? Delta { get; set; }
}

public sealed class OpenAiDelta
{
    [JsonPropertyName("content")] public string? Content { get; set; }
}

public sealed class AnthropicRequest
{
    [JsonPropertyName("model")] public string Model { get; set; } = string.Empty;
    [JsonPropertyName("max_tokens")] public int MaxTokens { get; set; }
    [JsonPropertyName("stream")] public bool Stream { get; set; }
    [JsonPropertyName("system")] public string System { get; set; } = string.Empty;
    [JsonPropertyName("messages")] public List<OpenAiMessage> Messages { get; set; } = [];
}

public sealed class GeminiRequest
{
    [JsonPropertyName("systemInstruction")] public GeminiContent? SystemInstruction { get; set; }
    [JsonPropertyName("contents")] public List<GeminiContent> Contents { get; set; } = [];
}

public sealed class GeminiContent
{
    [JsonPropertyName("role")]
    [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
    public string? Role { get; set; }

    [JsonPropertyName("parts")] public List<GeminiPart> Parts { get; set; } = [];
}

public sealed class GeminiPart
{
    [JsonPropertyName("text")] public string Text { get; set; } = string.Empty;
}

[JsonSerializable(typeof(OpenAiChatRequest))]
[JsonSerializable(typeof(OpenAiStreamChunk))]
[JsonSerializable(typeof(AnthropicRequest))]
[JsonSerializable(typeof(GeminiRequest))]
internal partial class LlmJsonContext : JsonSerializerContext
{
}
