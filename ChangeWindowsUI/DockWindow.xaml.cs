using System.Numerics;
using ChangeWindowsUI.Core.Layout;
using ChangeWindowsUI.Core.Models;
using ChangeWindowsUI.Core.Services;
using ChangeWindowsUI.Interop;
using ChangeWindowsUI.Services;
using ChangeWindowsUI.ViewModels;
using Microsoft.UI;
using Microsoft.UI.Composition;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Hosting;
using Microsoft.UI.Xaml.Input;
using Windows.Foundation;
using Windows.Graphics;
using WinRT.Interop;

namespace ChangeWindowsUI;

internal sealed partial class DockWindow : Window
{
    private Point _dragStart;
    private Button? _dragButton;
    private bool _dragArmed;
    private bool _suppressNextClick;
    private DockItemViewModel? _activeDragItem;
    private readonly DispatcherQueueTimer _visibilityTimer;
    private bool _windowHidden;
    private DateTimeOffset _forceVisibleUntil;
    private bool? _lastFullscreenState;

    internal DockWindow(DockViewModel viewModel, IWindowService windowService)
    {
        ViewModel = viewModel;
        WindowService = windowService;
        InitializeComponent();

        ConfigureWindow();
        RootGrid.Loaded += OnRootLoaded;
        ViewModel.SettingsChanged += OnSettingsChanged;
        ViewModel.ErrorOccurred += OnErrorOccurred;

        _visibilityTimer = DispatcherQueue.CreateTimer();
        _visibilityTimer.Interval = TimeSpan.FromMilliseconds(180);
        _visibilityTimer.IsRepeating = true;
        _visibilityTimer.Tick += (_, _) => UpdateVisibility();
        _visibilityTimer.Start();
    }

    internal DockViewModel ViewModel { get; }

    internal IWindowService WindowService { get; }

    internal void ShowDock()
    {
        _forceVisibleUntil = DateTimeOffset.UtcNow.AddSeconds(5);
        _windowHidden = false;
        AppWindow.Show(false);
        PositionDock();
        var windowHandle = WindowNative.GetWindowHandle(this);
        AppLog.Write("dock-visible", NativeMethods.IsWindowVisible(windowHandle).ToString());
    }

    private void ConfigureWindow()
    {
        var windowHandle = WindowNative.GetWindowHandle(this);
        var extendedStyle = NativeMethods.GetWindowLongPtr(
            windowHandle,
            NativeMethods.GwlExStyle).ToInt64();
        NativeMethods.SetWindowLongPtr(
            windowHandle,
            NativeMethods.GwlExStyle,
            (nint)(extendedStyle | NativeMethods.WsExToolWindow));

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }

        AppWindow.IsShownInSwitchers = false;
    }

    private void OnRootLoaded(object sender, RoutedEventArgs eventArgs)
    {
        PositionDock();
        UpdateDockPanelSpacing();
    }

    private void OnSettingsChanged(object? sender, EventArgs eventArgs)
    {
        DispatcherQueue.TryEnqueue(() =>
        {
            PositionDock();
            UpdateDockPanelSpacing();

            if (ViewModel.Settings.ReduceMotion || ViewModel.AnimationsPaused)
            {
                ResetDockMagnification(animated: false);
            }
        });
    }

    private void OnErrorOccurred(object? sender, string message)
    {
        _ = DispatcherQueue.TryEnqueue(async () =>
        {
            var dialog = new ContentDialog
            {
                XamlRoot = RootGrid.XamlRoot,
                Title = "Dock 操作失败",
                Content = message,
                CloseButtonText = "关闭",
            };
            await dialog.ShowAsync();
        });
    }

    private void PositionDock()
    {
        if (RootGrid.XamlRoot is null)
        {
            return;
        }

        var displayArea = DisplayArea.GetFromWindowId(
            AppWindow.Id,
            DisplayAreaFallback.Primary);
        var scale = RootGrid.XamlRoot.RasterizationScale;
        var metrics = DockLayoutMetrics.Calculate(
            ViewModel.Items.Count,
            ViewModel.Settings.IconSize,
            ViewModel.Settings.ItemSpacing);
        var width = Math.Min(
            Math.Max((int)(220 * scale), (int)(metrics.Width * scale)),
            displayArea.WorkArea.Width - (int)(24 * scale));
        var height = (int)(metrics.Height * scale);
        var bottomGap = (int)(12 * scale);
        var left = displayArea.WorkArea.X + (displayArea.WorkArea.Width - width) / 2;
        var top = displayArea.WorkArea.Y
            + displayArea.WorkArea.Height
            - height
            - bottomGap;

        AppWindow.MoveAndResize(new RectInt32(left, top, width, height));
        AppLog.Write(
            "dock-position",
            $"left={left},top={top},width={width},height={height},scale={scale},work={displayArea.WorkArea}");
        ApplyPillRegion(width, height, (int)(22 * scale));
    }

    private void ApplyPillRegion(int width, int height, int radius)
    {
        var windowHandle = WindowNative.GetWindowHandle(this);
        var region = NativeMethods.CreateRoundRectRgn(
            0,
            0,
            width + 1,
            height + 1,
            radius * 2,
            radius * 2);

        if (region != nint.Zero)
        {
            NativeMethods.SetWindowRgn(windowHandle, region, true);
        }
    }

    private void UpdateVisibility()
    {
        if (DateTimeOffset.UtcNow < _forceVisibleUntil)
        {
            if (_windowHidden)
            {
                AppWindow.Show(false);
                _windowHidden = false;
                PositionDock();
            }

            return;
        }

        var fullscreen = WindowService.IsForegroundWindowFullscreen();

        if (_lastFullscreenState != fullscreen)
        {
            _lastFullscreenState = fullscreen;
            AppLog.Write("dock-fullscreen-state", fullscreen.ToString());
        }

        var requiresEdgeReveal = ViewModel.Settings.DockAutoHide || fullscreen;
        var nearBottom = IsCursorNearPrimaryBottom();

        if (requiresEdgeReveal && !nearBottom)
        {
            if (!_windowHidden)
            {
                AppWindow.Hide();
                _windowHidden = true;
            }

            return;
        }

        if (_windowHidden)
        {
            AppWindow.Show(false);
            _windowHidden = false;
            PositionDock();
        }
    }

    private static bool IsCursorNearPrimaryBottom()
    {
        if (!NativeMethods.GetCursorPos(out var cursor))
        {
            return false;
        }

        var primary = DisplayArea.Primary.OuterBounds;
        return cursor.X >= primary.X
            && cursor.X <= primary.X + primary.Width
            && cursor.Y >= primary.Y + primary.Height - 12;
    }

    private async void OnAppClick(object sender, RoutedEventArgs eventArgs)
    {
        if (_suppressNextClick)
        {
            _suppressNextClick = false;
            return;
        }

        if (sender is not Button { DataContext: DockItemViewModel item } button)
        {
            return;
        }

        PlayBounce(button);
        await ViewModel.HandleAppClickAsync(item);
    }

    private async void OnAddAppClick(object sender, RoutedEventArgs eventArgs)
    {
        var dialog = new ContentDialog
        {
            XamlRoot = RootGrid.XamlRoot,
            Title = "添加应用",
            CloseButtonText = "关闭",
            DefaultButton = ContentDialogButton.Close,
        };
        var searchBox = new AutoSuggestBox
        {
            PlaceholderText = "搜索开始菜单应用",
            QueryIcon = new SymbolIcon(Symbol.Find),
        };
        var resultList = new ListView
        {
            Height = 320,
            SelectionMode = ListViewSelectionMode.Single,
        };
        var content = new StackPanel
        {
            Spacing = 12,
            Width = 420,
        };
        content.Children.Add(searchBox);
        content.Children.Add(resultList);
        dialog.Content = content;
        resultList.ItemsSource = await ViewModel.SearchAppsAsync(string.Empty);

        var searchTimer = DispatcherQueue.CreateTimer();
        searchTimer.Interval = TimeSpan.FromMilliseconds(250);
        searchTimer.IsRepeating = false;
        searchTimer.Tick += async (_, _) =>
        {
            var results = await ViewModel.SearchAppsAsync(searchBox.Text);
            resultList.ItemsSource = results;
        };
        searchBox.TextChanged += (_, _) =>
        {
            searchTimer.Stop();
            searchTimer.Start();
        };
        resultList.ItemClick += async (_, itemArgs) =>
        {
            if (itemArgs.ClickedItem is AppDescriptor app)
            {
                await ViewModel.AddPinnedAppAsync(app);
                dialog.Hide();
            }
        };

        Activate();
        await dialog.ShowAsync();
        searchTimer.Stop();
    }

    private void UpdateDockPanelSpacing()
    {
        if (DockItems.ItemsPanelRoot is StackPanel panel)
        {
            panel.Spacing = ViewModel.Settings.ItemSpacing;
        }
    }

    private void OnAppRightTapped(object sender, RightTappedRoutedEventArgs eventArgs)
    {
        if (sender is not Button { DataContext: DockItemViewModel item } button)
        {
            return;
        }

        var flyout = new MenuFlyout();

        foreach (var window in item.Windows)
        {
            var windowItem = new MenuFlyoutItem
            {
                Text = string.IsNullOrWhiteSpace(window.Title)
                    ? $"窗口 {window.Handle}"
                    : window.Title,
                Icon = new FontIcon { Glyph = "\uE8A7" },
            };
            windowItem.Click += (_, _) => WindowService.Activate(window);
            flyout.Items.Add(windowItem);
        }

        if (item.Windows.Count > 1)
        {
            var minimizeAll = new MenuFlyoutItem
            {
                Text = "最小化全部窗口",
                Icon = new FontIcon { Glyph = "\uE921" },
            };
            minimizeAll.Click += (_, _) =>
            {
                foreach (var window in item.Windows)
                {
                    WindowService.Minimize(window);
                }
            };
            flyout.Items.Add(new MenuFlyoutSeparator());
            flyout.Items.Add(minimizeAll);
        }

        if (item.IsPinned)
        {
            var unpin = new MenuFlyoutItem
            {
                Text = "从 Dock 移除",
                Icon = new FontIcon { Glyph = "\uE77A" },
            };
            unpin.Click += async (_, _) => await ViewModel.RemovePinnedAppAsync(item);
            flyout.Items.Add(new MenuFlyoutSeparator());
            flyout.Items.Add(unpin);
        }

        eventArgs.Handled = true;
        flyout.ShowAt(button, eventArgs.GetPosition(button));
    }

    private void OnDockPointerMoved(object sender, PointerRoutedEventArgs eventArgs)
    {
        if (ViewModel.Settings.ReduceMotion || ViewModel.AnimationsPaused)
        {
            return;
        }

        var pointerPosition = eventArgs.GetCurrentPoint(DockItems).Position;
        var amplitude = ViewModel.Settings.AnimationIntensity switch
        {
            AnimationIntensity.Dramatic => 0.34,
            AnimationIntensity.Subtle => 0.14,
            _ => 0.32,
        };
        var influenceRadius = Math.Max(96, ViewModel.Settings.IconSize * 2.2);

        for (var index = 0; index < ViewModel.Items.Count; index++)
        {
            if (DockItems.ContainerFromIndex(index) is not FrameworkElement container)
            {
                continue;
            }

            var center = container
                .TransformToVisual(DockItems)
                .TransformPoint(new Point(container.ActualWidth / 2, container.ActualHeight / 2));
            var scale = DockMagnification.CalculateScale(
                Math.Abs(pointerPosition.X - center.X),
                influenceRadius,
                amplitude);
            SetScaleImmediately(container, scale);
        }
    }

    private void OnDockPointerExited(object sender, PointerRoutedEventArgs eventArgs)
    {
        ResetDockMagnification();
    }

    private void ResetDockMagnification(bool animated = true)
    {
        for (var index = 0; index < ViewModel.Items.Count; index++)
        {
            if (DockItems.ContainerFromIndex(index) is FrameworkElement container)
            {
                if (animated)
                {
                    AnimateScale(container, 1, 220);
                }
                else
                {
                    SetScaleImmediately(container, 1);
                }
            }
        }
    }

    private static void SetScaleImmediately(FrameworkElement element, double scale)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        visual.CenterPoint = new Vector3(
            (float)element.ActualWidth / 2,
            (float)element.ActualHeight,
            0);
        visual.StopAnimation("Scale");
        visual.Scale = new Vector3((float)scale, (float)scale, 1);
    }

    private void PlayBounce(UIElement element)
    {
        if (ViewModel.Settings.ReduceMotion || ViewModel.AnimationsPaused)
        {
            return;
        }

        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        visual.CenterPoint = new Vector3(
            (float)element.ActualSize.X / 2,
            (float)element.ActualSize.Y,
            0);

        var animation = compositor.CreateVector3KeyFrameAnimation();
        animation.InsertKeyFrame(
            0.35f,
            new Vector3(1.12f, 1.12f, 1),
            compositor.CreateCubicBezierEasingFunction(
                new Vector2(0.2f, 0.8f),
                new Vector2(0.2f, 1)));
        animation.InsertKeyFrame(
            0.7f,
            new Vector3(0.97f, 0.97f, 1),
            compositor.CreateCubicBezierEasingFunction(
                new Vector2(0.2f, 0.8f),
                new Vector2(0.2f, 1)));
        animation.InsertKeyFrame(1, Vector3.One);
        animation.Duration = TimeSpan.FromMilliseconds(420);
        visual.StartAnimation("Scale", animation);
    }

    private static void AnimateScale(
        FrameworkElement element,
        double scale,
        int durationMilliseconds)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        visual.CenterPoint = new Vector3(
            (float)element.ActualWidth / 2,
            (float)element.ActualHeight,
            0);
        var animation = compositor.CreateVector3KeyFrameAnimation();
        animation.InsertKeyFrame(
            1,
            new Vector3((float)scale, (float)scale, 1),
            compositor.CreateCubicBezierEasingFunction(
                new Vector2(0.2f, 0.8f),
                new Vector2(0.2f, 1)));
        animation.Duration = TimeSpan.FromMilliseconds(durationMilliseconds);
        visual.StartAnimation("Scale", animation);
    }

    private void OnDockItemPointerPressed(object sender, PointerRoutedEventArgs eventArgs)
    {
        if (sender is not Button { DataContext: DockItemViewModel item } button)
        {
            return;
        }

        _dragButton = button;
        _activeDragItem = item;
        _dragStart = eventArgs.GetCurrentPoint(RootGrid).Position;
        _dragArmed = false;
        _suppressNextClick = false;
        button.CapturePointer(eventArgs.Pointer);
    }

    private void OnDockItemPointerMoved(object sender, PointerRoutedEventArgs eventArgs)
    {
        if (_dragButton is null)
        {
            return;
        }

        var current = eventArgs.GetCurrentPoint(RootGrid).Position;

        if (Math.Abs(current.X - _dragStart.X) >= 4)
        {
            _dragArmed = true;
            _dragButton.Opacity = 0.65;
        }
    }

    private async void OnDockItemPointerReleased(object sender, PointerRoutedEventArgs eventArgs)
    {
        if (_dragButton is null || _activeDragItem is null)
        {
            return;
        }

        var item = _activeDragItem;
        var button = _dragButton;
        var wasDrag = _dragArmed;
        var releasePosition = eventArgs.GetCurrentPoint(DockItems).Position;
        _dragButton = null;
        _activeDragItem = null;
        _dragArmed = false;
        _suppressNextClick = wasDrag;
        button.Opacity = 1;
        button.ReleasePointerCaptures();

        if (!wasDrag)
        {
            return;
        }

        for (var index = 0; index < ViewModel.Items.Count; index++)
        {
            if (DockItems.ContainerFromIndex(index) is not FrameworkElement container)
            {
                continue;
            }

            var bounds = container
                .TransformToVisual(DockItems)
                .TransformBounds(new Rect(0, 0, container.ActualWidth, container.ActualHeight));

            if (bounds.Contains(releasePosition))
            {
                await ViewModel.MovePinnedAppAsync(item, index);
                break;
            }
        }
    }
}
