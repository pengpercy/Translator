using System.Diagnostics;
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
    private const string ReleaseDownloadPrefix = "https://github.com/pengpercy/Translator/releases/download/";
    private const string CountryLookupUrl = "https://ipinfo.io/country";
    private static readonly string[] ChinaMirrorPrefixes = ["https://githubproxy.cc/", "https://gh-proxy.com/", "https://ghfast.top/"];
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
            AutomaticDecompression = DecompressionMethods.GZip | DecompressionMethods.Deflate
        })
        {
            Timeout = TimeSpan.FromMinutes(10)
        };
        downloadClient.DefaultRequestHeaders.Add("User-Agent", "Translator");

        await DownloadAsync(downloadClient, asset, destinationPath, progress, ct, UpdateMirror.Current).ConfigureAwait(false);
    }

    private static bool HasValidSha256Digest(string? digest)
    {
        if (digest is not { Length: 71 } || !digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            return false;
        foreach (var ch in digest.AsSpan(7))
        {
            if (!Uri.IsHexDigit(ch))
                return false;
        }
        return true;
    }

    private static async Task<bool> IsMainlandChinaAsync(HttpClient client, CancellationToken token)
    {
        using var probe = CancellationTokenSource.CreateLinkedTokenSource(token);
        probe.CancelAfter(TimeSpan.FromSeconds(2));
        try
        {
            var country = await client.GetStringAsync(CountryLookupUrl, probe.Token).ConfigureAwait(false);
            return country.Trim().Equals("CN", StringComparison.OrdinalIgnoreCase);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
        {
            token.ThrowIfCancellationRequested();
            return false;
        }
    }

    internal static async Task DownloadAsync(
        HttpClient client,
        ReleaseAsset asset,
        string destinationPath,
        IProgress<(long Received, long Total)> progress,
        CancellationToken token, string? customMirror = null)
    {
        var url = asset.BrowserDownloadUrl;
        var mirror = UpdateMirror.Normalize(customMirror);
        // Only proxy this repository's public release assets that carry a valid SHA-256 digest from GitHub.
        if (url.StartsWith(ReleaseDownloadPrefix, StringComparison.OrdinalIgnoreCase)
            && HasValidSha256Digest(asset.Digest)
            && (mirror != null || await IsMainlandChinaAsync(client, token).ConfigureAwait(false)))
        {
            foreach (var prefix in mirror == null ? ChinaMirrorPrefixes : new[] { mirror })
            {
                token.ThrowIfCancellationRequested();
                try
                {
                    await DownloadFromAsync(client, prefix + url, asset, destinationPath, progress, mirror: true, token).ConfigureAwait(false);
                    return;
                }
                catch (Exception ex) when (ex is HttpRequestException or IOException or InvalidDataException or OperationCanceledException)
                {
                    token.ThrowIfCancellationRequested();
                    progress.Report((0, asset.Size));
                }
            }
        }

        await DownloadFromAsync(client, url, asset, destinationPath, progress, mirror: false, token).ConfigureAwait(false);
    }

    private static async Task DownloadFromAsync(
        HttpClient client,
        string url,
        ReleaseAsset asset,
        string destinationPath,
        IProgress<(long Received, long Total)> progress,
        bool mirror,
        CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromMinutes(mirror ? 2 : 10));
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(deadline.Token);
        timeout.CancelAfter(mirror ? TimeSpan.FromSeconds(6) : TimeSpan.FromMinutes(10));
        using var response = await client.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, timeout.Token).ConfigureAwait(false);
        response.EnsureSuccessStatusCode();
        var length = response.Content.Headers.ContentLength;
        if (asset.Size > 0 && length.HasValue && length != asset.Size)
            throw new InvalidDataException($"更新包长度不匹配：{asset.Name}");

        var total = asset.Size > 0 ? asset.Size : length ?? -1L;
        var partial = destinationPath + "." + Guid.NewGuid().ToString("N") + ".part";
        try
        {
            using var sha256 = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
            await using var stream = await response.Content.ReadAsStreamAsync(timeout.Token).ConfigureAwait(false);
            long received = 0;
            await using (var fileStream = new FileStream(partial, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            {
                var buffer = new byte[81920];
                while (true)
                {
                    // ResponseHeadersRead needs a separate timeout for stalled bodies.
                    timeout.CancelAfter(TimeSpan.FromSeconds(mirror ? 10 : 60));
                    var bytesRead = await stream.ReadAsync(buffer, timeout.Token).ConfigureAwait(false);
                    if (bytesRead == 0) break;
                    received += bytesRead;
                    if (total > 0 && received > total)
                        throw new InvalidDataException($"更新包长度不匹配：{asset.Name}");
                    await fileStream.WriteAsync(buffer.AsMemory(0, bytesRead), token).ConfigureAwait(false);
                    sha256.AppendData(buffer, 0, bytesRead);
                    progress.Report((received, total));
                }
            }

            if (total > 0 && received != total)
                throw new InvalidDataException($"更新包下载不完整：{asset.Name}");
            if (!string.IsNullOrWhiteSpace(asset.Digest) &&
                asset.Digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase))
            {
                var expected = asset.Digest["sha256:".Length..].Trim();
                var actual = Convert.ToHexString(sha256.GetHashAndReset());
                if (!string.Equals(actual, expected, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("更新包 SHA-256 校验失败，请重试。");
            }

            token.ThrowIfCancellationRequested();
            File.Move(partial, destinationPath, overwrite: true);
        }
        catch (OperationCanceledException ex) when (!token.IsCancellationRequested)
        {
            throw new HttpRequestException($"更新包下载超时：{asset.Name}", ex);
        }
        finally
        {
            File.Delete(partial);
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
    public static bool CanInstallCurrentPlatform => !OperatingSystem.IsLinux() ||
        !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("APPIMAGE")) ||
        LinuxPackageKind() != null;

    private static readonly Lazy<string?> InstalledLinuxPackageKind = new(DetectLinuxPackageKind);

    internal static string? LinuxPackageKind() => InstalledLinuxPackageKind.Value;

    private static string? DetectLinuxPackageKind()
    {
        if (!OperatingSystem.IsLinux() || !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("APPIMAGE"))) return null;
        var executable = Environment.ProcessPath;
        if (string.IsNullOrEmpty(executable)) return null;
        foreach (var (manager, query, kind) in new[] { ("/usr/bin/dpkg-query", "-S", "deb"), ("/usr/bin/rpm", "-qf", "rpm") })
        {
            if (!File.Exists(manager)) continue;
            try
            {
                var start = new ProcessStartInfo(manager) { UseShellExecute = false, RedirectStandardOutput = true, RedirectStandardError = true };
                start.ArgumentList.Add(query);
                if (kind == "rpm")
                {
                    start.ArgumentList.Add("--qf");
                    start.ArgumentList.Add("%{NAME}");
                }
                start.ArgumentList.Add(executable);
                using var process = Process.Start(start);
                if (process is null) continue;
                var stdout = process.StandardOutput.ReadToEndAsync();
                if (!process.WaitForExit(1000)) { process.Kill(); continue; }
                if (process.ExitCode != 0) continue;
                var owner = stdout.GetAwaiter().GetResult().Trim();
                if (kind == "deb")
                    owner = owner.Split(':', 2)[0];
                if (owner.Equals("translator", StringComparison.OrdinalIgnoreCase))
                    return kind;
            }
            catch (Exception) { }
        }
        return null;
    }

    internal static ReleaseAsset? SelectLinuxPackage(ReleaseInfo release, string kind, Architecture arch)
    {
        if (kind is not ("deb" or "rpm") || arch is not (Architecture.X64 or Architecture.Arm64)) return null;
        var suffix = kind == "deb" ? (arch == Architecture.Arm64 ? "_arm64.deb" : "_amd64.deb")
            : (arch == Architecture.Arm64 ? ".aarch64.rpm" : ".x86_64.rpm");
        return release.Assets.FirstOrDefault(a => a.Name.StartsWith("Translator", StringComparison.OrdinalIgnoreCase)
            && a.Name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)
            && a.Digest is { Length: 71 } digest && digest.StartsWith("sha256:", StringComparison.OrdinalIgnoreCase)
            && digest.AsSpan(7).ToString().All(Uri.IsHexDigit));
    }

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

        if (LinuxPackageKind() is { } kind) return SelectLinuxPackage(release, kind, arch);
        var linuxRuntime = arch == Architecture.Arm64 ? "aarch64" : "x86_64";
        var appImageExact = $"Translator-{version}.linux.{linuxRuntime}.AppImage";
        return release.Assets.FirstOrDefault(a => a.Name.Equals(appImageExact, StringComparison.OrdinalIgnoreCase))
               ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith($".linux.{linuxRuntime}.AppImage", StringComparison.OrdinalIgnoreCase))
               ?? release.Assets.FirstOrDefault(a => a.Name.EndsWith(".AppImage", StringComparison.OrdinalIgnoreCase));
    }
}
