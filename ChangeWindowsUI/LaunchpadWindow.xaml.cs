using System.Numerics;
using ChangeWindowsUI.Core.Services;
using ChangeWindowsUI.Interop;
using ChangeWindowsUI.Services;
using ChangeWindowsUI.ViewModels;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Windows.ApplicationModel.DataTransfer;
using Windows.Graphics;
using WinRT.Interop;

namespace ChangeWindowsUI;

internal sealed partial class LaunchpadWindow : Window
{
    private readonly DockViewModel _dockViewModel;
    private readonly IWindowService _windowService;
    private readonly LaunchpadViewModel _launchpadViewModel;
    private readonly DispatcherQueueTimer _searchTimer;
    private bool _visible;
    private string _currentQuery = string.Empty;
    private int _currentPageIndex;
    private LaunchpadTileViewModel? _openFolder;

    internal LaunchpadWindow(
        DockViewModel dockViewModel,
        IWindowService windowService)
    {
        _dockViewModel = dockViewModel;
        _windowService = windowService;
        _launchpadViewModel = new LaunchpadViewModel(dockViewModel);
        InitializeComponent();
        ConfigureWindow();

        _searchTimer = DispatcherQueue.CreateTimer();
        _searchTimer.Interval = TimeSpan.FromMilliseconds(220);
        _searchTimer.IsRepeating = false;
        _searchTimer.Tick += async (_, _) => await RefreshAsync(SearchBox.Text);

        RootGrid.Loaded += (_, _) => PositionOnActiveMonitor();
        Closed += (_, _) => _searchTimer.Stop();
    }

    internal async Task ShowLaunchpadAsync()
    {
        if (!_visible)
        {
            _visible = true;
            AppLog.Write("launchpad-show-start");
            AppWindow.Show(true);
            WindowChrome.RemoveSystemBorder(WindowNative.GetWindowHandle(this));
            AppLog.Write("launchpad-window-shown");
            PositionOnActiveMonitor();
            AppLog.Write("launchpad-positioned");
            await RefreshAsync(string.Empty);
            AppLog.Write("launchpad-refreshed");
            SearchBox.Text = string.Empty;
            SearchBox.Focus(FocusState.Programmatic);
            AppLog.Write("launchpad-focused");
            AnimateOpen();
            AppLog.Write("launchpad-animated");
        }
        else
        {
            Activate();
        }
    }

    internal void HideLaunchpad()
    {
        if (!_visible)
        {
            return;
        }

        _visible = false;
        _searchTimer.Stop();
        AppWindow.Hide();
    }

    private void ConfigureWindow()
    {
        AppWindow.IsShownInSwitchers = false;
        WindowChrome.RemoveSystemBorder(WindowNative.GetWindowHandle(this));

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }
    }

    private void PositionOnActiveMonitor()
    {
        if (RootGrid.XamlRoot is null)
        {
            return;
        }

        var foreground = _windowService.ForegroundWindow;
        var monitor = NativeMethods.MonitorFromWindow(
            foreground,
            NativeMethods.MonitorDefaultToNearest);
        var monitorInfo = new NativeMethods.MonitorInfo
        {
            Size = System.Runtime.InteropServices.Marshal.SizeOf<NativeMethods.MonitorInfo>(),
        };

        if (monitor != nint.Zero
            && NativeMethods.GetMonitorInfo(monitor, ref monitorInfo))
        {
            var bounds = monitorInfo.Monitor;
            AppWindow.MoveAndResize(new RectInt32(
                bounds.Left,
                bounds.Top,
                bounds.Right - bounds.Left,
                bounds.Bottom - bounds.Top));
        }
        else
        {
            var area = DisplayArea.Primary.OuterBounds;
            AppWindow.MoveAndResize(area);
        }
    }

    private async Task RefreshAsync(string query)
    {
        _currentQuery = query;
        AppGrid.CanDragItems = string.IsNullOrWhiteSpace(query);
        StatusText.Text = "正在整理应用…";
        AppLog.Write("launchpad-refresh-start", query);
        await _launchpadViewModel.RefreshAsync(query);
        AppLog.Write("launchpad-apps-loaded");
        _currentPageIndex = Math.Clamp(
            _currentPageIndex,
            0,
            Math.Max(0, _launchpadViewModel.PageCount - 1));
        ShowCurrentPage();
        AppLog.Write("launchpad-page-shown", _currentPageIndex.ToString());

        StatusText.Text = string.IsNullOrWhiteSpace(query)
            ? $"共 {_launchpadViewModel.Pages.Sum(page => page.Items.Count)} 个应用"
            : $"搜索结果：{_launchpadViewModel.Pages.Sum(page => page.Items.Count)} 个应用";
        UpdatePageIndicator();
    }

    private void AnimateOpen()
    {
        var visual = ElementCompositionPreview.GetElementVisual(RootGrid);
        visual.CenterPoint = new Vector3(
            (float)RootGrid.ActualWidth / 2,
            (float)RootGrid.ActualHeight / 2,
            0);
        visual.Scale = new Vector3(0.96f, 0.96f, 1);
        visual.Opacity = 0;
        var compositor = visual.Compositor;
        var scale = compositor.CreateVector3KeyFrameAnimation();
        scale.InsertKeyFrame(
            1,
            Vector3.One,
            compositor.CreateCubicBezierEasingFunction(
                new Vector2(0.16f, 1),
                new Vector2(0.3f, 1)));
        scale.Duration = TimeSpan.FromMilliseconds(240);
        var opacity = compositor.CreateScalarKeyFrameAnimation();
        opacity.InsertKeyFrame(1, 1);
        opacity.Duration = TimeSpan.FromMilliseconds(160);
        visual.StartAnimation("Scale", scale);
        visual.StartAnimation("Opacity", opacity);
    }

    private void OnSearchTextChanged(object sender, TextChangedEventArgs eventArgs)
    {
        _searchTimer.Stop();
        _searchTimer.Start();
    }

    private async void OnAppItemClick(object sender, ItemClickEventArgs eventArgs)
    {
        if (eventArgs.ClickedItem is not LaunchpadTileViewModel tile)
        {
            return;
        }

        if (tile.IsFolder)
        {
            ShowFolder(tile);
            return;
        }

        try
        {
            await _launchpadViewModel.LaunchAsync(tile);
            HideLaunchpad();
        }
        catch (Exception exception)
        {
            StatusText.Text = $"无法打开 {tile.DisplayName}：{exception.Message}";
        }
    }

    private void OnAppDragStarting(object sender, DragItemsStartingEventArgs eventArgs)
    {
        if (eventArgs.Items.FirstOrDefault() is not LaunchpadTileViewModel tile
            || tile.IsFolder)
        {
            eventArgs.Cancel = true;
            return;
        }

        eventArgs.Data.SetText(tile.Id);
        eventArgs.Data.RequestedOperation = DataPackageOperation.Move;
    }

    private void OnAppDragOver(object sender, DragEventArgs eventArgs)
    {
        eventArgs.AcceptedOperation = DataPackageOperation.Move;
    }

    private async void OnAppDrop(object sender, DragEventArgs eventArgs)
    {
        if (sender is not FrameworkElement
            {
                DataContext: LaunchpadTileViewModel target
            })
        {
            return;
        }

        if (!eventArgs.DataView.Contains(StandardDataFormats.Text))
        {
            return;
        }

        var sourceId = await eventArgs.DataView.GetTextAsync();
        await _launchpadViewModel.MoveAsync(sourceId, target.Id);
        await RefreshAsync(_currentQuery);
    }

    private void OnAppRightTapped(object sender, RightTappedRoutedEventArgs eventArgs)
    {
        if (sender is not FrameworkElement
            {
                DataContext: LaunchpadTileViewModel tile
            } element)
        {
            return;
        }

        var flyout = new MenuFlyout();

        if (!tile.IsFolder && !tile.IsPinned)
        {
            var addItem = new MenuFlyoutItem
            {
                Text = "添加到 Dock",
            };
            addItem.Click += async (_, _) =>
            {
                await _launchpadViewModel.AddToDockAsync(tile);
                StatusText.Text = $"{tile.DisplayName} 已添加到 Dock";
            };
            flyout.Items.Add(addItem);
        }

        if (tile.IsFolder)
        {
            var renameItem = new MenuFlyoutItem
            {
                Text = "重命名文件夹",
            };
            renameItem.Click += async (_, _) =>
            {
                var name = await PromptForFolderNameAsync(tile.DisplayName);

                if (name is not null)
                {
                    await _launchpadViewModel.RenameFolderAsync(tile.Id, name);
                    await RefreshAsync(_currentQuery);
                }
            };
            flyout.Items.Add(renameItem);
            var dissolveItem = new MenuFlyoutItem
            {
                Text = "解散文件夹",
            };
            dissolveItem.Click += async (_, _) =>
            {
                await _launchpadViewModel.DissolveFolderAsync(tile.Id);
                HideFolder();
                await RefreshAsync(_currentQuery);
            };
            flyout.Items.Add(dissolveItem);
        }
        else
        {
            var folderItem = new MenuFlyoutItem
            {
                Text = "新建文件夹",
            };
            folderItem.Click += async (_, _) =>
            {
                await _launchpadViewModel.CreateFolderWithAppAsync(tile.Id);
                await RefreshAsync(_currentQuery);
            };
            flyout.Items.Add(folderItem);

            var launchItem = new MenuFlyoutItem
            {
                Text = "打开",
            };
            launchItem.Click += async (_, _) =>
            {
                await _launchpadViewModel.LaunchAsync(tile);
                HideLaunchpad();
            };
            flyout.Items.Add(launchItem);
        }
        eventArgs.Handled = true;
        flyout.ShowAt(element, eventArgs.GetPosition(element));
    }

    private void UpdatePageIndicator()
    {
        var page = _currentPageIndex + 1;
        PageIndicatorText.Text = $"{page} / {Math.Max(1, _launchpadViewModel.PageCount)}";
    }

    private void OnPreviousPageClick(object sender, RoutedEventArgs eventArgs)
    {
        if (_currentPageIndex > 0)
        {
            _currentPageIndex--;
            ShowCurrentPage();
        }
    }

    private void OnNextPageClick(object sender, RoutedEventArgs eventArgs)
    {
        if (_currentPageIndex + 1 < _launchpadViewModel.PageCount)
        {
            _currentPageIndex++;
            ShowCurrentPage();
        }
    }

    private void ShowCurrentPage()
    {
        AppGrid.ItemsSource = _launchpadViewModel.GetPageItems(_currentPageIndex);
        UpdatePageIndicator();
        _ = LoadCurrentPageIconsAsync();
    }

    private async Task LoadCurrentPageIconsAsync()
    {
        try
        {
            await _launchpadViewModel.LoadPageIconsAsync(_currentPageIndex);
        }
        catch (Exception exception)
        {
            AppLog.Write("launchpad-icon-load-failed", exception.ToString());
        }
    }

    private void ShowFolder(LaunchpadTileViewModel folder)
    {
        _openFolder = folder;
        FolderTitleText.Text = folder.DisplayName;
        FolderItemsControl.ItemsSource = folder.FolderItems;
        FolderOverlay.Visibility = Visibility.Visible;
        _ = LoadFolderIconsAsync(folder);
    }

    private void HideFolder()
    {
        _openFolder = null;
        FolderOverlay.Visibility = Visibility.Collapsed;
        FolderItemsControl.ItemsSource = null;
    }

    private async Task LoadFolderIconsAsync(LaunchpadTileViewModel folder)
    {
        foreach (var item in folder.FolderItems.Where(item => item.Icon is null))
        {
            try
            {
                item.Icon = await _dockViewModel.LoadIconAsync(item.App);
            }
            catch (Exception)
            {
            }
        }
    }

    private async void OnFolderItemClick(object sender, RoutedEventArgs eventArgs)
    {
        if (sender is not Button
            {
                DataContext: AppPickerItemViewModel item
            })
        {
            return;
        }

        await _dockViewModel.LaunchAppAsync(item.App);
        HideLaunchpad();
    }

    private void OnFolderItemRightTapped(object sender, RightTappedRoutedEventArgs eventArgs)
    {
        if (_openFolder is null
            || sender is not FrameworkElement
            {
                DataContext: AppPickerItemViewModel item
            } element)
        {
            return;
        }

        var flyout = new MenuFlyout();
        var launchItem = new MenuFlyoutItem
        {
            Text = "打开",
        };
        launchItem.Click += async (_, _) =>
        {
            await _dockViewModel.LaunchAppAsync(item.App);
            HideLaunchpad();
        };
        flyout.Items.Add(launchItem);
        var removeItem = new MenuFlyoutItem
        {
            Text = "从文件夹移除",
        };
        removeItem.Click += async (_, _) =>
        {
            await _launchpadViewModel.RemoveFromFolderAsync(_openFolder.Id, item.App.Id);
            HideFolder();
            await RefreshAsync(_currentQuery);
        };
        flyout.Items.Add(removeItem);
        eventArgs.Handled = true;
        flyout.ShowAt(element, eventArgs.GetPosition(element));
    }

    private void OnCloseFolderClick(object sender, RoutedEventArgs eventArgs)
    {
        HideFolder();
    }

    private async Task<string?> PromptForFolderNameAsync(string currentName)
    {
        var input = new TextBox
        {
            Text = currentName,
            SelectionStart = currentName.Length,
        };
        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "重命名文件夹",
            Content = input,
            PrimaryButtonText = "保存",
            CloseButtonText = "取消",
            DefaultButton = ContentDialogButton.Primary,
        };

        return await dialog.ShowAsync() == ContentDialogResult.Primary
            ? input.Text
            : null;
    }

    private void OnCloseClick(object sender, RoutedEventArgs eventArgs)
    {
        if (FolderOverlay.Visibility == Visibility.Visible)
        {
            HideFolder();
        }
        else
        {
            HideLaunchpad();
        }
    }

    private void OnEscapeInvoked(
        KeyboardAccelerator sender,
        KeyboardAcceleratorInvokedEventArgs eventArgs)
    {
        if (FolderOverlay.Visibility == Visibility.Visible)
        {
            HideFolder();
        }
        else
        {
            HideLaunchpad();
        }

        eventArgs.Handled = true;
    }
}
