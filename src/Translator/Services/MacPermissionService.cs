using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Translator.Services;

public enum MacPermissionKind
{
    ScreenRecording,
    Accessibility
}

/// <summary>
/// macOS privacy permission preflight & System Settings deep-link helper (100% NativeAOT P/Invoke).
/// On non-macOS platforms, permission checks always return true.
/// </summary>
public static class MacPermissionService
{
    private const string CoreGraphics = "/System/Library/Frameworks/CoreGraphics.framework/CoreGraphics";
    private const string ApplicationServices = "/System/Library/Frameworks/ApplicationServices.framework/ApplicationServices";

    public static bool HasScreenRecordingPermission()
    {
        if (!OperatingSystem.IsMacOS())
            return true;

        try
        {
            return CGPreflightScreenCaptureAccess();
        }
        catch
        {
            return true;
        }
    }

    public static bool RequestScreenRecordingPermission()
    {
        if (!OperatingSystem.IsMacOS())
            return true;

        try
        {
            return CGRequestScreenCaptureAccess();
        }
        catch
        {
            return false;
        }
    }

    public static bool HasAccessibilityPermission()
    {
        if (!OperatingSystem.IsMacOS())
            return true;

        try
        {
            return AXIsProcessTrusted();
        }
        catch
        {
            return true;
        }
    }

    public static void OpenScreenRecordingSettings()
    {
        if (!OperatingSystem.IsMacOS()) return;
        RequestScreenRecordingPermission();
        OpenUrl("x-apple.systempreferences:com.apple.preference.security?Privacy_ScreenCapture");
    }

    public static void OpenAccessibilitySettings()
    {
        if (!OperatingSystem.IsMacOS()) return;
        OpenUrl("x-apple.systempreferences:com.apple.preference.security?Privacy_Accessibility");
    }

    private static void OpenUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo("open")
            {
                UseShellExecute = false,
                CreateNoWindow = true,
                ArgumentList = { url }
            });
        }
        catch
        {
        }
    }

    [DllImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGPreflightScreenCaptureAccess();

    [DllImport(CoreGraphics)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool CGRequestScreenCaptureAccess();

    [DllImport(ApplicationServices)]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool AXIsProcessTrusted();
}
