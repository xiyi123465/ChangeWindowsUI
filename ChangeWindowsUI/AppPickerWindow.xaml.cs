using ChangeWindowsUI.ViewModels;
using ChangeWindowsUI.Services;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace ChangeWindowsUI;

internal sealed partial class AppPickerWindow : Window
{
    private readonly DockViewModel _viewModel;
    private readonly AppIconLoader _iconLoader = new();
    private readonly Microsoft.UI.Dispatching.DispatcherQueueTimer _searchTimer;
    private CancellationTokenSource? _searchCancellation;
    private AppPickerItemViewModel? _selectedItem;
    private int _resultCount;

    internal AppPickerWindow(DockViewModel viewModel)
    {
        _viewModel = viewModel;
        InitializeComponent();

        _searchTimer = DispatcherQueue.CreateTimer();
        _searchTimer.Interval = TimeSpan.FromMilliseconds(250);
        _searchTimer.IsRepeating = false;
        _searchTimer.Tick += async (_, _) => await RefreshResultsAsync(SearchBox.Text);

        PickerRoot.Loaded += OnRootLoaded;
        Closed += (_, _) =>
        {
            _searchTimer.Stop();
            _searchCancellation?.Cancel();
        };
    }

    private async void OnRootLoaded(object sender, RoutedEventArgs eventArgs)
    {
        var scale = PickerRoot.XamlRoot.RasterizationScale;
        var displayArea = DisplayArea.Primary;
        var width = Math.Min((int)(720 * scale), displayArea.WorkArea.Width - 32);
        var height = Math.Min((int)(680 * scale), displayArea.WorkArea.Height - 32);
        AppWindow.Resize(new Windows.Graphics.SizeInt32(width, height));
        AppWindow.Move(new Windows.Graphics.PointInt32(
            displayArea.WorkArea.X + (displayArea.WorkArea.Width - width) / 2,
            displayArea.WorkArea.Y + (displayArea.WorkArea.Height - height) / 2));

        SearchBox.Focus(FocusState.Programmatic);
        await RefreshResultsAsync(string.Empty);
    }

    private void OnSearchTextChanged(AutoSuggestBox sender, AutoSuggestBoxTextChangedEventArgs args)
    {
        if (args.Reason != AutoSuggestionBoxTextChangeReason.UserInput)
        {
            return;
        }

        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private async Task RefreshResultsAsync(string query)
    {
        _searchCancellation?.Cancel();
        _searchCancellation?.Dispose();
        _searchCancellation = new CancellationTokenSource();
        var cancellation = _searchCancellation;

        LoadingRing.IsActive = true;
        StatusText.Text = "正在读取应用列表…";
        _selectedItem = null;
        ResultsList.SelectedItem = null;
        AddButton.IsEnabled = false;

        try
        {
            var apps = await _viewModel.SearchAppsAsync(query, cancellation.Token);

            if (cancellation.IsCancellationRequested)
            {
                return;
            }

            var pinnedIds = _viewModel.Settings.PinnedAppIds.ToHashSet(
                StringComparer.OrdinalIgnoreCase);
            var items = apps
                .Select(app => new AppPickerItemViewModel(app with
                {
                    IsPinned = pinnedIds.Contains(app.Id),
                }))
                .ToArray();
            _resultCount = items.Length;
            ResultsList.ItemsSource = items;
            StatusText.Text = items.Length == 0
                ? "没有找到匹配的应用。"
                : $"找到 {items.Length} 个应用。";

            await Task.WhenAll(items.Take(12).Select(LoadIconAsync));

            foreach (var item in items.Skip(12))
            {
                _ = LoadIconAsync(item);
            }
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception exception)
        {
            StatusText.Text = $"无法读取应用列表：{exception.Message}";
        }
        finally
        {
            if (ReferenceEquals(cancellation, _searchCancellation))
            {
                LoadingRing.IsActive = false;
            }
        }
    }

    private async Task LoadIconAsync(AppPickerItemViewModel item)
    {
        try
        {
            item.Icon = await _iconLoader.LoadAsync(item.App);
        }
        catch (Exception)
        {
        }
    }

    private void OnSelectionChanged(object sender, SelectionChangedEventArgs eventArgs)
    {
        _selectedItem = ResultsList.SelectedItem as AppPickerItemViewModel;
        AddButton.IsEnabled = _selectedItem is { IsPinned: false };
        StatusText.Text = _selectedItem is null
            ? $"找到 {_resultCount} 个应用。"
            : _selectedItem.IsPinned
                ? $"{_selectedItem.DisplayName} 已在 Dock 中。"
                : $"准备添加 {_selectedItem.DisplayName}。";
    }

    private async void OnResultsDoubleTapped(object sender, DoubleTappedRoutedEventArgs eventArgs)
    {
        await AddSelectedAsync();
    }

    private async void OnAddClick(object sender, RoutedEventArgs eventArgs)
    {
        await AddSelectedAsync();
    }

    private async Task AddSelectedAsync()
    {
        if (_selectedItem is not { IsPinned: false } selected)
        {
            return;
        }

        AddButton.IsEnabled = false;
        StatusText.Text = $"正在添加 {selected.DisplayName}…";

        try
        {
            await _viewModel.AddPinnedAppAsync(selected.App);
            StatusText.Text = $"已添加 {selected.DisplayName}。";
            Close();
        }
        catch (Exception exception)
        {
            StatusText.Text = $"添加失败：{exception.Message}";
            AddButton.IsEnabled = true;
        }
    }

    private void OnCancelClick(object sender, RoutedEventArgs eventArgs)
    {
        Close();
    }

    private void OnRootKeyDown(object sender, KeyRoutedEventArgs eventArgs)
    {
        if (eventArgs.Key == VirtualKey.Escape)
        {
            Close();
            eventArgs.Handled = true;
        }
    }
}
