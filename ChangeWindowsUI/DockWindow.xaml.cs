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
using Microsoft.UI.Xaml.Controls.Primitives;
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
    private readonly DispatcherQueueTimer _hoverTimer;
    private Button? _hoverButton;
    private DockItemViewModel? _hoverItem;
    private Flyout? _previewFlyout;
    private bool _windowHidden;
    private DateTimeOffset _forceVisibleUntil;
    private bool? _lastFullscreenState;
    private AppPickerWindow? _appPickerWindow;

    internal DockWindow(DockViewModel viewModel, IWindowService windowService)
    {
        ViewModel = viewModel;
        WindowService = windowService;
        InitializeComponent();

        ConfigureWindow();
        RootGrid.Loaded += OnRootLoaded;
        ViewModel.SettingsChanged += OnSettingsChanged;
        ViewModel.LayoutChanged += OnLayoutChanged;
        ViewModel.ErrorOccurred += OnErrorOccurred;

        _visibilityTimer = DispatcherQueue.CreateTimer();
        _visibilityTimer.Interval = TimeSpan.FromMilliseconds(180);
        _visibilityTimer.IsRepeating = true;
        _visibilityTimer.Tick += (_, _) => UpdateVisibility();
        _visibilityTimer.Start();

        _hoverTimer = DispatcherQueue.CreateTimer();
        _hoverTimer.Interval = TimeSpan.FromMilliseconds(520);
        _hoverTimer.IsRepeating = false;
        _hoverTimer.Tick += (_, _) => ShowWindowPreview();
    }

    internal DockViewModel ViewModel { get; }

    internal IWindowService WindowService { get; }

    internal event EventHandler? MissionControlRequested;

    internal event EventHandler? WorkspacesRequested;

    internal event EventHandler? LaunchpadRequested;

    internal void ShowDock()
    {
        _forceVisibleUntil = DateTimeOffset.UtcNow.AddSeconds(5);
        _windowHidden = false;
        _visibilityTimer.Start();
        AppWindow.Show(false);
        WindowChrome.RemoveSystemBorder(WindowNative.GetWindowHandle(this));
        PositionDock();
        var windowHandle = WindowNative.GetWindowHandle(this);
        AppLog.Write("dock-visible", NativeMethods.IsWindowVisible(windowHandle).ToString());
    }

    internal void HideDock()
    {
        _visibilityTimer.Stop();
        _windowHidden = true;
        AppWindow.Hide();
    }

    internal void ShowAppPicker()
    {
        if (_appPickerWindow is not null)
        {
            _appPickerWindow.Activate();
            return;
        }

        _appPickerWindow = new AppPickerWindow(ViewModel);
        _appPickerWindow.Closed += (_, _) => _appPickerWindow = null;
        _appPickerWindow.Activate();
    }

    private void ConfigureWindow()
    {
        var windowHandle = WindowNative.GetWindowHandle(this);
        AppWindow.IsShownInSwitchers = false;
        WindowChrome.RemoveSystemBorder(windowHandle);

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }

        ApplyDisplayMode();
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
            ApplyDisplayMode();

            if (ViewModel.Settings.ReduceMotion || ViewModel.AnimationsPaused)
            {
                ResetDockMagnification(animated: false);
            }
        });
    }

    private void OnLayoutChanged(object? sender, EventArgs eventArgs)
    {
        DispatcherQueue.TryEnqueue(PositionDock);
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
            ViewModel.Settings.ItemSpacing,
            utilityButtonCount: 4);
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
        ApplyPillRegion(
            width,
            height,
            (int)Math.Round(DockLayoutMetrics.SurfaceCornerRadius * scale));
    }

    private void ApplyPillRegion(int width, int height, int radius)
    {
        var windowHandle = WindowNative.GetWindowHandle(this);
        var region = NativeMethods.CreateRoundRectRgn(
            0,
            0,
            width,
            height,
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

        var displayMode = ViewModel.Settings.DockDisplayMode;
        var requiresEdgeReveal = displayMode switch
        {
            DockDisplayMode.AlwaysVisible => false,
            DockDisplayMode.Hotkey => true,
            _ => fullscreen,
        };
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
        var action = await ViewModel.HandleAppClickAsync(item);

        if (action == DockActionKind.Minimize
            && ViewModel.Settings.EnableGenieMinimize
            && !ViewModel.Settings.ReduceMotion
            && !ViewModel.AnimationsPaused)
        {
            PlayMinimizeToDockAnimation(button);
        }
    }

    private void OnAddAppClick(object sender, RoutedEventArgs eventArgs)
    {
        ShowAppPicker();
    }

    private void OnMissionControlClick(object sender, RoutedEventArgs eventArgs)
    {
        MissionControlRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnLaunchpadClick(object sender, RoutedEventArgs eventArgs)
    {
        LaunchpadRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnWorkspacesClick(object sender, RoutedEventArgs eventArgs)
    {
        WorkspacesRequested?.Invoke(this, EventArgs.Empty);
    }

    private void UpdateDockPanelSpacing()
    {
        if (DockItems.ItemsPanelRoot is StackPanel panel)
        {
            panel.Spacing = ViewModel.Settings.ItemSpacing;
        }

        RunAppSeparator.Visibility = ViewModel.Settings.ShowRunAppSeparator
            ? Visibility.Visible
            : Visibility.Collapsed;
    }

    private void ApplyDisplayMode()
    {
        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.IsAlwaysOnTop =
                ViewModel.Settings.DockDisplayMode != DockDisplayMode.BottomLayer;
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
        var intensityFactor = ViewModel.Settings.AnimationIntensity switch
        {
            AnimationIntensity.Dramatic => 0.7,
            AnimationIntensity.Subtle => 0.25,
            _ => 0.45,
        };
        var configuredMagnification = Math.Max(
            0,
            ViewModel.Settings.MaxIconSize / ViewModel.Settings.IconSize - 1);
        var amplitude = Math.Min(0.55, configuredMagnification * intensityFactor);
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
            (float)element.ActualSize.Y / 2,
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
            (float)element.ActualHeight / 2,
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

    private void OnDockItemPointerEntered(object sender, PointerRoutedEventArgs eventArgs)
    {
        if (!ViewModel.Settings.EnableWindowPreviews
            || sender is not Button { DataContext: DockItemViewModel item } button
            || item.Windows.Count == 0)
        {
            return;
        }

        _hoverButton = button;
        _hoverItem = item;
        _hoverTimer.Stop();
        _hoverTimer.Start();
    }

    private void OnDockItemPointerExited(object sender, PointerRoutedEventArgs eventArgs)
    {
        _hoverTimer.Stop();
        _hoverButton = null;
        _hoverItem = null;
        _previewFlyout?.Hide();
        _previewFlyout = null;
    }

    private void ShowWindowPreview()
    {
        if (_hoverButton is null || _hoverItem is null)
        {
            return;
        }

        var panel = new StackPanel
        {
            Width = 300,
            Spacing = 6,
        };
        panel.Children.Add(new TextBlock
        {
            Text = _hoverItem.DisplayName,
            FontSize = 15,
            FontWeight = Microsoft.UI.Text.FontWeights.SemiBold,
        });

        foreach (var window in _hoverItem.Windows.Take(6))
        {
            var windowButton = new Button
            {
                Content = new StackPanel
                {
                    Spacing = 2,
                    Children =
                    {
                        new TextBlock
                        {
                            Text = string.IsNullOrWhiteSpace(window.Title)
                                ? $"窗口 {window.Handle}"
                                : window.Title,
                            TextTrimming = TextTrimming.CharacterEllipsis,
                        },
                        new TextBlock
                        {
                            Text = window.IsMinimized ? "已最小化" : "运行中",
                            FontSize = 11,
                            Opacity = 0.65,
                        },
                    },
                },
                HorizontalContentAlignment = HorizontalAlignment.Left,
                Tag = window.Handle,
            };
            windowButton.Click += (_, _) =>
            {
                WindowService.Restore(window);
                _previewFlyout?.Hide();
            };
            panel.Children.Add(windowButton);
        }

        if (_hoverItem.Windows.Count > 6)
        {
            panel.Children.Add(new TextBlock
            {
                Text = $"还有 {_hoverItem.Windows.Count - 6} 个窗口",
                FontSize = 11,
                Opacity = 0.65,
            });
        }

        _previewFlyout = new Flyout
        {
            Content = panel,
            Placement = FlyoutPlacementMode.Top,
        };
        _previewFlyout.Closed += (_, _) => _previewFlyout = null;
        _previewFlyout.ShowAt(_hoverButton);
    }

    private static void PlayMinimizeToDockAnimation(FrameworkElement element)
    {
        var visual = ElementCompositionPreview.GetElementVisual(element);
        var compositor = visual.Compositor;
        visual.CenterPoint = new Vector3(
            (float)element.ActualWidth / 2,
            (float)element.ActualHeight,
            0);
        var animation = compositor.CreateVector3KeyFrameAnimation();
        animation.InsertKeyFrame(
            0.35f,
            new Vector3(0.92f, 0.65f, 1),
            compositor.CreateCubicBezierEasingFunction(
                new Vector2(0.2f, 0.8f),
                new Vector2(0.2f, 1)));
        animation.InsertKeyFrame(1, Vector3.One);
        animation.Duration = TimeSpan.FromMilliseconds(300);
        visual.StartAnimation("Scale", animation);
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
