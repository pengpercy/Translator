using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Translator.Services;

namespace Translator.Views;

public partial class UpdateWindow : Window
{
    private const double ProgressWidth = 448;
    private const double ProgressHeight = 176;
    private const double PromptWidth = 588;
    private const double PromptHeight = 452;

    private readonly UpdateViewModel _viewModel;

    public UpdateWindow() : this(new UpdateViewModel())
    {
    }

    public UpdateWindow(UpdateViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        TranslatorWindowChrome.Attach(this);
        DataContext = viewModel;
        ApplyWindowSize(viewModel.IsPromptMode, recenter: false);
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        viewModel.CloseRequested += (_, _) => Close();
        Closed += (_, _) =>
        {
            viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            viewModel.Cancel();
        };
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(UpdateViewModel.IsPromptMode) or nameof(UpdateViewModel.ShowDismiss))
            ApplyWindowSize(_viewModel.IsPromptMode, recenter: true);
    }

    private void ApplyWindowSize(bool isPromptMode, bool recenter)
    {
        var targetWidth = isPromptMode ? PromptWidth : ProgressWidth;
        var targetHeight = isPromptMode ? PromptHeight : ProgressHeight + (_viewModel.ShowDismiss ? 168 : 0);

        if (recenter && IsVisible && Width > 0 && Height > 0)
        {
            var scale = RenderScaling > 0 ? RenderScaling : 1.0;
            var dx = (int)Math.Round((targetWidth - Width) * scale / 2.0);
            var dy = (int)Math.Round((targetHeight - Height) * scale / 2.0);
            Position = new PixelPoint(Position.X - dx, Position.Y - dy);
        }

        Width = targetWidth;
        Height = targetHeight;
    }

    private void DragTitleBar(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount != 1 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        BeginMoveDrag(e);
        e.Handled = true;
    }
}

public enum UpdateStage
{
    Checking,
    Available,
    UpToDate,
    Failed,
    Downloading,
    Extracting,
    ReadyToInstall
}

public sealed partial class UpdateViewModel : ObservableObject
{
    private const string AppName = "Translator";
    private readonly AppServices? _services;
    private CancellationTokenSource? _cts;
    private string? _stagedUpdatePath;

    public UpdateViewModel() : this(null)
    {
    }

    public UpdateViewModel(AppServices? services)
    {
        _services = services;
        CurrentVersion = UpdateService.GetCurrentVersion();
        AutoInstallUpdates = services?.Settings.AutoInstallUpdates ?? false;
    }

    public event EventHandler? CloseRequested;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPromptMode), nameof(IsProgressMode), nameof(WindowTitle), nameof(StageText),
        nameof(IsIndeterminate), nameof(ShowCancel), nameof(CanCancel), nameof(ShowInstallAndRelaunch), nameof(ShowDismiss))]
    private UpdateStage _stage = UpdateStage.Checking;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NewVersion), nameof(UpdateTitleText), nameof(UpdateDescriptionText), nameof(ReleaseNotes))]
    private ReleaseInfo _release = new();

    [ObservableProperty] private double _progress;
    [ObservableProperty] private string _detailText = string.Empty;
    [ObservableProperty] private bool _autoInstallUpdates;

    public string CurrentVersion { get; }
    public string NewVersion => Release.TagName.TrimStart('v', 'V');
    public string ReleaseNotes => string.IsNullOrWhiteSpace(Release.Body) ? "暂无更新说明。" : Release.Body.Trim();

    public bool IsPromptMode => Stage == UpdateStage.Available;
    public bool IsProgressMode => !IsPromptMode;
    public bool IsIndeterminate => Stage == UpdateStage.Checking;
    public bool ShowCancel => Stage is UpdateStage.Checking or UpdateStage.Downloading or UpdateStage.Extracting;
    public bool CanCancel => Stage != UpdateStage.Extracting;
    public bool ShowInstallAndRelaunch => Stage == UpdateStage.ReadyToInstall;
    public bool ShowDismiss => Stage is UpdateStage.UpToDate or UpdateStage.Failed;

    public string WindowTitle => IsPromptMode ? "软件更新" : $"正在更新 {AppName}";
    public string UpdateTitleText => $"发现 {AppName} 新版本！";
    public string UpdateDescriptionText => $"{AppName} {NewVersion} 现已发布，您当前版本为 {CurrentVersion}。是否立即下载并安装？";

    public string StageText => Stage switch
    {
        UpdateStage.Checking => "正在检查更新…",
        UpdateStage.Downloading => "正在下载更新…",
        UpdateStage.Extracting => "正在解压更新…",
        UpdateStage.ReadyToInstall => "更新已准备就绪",
        UpdateStage.UpToDate => "当前已是最新版本",
        UpdateStage.Failed => "更新失败",
        _ => string.Empty
    };

    partial void OnAutoInstallUpdatesChanged(bool value)
    {
        if (_services is null) return;
        _services.Settings.AutoInstallUpdates = value;
        _services.SaveSettings();
    }

    public async Task CheckAsync()
    {
        var cts = ResetCancellation();
        Stage = UpdateStage.Checking;
        DetailText = string.Empty;
        try
        {
            using var service = new UpdateService();
            var release = await service.CheckForUpdatesAsync(CurrentVersion, cts.Token);
            if (release is null)
            {
                DetailText = $"{AppName} {CurrentVersion} 目前已是最新版本。";
                Stage = UpdateStage.UpToDate;
                return;
            }

            ShowAvailable(release);
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            Fail(ex);
        }
    }

    public void ShowAvailable(ReleaseInfo release)
    {
        Release = release;
        Stage = UpdateStage.Available;
    }

    public async Task<bool> DownloadAndPrepareAsync(ReleaseInfo release)
    {
        Release = release;
        var cts = ResetCancellation();
        try
        {
            var asset = UpdateAssetSelector.SelectPreferredAsset(release)
                        ?? throw new InvalidOperationException("未找到适用于当前系统的更新包。");

            Stage = UpdateStage.Downloading;
            Progress = 0;
            DetailText = string.Empty;

            var updateDir = Path.Combine(Path.GetTempPath(), "Translator", "updates", NewVersion);
            Directory.CreateDirectory(updateDir);
            var downloadPath = Path.Combine(updateDir, asset.Name);

            var downloadProgress = new Progress<(long Received, long Total)>(p =>
            {
                Progress = p.Total > 0 ? (double)p.Received / p.Total : 0;
                DetailText = p.Total > 0
                    ? $"{FormatSize(p.Received)} / {FormatSize(p.Total)}"
                    : FormatSize(p.Received);
            });

            using var service = new UpdateService();
            await service.DownloadUpdateAsync(asset, downloadPath, downloadProgress, cts.Token);

            Stage = UpdateStage.Extracting;
            Progress = 0;
            DetailText = "正在校验并解压更新包…";
            _stagedUpdatePath = await UpdateApplier.PrepareAsync(downloadPath, new Progress<double>(p => Progress = p), cts.Token);

            Progress = 1;
            DetailText = $"{AppName} {NewVersion} 已就绪，点击「安装并重启」完成更新。";
            Stage = UpdateStage.ReadyToInstall;
            return true;
        }
        catch (OperationCanceledException)
        {
            return false;
        }
        catch (Exception ex)
        {
            Fail(ex);
            return false;
        }
    }

    [RelayCommand]
    private Task InstallUpdate() => DownloadAndPrepareAsync(Release);

    [RelayCommand]
    private void SkipThisVersion()
    {
        if (_services is not null)
        {
            _services.Settings.SkipVersion = Release.TagName;
            _services.SaveSettings();
        }
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void RemindMeLater() => CloseRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void Dismiss() => CloseRequested?.Invoke(this, EventArgs.Empty);

    [RelayCommand]
    private void CancelUpdate()
    {
        Cancel();
        CloseRequested?.Invoke(this, EventArgs.Empty);
    }

    [RelayCommand]
    private void InstallAndRelaunch()
    {
        if (_stagedUpdatePath is null || !UpdateApplier.TryInstallAndRelaunch(_stagedUpdatePath))
        {
            DetailText = "无法自动替换当前运行目录（开发调试模式不支持热替换，请在打包后的应用中更新）。";
            Stage = UpdateStage.Failed;
            return;
        }

        if (Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            desktop.Shutdown();
        }
    }

    public void Cancel() => _cts?.Cancel();

    private CancellationTokenSource ResetCancellation()
    {
        _cts?.Cancel();
        _cts?.Dispose();
        _cts = new CancellationTokenSource();
        return _cts;
    }

    private void Fail(Exception ex)
    {
        DetailText = ex is InvalidOperationException ? ex.Message : $"检查或下载更新失败：{ex.Message}";
        Stage = UpdateStage.Failed;
    }

    private static string FormatSize(long bytes) => bytes switch
    {
        < 1024 * 1024 => $"{bytes / 1024.0:F0} KB",
        < 1024L * 1024 * 1024 => $"{bytes / 1024.0 / 1024.0:F1} MB",
        _ => $"{bytes / 1024.0 / 1024.0 / 1024.0:F2} GB"
    };
}
