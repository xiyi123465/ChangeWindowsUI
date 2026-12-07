using ChangeWindowsUI.Core.Settings;
using ChangeWindowsUI.Core.Shell;
using ChangeWindowsUI.Services;
using ChangeWindowsUI.ViewModels;
using Microsoft.UI.Dispatching;
using Microsoft.UI.Xaml;

namespace ChangeWindowsUI;

public partial class App : Application
{
    private DockWindow? _dockWindow;
    private SettingsWindow? _settingsWindow;
    private WindowsWindowService? _windowService;
    private WindowsTaskbarService? _taskbarService;
    private TrayIconService? _trayIcon;
    private DockViewModel? _viewModel;
    private DispatcherQueueTimer? _taskbarMonitorTimer;
    private readonly StartupTaskService _startupTaskService = new();
    private MenuBarWindow? _menuBarWindow;
    private ShellCoordinator? _shellCoordinator;
    private BrokerProcessLauncher? _brokerLauncher;
    private IShellBrokerClient? _brokerClient;
    private Mutex? _singleInstanceMutex;
    private bool _exiting;

    public App()
    {
        InitializeComponent();
        UnhandledException += (_, eventArgs) =>
        {
            AppLog.Write("unhandled-exception", eventArgs.Exception.ToString());
        };
        AppDomain.CurrentDomain.UnhandledException += (_, eventArgs) =>
        {
            AppLog.Write("domain-unhandled-exception", eventArgs.ExceptionObject.ToString());
        };
    }

    protected override async void OnLaunched(LaunchActivatedEventArgs args)
    {
        AppLog.Write("launch-started");
        _singleInstanceMutex = new Mutex(
            initiallyOwned: true,
            name: @"Local\ChangeWindowsUI.Dock",
            createdNew: out var isFirstInstance);

        if (!isFirstInstance)
        {
            _singleInstanceMutex.Dispose();
            _singleInstanceMutex = null;
            AppLog.Write("duplicate-instance-exit");
            Exit();
            return;
        }

        try
        {
            if (args.Arguments.Contains("--safe-mode", StringComparison.OrdinalIgnoreCase))
            {
                var recoveryService = new WindowsTaskbarService(AppDataPaths.TaskbarRecoveryPath);
                recoveryService.RestoreOriginalState();
                recoveryService.Dispose();
                AppLog.Write("safe-mode-restored");
                Exit();
                return;
            }
        }
        catch (Exception exception)
        {
            AppLog.Write("safe-mode-restore-failed", exception.ToString());
        }

        try
        {
            var catalog = new WindowsAppCatalogService();
            _windowService = new WindowsWindowService(catalog);
            _taskbarService = new WindowsTaskbarService(AppDataPaths.TaskbarRecoveryPath);
            _viewModel = new DockViewModel(
                catalog,
                _windowService,
                _taskbarService,
                new JsonDockSettingsStore(),
                AppDataPaths.SettingsPath,
                new AppIconLoader(),
                DispatcherQueue.GetForCurrentThread());

            _dockWindow = new DockWindow(_viewModel, _windowService);
            AppLog.Write("dock-window-created");
            _dockWindow.Activate();

            _brokerLauncher = new BrokerProcessLauncher();
            _brokerClient = await _brokerLauncher.StartAsync();
            _menuBarWindow = new MenuBarWindow(
                _viewModel,
                _windowService,
                _brokerClient);
            _menuBarWindow.ShellMenuRequested += (_, _) => ShowSettings();
            _menuBarWindow.Activate();
            _shellCoordinator = new ShellCoordinator(
                _dockWindow,
                _menuBarWindow,
                new WorkspaceShellViewModel(_brokerClient, _windowService, _viewModel),
                _viewModel,
                _windowService,
                _brokerClient);

            CreateTrayIcon();
            AppLog.Write("tray-created", (_trayIcon is not null).ToString());

            await _viewModel.InitializeAsync();
            AppLog.Write("view-model-initialized");

            if (_viewModel.Settings.TaskbarAutoHide
                && !_viewModel.Settings.SystemSurfacesEnabled)
            {
                _taskbarService.TrySetAutoHide(true);
            }

            StartTaskbarMonitor();
            _shellCoordinator.Show();

            if (_viewModel.Settings.SystemSurfacesEnabled)
            {
                await ApplySystemSurfacesAsync(true);
            }
            AppLog.Write("dock-shown");

#if DEBUG
            if (args.Arguments.Contains("--app-picker", StringComparison.OrdinalIgnoreCase)
                || Environment.GetEnvironmentVariable("CHANGEWINDOWSUI_OPEN_APP_PICKER") == "1")
            {
                _dockWindow.ShowAppPicker();
            }

            if (args.Arguments.Contains("--mission-control", StringComparison.OrdinalIgnoreCase)
                || Environment.GetEnvironmentVariable("CHANGEWINDOWS_OPEN_MISSION_CONTROL") == "1")
            {
                _shellCoordinator.ShowMissionControl();
            }

            if (Environment.GetEnvironmentVariable("CHANGEWINDOWS_OPEN_LAUNCHPAD") == "1")
            {
                _shellCoordinator.ShowLaunchpad();
            }
#endif
        }
        catch (Exception exception)
        {
            AppLog.Write("launch-failed", exception.ToString());
            _taskbarService?.RestoreOriginalState();
            throw;
        }
    }

    private void CreateTrayIcon()
    {
        try
        {
            _trayIcon = new TrayIconService(
                Path.Combine(AppContext.BaseDirectory, "Assets", "AppIcon.ico"));
            _trayIcon.ShowDockRequested += (_, _) => ShowDock();
            _trayIcon.LaunchpadRequested += (_, _) => _shellCoordinator?.ShowLaunchpad();
            _trayIcon.SettingsRequested += (_, _) => ShowSettings();
            _trayIcon.RestoreWindowsRequested += async (_, _) =>
                await RestoreNativeShellAsync();
            _trayIcon.AnimationsToggled += (_, paused) =>
            {
                if (_viewModel is not null)
                {
                    _viewModel.AnimationsPaused = paused;
                }
            };
            _trayIcon.ExitRequested += async (_, _) => await ExitAsync();
        }
        catch (Exception)
        {
            _trayIcon = null;
        }
    }

    private void StartTaskbarMonitor()
    {
        var dispatcherQueue = DispatcherQueue.GetForCurrentThread();
        _taskbarMonitorTimer = dispatcherQueue.CreateTimer();
        _taskbarMonitorTimer.Interval = TimeSpan.FromSeconds(2);
        _taskbarMonitorTimer.IsRepeating = true;
        _taskbarMonitorTimer.Tick += (_, _) =>
        {
            if (_viewModel?.Settings.TaskbarAutoHide == true
                && _viewModel.Settings.SystemSurfacesEnabled == false
                && _taskbarService?.IsAutoHideEnabled == false)
            {
                _taskbarService.TrySetAutoHide(true);
            }
        };
        _taskbarMonitorTimer.Start();
    }

    private async void ShowDock()
    {
        if (_viewModel?.Settings.SystemSurfacesEnabled == true)
        {
            await ApplySystemSurfacesAsync(true);
        }

        _shellCoordinator?.Show();
    }

    private void ShowSettings()
    {
        if (_viewModel is null)
        {
            return;
        }

        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(
                _viewModel,
                _startupTaskService,
                _brokerClient);
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
        }

        _settingsWindow.Activate();
    }

    private async Task ExitAsync()
    {
        if (_exiting)
        {
            return;
        }

        _exiting = true;
        _taskbarMonitorTimer?.Stop();
        _trayIcon?.Dispose();
        _shellCoordinator?.Dispose();
        _taskbarService?.RestoreOriginalState();
        _viewModel?.Dispose();
        _windowService?.Dispose();
        if (_brokerClient is not null)
        {
            await _brokerClient.DisposeAsync();
        }

        if (_brokerLauncher is not null)
        {
            await _brokerLauncher.DisposeAsync();
        }

        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        _singleInstanceMutex = null;
        await Task.CompletedTask;
        Exit();
    }

    private async Task RestoreNativeShellAsync()
    {
        await ApplySystemSurfacesAsync(false);
        _shellCoordinator?.Hide();
        _taskbarService?.RestoreOriginalState();
        AppLog.Write("shell-paused");
    }

    private async Task ApplySystemSurfacesAsync(bool enabled)
    {
        if (_brokerClient is not { IsConnected: true })
        {
            return;
        }

        try
        {
            await _brokerClient.SendAsync(
                BrokerMessageType.SystemState,
                new SystemSurfaceControlMessage(enabled));
        }
        catch (Exception exception) when (
            exception is IOException
            or TimeoutException
            or InvalidOperationException)
        {
            AppLog.Write("system-surface-change-failed", exception.ToString());
        }
    }
}
