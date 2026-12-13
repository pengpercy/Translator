using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;

namespace Translator.Helpers;

/// <summary>
/// Detects the OS "Reduce Motion" / "Disable Animations" accessibility preference
/// so spatial transitions gracefully degrade to instant switches or short fades.
/// </summary>
public static partial class MotionPreferences
{
    private static readonly Lazy<bool> ReducedMotion = new(DetectReducedMotion);

    public static bool PreferReducedMotion => ReducedMotion.Value;

    public static void ApplyToWindow(Window window)
    {
        window.Classes.Set("reducedMotion", PreferReducedMotion);
    }

    private static bool DetectReducedMotion()
    {
        if (OperatingSystem.IsMacOS())
        {
            return RunAndRead("defaults", "read", "com.apple.universalaccess", "reduceMotion") == "1";
        }

        if (OperatingSystem.IsWindows())
        {
            const uint spiGetClientAreaAnimation = 0x1042;
            if (SystemParametersInfo(spiGetClientAreaAnimation, 0, out var enabled, 0))
                return !enabled;
            return false;
        }

        if (OperatingSystem.IsLinux())
        {
            var val = RunAndRead("gsettings", "get", "org.gnome.desktop.interface", "enable-animations");
            return string.Equals(val, "false", StringComparison.OrdinalIgnoreCase);
        }

        return false;
    }

    private static string? RunAndRead(string fileName, params string[] args)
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
            foreach (var a in args)
                psi.ArgumentList.Add(a);

            using var proc = Process.Start(psi);
            if (proc is null) return null;
            var output = proc.StandardOutput.ReadToEnd();
            return proc.WaitForExit(300) && proc.ExitCode == 0 ? output.Trim() : null;
        }
        catch
        {
            return null;
        }
    }

    [LibraryImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool SystemParametersInfo(uint uiAction, uint uiParam, [MarshalAs(UnmanagedType.Bool)] out bool pvParam, uint fWinIni);
}
