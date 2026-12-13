using System.Diagnostics;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Translator.Services;

namespace Translator.Views;

public partial class AboutWindow : Window
{
    public const string RepositoryUrl = "https://github.com/pengpercy/Translator";
    public const string IssuesUrl = "https://github.com/pengpercy/Translator/issues";

    private static AboutWindow? _instance;
    private readonly Action? _checkForUpdates;

    public AboutWindow() : this(null)
    {
    }

    public AboutWindow(Action? checkForUpdates)
    {
        _checkForUpdates = checkForUpdates;
        InitializeComponent();
        TranslatorWindowChrome.Attach(this);

        var version = UpdateService.GetCurrentVersion();
        var arch = RuntimeInformation.ProcessArchitecture.ToString().ToLowerInvariant();
        var os = OperatingSystem.IsMacOS() ? "macOS"
            : OperatingSystem.IsWindows() ? "Windows"
            : OperatingSystem.IsLinux() ? "Linux"
            : "Desktop";

        VersionText.Text = $"版本 {version} ({os} · {arch})";
        RuntimeText.Text = $".NET {Environment.Version.Major}.{Environment.Version.Minor} · Avalonia 12";
    }

    public static void ShowSingleton(Window owner, Action? checkForUpdates = null)
    {
        if (_instance is { } existing)
        {
            if (existing.WindowState == WindowState.Minimized)
                existing.WindowState = WindowState.Normal;
            existing.Activate();
            return;
        }

        var window = new AboutWindow(checkForUpdates);
        _instance = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_instance, window))
                _instance = null;
        };

        if (owner.IsVisible)
        {
            window.Show(owner);
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            window.Show();
        }
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        base.OnKeyDown(e);
        if (e.Key == Key.Escape)
        {
            Close();
            e.Handled = true;
        }
    }

    private void OnCheckUpdatesClick(object? sender, RoutedEventArgs e)
    {
        _checkForUpdates?.Invoke();
    }

    private void OnOpenGitHubClick(object? sender, RoutedEventArgs e)
    {
        OpenExternalUrl(RepositoryUrl);
    }

    private void DragTitleBar(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount != 1 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        BeginMoveDrag(e);
        e.Handled = true;
    }

    public static void OpenExternalUrl(string url)
    {
        try
        {
            Process.Start(new ProcessStartInfo
            {
                FileName = url,
                UseShellExecute = true
            });
        }
        catch
        {
        }
    }
}
