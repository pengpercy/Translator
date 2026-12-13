using System.Diagnostics;
using Translator.Services.Ocr;

namespace Translator.Services;

public sealed record ScreenshotOcrOutcome(bool Cancelled, string? Text, string? ErrorMessage);

/// <summary>
/// Captures a user-selected screen region to a temporary PNG, extracts text via the platform OCR engine
/// (Apple Vision on macOS, Windows.Media.Ocr on Windows 10+, Tesseract on Linux), and immediately deletes the image.
/// </summary>
public sealed class ScreenshotCaptureService
{
    public bool IsOcrAvailable => OcrEngines.IsAvailable;

    public async Task<ScreenshotOcrOutcome> CaptureAndRecognizeAsync(CancellationToken ct = default)
    {
        if (!OcrEngines.IsAvailable)
        {
            return new ScreenshotOcrOutcome(false, null, "当前系统未找到可用的文字识别引擎。");
        }

        var tempFile = Path.Combine(Path.GetTempPath(), $"translator-ocr-{Guid.NewGuid():N}.png");
        try
        {
            var captured = await CaptureRegionAsync(tempFile, ct).ConfigureAwait(false);
            if (!captured || !File.Exists(tempFile) || new FileInfo(tempFile).Length == 0)
                return new ScreenshotOcrOutcome(true, null, null);

            var ocr = await OcrEngines.RecognizeAsync(tempFile, ct).ConfigureAwait(false);
            var text = ocr.Text.Trim();
            if (string.IsNullOrWhiteSpace(text))
                return new ScreenshotOcrOutcome(false, null, "未在框选区域识别到文字。");

            return new ScreenshotOcrOutcome(false, text, null);
        }
        catch (OperationCanceledException)
        {
            return new ScreenshotOcrOutcome(true, null, null);
        }
        catch (Exception ex)
        {
            return new ScreenshotOcrOutcome(false, null, $"截图识别失败：{ex.Message}");
        }
        finally
        {
            try
            {
                if (File.Exists(tempFile))
                    File.Delete(tempFile);
            }
            catch
            {
            }
        }
    }

    private static async Task<bool> CaptureRegionAsync(string outputPath, CancellationToken ct)
    {
        if (OperatingSystem.IsMacOS())
        {
            var psi = new ProcessStartInfo("screencapture")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-i"); // interactive region selection
            psi.ArgumentList.Add("-s"); // selection mode only
            psi.ArgumentList.Add("-r"); // no shadow
            psi.ArgumentList.Add(outputPath);

            using var proc = Process.Start(psi);
            if (proc is null) return false;
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            return proc.ExitCode == 0 && File.Exists(outputPath);
        }

        if (OperatingSystem.IsLinux())
        {
            // Try Wayland grim+slurp, then gnome-screenshot, spectacle, scrot
            if (await TryRunAsync("sh", ["-c", $"geom=$(slurp) && grim -g \"$geom\" \"{outputPath}\""], ct).ConfigureAwait(false) && File.Exists(outputPath))
                return true;
            if (await TryRunAsync("gnome-screenshot", ["-a", "-f", outputPath], ct).ConfigureAwait(false) && File.Exists(outputPath))
                return true;
            if (await TryRunAsync("spectacle", ["-b", "-r", "-n", "-o", outputPath], ct).ConfigureAwait(false) && File.Exists(outputPath))
                return true;
            if (await TryRunAsync("scrot", ["-s", outputPath], ct).ConfigureAwait(false) && File.Exists(outputPath))
                return true;
            return false;
        }

        if (OperatingSystem.IsWindows())
        {
            // Launch Windows Snipping overlay and read resulting clipboard bitmap via PowerShell
            var script =
                "Add-Type -AssemblyName System.Windows.Forms; " +
                "[System.Windows.Forms.Clipboard]::Clear(); " +
                "Start-Process 'ms-screenclip:'; " +
                "$deadline = (Get-Date).AddSeconds(30); " +
                "while ((Get-Date) -lt $deadline) { " +
                "  if ([System.Windows.Forms.Clipboard]::ContainsImage()) { " +
                $"    $img = [System.Windows.Forms.Clipboard]::GetImage(); $img.Save('{outputPath.Replace("'", "''")}', [System.Drawing.Imaging.ImageFormat]::Png); exit 0 " +
                "  } " +
                "  Start-Sleep -Milliseconds 150 " +
                "} exit 1";
            return await TryRunAsync("powershell", ["-NoProfile", "-STA", "-Command", script], ct).ConfigureAwait(false) && File.Exists(outputPath);
        }

        return false;
    }

    private static async Task<bool> TryRunAsync(string fileName, string[] args, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo(fileName)
            {
                UseShellExecute = false,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            foreach (var arg in args)
                psi.ArgumentList.Add(arg);

            using var proc = Process.Start(psi);
            if (proc is null) return false;
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            return proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
