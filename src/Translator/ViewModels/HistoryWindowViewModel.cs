using System.Collections.ObjectModel;
using Avalonia.Threading;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Translator.Helpers;
using Translator.Services;

namespace Translator.ViewModels;

public sealed partial class HistoryWindowViewModel : ObservableObject
{
    private readonly AppServices? _services;

    public bool IsMacOS => OperatingSystem.IsMacOS();
    public bool IsWindows => OperatingSystem.IsWindows();
    public bool IsLinux => OperatingSystem.IsLinux();
    public bool ButtonsOnLeft => DesktopWindowChrome.ButtonsOnLeft;
    public double LeftCaptionInset => DesktopWindowChrome.LeftCaptionInset;

    [ObservableProperty] private string _searchText = string.Empty;
    [ObservableProperty] private bool _favoritesOnly;
    [ObservableProperty] private string _totalCountText = "0 条";
    [ObservableProperty] private HistoryItemViewModel? _selectedItem;
    [ObservableProperty] private bool _isSelectionMode;
    [ObservableProperty] private int _selectedCount;

    [ObservableProperty] private bool _isSpeakingSource;
    [ObservableProperty] private bool _isSpeakingTarget;
    [ObservableProperty] private double _audioProgress;
    [ObservableProperty] private string _audioStatusText = string.Empty;

    public bool HasSelectedItem => SelectedItem is not null;
    public bool ShowWordDetail => SelectedItem is { IsWordMode: true, WordEntry: not null };
    public bool ShowSentenceDetail => SelectedItem is not null && !ShowWordDetail;

    public ObservableCollection<HistoryGroupViewModel> Groups { get; } = [];

    public Action<HistoryItemViewModel>? OpenInMainWindowRequested { get; set; }

    public HistoryWindowViewModel() : this(null)
    {
    }

    public HistoryWindowViewModel(AppServices? services)
    {
        _services = services;
        if (_services is not null)
        {
            _ = ReloadAsync();
        }
    }

    public async Task ReloadAsync()
    {
        if (_services is null) return;
        var records = await _services.History.QueryAsync(search: SearchText, favoritesOnly: FavoritesOnly, limit: 500);
        var grouped = MainWindowViewModel.BuildGroupedItems(records);

        await Dispatcher.UIThread.InvokeAsync(() =>
        {
            var prevId = SelectedItem?.Id;
            Groups.Clear();
            foreach (var g in grouped)
                Groups.Add(g);

            TotalCountText = $"{records.Count} 条";
            SelectedCount = 0;

            var flat = Groups.SelectMany(g => g.Items).ToList();
            SelectedItem = (prevId is { } id ? flat.FirstOrDefault(i => i.Id == id) : null) ?? flat.FirstOrDefault();
        });
    }

    partial void OnSearchTextChanged(string value)
    {
        if (_services is not null)
            _ = ReloadAsync();
    }

    partial void OnFavoritesOnlyChanged(bool value)
    {
        if (_services is not null)
            _ = ReloadAsync();
    }

    partial void OnSelectedItemChanged(HistoryItemViewModel? value)
    {
        StopAudio();
        OnPropertyChanged(nameof(HasSelectedItem));
        OnPropertyChanged(nameof(ShowWordDetail));
        OnPropertyChanged(nameof(ShowSentenceDetail));
    }

    [RelayCommand]
    private void SetFilterAll() => FavoritesOnly = false;

    [RelayCommand]
    private void SetFilterFavorites() => FavoritesOnly = true;

    [RelayCommand]
    private void ToggleSelectionMode()
    {
        IsSelectionMode = !IsSelectionMode;
        if (!IsSelectionMode)
        {
            foreach (var item in Groups.SelectMany(g => g.Items))
                item.IsSelected = false;
            SelectedCount = 0;
        }
    }

    [RelayCommand]
    private void SelectItem(HistoryItemViewModel? item)
    {
        if (item is null) return;
        if (IsSelectionMode)
        {
            item.IsSelected = !item.IsSelected;
            SelectedCount = Groups.SelectMany(g => g.Items).Count(i => i.IsSelected);
            return;
        }
        SelectedItem = item;
    }

    [RelayCommand]
    private async Task ExportAsync()
    {
        if (_services is null) return;
        await _services.ExportHistoryWithDialogAsync();
    }

    [RelayCommand]
    private async Task DeleteSelectedAsync()
    {
        if (_services is null) return;
        var ids = Groups.SelectMany(g => g.Items).Where(i => i.IsSelected).Select(i => i.Id).ToList();
        if (ids.Count == 0) return;

        await _services.History.DeleteManyAsync(ids);
        IsSelectionMode = false;
        SelectedCount = 0;
        _services.NotifyHistoryChanged();
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task DeleteCurrentAsync()
    {
        if (_services is null || SelectedItem is null) return;
        await _services.History.DeleteAsync(SelectedItem.Id);
        _services.NotifyHistoryChanged();
        await ReloadAsync();
    }

    [RelayCommand]
    private async Task ToggleFavoriteAsync()
    {
        if (SelectedItem is null) return;
        await ToggleItemFavoriteAsync(SelectedItem);
    }

    [RelayCommand]
    private async Task ToggleItemFavoriteAsync(HistoryItemViewModel? item)
    {
        if (item is null) return;
        item.IsFavorite = !item.IsFavorite;
        if (_services is not null)
        {
            await _services.History.UpdateFavoriteAsync(item.Id, item.IsFavorite);
            _services.NotifyHistoryChanged();
        }
    }

    [RelayCommand]
    private void OpenInMainWindow()
    {
        if (SelectedItem is not null)
            OpenInMainWindowRequested?.Invoke(SelectedItem);
    }

    [RelayCommand]
    private async Task SpeakSourceAsync()
    {
        if (_services is null || SelectedItem is null) return;
        if (IsSpeakingSource)
        {
            StopAudio();
            return;
        }

        StopAudio();
        IsSpeakingSource = true;
        AudioStatusText = "正在朗读原文";
        await _services.Speech.SpeakAsync(
            SelectedItem.SourceText,
            SelectedItem.DetectedLangCode,
            p => Dispatcher.UIThread.Post(() => AudioProgress = p));

        IsSpeakingSource = false;
        AudioProgress = 0;
        AudioStatusText = string.Empty;
    }

    [RelayCommand]
    private async Task SpeakTargetAsync()
    {
        if (_services is null || SelectedItem is null) return;
        if (IsSpeakingTarget)
        {
            StopAudio();
            return;
        }

        StopAudio();
        IsSpeakingTarget = true;
        AudioStatusText = SelectedItem.IsWordMode ? "正在朗读释义" : "正在朗读译文";
        var textToSpeak = SelectedItem.IsWordMode && SelectedItem.WordEntry is { Senses.Count: > 0 } entry
            ? string.Join("；", entry.Senses.Select(s => s.Meaning))
            : SelectedItem.TranslatedText;
        await _services.Speech.SpeakAsync(
            textToSpeak,
            SelectedItem.TargetLangCode,
            p => Dispatcher.UIThread.Post(() => AudioProgress = p));

        IsSpeakingTarget = false;
        AudioProgress = 0;
        AudioStatusText = string.Empty;
    }

    [RelayCommand]
    private async Task SpeakExampleAsync(string? sentence)
    {
        if (_services is null || SelectedItem is null || string.IsNullOrWhiteSpace(sentence)) return;
        StopAudio();
        await _services.Speech.SpeakAsync(sentence, SelectedItem.DetectedLangCode);
    }

    [RelayCommand]
    private void StopAudio()
    {
        _services?.Speech.Stop();
        IsSpeakingSource = false;
        IsSpeakingTarget = false;
        AudioProgress = 0;
        AudioStatusText = string.Empty;
    }

    [RelayCommand]
    private Task CopySourceAsync() => AppServices.CopyTextAsync(SelectedItem?.SourceText);

    [RelayCommand]
    private Task CopyTargetAsync() => AppServices.CopyTextAsync(SelectedItem?.TranslatedText);
}
