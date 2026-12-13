using System.ComponentModel;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Translator.Helpers;
using Translator.ViewModels;

namespace Translator.Views;

public partial class SettingsWindow : Window
{
    private SettingsWindowViewModel? _observedVm;

    public SettingsWindow()
    {
        InitializeComponent();
        TranslatorWindowChrome.Attach(this);
        ScreenshotShortcutField.AddHandler(KeyDownEvent, RecordShortcut, RoutingStrategies.Tunnel);
        SelectionShortcutField.AddHandler(KeyDownEvent, RecordShortcut, RoutingStrategies.Tunnel);

        if (!MotionPreferences.PreferReducedMotion)
        {
            TabContentHost.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(120) }];
        }

        DataContextChanged += (_, _) =>
        {
            if (_observedVm is not null)
                _observedVm.PropertyChanged -= OnVmPropertyChanged;
            _observedVm = DataContext as SettingsWindowViewModel;
            if (_observedVm is not null)
                _observedVm.PropertyChanged += OnVmPropertyChanged;
        };
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SettingsWindowViewModel.SelectedTabIndex) || MotionPreferences.PreferReducedMotion)
            return;

        TabContentHost.Opacity = 0.25;
        Dispatcher.UIThread.Post(() => TabContentHost.Opacity = 1, DispatcherPriority.Render);
    }

    private void DragTitleBar(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount != 1 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        BeginMoveDrag(e);
        e.Handled = true;
    }

    private void RecordShortcut(object? sender, KeyEventArgs e)
    {
        if (sender is not TextBox field || e.KeyModifiers == KeyModifiers.None ||
            e.Key is Key.None or Key.Tab or Key.LeftCtrl or Key.RightCtrl or Key.LeftShift or Key.RightShift or
                Key.LeftAlt or Key.RightAlt or Key.LWin or Key.RWin)
            return;

        var modifiers = new List<string>(4);
        var isMacOS = OperatingSystem.IsMacOS();
        if (e.KeyModifiers.HasFlag(KeyModifiers.Control)) modifiers.Add(isMacOS ? "⌃" : "Ctrl");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Alt)) modifiers.Add(isMacOS ? "⌥" : "Alt");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Shift)) modifiers.Add(isMacOS ? "⇧" : "Shift");
        if (e.KeyModifiers.HasFlag(KeyModifiers.Meta)) modifiers.Add(isMacOS ? "⌘" : "Super");
        modifiers.Add(e.Key.ToString());
        field.SetCurrentValue(TextBox.TextProperty, string.Join(isMacOS ? " " : " + ", modifiers));
        e.Handled = true;
    }
}
