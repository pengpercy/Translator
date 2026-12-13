using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Avalonia.Styling;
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

            var mainWindow = new MainWindow
            {
                DataContext = vm
            };
            desktop.MainWindow = mainWindow;
            MacMenuLocalization.AttachWindowMenu(mainWindow);

            void ActivateMainWindow()
            {
                if (mainWindow.WindowState == WindowState.Minimized)
                    mainWindow.WindowState = WindowState.Normal;
                if (!mainWindow.IsVisible)
                    mainWindow.Show();
                mainWindow.Activate();
            }

            vm.ShowMainWindowRequested = ActivateMainWindow;
            vm.OpenAboutRequested = () => AboutWindow.ShowSingleton(mainWindow, () => UpdateWindowService.CheckInteractively(services, mainWindow));
            vm.CheckForUpdatesRequested = () => UpdateWindowService.CheckInteractively(services, mainWindow);
            vm.QuitAppRequested = () => desktop.Shutdown();

            mainWindow.Opened += (_, _) =>
            {
                _ = Task.Run(async () =>
                {
                    await Task.Delay(TimeSpan.FromSeconds(3));
                    await UpdateWindowService.CheckAutomaticallyAsync(services, mainWindow);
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
}
