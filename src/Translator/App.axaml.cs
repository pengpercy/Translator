using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
using Avalonia.Threading;
using Translator.Helpers;
using Translator.Services;
using Translator.ViewModels;
using Translator.Views;

namespace Translator;

public partial class App : Application
{
    internal static SingleInstanceService? SingleInstance { get; set; }
    internal Win32PlatformOptions? WindowsOptions { get; init; }

    public override void Initialize()
    {
        AvaloniaXamlLoader.Load(this);
        if (DesktopWindowChrome.LinuxButtonSide is { } side)
        {
            var key = side == CaptionButtonSide.Left ? "LinuxCaptionOnLeft" : "LinuxCaptionOnRight";
            Styles.Add((Styles)this.FindResource("LinuxWindowChromeStyles")!);
            Styles.Add(new Style(selector => selector.Is<Window>())
            {
                Setters = { new Setter(Window.WindowDecorationsThemeProperty, this.FindResource(key)) }
            });
        }
        else if (OperatingSystem.IsWindows())
        {
            Styles.Add((Styles)this.FindResource("WindowsCaptionStyles")!);
        }
    }

    public override void OnFrameworkInitializationCompleted()
    {
        DesktopWindowChrome.AttachLinuxWindowChrome();

        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            var services = new AppServices();
            var vm = new MainWindowViewModel(services);
            DataContext = vm;

            if (OperatingSystem.IsMacOS())
            {
                MacMenuLocalization.SetMacDockIcon();
                if (NativeMenu.GetMenu(this) is { } appMenu)
                    MacMenuLocalization.AttachAppMenu(appMenu, isChinese: true);
                if (TrayIcon.GetIcons(this)?.FirstOrDefault() is { } trayIcon)
                {
                    var uri = new Uri("avares://Translator/Assets/Branding/tray_icon_macos.png");
                    if (Avalonia.Platform.AssetLoader.Exists(uri))
                    {
                        using var s = Avalonia.Platform.AssetLoader.Open(uri);
                        trayIcon.Icon = new WindowIcon(s);
                        MacOSProperties.SetIsTemplateIcon(trayIcon, true);
                    }
                }
            }

            if (!OperatingSystem.IsMacOS() && TrayIcon.GetIcons(this)?.FirstOrDefault()?.Menu is { } trayMenu)
                AdaptMenuGesturesForNonMac(trayMenu);

            desktop.ShutdownMode = ShutdownMode.OnExplicitShutdown;

            MainWindow? mainWindow = null;
            SettingsWindow? settingsWindow = null;
            HistoryWindow? historyWindow = null;

            MainWindow CreateMainWindow()
            {
                var window = new MainWindow { DataContext = vm };
                mainWindow = window;
                desktop.MainWindow = window;
                MacMenuLocalization.AttachWindowMenu(window);
                window.Closed += (_, _) =>
                {
                    if (ReferenceEquals(mainWindow, window))
                        mainWindow = null;
                    if (ReferenceEquals(desktop.MainWindow, window))
                        desktop.MainWindow = null;
                };
                return window;
            }

            void ActivateMainWindow()
            {
                if (mainWindow is null)
                {
                    var created = CreateMainWindow();
                    created.Show();
                    created.Activate();
                    return;
                }

                if (mainWindow.WindowState == WindowState.Minimized)
                    mainWindow.WindowState = WindowState.Normal;
                if (!mainWindow.IsVisible)
                    mainWindow.Show();
                mainWindow.Activate();
            }

            void ShowLivePopup(PopupWindowViewModel popupVm)
            {
                var popup = new PopupWindow { DataContext = popupVm };
                popup.Show();
            }

            void ShowPermissionGuidance(MacPermissionKind kind)
            {
                var dialog = new PermissionDialog(kind);
                var owner = settingsWindow is { IsVisible: true }
                    ? (Window)settingsWindow
                    : mainWindow is { IsVisible: true } ? mainWindow : null;
                if (owner is not null)
                {
                    dialog.Show(owner);
                }
                else
                {
                    dialog.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    dialog.Show();
                }
            }

            void OpenPopupPreview(bool isSelection)
            {
                if (settingsWindow is not { } settings)
                    return;

                var item = vm.RecentGroups.SelectMany(group => group.Items)
                    .FirstOrDefault(entry => entry.IsWordMode == isSelection);
                var viewModel = new PopupWindowViewModel
                {
                    IsSelectionPopup = isSelection,
                    IsWordMode = isSelection,
                    PopupKindTitle = isSelection ? "划词翻译" : "截图翻译",
                    SourceText = isSelection ? "explore" : "The best way to explore a new city is to get a little lost. Take a side street, follow the smell of fresh bread, and see where the morning takes you.",
                    TranslatedText = isSelection ? string.Empty : "想好好逛一座陌生的城市，不妨先迷个路。拐进一条小巷，循着刚出炉的面包香，看看这个清晨会带你去哪里。"
                };
                if (item is not null)
                {
                    viewModel.LanguagePairText = item.LanguagePairDisplay;
                    viewModel.SourceText = item.SourceText;
                    viewModel.TranslatedText = item.TranslatedText;
                }

                var popup = new PopupWindow { DataContext = viewModel };
                viewModel.OpenInMainWindowRequested = () =>
                {
                    if (item is not null)
                    {
                        vm.SelectHistoryItemCommand.Execute(item);
                    }
                    else
                    {
                        vm.NewTranslationCommand.Execute(null);
                        vm.SourceText = viewModel.SourceText;
                    }

                    popup.Close();
                    settings.Close();
                    ActivateMainWindow();
                };
                popup.Show(settings);
            }

            void OpenSettings()
            {
                if (settingsWindow is not null)
                {
                    if (settingsWindow.WindowState == WindowState.Minimized)
                        settingsWindow.WindowState = WindowState.Normal;
                    settingsWindow.Activate();
                    return;
                }

                var viewModel = new SettingsWindowViewModel(services)
                {
                    PreviewScreenshotPopupRequested = () =>
                    {
                        if (services.Screenshot.IsOcrAvailable)
                        {
                            _ = vm.CaptureScreenshotTranslateCommand.ExecuteAsync(null);
                            return;
                        }
                        OpenPopupPreview(isSelection: false);
                    },
                    PreviewSelectionPopupRequested = () => OpenPopupPreview(isSelection: true),
                    CheckForUpdatesRequested = () =>
                        UpdateWindowService.CheckInteractively(services, settingsWindow ?? (Window?)mainWindow)
                };
                settingsWindow = new SettingsWindow { DataContext = viewModel };
                settingsWindow.Closed += (_, _) => settingsWindow = null;
                if (mainWindow is { IsVisible: true })
                {
                    settingsWindow.Show(mainWindow);
                }
                else
                {
                    settingsWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    settingsWindow.Show();
                }
            }

            void OpenHistory()
            {
                if (historyWindow is not null)
                {
                    if (historyWindow.WindowState == WindowState.Minimized)
                        historyWindow.WindowState = WindowState.Normal;
                    historyWindow.Activate();
                    return;
                }

                var viewModel = new HistoryWindowViewModel(services)
                {
                    OpenInMainWindowRequested = item =>
                    {
                        vm.SelectHistoryItemCommand.Execute(item);
                        historyWindow?.Close();
                        ActivateMainWindow();
                    }
                };
                historyWindow = new HistoryWindow { DataContext = viewModel };
                historyWindow.Closed += (_, _) => historyWindow = null;
                if (mainWindow is { IsVisible: true })
                {
                    historyWindow.Show(mainWindow);
                }
                else
                {
                    historyWindow.WindowStartupLocation = WindowStartupLocation.CenterScreen;
                    historyWindow.Show();
                }
            }

            var initialMainWindow = CreateMainWindow();

            if (TryGetFeature(typeof(IActivatableLifetime)) is IActivatableLifetime activatable)
            {
                activatable.Activated += (_, e) =>
                {
                    if (e.Kind == ActivationKind.Reopen)
                        Dispatcher.UIThread.Post(ActivateMainWindow);
                };
            }

            vm.ShowMainWindowRequested = ActivateMainWindow;
            vm.OpenSettingsRequested = OpenSettings;
            vm.OpenHistoryRequested = OpenHistory;
            vm.ShowPopupRequested = ShowLivePopup;
            vm.RequestPermissionGuidanceRequested = ShowPermissionGuidance;
            vm.OpenAboutRequested = () => AboutWindow.ShowSingleton(mainWindow, () => UpdateWindowService.CheckInteractively(services, mainWindow));
            vm.CheckForUpdatesRequested = () => UpdateWindowService.CheckInteractively(services, mainWindow);
            vm.QuitAppRequested = () => desktop.Shutdown();

            initialMainWindow.Opened += (_, _) =>
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(3));
                    await UpdateWindowService.CheckAutomaticallyAsync(services, () => mainWindow);
                });
            };

            SingleInstance?.SetActivateHandler(ActivateMainWindow);

            desktop.Exit += (_, _) =>
            {
                vm.Dispose();
                services.Dispose();
                SingleInstance?.Dispose();
                SingleInstance = null;
            };
        }

        base.OnFrameworkInitializationCompleted();
    }

    private static void AdaptMenuGesturesForNonMac(NativeMenu menu)
    {
        foreach (var item in menu.Items.OfType<NativeMenuItem>())
        {
            if (item.Gesture is { } g && g.KeyModifiers.HasFlag(KeyModifiers.Meta))
            {
                var modifiers = (g.KeyModifiers & ~KeyModifiers.Meta) | KeyModifiers.Control;
                item.Gesture = new KeyGesture(g.Key, modifiers);
            }
            if (item.Menu is not null)
                AdaptMenuGesturesForNonMac(item.Menu);
        }
    }
}
