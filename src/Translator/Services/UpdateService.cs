using System.Net;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Translator.Services;

/// <summary>
/// GitHub Releases auto-update check and SHA-256 verified streaming downloader (100% NativeAOT).
/// Adapted from Downio's UpdateService.
/// </summary>
public sealed class UpdateService : IDisposable
{
    private const string GitHubReleasesApiUrl = "https://api.github.com/repos/pengpercy/Translator/releases";
    private readonly HttpClient _httpClient;

    public UpdateService()
    {
        var handler = new HttpClientHandler
        {
            UseProxy = true,
            AutomaticDecompression = DecompressionMethods.All
        };
        _httpClient = new HttpClient(handler)
        {
            Timeout = TimeSpan.FromSeconds(15)
        };
        _httpClient.DefaultRequestHeaders.Add("User-Agent", "Translator");
        _httpClient.DefaultRequestHeaders.Add("Accept", "application/vnd.github+json");
    }

    public static string GetCurrentVersion()
    {
        var raw = typeof(UpdateService).Assembly
            .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion
            ?? typeof(UpdateService).Assembly.GetName().Version?.ToString(3)
            ?? "0.1.0";

        var plusIndex = raw.IndexOf('+');
        if (plusIndex >= 0)
            raw = raw[..plusIndex];
        return raw.TrimStart('v', 'V');
    }

    public async Task<ReleaseInfo?> CheckForUpdatesAsync(string currentVersion, CancellationToken ct = default)
    {
        var release = await GetLatestReleaseAsync(ct).ConfigureAwait(false);
        if (release is null) return null;

        var serverVersion = release.TagName.TrimStart('v', 'V');
        if (Version.TryParse(serverVersion, out var sVer) &&
            Version.TryParse(currentVersion.TrimStart('v', 'V'), out var cVer) &&
            sVer > cVer)
        {
            return release;
        }

        return null;
    }

    public async Task<ReleaseInfo?> GetLatestReleaseAsync(CancellationToken ct = default)
    {
        using var response = await _httpClient.GetAsync(GitHubReleasesApiUrl, ct).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var body = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
            throw new HttpRequestException($"HTTP {(int)response.StatusCode} {response.ReasonPhrase}: {body}");
        }

        var json = await response.Content.ReadAsStringAsync(ct).ConfigureAwait(false);
        var releases = JsonSerializer.Deserialize(json, GitHubUpdateJsonContext.Default.ListReleaseInfo) ?? [];

        return releases
            .Where(r => !r.Draft && !r.Prerelease && Version.TryParse(r.TagName.TrimStart('v', 'V'), out _))
            .OrderByDescending(r => Version.Parse(r.TagName.TrimStart('v', 'V')))
            .FirstOrDefault();
    }

    public async Task DownloadUpdateAsync(
        ReleaseAsset asset,
        string destinationPath,
        IProgress<(long Received, long Total)> progress,
        CancellationToken ct = default)
    {
        using var downloadClient = new HttpClient(new HttpClientHandler
        {
            UseProxy = true,
            AutomaticDecompression = DecompressionMethods.All
        })
        {
            Timeout = TimeSpan.FromMinutes(10)
        };
        downloadClient.DefaultRequestHeaders.Add("User-Agent", "Translator");

        using var response = await downloadClient.GetAsync(asset.BrowserDownloadUrl, HttpCompletionOption.ResponseHeadersRead, ct).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength ?? (asset.Size > 0 ? asset.Size : -1L);
        using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);

        await using (var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false))
        await using (var fileStream = new FileStream(destinationPath, FileMode.Create, FileAccess.Write, FileShare.None))
        {
            var buffer = new byte[81920];
            long totalRead = 0;
            int bytesRead;
            while ((bytesRead = await stream.ReadAsync(buffer, ct).ConfigureAwait(false)) > 0)
            {
                await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), ct).ConfigureAwait(false);
                sha256.AppendData(buffer, 0, bytesRead);
                totalRead += bytesRead;
                progress.Report((totalRead, totalBytes));
            }
        }

        if (!string.IsNullOrWhiteSpace(asset.Digest) &&
            asset.Digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
        {
            var expected = asset.Digest["sha256:".Length..].Trim();
            var actual = Convert.ToHexString(sha256.GetHashAndReset());
            if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
            {
                try { File.Delete(destinationPath); } catch { }
                throw new InvalidDataException("更新包 SHA-256 校验失败，请重试。");
            }
        }
    }

    public void Dispose() => _httpClient.Dispose();
}

public sealed class ReleaseInfo
{
    [JsonPropertyName("tag_name")] public string TagName { get; set; } = string.Empty;
    [JsonPropertyName("html_url")] public string HtmlUrl { get; set; } = string.Empty;
    [JsonPropertyName("body")] public string Body { get; set; } = string.Empty;
    [JsonPropertyName("draft")] public bool Draft { get; set; }
    [JsonPropertyName("prerelease")] public bool Prerelease { get; set; }
    [JsonPropertyName("assets")] public List<ReleaseAsset> Assets { get; set; } = [];
}

public sealed class ReleaseAsset
{
    [JsonPropertyName("name")] public string Name { get; set; } = string.Empty;
    [JsonPropertyName("browser_download_url")] public string BrowserDownloadUrl { get; set; } = string.Empty;
    [JsonPropertyName("size")] public long Size { get; set; }
    [JsonPropertyName("digest")] public string? Digest { get; set; }
}

[JsonSourceGenerationOptions(WriteIndented = false, PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
[JsonSerializable(typeof(ReleaseInfo))]
[JsonSerializable(typeof(List<ReleaseInfo>))]
public partial class GitHubUpdateJsonContext : JsonSerializerContext;

public static class UpdateAssetSelector
{
    public static ReleaseAsset? SelectPreferredAsset(ReleaseInfo release)
    {
        var version = release.TagName.TrimStart('v', 'V');
        var arch = RuntimeInformation.ProcessArchitecture;

        if (OperatingSystem.IsWindows())
        {
            var runtime = arch == Architecture.Arm64 ? "win-arm64"
                : OperatingSystem.IsWindowsVersionAtLeast(10) ? "win-x64"
                : "win7-x64";
            var exact = $"Translator_{version}.{runtime}.zip";
            return release.Assets.FirstOrDefault(a => a.Name.Equals(exact, StringComparison.OrdinalIgnoreCase))
                   ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith($".{runtime}.zip", StringComparison.OrdinalIgnoreCase));
        }

        if (OperatingSystem.IsMacOS())
        {
            var runtime = arch == Architecture.Arm64 ? "osx-arm64" : "osx-x64";
            var zipExact = $"Translator_{version}.{runtime}.zip";
            var dmgExact = $"Translator_{version}.{runtime}.dmg";

            return release.Assets.FirstOrDefault(a => a.Name.Equals(zipExact, StringComparison.OrdinalIgnoreCase))
                   ?? release.Assets.FirstOrDefault(a => a.Name.Equals(dmgExact, StringComparison.OrdinalIgnoreCase))
                   ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith($".{runtime}.zip", StringComparison.OrdinalIgnoreCase))
                   ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith($".{runtime}.dmg", StringComparison.OrdinalIgnoreCase));
        }

        var linuxRuntime = arch == Architecture.Arm64 ? "aarch64" : "x86_64";
        var appImageExact = $"Translator-{version}.linux.{linuxRuntime}.AppImage";
        return release.Assets.FirstOrDefault(a => a.Name.Equals(appImageExact, StringComparison.OrdinalIgnoreCase))
               ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith($".linux.{linuxRuntime}.AppImage", StringComparison.OrdinalIgnoreCase))
               ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase));
    }
}
