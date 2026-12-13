using System.Diagnostics;
using System.IO.Compression;
using System.Text;

namespace Translator.Services;

/// <summary>
/// Cross-platform staged update extractor and relaunch applier (adapted from Downio).
/// Supports macOS .app bundle (.zip / .dmg), Windows .zip overlay, and Linux AppImage replacement.
/// </summary>
public static class UpdateApplier
{
    private static string UpdaterDirectory => Path.Combine(Path.GetTempPath(), "Translator", "updater");

    public static async Task<string> PrepareAsync(
        string downloadedFilePath,
        IProgress<double> progress,
        CancellationToken cancellationToken)
    {
        var stagingDir = Path.Combine(UpdaterDirectory, "staged");
        if (Directory.Exists(stagingDir)) Directory.Delete(stagingDir, true);
        Directory.CreateDirectory(stagingDir);

        if (OperatingSystem.IsLinux())
        {
            var appImage = Path.Combine(stagingDir, Path.GetFileName(downloadedFilePath));
            File.Copy(downloadedFilePath, appImage, true);
            File.SetUnixFileMode(appImage, File.GetUnixFileMode(appImage) | UnixFileMode.UserExecute | UnixFileMode.GroupExecute | UnixFileMode.OtherExecute);
            progress.Report(1);
            return appImage;
        }

        if (downloadedFilePath.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
        {
            await Task.Run(() => ExtractZip(downloadedFilePath, stagingDir, progress, cancellationToken), cancellationToken).ConfigureAwait(false);
        }
        else if (OperatingSystem.IsMacOS() && downloadedFilePath.EndsWith(".dmg", StringComparison.OrdinalIgnoreCase))
        {
            await CopyAppFromDmgAsync(downloadedFilePath, stagingDir, cancellationToken).ConfigureAwait(false);
            progress.Report(1);
        }
        else
        {
            throw new NotSupportedException($"不支持的更新包格式：{Path.GetFileName(downloadedFilePath)}");
        }

        if (OperatingSystem.IsMacOS())
        {
            return Directory.EnumerateDirectories(stagingDir, "*.app", SearchOption.AllDirectories).FirstOrDefault()
                   ?? throw new InvalidDataException("更新包中未找到 .app 应用包。");
        }

        var entries = Directory.EnumerateFileSystemEntries(stagingDir).ToList();
        return entries.Count == 1 && Directory.Exists(entries[0]) ? entries[0] : stagingDir;
    }

    public static bool TryInstallAndRelaunch(string stagedPath)
    {
        try
        {
            if (OperatingSystem.IsWindows()) return InstallWindows(stagedPath);
            if (OperatingSystem.IsMacOS()) return InstallMac(stagedPath);
            return InstallLinux(stagedPath);
        }
        catch
        {
            return false;
        }
    }

    private static void ExtractZip(string zipPath, string destination, IProgress<double> progress, CancellationToken ct)
    {
        using var archive = ZipFile.OpenRead(zipPath);
        var root = Path.GetFullPath(destination) + Path.DirectorySeparatorChar;
        var total = Math.Max(1, archive.Entries.Count);
        var done = 0;

        foreach (var entry in archive.Entries)
        {
            ct.ThrowIfCancellationRequested();

            var target = Path.GetFullPath(Path.Combine(destination, entry.FullName));
            if (!target.StartsWith(root, StringComparison.Ordinal))
                throw new InvalidDataException($"更新包包含不安全路径：{entry.FullName}");

            if (entry.FullName.EndsWith('/') || entry.FullName.EndsWith('\\'))
            {
                Directory.CreateDirectory(target);
            }
            else
            {
                Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                var unixMode = (entry.ExternalAttributes >> 16) & 0xFFFF;
                const int symlinkType = 0xA000;
                if (!OperatingSystem.IsWindows() && (unixMode & 0xF000) == symlinkType)
                {
                    using var reader = new StreamReader(entry.Open());
                    if (File.Exists(target)) File.Delete(target);
                    File.CreateSymbolicLink(target, reader.ReadToEnd());
                }
                else
                {
                    entry.ExtractToFile(target, true);
                    if (!OperatingSystem.IsWindows() && (unixMode & 0x1FF) != 0)
                        File.SetUnixFileMode(target, (UnixFileMode)(unixMode & 0x1FF));
                }
            }

            progress.Report(++done / (double)total);
        }
    }

    private static async Task CopyAppFromDmgAsync(string dmgPath, string destination, CancellationToken ct)
    {
        var mountPoint = Path.Combine(UpdaterDirectory, "mount");
        Directory.CreateDirectory(mountPoint);
        await RunAsync("/usr/bin/hdiutil", ct, "attach", "-nobrowse", "-readonly", "-mountpoint", mountPoint, dmgPath).ConfigureAwait(false);
        try
        {
            var app = Directory.EnumerateDirectories(mountPoint, "*.app").FirstOrDefault()
                      ?? throw new InvalidDataException("DMG 镜像中未找到 .app 应用包。");
            await RunAsync("/usr/bin/ditto", ct, app, Path.Combine(destination, Path.GetFileName(app))).ConfigureAwait(false);
        }
        finally
        {
            await RunAsync("/usr/bin/hdiutil", CancellationToken.None, "detach", mountPoint, "-force").ConfigureAwait(false);
        }
    }

    private static async Task RunAsync(string fileName, CancellationToken ct, params string[] arguments)
    {
        var info = new ProcessStartInfo(fileName) { UseShellExecute = false, RedirectStandardError = true };
        foreach (var argument in arguments) info.ArgumentList.Add(argument);
        using var process = Process.Start(info) ?? throw new IOException($"无法启动 {fileName}");
        var error = await process.StandardError.ReadToEndAsync(ct).ConfigureAwait(false);
        await process.WaitForExitAsync(ct).ConfigureAwait(false);
        if (process.ExitCode != 0)
            throw new IOException($"{Path.GetFileName(fileName)} 退出码 {process.ExitCode}: {error.Trim()}");
    }

    private static bool InstallWindows(string stagedDir)
    {
        var processPath = Environment.ProcessPath;
        var targetDir = Path.GetDirectoryName(processPath);
        if (string.IsNullOrWhiteSpace(processPath) || string.IsNullOrWhiteSpace(targetDir)) return false;

        var scriptPath = Path.Combine(UpdaterDirectory, "apply_update.bat");
        var bat = $"""
            @echo off
            set PID={Environment.ProcessId}
            :wait
            tasklist /fi "PID eq %PID%" | find "%PID%" >nul
            if "%ERRORLEVEL%"=="0" (timeout /t 1 /nobreak >nul & goto wait)
            robocopy "{stagedDir}" "{targetDir}" /E /NFL /NDL /NJH /NJS /NP
            if errorlevel 8 exit /b 1
            start "" "{processPath}"
            """;
        File.WriteAllText(scriptPath, bat, Encoding.UTF8);

        Process.Start(new ProcessStartInfo("cmd.exe", $"/c \"{scriptPath}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = UpdaterDirectory
        });
        return true;
    }

    private static bool InstallMac(string stagedAppPath)
    {
        var appBundlePath = FindAppBundlePath(Environment.ProcessPath);
        if (string.IsNullOrWhiteSpace(appBundlePath)) return false;

        var scriptPath = Path.Combine(UpdaterDirectory, "apply_update.sh");
        var sh = $$"""
            #!/usr/bin/env bash
            set -e
            PID={{Environment.ProcessId}}
            NEW_APP='{{QuoteSh(stagedAppPath)}}'
            TARGET_APP='{{QuoteSh(appBundlePath)}}'
            while kill -0 "$PID" 2>/dev/null; do sleep 0.5; done
            BACKUP_APP="$TARGET_APP.bak"
            rm -rf "$BACKUP_APP" || true
            mv "$TARGET_APP" "$BACKUP_APP"
            ditto "$NEW_APP" "$TARGET_APP"
            xattr -dr com.apple.quarantine "$TARGET_APP" >/dev/null 2>&1 || true
            open "$TARGET_APP"
            rm -rf "$BACKUP_APP"
            """;
        File.WriteAllText(scriptPath, sh, new UTF8Encoding(false));

        Process.Start(new ProcessStartInfo("/bin/bash", $"\"{scriptPath}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = UpdaterDirectory
        });
        return true;
    }

    private static bool InstallLinux(string stagedAppImagePath)
    {
        var appImagePath = Environment.GetEnvironmentVariable("APPIMAGE");
        if (string.IsNullOrWhiteSpace(appImagePath)) return false;

        var scriptPath = Path.Combine(UpdaterDirectory, "apply_update.sh");
        var sh = $"""
            #!/usr/bin/env bash
            set -e
            PID={Environment.ProcessId}
            while kill -0 "$PID" 2>/dev/null; do sleep 0.5; done
            chmod +x '{QuoteSh(stagedAppImagePath)}'
            mv -f '{QuoteSh(stagedAppImagePath)}' '{QuoteSh(appImagePath)}'
            '{QuoteSh(appImagePath)}' >/dev/null 2>&1 &
            """;
        File.WriteAllText(scriptPath, sh, new UTF8Encoding(false));

        Process.Start(new ProcessStartInfo("/bin/bash", $"\"{scriptPath}\"")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = UpdaterDirectory
        });
        return true;
    }

    private static string? FindAppBundlePath(string? processPath)
    {
        var dir = string.IsNullOrWhiteSpace(processPath) ? null : Path.GetDirectoryName(processPath);
        while (!string.IsNullOrWhiteSpace(dir))
        {
            if (dir.EndsWith(".app", StringComparison.OrdinalIgnoreCase) && Directory.Exists(dir))
                return dir;
            dir = Path.GetDirectoryName(dir);
        }
        return null;
    }

    private static string QuoteSh(string s) => s.Replace("'", "'\"'\"'");
}
