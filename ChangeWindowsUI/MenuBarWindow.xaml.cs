using System.Globalization;
using System.Text;
using System.Text.Json;
using ChangeWindowsUI.Core.Models;
using ChangeWindowsUI.Core.Services;
using ChangeWindowsUI.Core.Shell;
using ChangeWindowsUI.Interop;
using ChangeWindowsUI.Services;
using ChangeWindowsUI.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Windowing;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Windows.Graphics;
using WinRT.Interop;

namespace ChangeWindowsUI;

internal sealed partial class MenuBarWindow : Window
{
    private readonly DockViewModel _viewModel;
    private readonly IWindowService _windowService;
    private readonly IShellBrokerClient? _brokerClient;
    private readonly DispatcherQueueTimer _clockTimer;
    private readonly DispatcherQueueTimer _menuTimer;
    private readonly SemaphoreSlim _menuRefreshLock = new(1, 1);
    private long _lastWindowHandle;
    private string _lastMenuSignature = string.Empty;
    private bool _menuOpen;

    internal MenuBarWindow(
        DockViewModel viewModel,
        IWindowService windowService,
        IShellBrokerClient? brokerClient)
    {
        _viewModel = viewModel;
        _windowService = windowService;
        _brokerClient = brokerClient;
        InitializeComponent();
        ConfigureWindow();

        RootGrid.Loaded += OnRootLoaded;
        Activated += OnActivated;
        Closed += OnClosed;

        _clockTimer = DispatcherQueue.CreateTimer();
        _clockTimer.Interval = TimeSpan.FromSeconds(1);
        _clockTimer.IsRepeating = true;
        _clockTimer.Tick += (_, _) => UpdateClock();

        _menuTimer = DispatcherQueue.CreateTimer();
        _menuTimer.Interval = TimeSpan.FromMilliseconds(700);
        _menuTimer.IsRepeating = true;
        _menuTimer.Tick += (_, _) => _ = RefreshApplicationMenuAsync();
    }

    internal event EventHandler? MissionControlRequested;

    internal event EventHandler? WorkspacesRequested;

    internal event EventHandler? ShellMenuRequested;

    internal event EventHandler? LaunchpadRequested;

    internal void ShowMenuBar()
    {
        AppWindow.Show(true);
        WindowChrome.RemoveSystemBorder(WindowNative.GetWindowHandle(this));
        PositionMenuBar();
        var windowHandle = WindowNative.GetWindowHandle(this);
        AppLog.Write(
            "menubar-visible",
            $"visible={NativeMethods.IsWindowVisible(windowHandle)},handle={windowHandle}");
        UpdateClock();
        _clockTimer.Start();
        _menuTimer.Start();
        _ = RefreshApplicationMenuAsync();
    }

    internal void HideApplicationMenu()
    {
        _menuOpen = false;
    }

    private void ConfigureWindow()
    {
        AppWindow.IsShownInSwitchers = false;
        var windowHandle = WindowNative.GetWindowHandle(this);
        var extendedStyle = NativeMethods.GetWindowLongPtr(
            windowHandle,
            NativeMethods.GwlExStyle).ToInt64();
        NativeMethods.SetWindowLongPtr(
            windowHandle,
            NativeMethods.GwlExStyle,
            (nint)(extendedStyle
                | NativeMethods.WsExToolWindow
                | NativeMethods.WsExNoActivate));
        WindowChrome.RemoveSystemBorder(windowHandle);

        if (AppWindow.Presenter is OverlappedPresenter presenter)
        {
            presenter.SetBorderAndTitleBar(false, false);
            presenter.IsResizable = false;
            presenter.IsMaximizable = false;
            presenter.IsMinimizable = false;
            presenter.IsAlwaysOnTop = true;
        }
    }

    private void OnRootLoaded(object sender, RoutedEventArgs eventArgs)
    {
        PositionMenuBar();
    }

    private void OnActivated(object sender, WindowActivatedEventArgs eventArgs)
    {
        if (eventArgs.WindowActivationState != WindowActivationState.Deactivated)
        {
            PositionMenuBar();
        }
    }

    private void OnClosed(object sender, WindowEventArgs eventArgs)
    {
        _clockTimer.Stop();
        _menuTimer.Stop();
    }

    private void PositionMenuBar()
    {
        if (RootGrid.XamlRoot is null)
        {
            return;
        }

        var area = DisplayArea.Primary.WorkArea;
        var scale = RootGrid.XamlRoot.RasterizationScale;
        var height = Math.Max(30, (int)Math.Ceiling(30 * scale));
        AppWindow.MoveAndResize(new RectInt32(
            area.X,
            area.Y,
            area.Width,
            height));
        NativeMethods.SetWindowPos(
            WindowNative.GetWindowHandle(this),
            NativeMethods.HwndTopmost,
            area.X,
            area.Y,
            area.Width,
            height,
            NativeMethods.SwpNoActivate | NativeMethods.SwpShowWindow);
        AppLog.Write(
            "menubar-position",
            $"left={area.X},top={area.Y},width={area.Width},height={height},scale={scale}");
    }

    private void UpdateClock()
    {
        var now = DateTimeOffset.Now;
        ClockText.Text = now.ToString(
            "M月d日 ddd HH:mm",
            CultureInfo.GetCultureInfo("zh-CN"));
        UpdateSystemStatus(now);
    }

    private void UpdateSystemStatus(DateTimeOffset now)
    {
        var power = new NativeMethods.SystemPowerStatus();

        if (NativeMethods.GetSystemPowerStatus(ref power)
            && power.BatteryLifePercent != byte.MaxValue)
        {
            BatteryText.Text = $"{power.BatteryLifePercent}%";
        }

        var languageTag = Windows.Globalization.Language.CurrentInputMethodLanguageTag;
        InputMethodText.Text = languageTag.StartsWith("zh", StringComparison.OrdinalIgnoreCase)
            ? "中"
            : "A";
    }

    private static async void OpenSettingsUri(string uri)
    {
        await Windows.System.Launcher.LaunchUriAsync(new Uri(uri));
    }

    private async Task RefreshApplicationMenuAsync()
    {
        if (_menuOpen
            || !await _menuRefreshLock.WaitAsync(0))
        {
            return;
        }

        try
        {
            var externalWindows = _windowService.GetWindows();
            var foregroundHandle = _windowService.ForegroundWindow;
            var foregroundWindow = externalWindows
                .FirstOrDefault(window => window.Handle == foregroundHandle);
            foregroundWindow ??= externalWindows.FirstOrDefault();
            foregroundHandle = foregroundWindow?.Handle ?? nint.Zero;
            var fallbackName = foregroundWindow?.ProcessName ?? "Windows";
            MenuSnapshotMessage snapshot;

            if (_brokerClient is { IsConnected: true })
            {
                try
                {
                    var response = await _brokerClient.SendAsync(
                        BrokerMessageType.MenuSnapshot,
                        new MenuSnapshotRequest(foregroundHandle.ToInt64()),
                        CancellationToken.None);
                    snapshot = response.Payload.Deserialize<MenuSnapshotMessage>(
                        BrokerProtocol.SerializerOptions)
                        ?? CreateFallbackMenu(fallbackName);
                }
                catch (Exception exception) when (
                    exception is IOException
                    or TimeoutException
                    or InvalidOperationException)
                {
                    snapshot = CreateFallbackMenu(fallbackName);
                }
            }
            else
            {
                snapshot = CreateFallbackMenu(fallbackName);
            }

            var signature = CreateSignature(foregroundHandle, snapshot);

            if (signature == _lastMenuSignature)
            {
                return;
            }

            _lastMenuSignature = signature;
            _lastWindowHandle = foregroundHandle.ToInt64();
            RenderMenu(snapshot);
        }
        finally
        {
            _menuRefreshLock.Release();
        }
    }

    private void RenderMenu(MenuSnapshotMessage snapshot)
    {
        ActiveApplicationText.Text = string.IsNullOrWhiteSpace(snapshot.ApplicationName)
            ? "Windows"
            : snapshot.ApplicationName;
        ApplicationMenuPanel.Children.Clear();

        foreach (var item in snapshot.Items.Take(8))
        {
            var button = new Button
            {
                Content = item.Label,
                Padding = new Thickness(7, 3, 7, 3),
                Background = new Microsoft.UI.Xaml.Media.SolidColorBrush(
                    Microsoft.UI.Colors.Transparent),
                BorderThickness = new Thickness(0),
                CornerRadius = new CornerRadius(5),
                FontSize = 12,
                IsEnabled = item.IsEnabled,
            };
            var flyout = new MenuFlyout();
            AddMenuItems(flyout.Items, item.Children);
            flyout.Opening += (_, _) => _menuOpen = true;
            flyout.Closed += (_, _) => _menuOpen = false;
            button.Flyout = flyout;
            ApplicationMenuPanel.Children.Add(button);
        }
    }

    private void AddMenuItems(
        IList<MenuFlyoutItemBase> target,
        IReadOnlyList<MenuItemSnapshot> items)
    {
        foreach (var item in items)
        {
            if (item.Children.Count > 0)
            {
                var subItem = new MenuFlyoutSubItem
                {
                    Text = item.Label,
                    IsEnabled = item.IsEnabled,
                };
                AddMenuItems(subItem.Items, item.Children);
                target.Add(subItem);
                continue;
            }

            var flyoutItem = new MenuFlyoutItem
            {
                Text = item.Label,
                IsEnabled = item.IsEnabled && item.CommandId != 0,
            };
            var commandId = item.CommandId;
            var windowHandle = _lastWindowHandle;
            flyoutItem.Click += async (_, _) =>
            {
                if (_brokerClient is { IsConnected: true })
                {
                    try
                    {
                        await _brokerClient.SendAsync(
                            BrokerMessageType.MenuInvoke,
                            new MenuInvokeMessage(windowHandle, commandId),
                            CancellationToken.None);
                    }
                    catch (Exception exception) when (
                        exception is IOException
                        or TimeoutException
                        or InvalidOperationException)
                    {
                        AppLog.Write("menu-invoke-failed", exception.ToString());
                    }
                }
            };
            target.Add(flyoutItem);
        }
    }

    private static MenuSnapshotMessage CreateFallbackMenu(string applicationName)
    {
        return new MenuSnapshotMessage(
            applicationName,
            0,
            [],
            true,
            "Menu mirroring is unavailable.");
    }

    private static string CreateSignature(
        nint foregroundHandle,
        MenuSnapshotMessage snapshot)
    {
        var builder = new StringBuilder();
        builder.Append(foregroundHandle)
            .Append('|')
            .Append(snapshot.ApplicationName);

        foreach (var item in snapshot.Items)
        {
            AppendItemSignature(builder, item);
        }

        return builder.ToString();
    }

    private static void AppendItemSignature(
        StringBuilder builder,
        MenuItemSnapshot item)
    {
        builder.Append('|')
            .Append(item.Id)
            .Append(':')
            .Append(item.Label)
            .Append(':')
            .Append(item.CommandId);

        foreach (var child in item.Children)
        {
            AppendItemSignature(builder, child);
        }
    }

    private void OnShellMenuClick(object sender, RoutedEventArgs eventArgs)
    {
        ShellMenuRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnWorkspacesClick(object sender, RoutedEventArgs eventArgs)
    {
        WorkspacesRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnMissionControlClick(object sender, RoutedEventArgs eventArgs)
    {
        MissionControlRequested?.Invoke(this, EventArgs.Empty);
    }

    private void OnInputMethodClick(object sender, RoutedEventArgs eventArgs)
    {
        OpenSettingsUri("ms-settings:regionlanguage");
    }

    private void OnBluetoothClick(object sender, RoutedEventArgs eventArgs)
    {
        OpenSettingsUri("ms-settings:bluetooth");
    }

    private void OnNetworkClick(object sender, RoutedEventArgs eventArgs)
    {
        OpenSettingsUri("ms-settings:network-wifi");
    }

    private void OnVolumeClick(object sender, RoutedEventArgs eventArgs)
    {
        OpenSettingsUri("ms-settings:sound");
    }

    private void OnBatteryClick(object sender, RoutedEventArgs eventArgs)
    {
        OpenSettingsUri("ms-settings:batterysaver");
    }

    private void OnControlCenterClick(object sender, RoutedEventArgs eventArgs)
    {
        OpenSettingsUri("ms-settings:notifications");
    }

    private void OnLaunchpadClick(object sender, RoutedEventArgs eventArgs)
    {
        LaunchpadRequested?.Invoke(this, EventArgs.Empty);
    }
}
