using System.Collections.ObjectModel;
using System.Globalization;
using ChangeWindowsUI.Core.Apps;
using ChangeWindowsUI.Core.Docking;
using ChangeWindowsUI.Core.Models;
using ChangeWindowsUI.Core.Runtime;
using ChangeWindowsUI.Core.Services;
using ChangeWindowsUI.Services;
using Microsoft.UI.Dispatching;

namespace ChangeWindowsUI.ViewModels;

public sealed class DockViewModel : IDisposable
{
    private readonly IAppCatalogService _catalog;
    private readonly IWindowService _windowService;
    private readonly ITaskbarService _taskbarService;
    private readonly ISettingsStore _settingsStore;
    private readonly string _settingsPath;
    private readonly AppIconLoader _iconLoader;
    private readonly DispatcherQueue _dispatcherQueue;
    private readonly DispatcherQueueTimer _refreshTimer;
    private readonly SemaphoreSlim _refreshLock = new(1, 1);
    private readonly DockClickPlanner _clickPlanner = new();
    private readonly WindowGroupingService _groupingService = new();
    private readonly PinOrderService _pinOrderService = new();
    private IReadOnlyList<WindowDescriptor> _windowSnapshot = [];
    private DockSettings _settings = DockSettings.CreateDefault();
    private bool _animationsPaused;
    private bool _disposed;

    internal DockViewModel(
        IAppCatalogService catalog,
        IWindowService windowService,
        ITaskbarService taskbarService,
        ISettingsStore settingsStore,
        string settingsPath,
        AppIconLoader iconLoader,
        DispatcherQueue dispatcherQueue)
    {
        _catalog = catalog;
        _windowService = windowService;
        _taskbarService = taskbarService;
        _settingsStore = settingsStore;
        _settingsPath = settingsPath;
        _iconLoader = iconLoader;
        _dispatcherQueue = dispatcherQueue;

        _refreshTimer = dispatcherQueue.CreateTimer();
        _refreshTimer.Interval = TimeSpan.FromMilliseconds(200);
        _refreshTimer.IsRepeating = false;
        _refreshTimer.Tick += (_, _) => _ = RefreshWindowsAsync();

        _windowService.WindowsChanged += OnWindowsChanged;
    }

    internal event EventHandler? SettingsChanged;

    internal event EventHandler? LayoutChanged;

    internal event EventHandler<string>? ErrorOccurred;

    internal ObservableCollection<DockItemViewModel> Items { get; } = [];

    internal DockSettings Settings => _settings;

    internal bool AnimationsPaused
    {
        get => _animationsPaused;
        set
        {
            if (_animationsPaused == value)
            {
                return;
            }

            _animationsPaused = value;
            SettingsChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    internal async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        _settings = await _settingsStore.LoadAsync(_settingsPath, cancellationToken);
        await _catalog.SearchAsync(string.Empty, cancellationToken);
        await RefreshWindowsAsync(cancellationToken);
    }

    internal async Task<DockClickCommand> HandleAppClickAsync(
        DockItemViewModel item,
        bool deferMinimize = false,
        CancellationToken cancellationToken = default)
    {
        var command = _clickPlanner.Plan(
            item.App,
            _windowSnapshot,
            _windowService.ForegroundWindow);

        try
        {
            switch (command.Kind)
            {
                case DockActionKind.Launch:
                    await _catalog.LaunchAsync(item.App, cancellationToken);
                    break;
                case DockActionKind.Restore when command.TargetWindow is not null:
                    _windowService.Restore(command.TargetWindow);
                    break;
                case DockActionKind.Activate when command.TargetWindow is not null:
                    _windowService.Activate(command.TargetWindow);
                    break;
                case DockActionKind.CycleWindow when command.TargetWindow is not null:
                    _windowService.Activate(command.TargetWindow);
                    break;
                case DockActionKind.Minimize when command.TargetWindow is not null && !deferMinimize:
                    _windowService.Minimize(command.TargetWindow);
                    break;
            }
        }
        catch (Exception exception)
        {
            ErrorOccurred?.Invoke(
                this,
                $"无法打开“{item.DisplayName}”：{exception.Message}");
        }

        _refreshTimer.Stop();
        _refreshTimer.Start();
        return command;
    }

    internal async Task<IReadOnlyList<AppDescriptor>> SearchAppsAsync(
        string query,
        CancellationToken cancellationToken = default)
    {
        return await _catalog.SearchAsync(query, cancellationToken);
    }

    internal async Task<IReadOnlyList<AppDescriptor>> GetAllAppsAsync(
        CancellationToken cancellationToken = default)
    {
        return await _catalog.SearchAsync(string.Empty, cancellationToken);
    }

    internal async Task<Microsoft.UI.Xaml.Media.ImageSource?> LoadIconAsync(
        AppDescriptor app,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        return await _iconLoader.LoadAsync(app);
    }

    internal async Task LaunchAppAsync(
        AppDescriptor app,
        CancellationToken cancellationToken = default)
    {
        await _catalog.LaunchAsync(app, cancellationToken);
    }

    internal async Task UpdateLaunchpadOrderAsync(
        IReadOnlyList<string> appIds,
        CancellationToken cancellationToken = default)
    {
        await UpdateSettingsAsync(
            _settings with
            {
                LaunchpadAppIds = appIds
                    .Where(appId => !string.IsNullOrWhiteSpace(appId))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
            },
            cancellationToken);
    }

    internal async Task UpdateLaunchpadFoldersAsync(
        IReadOnlyList<LaunchpadFolderDefinition> folders,
        CancellationToken cancellationToken = default)
    {
        await UpdateSettingsAsync(
            _settings with
            {
                LaunchpadFolders = folders.ToArray(),
            },
            cancellationToken);
    }

    internal async Task AddPinnedAppAsync(
        AppDescriptor app,
        CancellationToken cancellationToken = default)
    {
        if (_settings.PinnedAppIds.Contains(app.Id, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        await UpdateSettingsAsync(
            _settings with
            {
                PinnedAppIds = _settings.PinnedAppIds.Append(app.Id).ToArray(),
            },
            cancellationToken);
    }

    internal async Task RemovePinnedAppAsync(
        DockItemViewModel item,
        CancellationToken cancellationToken = default)
    {
        await UpdateSettingsAsync(
            _settings with
            {
                PinnedAppIds = _settings.PinnedAppIds
                    .Where(id => !string.Equals(id, item.Id, StringComparison.OrdinalIgnoreCase))
                    .ToArray(),
            },
            cancellationToken);
    }

    internal async Task MovePinnedAppAsync(
        DockItemViewModel item,
        int targetIndex,
        CancellationToken cancellationToken = default)
    {
        if (!item.IsPinned)
        {
            return;
        }

        var moved = _pinOrderService.Move(_settings.PinnedAppIds, item.Id, targetIndex);
        await UpdateSettingsAsync(
            _settings with
            {
                PinnedAppIds = moved,
            },
            cancellationToken);
    }

    internal async Task<bool> UpdateSettingsAsync(
        DockSettings settings,
        CancellationToken cancellationToken = default)
    {
        var normalized = settings with
        {
            IconSize = Math.Clamp(settings.IconSize, 48, 96),
            MaxIconSize = Math.Clamp(settings.MaxIconSize, 64, 160),
            ItemSpacing = Math.Clamp(settings.ItemSpacing, 6, 24),
        };

        if (normalized.TaskbarAutoHide != _settings.TaskbarAutoHide
            && !_taskbarService.TrySetAutoHide(normalized.TaskbarAutoHide))
        {
            normalized = normalized with
            {
                TaskbarAutoHide = _taskbarService.IsAutoHideEnabled,
            };

            ErrorOccurred?.Invoke(
                this,
                "无法修改 Windows 任务栏自动隐藏设置。请在系统“个性化 > 任务栏”中手动调整。");
        }

        _settings = normalized;
        await _settingsStore.SaveAsync(_settingsPath, _settings, cancellationToken);

        foreach (var item in Items)
        {
            item.IconSize = _settings.IconSize;
            item.ShowRunningIndicator = _settings.ShowRunningIndicators;
        }

        SettingsChanged?.Invoke(this, EventArgs.Empty);
        await RefreshWindowsAsync(cancellationToken);
        return true;
    }

    internal void RefreshDockLayout()
    {
        SettingsChanged?.Invoke(this, EventArgs.Empty);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _windowService.WindowsChanged -= OnWindowsChanged;
        _refreshTimer.Stop();
        _disposed = true;
    }

    private void OnWindowsChanged(object? sender, EventArgs eventArgs)
    {
        _dispatcherQueue.TryEnqueue(() =>
        {
            _refreshTimer.Stop();
            _refreshTimer.Start();
        });
    }

    private async Task RefreshWindowsAsync(CancellationToken cancellationToken = default)
    {
        await _refreshLock.WaitAsync(cancellationToken);

        try
        {
            _windowSnapshot = _windowService.GetWindows();
            var groups = _groupingService.Group(_windowSnapshot);
            var groupsById = groups.ToDictionary(
                group => group.AppId,
                StringComparer.OrdinalIgnoreCase);
            var knownApps = _catalog.GetKnownApps().ToDictionary(
                app => app.Id,
                StringComparer.OrdinalIgnoreCase);
            var orderedIds = _settings.PinnedAppIds
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray();

            var refreshedItems = new List<DockItemViewModel>(orderedIds.Length);

            foreach (var appId in orderedIds)
            {
                if (!knownApps.TryGetValue(appId, out var descriptor)
                    && !groupsById.ContainsKey(appId))
                {
                    continue;
                }

                var isPinned = _settings.PinnedAppIds.Contains(
                    appId,
                    StringComparer.OrdinalIgnoreCase);
                groupsById.TryGetValue(appId, out var group);
                descriptor ??= CreateUnknownDescriptor(appId, group);
                descriptor = descriptor with
                {
                    IsPinned = isPinned,
                };

                var windows = group?.Windows ?? [];
                var item = Items.FirstOrDefault(existing =>
                    string.Equals(existing.Id, appId, StringComparison.OrdinalIgnoreCase));

                if (item is null)
                {
                    item = new DockItemViewModel(
                        descriptor,
                        _settings.IconSize,
                        _settings.ShowRunningIndicators);
                    item.Windows = windows;
                }
                else
                {
                    item.Update(descriptor, windows);
                }

                if (item.Icon is null)
                {
                    item.Icon = await _iconLoader.LoadAsync(descriptor);
                }

                refreshedItems.Add(item);
            }

            var existingIds = Items.Select(item => item.Id).ToArray();
            var desiredIds = refreshedItems.Select(item => item.Id).ToArray();

            if (DockCollectionUpdatePolicy.RequiresReset(existingIds, desiredIds))
            {
                Items.Clear();

                foreach (var item in refreshedItems)
                {
                    Items.Add(item);
                }

                LayoutChanged?.Invoke(this, EventArgs.Empty);
            }
        }
        finally
        {
            _refreshLock.Release();
        }
    }

    private static AppDescriptor CreateUnknownDescriptor(
        string appId,
        AppWindowGroup? group)
    {
        var processName = group?.MostRecentWindow.ProcessName
            ?? appId[(appId.LastIndexOf(':') + 1)..];
        var displayName = CultureInfo.CurrentCulture.TextInfo.ToTitleCase(
            processName.Replace('-', ' ').Replace('_', ' '));
        var executablePath = group?.MostRecentWindow.ExecutablePath;
        return new AppDescriptor(appId, displayName)
        {
            ExecutablePath = executablePath,
            IconPath = executablePath,
            ProcessName = processName,
        };
    }
}
