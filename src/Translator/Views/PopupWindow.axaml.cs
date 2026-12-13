using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Input;
using Translator.Helpers;
using Translator.ViewModels;

namespace Translator.Views;

public partial class PopupWindow : Window
{
    public PopupWindow()
    {
        InitializeComponent();
        MotionPreferences.ApplyToWindow(this);

        if (!MotionPreferences.PreferReducedMotion)
        {
            Opacity = 0;
            Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(120) }];
            Opened += (_, _) => Opacity = 1;
        }

        DataContextChanged += (_, _) =>
        {
            if (DataContext is PopupWindowViewModel viewModel)
                viewModel.CloseRequested ??= Close;
        };
    }

    private void DragTitleBar(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount != 1 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        BeginMoveDrag(e);
        e.Handled = true;
    }
}
