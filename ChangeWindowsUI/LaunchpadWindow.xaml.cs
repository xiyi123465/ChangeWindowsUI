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
        if (eventArgs.ClickedItem is not AppPickerItemViewModel item)
        {
            return;
        }

        try
        {
            await _launchpadViewModel.LaunchAsync(item);
            HideLaunchpad();
        }
        catch (Exception exception)
        {
            StatusText.Text = $"无法打开 {item.DisplayName}：{exception.Message}";
        }
    }

    private void OnAppDragStarting(object sender, DragItemsStartingEventArgs eventArgs)
    {
        if (eventArgs.Items.FirstOrDefault() is not AppPickerItemViewModel item)
        {
            eventArgs.Cancel = true;
            return;
        }

        eventArgs.Data.SetText(item.App.Id);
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
                DataContext: AppPickerItemViewModel target
            })
        {
            return;
        }

        if (!eventArgs.DataView.Contains(StandardDataFormats.Text))
        {
            return;
        }

        var sourceId = await eventArgs.DataView.GetTextAsync();
        await _launchpadViewModel.MoveAsync(sourceId, target.App.Id);
        await RefreshAsync(_currentQuery);
    }

    private void OnAppRightTapped(object sender, RightTappedRoutedEventArgs eventArgs)
    {
        if (sender is not FrameworkElement
            {
                DataContext: AppPickerItemViewModel item
            } element)
        {
            return;
        }

        var flyout = new MenuFlyout();

        if (!item.IsPinned)
        {
            var addItem = new MenuFlyoutItem
            {
                Text = "添加到 Dock",
            };
            addItem.Click += async (_, _) =>
            {
                await _launchpadViewModel.AddToDockAsync(item);
                StatusText.Text = $"{item.DisplayName} 已添加到 Dock";
            };
            flyout.Items.Add(addItem);
        }

        var launchItem = new MenuFlyoutItem
        {
            Text = "打开",
        };
        launchItem.Click += async (_, _) =>
        {
            await _launchpadViewModel.LaunchAsync(item);
            HideLaunchpad();
        };
        flyout.Items.Add(launchItem);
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

    private void OnCloseClick(object sender, RoutedEventArgs eventArgs)
    {
        HideLaunchpad();
    }

    private void OnEscapeInvoked(
        KeyboardAccelerator sender,
        KeyboardAcceleratorInvokedEventArgs eventArgs)
    {
        HideLaunchpad();
        eventArgs.Handled = true;
    }
}
