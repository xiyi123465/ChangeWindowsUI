using ChangeWindowsUI.Core.Shell;

namespace ChangeWindowsUI.Core.Workspaces;

public sealed class WorkspaceTransactionExecutor
{
    private readonly object _sync = new();
    private readonly SemaphoreSlim _switchLock = new(1, 1);
    private long _latestEpoch;
    private readonly HashSet<long> _minimizedByShell = [];

    public async Task<WorkspaceSwitchResult> ExecuteAsync(
        WorkspaceSwitchPlan plan,
        IWorkspaceWindowController controller,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plan);
        ArgumentNullException.ThrowIfNull(controller);

        if (plan.Epoch <= Volatile.Read(ref _latestEpoch))
        {
            return Failure(plan, "A newer workspace switch superseded this request.");
        }

        Interlocked.Exchange(ref _latestEpoch, plan.Epoch);
        await _switchLock.WaitAsync(cancellationToken);

        try
        {
            if (plan.Epoch != Volatile.Read(ref _latestEpoch))
            {
                return Failure(plan, "A newer workspace switch superseded this request.");
            }

            var minimized = new List<long>();
            var restored = new List<long>();

            foreach (var handle in plan.WindowsToMinimize)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (plan.Epoch != Volatile.Read(ref _latestEpoch))
                {
                    RollbackMinimize(controller, minimized, restored);
                    return Failure(plan, "A newer workspace switch superseded this request.");
                }

                if (!controller.IsWindowAvailable(handle))
                {
                    lock (_sync)
                    {
                        _minimizedByShell.Remove(handle);
                    }

                    continue;
                }

                if (!controller.Minimize(handle))
                {
                    RollbackMinimize(controller, minimized, restored);
                    return Failure(plan, $"Window {handle} could not be minimized.");
                }

                minimized.Add(handle);
                lock (_sync)
                {
                    _minimizedByShell.Add(handle);
                }
            }

            foreach (var handle in plan.WindowsToRestore)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (plan.Epoch != Volatile.Read(ref _latestEpoch))
                {
                    RollbackRestore(controller, minimized, restored);
                    return Failure(plan, "A newer workspace switch superseded this request.");
                }

                if (!controller.IsWindowAvailable(handle))
                {
                    lock (_sync)
                    {
                        _minimizedByShell.Remove(handle);
                    }

                    continue;
                }

                if (!controller.Restore(handle))
                {
                    RollbackRestore(controller, minimized, restored);
                    return Failure(plan, $"Window {handle} could not be restored.");
                }

                restored.Add(handle);
                lock (_sync)
                {
                    _minimizedByShell.Remove(handle);
                }
            }

            if (plan.Epoch != Volatile.Read(ref _latestEpoch))
            {
                RollbackRestore(controller, minimized, restored);
                return Failure(plan, "A newer workspace switch superseded this request.");
            }

            return new WorkspaceSwitchResult(
                plan.Epoch,
                true,
                minimized,
                restored,
                null);
        }
        finally
        {
            _switchLock.Release();
        }
    }

    public bool WasMinimizedByShell(long handle)
    {
        lock (_sync)
        {
            return _minimizedByShell.Contains(handle);
        }
    }

    private void RollbackMinimize(
        IWorkspaceWindowController controller,
        List<long> minimized,
        List<long> restored)
    {
        for (var index = minimized.Count - 1; index >= 0; index--)
        {
            var handle = minimized[index];

            if (controller.IsWindowAvailable(handle) && controller.Restore(handle))
            {
                restored.Add(handle);
                lock (_sync)
                {
                    _minimizedByShell.Remove(handle);
                }
            }
        }
    }

    private void RollbackRestore(
        IWorkspaceWindowController controller,
        List<long> minimized,
        List<long> restored)
    {
        for (var index = restored.Count - 1; index >= 0; index--)
        {
            var handle = restored[index];

            if (controller.IsWindowAvailable(handle) && controller.Minimize(handle))
            {
                lock (_sync)
                {
                    _minimizedByShell.Add(handle);
                }
            }
        }

        RollbackMinimize(controller, minimized, []);
    }

    private static WorkspaceSwitchResult Failure(
        WorkspaceSwitchPlan plan,
        string message)
    {
        return new WorkspaceSwitchResult(plan.Epoch, false, [], [], message);
    }
}
