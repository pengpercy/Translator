using System.ComponentModel;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Media;
using Avalonia.Threading;
using Translator.Helpers;
using Translator.ViewModels;

namespace Translator.Views;

public partial class SettingsWindow : Window
{
    private SettingsWindowViewModel? _observedVm;
    private int _lastTabIndex;

    public SettingsWindow()
    {
        InitializeComponent();
        TranslatorWindowChrome.Attach(this);
        ScreenshotShortcutField.AddHandler(KeyDownEvent, RecordShortcut, RoutingStrategies.Tunnel);
        SelectionShortcutField.AddHandler(KeyDownEvent, RecordShortcut, RoutingStrategies.Tunnel);

        if (!MotionPreferences.PreferReducedMotion && SettingsTabPill.RenderTransform is TranslateTransform pillTransform)
        {
            pillTransform.Transitions = [new DoubleTransition { Property = TranslateTransform.XProperty, Duration = TimeSpan.FromMilliseconds(185), Easing = new CubicEaseOut() }];
        }

        DataContextChanged += (_, _) =>
        {
            if (_observedVm is not null)
                _observedVm.PropertyChanged -= OnVmPropertyChanged;
            _observedVm = DataContext as SettingsWindowViewModel;
            if (_observedVm is not null)
            {
                _observedVm.PropertyChanged += OnVmPropertyChanged;
                _lastTabIndex = _observedVm.SelectedTabIndex;
                UpdateTabPill(_lastTabIndex);
            }
        };
    }

    private void UpdateTabPill(int index)
    {
        if (SettingsTabPill.RenderTransform is TranslateTransform transform)
            transform.X = index * 73.0; // 68px width + 5px spacing
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(SettingsWindowViewModel.SelectedTabIndex) || _observedVm is null)
            return;

        var newIndex = _observedVm.SelectedTabIndex;
        var direction = newIndex >= _lastTabIndex ? 1 : -1;
        _lastTabIndex = newIndex;

        UpdateTabPill(newIndex);

        if (MotionPreferences.PreferReducedMotion)
            return;

        if (TabContentHost.RenderTransform is not TranslateTransform contentTransform)
            return;

        contentTransform.Transitions = null;
        TabContentHost.Transitions = null;
        contentTransform.X = direction * 14;
        TabContentHost.Opacity = 0.25;

        Dispatcher.UIThread.Post(() =>
        {
            var easing = new CubicEaseOut();
            contentTransform.Transitions = [new DoubleTransition { Property = TranslateTransform.XProperty, Duration = TimeSpan.FromMilliseconds(165), Easing = easing }];
            TabContentHost.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(140) }];
            contentTransform.X = 0;
            TabContentHost.Opacity = 1;
        }, DispatcherPriority.Render);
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
