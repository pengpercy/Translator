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
    private const double ProgressHeight = 196;
    private const double ProgressEditorHeight = 316;
    private const double PromptWidth = 624;
    private const double PromptHeight = 468;
    private const double PromptEditorHeight = 582;

    private readonly UpdateViewModel _viewModel;
    private bool _lastRounded;

    public UpdateWindow() : this(new UpdateViewModel())
    {
    }

    public UpdateWindow(UpdateViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();
        TranslatorWindowChrome.Attach(this);
        DataContext = viewModel;
        ApplyWindowSize(recenter: false);
        PromptDownloadSource.EditingChanged += OnMirrorEditingChanged;
        ProgressDownloadSource.EditingChanged += OnMirrorEditingChanged;
        viewModel.PropertyChanged += OnViewModelPropertyChanged;
        PropertyChanged += OnWindowPropertyChanged;
        viewModel.CloseRequested += (_, _) => Close();
        Closing += (_, e) => e.Cancel = !viewModel.CanCancel;
        Closed += (_, _) =>
        {
            PropertyChanged -= OnWindowPropertyChanged;
            PromptDownloadSource.EditingChanged -= OnMirrorEditingChanged;
            ProgressDownloadSource.EditingChanged -= OnMirrorEditingChanged;
            viewModel.PropertyChanged -= OnViewModelPropertyChanged;
            viewModel.Cancel();
        };
    }

    private void OnWindowPropertyChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (e.Property != ActualTransparencyLevelProperty && e.Property != WindowStateProperty)
            return;

        bool rounded = Classes.Contains("linuxRounded");
        if (rounded != _lastRounded)
            ApplyWindowSize(recenter: true);
    }

    private void OnViewModelPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UpdateViewModel.IsPromptMode))
            ApplyWindowSize(recenter: true);
    }

    private void OnMirrorEditingChanged(object? sender, bool isEditing)
    {
        ApplyWindowSize(recenter: false);
    }

    private void ApplyWindowSize(bool recenter)
    {
        bool isPrompt = _viewModel.IsPromptMode;
        bool isEditing = isPrompt ? PromptDownloadSource.IsEditing : ProgressDownloadSource.IsEditing;
        bool rounded = Classes.Contains("linuxRounded");
        _lastRounded = rounded;

        double inset = rounded ? 24 : 0;
        double targetWidth = (isPrompt ? PromptWidth : ProgressWidth) + inset;
        double targetHeight = (isPrompt
            ? (isEditing ? PromptEditorHeight : PromptHeight)
            : (isEditing ? ProgressEditorHeight : ProgressHeight)) + inset;

        if (recenter && IsVisible && Width > 0 && Height > 0)
        {
            var scale = RenderScaling > 0 ? RenderScaling : 1.0;
            var dx = (int)Math.Round((targetWidth - Width) * scale / 2.0);
            var dy = (int)Math.Round((targetHeight - Height) * scale / 2.0);
            Position = new PixelPoint(Position.X - dx, Position.Y - dy);
        }

        if (Math.Abs(Width - targetWidth) > 0.5) Width = targetWidth;
        if (Math.Abs(Height - targetHeight) > 0.5) Height = targetHeight;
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
        nameof(IsIndeterminate), nameof(IsExtracting), nameof(ShowCancel), nameof(CanCancel), nameof(ShowInstallAndRelaunch), nameof(ShowDismiss))]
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
    public string InstallButtonText => CanInstallUpdate ? "安装更新" : "前往下载页";
    public bool CanInstallUpdate => UpdateAssetSelector.CanInstallCurrentPlatform;
    public bool IsExtracting => Stage == UpdateStage.Extracting;
    public bool IsIndeterminate => Stage == UpdateStage.Checking;
    public bool ShowCancel => Stage is UpdateStage.Checking or UpdateStage.Downloading or UpdateStage.Extracting;
    public bool CanCancel => Stage != UpdateStage.Extracting;
    public bool ShowInstallAndRelaunch => Stage == UpdateStage.ReadyToInstall;
    public bool ShowDismiss => Stage is UpdateStage.UpToDate or UpdateStage.Failed;

    public string WindowTitle => IsPromptMode ? "软件更新" : $"正在更新 {AppName}";
    public string UpdateTitleText => $"新版本的 {AppName} 已经发布";
    public string UpdateDescriptionText => $"{AppName} {NewVersion} 可供下载，您现在的版本是 {CurrentVersion}。要现在下载吗？";

    public string StageText => Stage switch
    {
        UpdateStage.Checking => "正在检查更新…",
        UpdateStage.Downloading => "正在下载更新…",
        UpdateStage.Extracting => "正在解压更新…",
        UpdateStage.ReadyToInstall => "可以开始安装了",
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
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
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
        string? updateDir = null;
        try
        {
            var asset = UpdateAssetSelector.SelectPreferredAsset(release)
                        ?? throw new InvalidOperationException("未找到适用于当前系统的更新包。");

            Stage = UpdateStage.Downloading;
            Progress = 0;
            DetailText = string.Empty;

            updateDir = Directory.CreateTempSubdirectory("Translator-update-").FullName;
            var downloadPath = Path.Combine(updateDir, asset.Name);

            var downloadProgress = new Progress<(long Received, long Total)>(p =>
            {
                if (Stage != UpdateStage.Downloading || cts.IsCancellationRequested) return;
                Progress = p.Total > 0 ? (double)p.Received / p.Total : 0;
                DetailText = p.Total > 0
                    ? $"{FormatSize(p.Received)} / {FormatSize(p.Total)}"
                    : FormatSize(p.Received);
            });

            using var service = new UpdateService();
            await service.DownloadUpdateAsync(asset, downloadPath, downloadProgress, cts.Token);

            cts.Token.ThrowIfCancellationRequested();
            Stage = UpdateStage.Extracting;
            Progress = 0;
            DetailText = string.Empty;
            _stagedUpdatePath = await UpdateApplier.PrepareAsync(downloadPath, new Progress<double>(p => { if (Stage == UpdateStage.Extracting && !cts.IsCancellationRequested) Progress = p; }), cts.Token);

            Progress = 1;
            DetailText = string.Empty;
            Stage = UpdateStage.ReadyToInstall;
            return true;
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            return false;
        }
        catch (Exception ex)
        {
            Fail(ex);
            return false;
        }
        finally
        {
            if (updateDir is not null)
            {
                try { Directory.Delete(updateDir, true); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }

    [RelayCommand]
    private Task InstallUpdate()
    {
        if (CanInstallUpdate) return DownloadAndPrepareAsync(Release);
        var url = Release.HtmlUrl;
        if (string.IsNullOrWhiteSpace(url)) url = "https://github.com/pengpercy/Translator/releases/latest";
        try
        {
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (Exception ex) { Fail(ex); }
        return Task.CompletedTask;
    }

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
