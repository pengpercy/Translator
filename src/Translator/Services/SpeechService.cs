using System.Diagnostics;

namespace Translator.Services;

/// <summary>
/// Cross-platform native speech synthesis service (AOT-compatible, zero native bindings).
/// Uses macOS `say`, Windows PowerShell SpeechSynthesizer, and Linux `espeak-ng`/`spd-say`.
/// </summary>
public sealed class SpeechService : IDisposable
{
    private readonly object _gate = new();
    private Process? _currentProcess;
    private CancellationTokenSource? _currentCts;

    public bool IsSpeaking
    {
        get
        {
            lock (_gate)
                return _currentProcess is not null && !_currentProcess.HasExited;
        }
    }

    public async Task SpeakAsync(
        string text,
        string langCode,
        Action<double>? onProgress = null,
        CancellationToken cancellationToken = default)
    {
        Stop();
        if (string.IsNullOrWhiteSpace(text))
            return;

        var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        lock (_gate)
            _currentCts = cts;

        var startInfo = BuildSpeechProcess(text.Trim(), langCode);
        if (startInfo is null)
            return;

        Process? proc = null;
        try
        {
            proc = Process.Start(startInfo);
            if (proc is null)
                return;

            lock (_gate)
                _currentProcess = proc;

            // Estimate speech duration for smooth progress bar feedback (~12 chars/sec, min 1.2s)
            var estimatedMs = Math.Clamp(text.Length * 80.0, 1200.0, 30000.0);
            var sw = Stopwatch.StartNew();

            var progressTask = Task.Run(async () =>
            {
                while (!cts.IsCancellationRequested && !proc.HasExited)
                {
                    var ratio = Math.Min(0.95, sw.ElapsedMilliseconds / estimatedMs);
                    onProgress?.Invoke(ratio);
                    try
                    {
                        await Task.Delay(60, cts.Token).ConfigureAwait(false);
                    }
                    catch (OperationCanceledException)
                    {
                        break;
                    }
                }
            }, cts.Token);

            await proc.WaitForExitAsync(cts.Token).ConfigureAwait(false);
            onProgress?.Invoke(1.0);
            await progressTask.ConfigureAwait(false);
        }
        catch (OperationCanceledException)
        {
            KillProcess(proc);
        }
        catch
        {
            KillProcess(proc);
        }
        finally
        {
            lock (_gate)
            {
                if (_currentProcess == proc)
                    _currentProcess = null;
                if (_currentCts == cts)
                    _currentCts = null;
            }
            proc?.Dispose();
            cts.Dispose();
        }
    }

    public void Stop()
    {
        Process? proc;
        CancellationTokenSource? cts;
        lock (_gate)
        {
            proc = _currentProcess;
            cts = _currentCts;
            _currentProcess = null;
            _currentCts = null;
        }

        try { cts?.Cancel(); } catch { }
        KillProcess(proc);
    }

    private static void KillProcess(Process? proc)
    {
        if (proc is null) return;
        try
        {
            if (!proc.HasExited)
                proc.Kill(entireProcessTree: true);
        }
        catch
        {
        }
    }

    private static ProcessStartInfo? BuildSpeechProcess(string text, string langCode)
    {
        if (OperatingSystem.IsMacOS())
        {
            var psi = new ProcessStartInfo("say")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            var voice = MapMacVoice(langCode);
            if (!string.IsNullOrEmpty(voice))
            {
                psi.ArgumentList.Add("-v");
                psi.ArgumentList.Add(voice);
            }
            psi.ArgumentList.Add(text);
            return psi;
        }

        if (OperatingSystem.IsWindows())
        {
            var escaped = text.Replace("'", "''");
            var psi = new ProcessStartInfo("powershell")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add("-NoProfile");
            psi.ArgumentList.Add("-Command");
            psi.ArgumentList.Add($"Add-Type -AssemblyName System.Speech; $s = New-Object System.Speech.Synthesis.SpeechSynthesizer; $s.Speak('{escaped}')");
            return psi;
        }

        if (OperatingSystem.IsLinux())
        {
            var psi = new ProcessStartInfo("espeak-ng")
            {
                UseShellExecute = false,
                CreateNoWindow = true
            };
            psi.ArgumentList.Add(text);
            return psi;
        }

        return null;
    }

    private static string? MapMacVoice(string langCode) => langCode switch
    {
        "zh-Hans" or "lzh" or "jdbhw" or "xdbhw" => "Tingting",
        "zh-Hant" => "Meijia",
        "yue" => "Sinji",
        "ja" => "Kyoko",
        "ko" or "ko-banmal" => "Yuna",
        "fr" => "Thomas",
        "de" => "Anna",
        "es" => "Monica",
        "it" => "Alice",
        "ru" => "Milena",
        "en" or "en-US" or "en-GB" or "en-CA" or "en-AU" => "Samantha",
        _ => null
    };

    public void Dispose() => Stop();
}
