using System.Collections.ObjectModel;
using System.Text.Json;
using ChangeWindowsUI.Core.Services;
using ChangeWindowsUI.Core.Shell;
using ChangeWindowsUI.Core.Workspaces;

namespace ChangeWindowsUI.ViewModels;

internal sealed class WorkspaceShellViewModel
{
    private readonly IShellBrokerClient? _brokerClient;
    private readonly IWindowService _windowService;
    private readonly DockViewModel _dockViewModel;
    private readonly Dictionary<long, string> _assignments = [];
    private readonly HashSet<long> _shellMinimized = [];
    private long _epoch;

    internal WorkspaceShellViewModel(
        IShellBrokerClient? brokerClient,
        IWindowService windowService,
        DockViewModel dockViewModel)
    {
        _brokerClient = brokerClient;
        _windowService = windowService;
        _dockViewModel = dockViewModel;

        var names = dockViewModel.Settings.WorkspaceNames.Count == 0
            ? new[] { "工作区 1" }
            : dockViewModel.Settings.WorkspaceNames.ToArray();

        for (var index = 0; index < names.Length; index++)
        {
            Workspaces.Add(new WorkspaceDefinition(
                $"workspace-{index + 1}",
                names[index]));
        }

        CurrentWorkspaceId = Workspaces[0].Id;
    }

    internal ObservableCollection<WorkspaceDefinition> Workspaces { get; } = [];

    internal ObservableCollection<WindowCardViewModel> Windows { get; } = [];

    internal string CurrentWorkspaceId { get; private set; }

    internal WorkspaceDefinition CurrentWorkspace =>
        Workspaces.First(workspace => workspace.Id == CurrentWorkspaceId);

    internal async Task RefreshWindowsAsync(
        CancellationToken cancellationToken = default)
    {
        var snapshots = await GetWindowSnapshotsAsync(cancellationToken);
        var liveHandles = snapshots.Select(snapshot => snapshot.Handle).ToHashSet();

        foreach (var staleHandle in _assignments.Keys.Where(handle => !liveHandles.Contains(handle)))
        {
            _assignments.Remove(staleHandle);
            _shellMinimized.Remove(staleHandle);
        }

        Windows.Clear();

        foreach (var snapshot in snapshots)
        {
            if (!_assignments.TryGetValue(snapshot.Handle, out var workspaceId))
            {
                workspaceId = CurrentWorkspaceId;
                _assignments[snapshot.Handle] = workspaceId;
            }

            var card = new WindowCardViewModel(snapshot, workspaceId)
            {
                IsMinimizedByShell = _shellMinimized.Contains(snapshot.Handle),
            };
            Windows.Add(card);
        }
    }

    internal IReadOnlyList<WindowCardViewModel> GetWorkspaceWindows(string workspaceId)
    {
        return Windows
            .Where(window => window.WorkspaceId == workspaceId)
            .ToArray();
    }

    internal async Task<WorkspaceSwitchResult> SwitchToAsync(
        string workspaceId,
        CancellationToken cancellationToken = default)
    {
        if (!Workspaces.Any(workspace => workspace.Id == workspaceId))
        {
            return new WorkspaceSwitchResult(
                _epoch,
                false,
                [],
                [],
                "The requested workspace no longer exists.");
        }

        if (workspaceId == CurrentWorkspaceId)
        {
            return new WorkspaceSwitchResult(_epoch, true, [], [], null);
        }

        await RefreshWindowsAsync(cancellationToken);
        var planEpoch = Interlocked.Increment(ref _epoch);
        var managedWindows = Windows
            .Select(window => new ManagedWindow(
                window.Handle,
                window.WorkspaceId,
                IsVisible: !window.IsMinimizedByUser && !window.IsMinimizedByShell,
                IsMinimized: window.IsMinimizedByUser || window.IsMinimizedByShell,
                IsMinimizedByShell: window.IsMinimizedByShell))
            .ToArray();
        var plan = WorkspacePlanner.CreateSwitchPlan(
            CurrentWorkspaceId,
            workspaceId,
            planEpoch,
            managedWindows);
        WorkspaceSwitchResult result;

        if (_brokerClient is { IsConnected: true })
        {
            try
            {
                var response = await _brokerClient.SendAsync(
                    BrokerMessageType.WorkspaceSwitch,
                    new WorkspaceSwitchMessage(
                        plan.Epoch,
                        plan.WindowsToMinimize,
                        plan.WindowsToRestore),
                    cancellationToken);
                result = response.Payload.Deserialize<WorkspaceSwitchResult>(
                    BrokerProtocol.SerializerOptions)
                    ?? new WorkspaceSwitchResult(
                        plan.Epoch,
                        false,
                        [],
                        [],
                        "The broker returned an empty workspace result.");
            }
            catch (Exception exception) when (
                exception is IOException
                or TimeoutException
                or InvalidOperationException)
            {
                result = new WorkspaceSwitchResult(
                    plan.Epoch,
                    false,
                    [],
                    [],
                    exception.Message);
            }
        }
        else
        {
            result = await ExecuteLocalSwitchAsync(plan, cancellationToken);
        }

        if (result.Succeeded)
        {
            CurrentWorkspaceId = workspaceId;

            foreach (var handle in result.MinimizedWindows)
            {
                _shellMinimized.Add(handle);
            }

            foreach (var handle in result.RestoredWindows)
            {
                _shellMinimized.Remove(handle);
            }
        }

        return result;
    }

    internal async Task<WorkspaceDefinition> CreateWorkspaceAsync(string name)
    {
        var id = $"workspace-{Guid.NewGuid():N}";
        var workspace = new WorkspaceDefinition(
            id,
            string.IsNullOrWhiteSpace(name) ? $"工作区 {Workspaces.Count + 1}" : name.Trim());
        Workspaces.Add(workspace);
        await PersistWorkspaceNamesAsync();
        return workspace;
    }

    internal async Task<bool> RenameWorkspaceAsync(string workspaceId, string name)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return false;
        }

        var index = Workspaces
            .Select((workspace, index) => (workspace, index))
            .Where(entry => entry.workspace.Id == workspaceId)
            .Select(entry => entry.index)
            .DefaultIfEmpty(-1)
            .First();

        if (index < 0 || index >= Workspaces.Count)
        {
            return false;
        }

        Workspaces[index] = Workspaces[index] with { Name = name.Trim() };
        await PersistWorkspaceNamesAsync();
        return true;
    }

    internal async Task<bool> DeleteWorkspaceAsync(string workspaceId)
    {
        if (Workspaces.Count == 1 || workspaceId == "workspace-1")
        {
            return false;
        }

        var workspace = Workspaces.FirstOrDefault(item => item.Id == workspaceId);

        if (workspace is null)
        {
            return false;
        }

        Workspaces.Remove(workspace);

        foreach (var handle in _assignments
                     .Where(entry => entry.Value == workspaceId)
                     .Select(entry => entry.Key)
                     .ToArray())
        {
            _assignments[handle] = "workspace-1";
        }

        if (CurrentWorkspaceId == workspaceId)
        {
            CurrentWorkspaceId = "workspace-1";
        }

        await PersistWorkspaceNamesAsync();
        return true;
    }

    internal void MoveWindow(long handle, string workspaceId)
    {
        if (Workspaces.Any(workspace => workspace.Id == workspaceId))
        {
            _assignments[handle] = workspaceId;
            var card = Windows.FirstOrDefault(window => window.Handle == handle);

            if (card is not null)
            {
                card.WorkspaceId = workspaceId;
            }
        }
    }

    private async Task<IReadOnlyList<WindowSnapshot>> GetWindowSnapshotsAsync(
        CancellationToken cancellationToken)
    {
        if (_brokerClient is { IsConnected: true })
        {
            try
            {
                var response = await _brokerClient.SendAsync(
                    BrokerMessageType.WindowSnapshot,
                    new { },
                    cancellationToken);
                var message = response.Payload.Deserialize<WindowSnapshotMessage>(
                    BrokerProtocol.SerializerOptions);

                if (message is not null)
                {
                    return message.Windows;
                }
            }
            catch (Exception exception) when (
                exception is IOException
                or TimeoutException
                or InvalidOperationException)
            {
            }
        }

        return _windowService.GetWindows()
            .Select(window => new WindowSnapshot(
                window.Handle.ToInt64(),
                window.ProcessId,
                window.AppId,
                window.Title,
                0,
                0,
                0,
                0,
                0,
                true,
                window.IsMinimized,
                false,
                false))
            .ToArray();
    }

    private async Task<WorkspaceSwitchResult> ExecuteLocalSwitchAsync(
        WorkspaceSwitchPlan plan,
        CancellationToken cancellationToken)
    {
        var controller = new WindowServiceWorkspaceController(_windowService);
        var executor = new WorkspaceTransactionExecutor();
        return await executor.ExecuteAsync(plan, controller, cancellationToken);
    }

    private async Task PersistWorkspaceNamesAsync()
    {
        await _dockViewModel.UpdateSettingsAsync(
            _dockViewModel.Settings with
            {
                WorkspaceNames = Workspaces.Select(workspace => workspace.Name).ToArray(),
            });
    }

    private sealed class WindowServiceWorkspaceController(
        IWindowService windowService) : IWorkspaceWindowController
    {
        public bool IsWindowAvailable(long handle) =>
            windowService.GetWindows().Any(window => window.Handle.ToInt64() == handle);

        public bool Minimize(long handle)
        {
            var window = windowService.GetWindows()
                .FirstOrDefault(item => item.Handle.ToInt64() == handle);

            if (window is null)
            {
                return false;
            }

            windowService.Minimize(window);
            return true;
        }

        public bool Restore(long handle)
        {
            var window = windowService.GetWindows()
                .FirstOrDefault(item => item.Handle.ToInt64() == handle);

            if (window is null)
            {
                return false;
            }

            windowService.Restore(window);
            return true;
        }
    }
}
