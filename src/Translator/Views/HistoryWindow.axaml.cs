using Avalonia.Controls;
using Avalonia.Input;

namespace Translator.Views;

public partial class HistoryWindow : Window
{
    public HistoryWindow()
    {
        InitializeComponent();
        TranslatorWindowChrome.Attach(this);
    }

    private void DragTitleBar(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount != 1 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        BeginMoveDrag(e);
        e.Handled = true;
    }
}
