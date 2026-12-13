using System.Diagnostics;
using Translator.Core.Ocr;

namespace Translator.Services.Ocr;

/// <summary>
/// Linux text recognition via system `tesseract` CLI (zero extra native dependencies, AOT-safe).
/// </summary>
internal sealed class TesseractOcrEngine : IOcrEngine
{
    private static readonly Lazy<bool> Available = new(CheckTesseract);

    public bool IsAvailable => OperatingSystem.IsLinux() && Available.Value;

    public async Task<OcrResult> RecognizeAsync(string imagePath, CancellationToken cancel = default)
    {
        if (!IsAvailable || !File.Exists(imagePath))
            return OcrResult.Empty;

        var psi = new ProcessStartInfo("tesseract")
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            CreateNoWindow = true
        };
        psi.ArgumentList.Add(imagePath);
        psi.ArgumentList.Add("stdout");
        psi.ArgumentList.Add("-l");
        psi.ArgumentList.Add("chi_sim+eng");
        psi.ArgumentList.Add("--psm");
        psi.ArgumentList.Add("3");

        try
        {
            using var proc = Process.Start(psi);
            if (proc is null) return OcrResult.Empty;

            var stdout = await proc.StandardOutput.ReadToEndAsync(cancel).ConfigureAwait(false);
            await proc.WaitForExitAsync(cancel).ConfigureAwait(false);

            if (proc.ExitCode != 0 || string.IsNullOrWhiteSpace(stdout))
                return OcrResult.Empty;

            var rawLines = stdout.Replace("\r\n", "\n").Split('\n', StringSplitOptions.RemoveEmptyEntries);
            var lines = new List<OcrLine>(rawLines.Length);
            for (var i = 0; i < rawLines.Length; i++)
            {
                var cleaned = OcrText.CollapseCjkSpaces(rawLines[i].Trim());
                if (cleaned.Length > 0)
                    lines.Add(new OcrLine(cleaned, new OcrRect(0, (double)i / Math.Max(1, rawLines.Length), 1, 1.0 / Math.Max(1, rawLines.Length)), 0.9f));
            }
            return new OcrResult(lines);
        }
        catch
        {
            return OcrResult.Empty;
        }
    }

    private static bool CheckTesseract()
    {
        try
        {
            using var proc = Process.Start(new ProcessStartInfo("tesseract", "--version")
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            });
            return proc is not null && proc.WaitForExit(1500) && proc.ExitCode == 0;
        }
        catch
        {
            return false;
        }
    }
}
