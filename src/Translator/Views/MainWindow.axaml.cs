using System.ComponentModel;
using System.Runtime.InteropServices;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Controls.Chrome;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Translator.Core.Models;
using Translator.Helpers;
using Translator.Services;
using Translator.ViewModels;

namespace Translator.Views;

public partial class MainWindow : Window
{
    private SettingsWindow? _settingsWindow;
    private HistoryWindow? _historyWindow;
    private MainWindowViewModel? _observedVm;
    private bool _isResizingSidebar;
    private double _sidebarResizeStartX;
    private double _sidebarResizeStartWidth;
    private bool _modePillInitialized;
    private bool _sidebarPillInitialized;

    public MainWindow()
    {
        InitializeComponent();
        TranslatorWindowChrome.Attach(this);
        var modifier = OperatingSystem.IsMacOS() ? KeyModifiers.Meta : KeyModifiers.Control;
        DataContextChanged += (_, _) =>
        {
            KeyBindings.Clear();
            if (_observedVm is not null)
                _observedVm.PropertyChanged -= OnVmPropertyChanged;
            _observedVm = DataContext as MainWindowViewModel;
            if (_observedVm is not { } viewModel)
                return;

            if (viewModel.Services?.Settings is { } saved)
            {
                if (saved.WindowWidth >= MinWidth && saved.WindowWidth <= 3840)
                    Width = saved.WindowWidth;
                if (saved.WindowHeight >= MinHeight && saved.WindowHeight <= 2160)
                    Height = saved.WindowHeight;
            }

            viewModel.PropertyChanged += OnVmPropertyChanged;
            viewModel.OpenSettingsRequested ??= OpenSettings;
            viewModel.OpenHistoryRequested ??= OpenHistory;
            viewModel.ShowPopupRequested ??= ShowLivePopup;
            viewModel.RequestPermissionGuidanceRequested ??= ShowPermissionGuidance;
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.Enter, modifier), Command = viewModel.TranslateCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.OemComma, modifier), Command = viewModel.OpenSettingsCommand });
            KeyBindings.Add(new KeyBinding { Gesture = new KeyGesture(Key.S, KeyModifiers.Control | KeyModifiers.Alt), Command = viewModel.CaptureScreenshotTranslateCommand });

            Dispatcher.UIThread.Post(() =>
            {
                UpdateModeSegmentPill(animate: false);
                UpdateSidebarSelectionPill(animate: false);
            }, DispatcherPriority.Loaded);
        };

        Opened += (_, _) =>
        {
            UpdateModeSegmentPill(animate: false);
            UpdateSidebarSelectionPill(animate: false);
        };

        Closing += (_, _) =>
        {
            if (WindowState == WindowState.Normal && DataContext is MainWindowViewModel { Services: { } svc } &&
                Width >= MinWidth && Height >= MinHeight)
            {
                svc.Settings.WindowWidth = Math.Round(Width);
                svc.Settings.WindowHeight = Math.Round(Height);
                svc.SaveSettings();
            }
        };
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(MainWindowViewModel.SelectedMode))
        {
            UpdateModeSegmentPill(animate: !MotionPreferences.PreferReducedMotion);
        }
        else if (e.PropertyName == nameof(MainWindowViewModel.SelectedHistoryItem))
        {
            Dispatcher.UIThread.Post(() =>
            {
                UpdateSidebarSelectionPill(animate: !MotionPreferences.PreferReducedMotion);
                PlayWorkspaceSlideIn();
            }, DispatcherPriority.Loaded);
        }
    }

    private void UpdateModeSegmentPill(bool animate)
    {
        if (_observedVm is null) return;
        Button target = _observedVm.SelectedMode switch
        {
            TranslateMode.Polishing => ModeBtnPolishing,
            TranslateMode.Summarize => ModeBtnSummarize,
            TranslateMode.Analyze => ModeBtnAnalyze,
            TranslateMode.ExplainCode => ModeBtnExplainCode,
            _ => ModeBtnTranslate
        };

        if (target.Bounds.Width <= 0)
            return;

        var offset = target.TranslatePoint(new Point(0, 0), ModeSegmentHost);
        if (offset is null)
            return;

        if (!animate || !_modePillInitialized)
        {
            ModeSegmentPill.Transitions = null;
            if (ModeSegmentPill.RenderTransform is TranslateTransform t0)
                t0.Transitions = null;
        }
        else
        {
            var easing = new CubicEaseOut();
            ModeSegmentPill.Transitions = [new DoubleTransition { Property = WidthProperty, Duration = TimeSpan.FromMilliseconds(185), Easing = easing }];
            if (ModeSegmentPill.RenderTransform is TranslateTransform t1)
                t1.Transitions = [new DoubleTransition { Property = TranslateTransform.XProperty, Duration = TimeSpan.FromMilliseconds(185), Easing = easing }];
        }

        ModeSegmentPill.Width = target.Bounds.Width;
        if (ModeSegmentPill.RenderTransform is TranslateTransform transform)
            transform.X = offset.Value.X;

        _modePillInitialized = true;
    }

    private void UpdateSidebarSelectionPill(bool animate)
    {
        if (_observedVm?.SelectedHistoryItem is not { } selected)
        {
            SidebarSelectionPill.Opacity = 0;
            return;
        }

        Button? target = null;
        foreach (var btn in RecentGroupsControl.GetVisualDescendants().OfType<Button>())
        {
            if (btn.Classes.Contains("recent") && ReferenceEquals(btn.DataContext, selected))
            {
                target = btn;
                break;
            }
        }

        if (target is null)
        {
            SidebarSelectionPill.Opacity = 0;
            return;
        }

        var offset = target.TranslatePoint(new Point(0, 0), RecentListHost);
        if (offset is null)
            return;

        if (!animate || !_sidebarPillInitialized)
        {
            SidebarSelectionPill.Transitions = null;
            if (SidebarSelectionPill.RenderTransform is TranslateTransform t0)
                t0.Transitions = null;
        }
        else
        {
            var easing = new CubicEaseOut();
            SidebarSelectionPill.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(140) }];
            if (SidebarSelectionPill.RenderTransform is TranslateTransform t1)
                t1.Transitions = [new DoubleTransition { Property = TranslateTransform.YProperty, Duration = TimeSpan.FromMilliseconds(185), Easing = easing }];
        }

        if (SidebarSelectionPill.RenderTransform is TranslateTransform transform)
            transform.Y = offset.Value.Y;
        SidebarSelectionPill.Height = target.Bounds.Height > 0 ? target.Bounds.Height : 55;
        SidebarSelectionPill.Opacity = 1;
        _sidebarPillInitialized = true;
    }

    private void PlayWorkspaceSlideIn()
    {
        if (MotionPreferences.PreferReducedMotion)
            return;

        if (WorkspaceHost.RenderTransform is not TranslateTransform transform)
            return;

        transform.Transitions = null;
        WorkspaceHost.Transitions = null;
        transform.Y = 8;
        WorkspaceHost.Opacity = 0.45;

        Dispatcher.UIThread.Post(() =>
        {
            var easing = new CubicEaseOut();
            transform.Transitions = [new DoubleTransition { Property = TranslateTransform.YProperty, Duration = TimeSpan.FromMilliseconds(185), Easing = easing }];
            WorkspaceHost.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(160) }];
            transform.Y = 0;
            WorkspaceHost.Opacity = 1;
        }, DispatcherPriority.Render);
    }

    private void ShowLivePopup(PopupWindowViewModel popupVm)
    {
        var popup = new PopupWindow { DataContext = popupVm };
        popup.Show();
    }

    private void ShowPermissionGuidance(Services.MacPermissionKind kind)
    {
        var dialog = new PermissionDialog(kind);
        var owner = _settingsWindow ?? (Window)this;
        dialog.Show(owner);
    }

    private void OpenSettings()
    {
        if (_settingsWindow is not null)
        {
            _settingsWindow.Activate();
            return;
        }

        var services = (DataContext as MainWindowViewModel)?.Services;
        var viewModel = new SettingsWindowViewModel(services)
        {
            PreviewScreenshotPopupRequested = () =>
            {
                if (DataContext is MainWindowViewModel main && main.Services?.Screenshot.IsOcrAvailable == true)
                {
                    _ = main.CaptureScreenshotTranslateCommand.ExecuteAsync(null);
                    return;
                }
                OpenPopupPreview(isSelection: false);
            },
            PreviewSelectionPopupRequested = () => OpenPopupPreview(isSelection: true),
            CheckForUpdatesRequested = () =>
            {
                if (services is not null)
                    UpdateWindowService.CheckInteractively(services, _settingsWindow ?? (Window)this);
            }
        };
        _settingsWindow = new SettingsWindow { DataContext = viewModel };
        _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        _settingsWindow.Show(this);
    }

    private void OpenHistory()
    {
        if (_historyWindow is not null)
        {
            _historyWindow.Activate();
            return;
        }

        var services = (DataContext as MainWindowViewModel)?.Services;
        var viewModel = new HistoryWindowViewModel(services)
        {
            OpenInMainWindowRequested = item =>
            {
                if (DataContext is MainWindowViewModel main)
                    main.SelectHistoryItemCommand.Execute(item);
                _historyWindow?.Close();
                Activate();
            }
        };

        _historyWindow = new HistoryWindow { DataContext = viewModel };
        _historyWindow.Closed += (_, _) => _historyWindow = null;
        _historyWindow.Show(this);
    }

    private void OpenPopupPreview(bool isSelection)
    {
        if (_settingsWindow is not { } settings || DataContext is not MainWindowViewModel main)
            return;

        var item = main.RecentGroups.SelectMany(group => group.Items)
            .FirstOrDefault(item => item.IsWordMode == isSelection);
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
                main.SelectHistoryItemCommand.Execute(item);
            }
            else
            {
                main.NewTranslationCommand.Execute(null);
                main.SourceText = viewModel.SourceText;
            }

            popup.Close();
            settings.Close();
            Activate();
        };
        popup.Show(settings);
    }

    private void SelectModel(object? sender, SelectionChangedEventArgs e)
    {
        if (DataContext is MainWindowViewModel main && e.AddedItems is [string model] && model != main.CurrentModelName)
            main.SelectModelCommand.Execute(model);
    }

    private void DragTitleBar(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount != 1 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        BeginMoveDrag(e);
        e.Handled = true;
    }

    private void OnSourceLangFlyoutOpened(object? sender, EventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.SourceLanguageSearch = string.Empty;
        Dispatcher.UIThread.Post(() => SourceLangSearchBox.Focus(), DispatcherPriority.Input);
    }

    private void OnTargetLangFlyoutOpened(object? sender, EventArgs e)
    {
        if (DataContext is MainWindowViewModel vm)
            vm.TargetLanguageSearch = string.Empty;
        Dispatcher.UIThread.Post(() => TargetLangSearchBox.Focus(), DispatcherPriority.Input);
    }

    private void OnSourceLangItemClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        SourceLangButton.Flyout?.Hide();

    private void OnTargetLangItemClicked(object? sender, Avalonia.Interactivity.RoutedEventArgs e) =>
        TargetLangButton.Flyout?.Hide();

    private void StartSidebarResize(object? sender, PointerPressedEventArgs e)
    {
        if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || DataContext is not MainWindowViewModel vm)
            return;

        _isResizingSidebar = true;
        _sidebarResizeStartX = e.GetPosition(this).X;
        _sidebarResizeStartWidth = vm.SidebarWidth;
        SidebarHost.Classes.Add("dragging");
        SidebarSplitter.Classes.Add("dragging");
        e.Pointer.Capture(SidebarSplitter);
        e.Handled = true;
    }

    private void MoveSidebarResize(object? sender, PointerEventArgs e)
    {
        if (!_isResizingSidebar || DataContext is not MainWindowViewModel vm)
            return;

        var delta = e.GetPosition(this).X - _sidebarResizeStartX;
        vm.SidebarWidth = Math.Clamp(_sidebarResizeStartWidth + delta, 180, 420);
        e.Handled = true;
    }

    private void EndSidebarResize(object? sender, PointerReleasedEventArgs e)
    {
        if (!_isResizingSidebar)
            return;

        _isResizingSidebar = false;
        SidebarHost.Classes.Remove("dragging");
        SidebarSplitter.Classes.Remove("dragging");
        e.Pointer.Capture(null);
        if (DataContext is MainWindowViewModel vm)
            vm.SaveSidebarWidth();
        e.Handled = true;
    }
}

internal static class TranslatorWindowChrome
{
    private const string ObjectiveCLibrary = "/usr/lib/libobjc.A.dylib";
    private static bool _windowsCaptionHandlerAttached;

    public static void Attach(Window window)
    {
        Helpers.MotionPreferences.ApplyToWindow(window);
        if (OperatingSystem.IsWindows() && !_windowsCaptionHandlerAttached)
        {
            _windowsCaptionHandlerAttached = true;
            Control.LoadedEvent.AddClassHandler<StackPanel>((panel, _) =>
            {
                if (panel.Name != "PART_OverlayPanel" || panel.TemplatedParent is not WindowDrawnDecorations)
                    return;

                panel.Spacing = 0;
                panel.Margin = default;
                if (panel.GetVisualParent() is Control { Name: "PART_OverlayWrapper" } wrapper)
                    wrapper.Margin = default;
            });
        }

        if (!OperatingSystem.IsMacOS())
            return;

        void CenterTrafficLights()
        {
            if (window.WindowState != WindowState.FullScreen &&
                window.TryGetPlatformHandle() is { HandleDescriptor: "NSWindow", Handle: var handle } && handle != 0)
                CenterMacCaption(handle, window.ExtendClientAreaTitleBarHeightHint);
        }

        window.Opened += (_, _) => CenterTrafficLights();
        window.Activated += (_, _) => CenterTrafficLights();
        window.Resized += (_, _) => CenterTrafficLights();
        window.ScalingChanged += (_, _) => CenterTrafficLights();
        window.PropertyChanged += (_, e) =>
        {
            if (e.Property == Window.WindowStateProperty)
                Dispatcher.UIThread.Post(CenterTrafficLights, DispatcherPriority.Background);
        };
        window.ActualThemeVariantChanged += (_, _) =>
            Dispatcher.UIThread.Post(CenterTrafficLights, DispatcherPriority.Background);
    }

    private static void CenterMacCaption(nint window, double height)
    {
        var standardButton = Selector("standardWindowButton:");
        var close = GetWindowButton(window, standardButton, 0);
        var minimize = GetWindowButton(window, standardButton, 1);
        var zoom = GetWindowButton(window, standardButton, 2);
        if (close == 0 || minimize == 0 || zoom == 0)
            return;

        var superview = Selector("superview");
        var titleBar = Send(close, superview);
        var container = Send(titleBar, superview);
        var frameView = Send(container, superview);
        if (frameView == 0 || !IsKindOfClass(titleBar, Selector("isKindOfClass:"), GetClass("NSTitlebarView")) ||
            !IsKindOfClass(container, Selector("isKindOfClass:"), GetClass("NSTitlebarContainerView")))
            return;

        var frameSelector = Selector("frame");
        var windowFrame = ReadFrame(frameView, frameSelector);
        var titleBarFrame = ReadFrame(titleBar, frameSelector);
        var closeFrame = ReadFrame(close, frameSelector);
        var minimizeFrame = ReadFrame(minimize, frameSelector);
        var zoomFrame = ReadFrame(zoom, frameSelector);
        var spacing = minimizeFrame.X - closeFrame.X;
        if (titleBarFrame.Height <= 0 || closeFrame.Height <= 0 || spacing <= 0 || height <= titleBarFrame.Height)
            return;

        // Extend the container downward while preserving the highlight at its top edge.
        var containerHeight = (height + titleBarFrame.Height) / 2;
        var setFrame = Selector("setFrame:");
        SetFrame(container, setFrame, new NativeRect(0, windowFrame.Height - containerHeight, windowFrame.Width, containerHeight));
        SetFrame(titleBar, setFrame, new NativeRect(0, 0, windowFrame.Width, titleBarFrame.Height));

        var left = (height - closeFrame.Height) / 2;
        var setOrigin = Selector("setFrameOrigin:");
        SetOrigin(close, setOrigin, new NativePoint(left, closeFrame.Y));
        SetOrigin(minimize, setOrigin, new NativePoint(left + spacing, minimizeFrame.Y));
        SetOrigin(zoom, setOrigin, new NativePoint(left + 2 * spacing, zoomFrame.Y));
    }

    private static NativeRect ReadFrame(nint view, nint selector)
    {
        if (RuntimeInformation.ProcessArchitecture != Architecture.X64)
            return GetFrame(view, selector);

        GetIntelFrame(out var frame, view, selector);
        return frame;
    }

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativeRect(double X, double Y, double Width, double Height);

    [StructLayout(LayoutKind.Sequential)]
    private readonly record struct NativePoint(double X, double Y);

    [DllImport(ObjectiveCLibrary, EntryPoint = "sel_registerName")]
    private static extern nint Selector(string name);

    [DllImport(ObjectiveCLibrary, EntryPoint = "objc_getClass")]
    private static extern nint GetClass(string name);

    [DllImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static extern nint Send(nint receiver, nint selector);

    [DllImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static extern nint GetWindowButton(nint receiver, nint selector, nint button);

    [DllImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    [return: MarshalAs(UnmanagedType.I1)]
    private static extern bool IsKindOfClass(nint receiver, nint selector, nint type);

    [DllImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static extern NativeRect GetFrame(nint receiver, nint selector);

    [DllImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend_stret")]
    private static extern void GetIntelFrame(out NativeRect result, nint receiver, nint selector);

    [DllImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static extern void SetFrame(nint receiver, nint selector, NativeRect frame);

    [DllImport(ObjectiveCLibrary, EntryPoint = "objc_msgSend")]
    private static extern void SetOrigin(nint receiver, nint selector, NativePoint point);
}
