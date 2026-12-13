using System.ComponentModel;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Translator.Helpers;
using Translator.ViewModels;

namespace Translator.Views;

public partial class HistoryWindow : Window
{
    private HistoryWindowViewModel? _observedVm;
    private bool _filterPillInitialized;
    private bool _selectionPillInitialized;

    public HistoryWindow()
    {
        InitializeComponent();
        TranslatorWindowChrome.Attach(this);

        DataContextChanged += (_, _) =>
        {
            if (_observedVm is not null)
                _observedVm.PropertyChanged -= OnVmPropertyChanged;
            _observedVm = DataContext as HistoryWindowViewModel;
            if (_observedVm is not null)
            {
                _observedVm.PropertyChanged += OnVmPropertyChanged;
                Dispatcher.UIThread.Post(() =>
                {
                    UpdateFilterPill(animate: false);
                    UpdateSelectionPill(animate: false);
                }, DispatcherPriority.Loaded);
            }
        };

        Opened += (_, _) =>
        {
            UpdateFilterPill(animate: false);
            UpdateSelectionPill(animate: false);
        };

        FilterSegmentHost.SizeChanged += (_, _) => UpdateFilterPill(animate: false);
    }

    private void OnVmPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(HistoryWindowViewModel.FavoritesOnly))
        {
            UpdateFilterPill(animate: !MotionPreferences.PreferReducedMotion);
            Dispatcher.UIThread.Post(() => UpdateSelectionPill(animate: !MotionPreferences.PreferReducedMotion), DispatcherPriority.Loaded);
        }
        else if (e.PropertyName == nameof(HistoryWindowViewModel.SelectedItem))
        {
            Dispatcher.UIThread.Post(() =>
            {
                UpdateSelectionPill(animate: !MotionPreferences.PreferReducedMotion);
                PlayDetailSlideIn();
            }, DispatcherPriority.Loaded);
        }
    }

    private void UpdateFilterPill(bool animate)
    {
        if (_observedVm is null) return;
        var target = _observedVm.FavoritesOnly ? FilterBtnFav : FilterBtnAll;
        if (target.Bounds.Width <= 0) return;

        var offset = target.TranslatePoint(new Point(0, 0), FilterSegmentHost);
        if (offset is null) return;

        if (!animate || !_filterPillInitialized)
        {
            FilterSegmentPill.Transitions = null;
            if (FilterSegmentPill.RenderTransform is TranslateTransform t0)
                t0.Transitions = null;
        }
        else
        {
            var easing = new CubicEaseOut();
            FilterSegmentPill.Transitions = [new DoubleTransition { Property = WidthProperty, Duration = TimeSpan.FromMilliseconds(185), Easing = easing }];
            if (FilterSegmentPill.RenderTransform is TranslateTransform t1)
                t1.Transitions = [new DoubleTransition { Property = TranslateTransform.XProperty, Duration = TimeSpan.FromMilliseconds(185), Easing = easing }];
        }

        FilterSegmentPill.Width = target.Bounds.Width;
        if (FilterSegmentPill.RenderTransform is TranslateTransform transform)
            transform.X = offset.Value.X;
        _filterPillInitialized = true;
    }

    private void UpdateSelectionPill(bool animate)
    {
        if (_observedVm?.SelectedItem is not { } selected)
        {
            HistorySelectionPill.Opacity = 0;
            return;
        }

        Button? target = null;
        foreach (var btn in HistoryGroupsControl.GetVisualDescendants().OfType<Button>())
        {
            if (btn.Classes.Contains("recent") && btn.IsEffectivelyVisible && ReferenceEquals(btn.DataContext, selected))
            {
                target = btn;
                break;
            }
        }

        if (target is null)
        {
            HistorySelectionPill.Opacity = 0;
            return;
        }

        var offset = target.TranslatePoint(new Point(0, 0), HistoryListHost);
        if (offset is null) return;

        if (!animate || !_selectionPillInitialized)
        {
            HistorySelectionPill.Transitions = null;
            if (HistorySelectionPill.RenderTransform is TranslateTransform t0)
                t0.Transitions = null;
        }
        else
        {
            var easing = new CubicEaseOut();
            HistorySelectionPill.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(140) }];
            if (HistorySelectionPill.RenderTransform is TranslateTransform t1)
                t1.Transitions = [new DoubleTransition { Property = TranslateTransform.YProperty, Duration = TimeSpan.FromMilliseconds(185), Easing = easing }];
        }

        if (HistorySelectionPill.RenderTransform is TranslateTransform transform)
            transform.Y = offset.Value.Y;
        HistorySelectionPill.Height = target.Bounds.Height > 0 ? target.Bounds.Height : 55;
        HistorySelectionPill.Opacity = 1;
        _selectionPillInitialized = true;
    }

    private void PlayDetailSlideIn()
    {
        if (MotionPreferences.PreferReducedMotion) return;
        if (DetailHost.RenderTransform is not TranslateTransform transform) return;

        transform.Transitions = null;
        DetailHost.Transitions = null;
        transform.Y = 8;
        DetailHost.Opacity = 0.45;

        Dispatcher.UIThread.Post(() =>
        {
            var easing = new CubicEaseOut();
            transform.Transitions = [new DoubleTransition { Property = TranslateTransform.YProperty, Duration = TimeSpan.FromMilliseconds(185), Easing = easing }];
            DetailHost.Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(160) }];
            transform.Y = 0;
            DetailHost.Opacity = 1;
        }, DispatcherPriority.Render);
    }

    private void DragTitleBar(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount != 1 || !e.GetCurrentPoint(this).Properties.IsLeftButtonPressed)
            return;

        BeginMoveDrag(e);
        e.Handled = true;
    }
}
