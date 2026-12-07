using ChangeWindowsUI.Core.Settings;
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

            CreateTrayIcon();
            AppLog.Write("tray-created", (_trayIcon is not null).ToString());

            await _viewModel.InitializeAsync();
            AppLog.Write("view-model-initialized");

            if (_viewModel.Settings.TaskbarAutoHide)
            {
                _taskbarService.TrySetAutoHide(true);
            }

            StartTaskbarMonitor();
            _dockWindow.ShowDock();
            AppLog.Write("dock-shown");

#if DEBUG
            if (args.Arguments.Contains("--app-picker", StringComparison.OrdinalIgnoreCase)
                || Environment.GetEnvironmentVariable("CHANGEWINDOWSUI_OPEN_APP_PICKER") == "1")
            {
                _dockWindow.ShowAppPicker();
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
            _trayIcon.SettingsRequested += (_, _) => ShowSettings();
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
                && _taskbarService?.IsAutoHideEnabled == false)
            {
                _taskbarService.TrySetAutoHide(true);
            }
        };
        _taskbarMonitorTimer.Start();
    }

    private void ShowDock()
    {
        _dockWindow?.ShowDock();
    }

    private void ShowSettings()
    {
        if (_viewModel is null)
        {
            return;
        }

        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(_viewModel, _startupTaskService);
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
        _taskbarService?.RestoreOriginalState();
        _viewModel?.Dispose();
        _windowService?.Dispose();
        _singleInstanceMutex?.ReleaseMutex();
        _singleInstanceMutex?.Dispose();
        _singleInstanceMutex = null;
        await Task.CompletedTask;
        Exit();
    }
}
