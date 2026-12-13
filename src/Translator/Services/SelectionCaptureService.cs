using System.Diagnostics;

namespace Translator.Services;

/// <summary>
/// Reads currently selected text from the active application when the user triggers Selection Translate.
/// Only reads on explicit user hotkey trigger (respects privacy guideline in design/README.md).
/// </summary>
public sealed class SelectionCaptureService
{
    public async Task<string?> CaptureSelectedTextAsync(CancellationToken ct = default)
    {
        if (OperatingSystem.IsLinux())
        {
            // Wayland primary selection, then X11 primary selection
            var wayland = await RunReadAsync("wl-paste", ["-p", "--no-newline"], ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(wayland))
                return wayland.Trim();
            var x11 = await RunReadAsync("xclip", ["-o", "-selection", "primary"], ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(x11))
                return x11.Trim();
            return null;
        }

        if (OperatingSystem.IsMacOS())
        {
            // Trigger Cmd+C via System Events (requires Accessibility permission if not granted)
            var previous = await RunReadAsync("pbpaste", [], ct).ConfigureAwait(false);
            await RunReadAsync("osascript", ["-e", "tell application \"System Events\" to keystroke \"c\" using {command down}"], ct).ConfigureAwait(false);
            await Task.Delay(120, ct).ConfigureAwait(false);
            var current = await RunReadAsync("pbpaste", [], ct).ConfigureAwait(false);
            if (!string.IsNullOrWhiteSpace(current) && current != previous)
                return current.Trim();
            return string.IsNullOrWhiteSpace(current) ? null : current.Trim();
        }

        if (OperatingSystem.IsWindows())
        {
            const string script =
                "Add-Type -AssemblyName System.Windows.Forms; " +
                "[System.Windows.Forms.SendKeys]::SendWait('^c'); " +
                "Start-Sleep -Milliseconds 120; " +
                "Get-Clipboard -Format Text";
            var text = await RunReadAsync("powershell", ["-NoProfile", "-STA", "-Command", script], ct).ConfigureAwait(false);
            return string.IsNullOrWhiteSpace(text) ? null : text.Trim();
        }

        return null;
    }

    private static async Task<string?> RunReadAsync(string fileName, string[] args, CancellationToken ct)
    {
        try
        {
            var psi = new ProcessStartInfo(fileName)
            {
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            foreach (var arg in args)
                psi.ArgumentList.Add(arg);

            using var proc = Process.Start(psi);
            if (proc is null) return null;
            var stdout = await proc.StandardOutput.ReadToEndAsync(ct).ConfigureAwait(false);
            await proc.WaitForExitAsync(ct).ConfigureAwait(false);
            return proc.ExitCode == 0 ? stdout : null;
        }
        catch
        {
            return null;
        }
    }
}
