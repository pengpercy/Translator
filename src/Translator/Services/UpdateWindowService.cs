using Avalonia.Controls;
using Avalonia.Threading;
using Translator.Views;

namespace Translator.Services;

/// <summary>
/// Single-instance coordinator for interactive and background automatic update checks (adapted from Downio).
/// </summary>
public static class UpdateWindowService
{
    private static UpdateWindow? _currentWindow;
    private static bool _isPreparingInBackground;
    private static UpdateViewModel? _backgroundViewModel;

    public static bool ActivateExisting()
    {
        if (_currentWindow is not { } existing)
            return false;

        if (existing.WindowState == WindowState.Minimized)
            existing.WindowState = WindowState.Normal;

        existing.Activate();
        return true;
    }

    public static void CheckInteractively(AppServices services, Window? owner)
    {
        if (ActivateExisting()) return;
        if (_backgroundViewModel is { } background)
        {
            Show(background, owner);
            return;
        }

        var viewModel = new UpdateViewModel(services);
        Show(viewModel, owner);
        _ = viewModel.CheckAsync();
    }

    public static async Task CheckAutomaticallyAsync(AppServices services, Func<Window?> getOwner)
    {
        if (_currentWindow is not null || _isPreparingInBackground) return;

        ReleaseInfo? release;
        try
        {
            using var updateService = new UpdateService();
            release = await updateService.CheckForUpdatesAsync(UpdateService.GetCurrentVersion());
        }
        catch
        {
            return;
        }

        if (release is null || string.Equals(release.TagName, services.Settings.SkipVersion, StringComparison.OrdinalIgnoreCase))
            return;

        var viewModel = new UpdateViewModel(services);
        if (!services.Settings.AutoInstallUpdates || !viewModel.CanInstallUpdate)
        {
            await Dispatcher.UIThread.InvokeAsync(() =>
            {
                if (_currentWindow is not null) return;
                viewModel.ShowAvailable(release);
                Show(viewModel, getOwner());
            });
            return;
        }

        if (_currentWindow is not null) return;
        _isPreparingInBackground = true;
        _backgroundViewModel = viewModel;
        try
        {
            if (!await viewModel.DownloadAndPrepareAsync(release))
                return;
        }
        finally
        {
            _isPreparingInBackground = false;
            _backgroundViewModel = null;
        }

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            if (_currentWindow is not null) return;
            Show(viewModel, getOwner());
        });
    }

    private static void Show(UpdateViewModel viewModel, Window? owner)
    {
        var window = new UpdateWindow(viewModel);
        _currentWindow = window;
        window.Closed += (_, _) =>
        {
            if (ReferenceEquals(_currentWindow, window))
                _currentWindow = null;
        };

        if (owner is { IsVisible: true })
        {
            window.Show(owner);
        }
        else
        {
            window.WindowStartupLocation = WindowStartupLocation.CenterScreen;
            window.Show();
        }
    }
}
