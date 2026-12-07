using ChangeWindowsUI.Core.Workspaces;

namespace ChangeWindowsUI.Core.Tests;

public sealed class WorkspacePlannerTests
{
    [Fact]
    public void Plan_minimizes_visible_non_target_windows_and_restores_shell_minimized_targets()
    {
        ManagedWindow[] windows =
        [
            new ManagedWindow(1, "one", IsVisible: true, IsMinimized: false, IsMinimizedByShell: false),
            new ManagedWindow(2, "two", IsVisible: true, IsMinimized: false, IsMinimizedByShell: false),
            new ManagedWindow(3, "two", IsVisible: true, IsMinimized: false, IsMinimizedByShell: true),
            new ManagedWindow(4, "one", IsVisible: false, IsMinimized: true, IsMinimizedByShell: false),
        ];

        var plan = WorkspacePlanner.CreateSwitchPlan(
            "one",
            "two",
            epoch: 9,
            windows);

        Assert.Equal([1L], plan.WindowsToMinimize);
        Assert.Equal([3L], plan.WindowsToRestore);
        Assert.DoesNotContain(4, plan.WindowsToRestore);
    }

    [Fact]
    public void Plan_does_not_restore_windows_minimized_by_the_user()
    {
        ManagedWindow[] windows =
        [
            new(10, "work", IsVisible: false, IsMinimized: true, IsMinimizedByShell: false),
            new(11, "home", IsVisible: true, IsMinimized: false, IsMinimizedByShell: false),
        ];

        var plan = WorkspacePlanner.CreateSwitchPlan(
            "home",
            "work",
            epoch: 1,
            windows);

        Assert.Equal([11L], plan.WindowsToMinimize);
        Assert.Empty(plan.WindowsToRestore);
    }

    [Fact]
    public async Task Failed_minimize_rolls_back_windows_already_changed()
    {
        var controller = new FakeController
        {
            MinimizeFailures = { 2 },
        };
        var executor = new WorkspaceTransactionExecutor();
        var plan = new WorkspaceSwitchPlan(
            1,
            "home",
            "work",
            [1L, 2L],
            [3L]);

        var result = await executor.ExecuteAsync(plan, controller, CancellationToken.None);

        Assert.False(result.Succeeded);
        Assert.Equal([1L], controller.RestoreCalls);
        Assert.Contains(1, controller.MinimizeCalls);
    }

    [Fact]
    public async Task Closed_windows_are_removed_without_failing_the_transaction()
    {
        var controller = new FakeController
        {
            ClosedWindows = { 1 },
        };
        var executor = new WorkspaceTransactionExecutor();
        var plan = new WorkspaceSwitchPlan(
            1,
            "home",
            "work",
            [1L],
            [2L]);

        var result = await executor.ExecuteAsync(plan, controller, CancellationToken.None);

        Assert.True(result.Succeeded);
        Assert.Empty(result.MinimizedWindows);
        Assert.Equal([2L], result.RestoredWindows);
    }

    [Fact]
    public async Task A_newer_epoch_cancels_an_in_progress_older_switch()
    {
        var controller = new BlockingController();
        var executor = new WorkspaceTransactionExecutor();
        var first = Task.Run(() => executor.ExecuteAsync(
            new WorkspaceSwitchPlan(
                1,
                "home",
                "work",
                [1L],
                []),
            controller,
            CancellationToken.None));
        await controller.FirstMinimizeStarted.Task;

        var second = executor.ExecuteAsync(
            new WorkspaceSwitchPlan(
                2,
                "work",
                "home",
                [2L],
                []),
            controller,
            CancellationToken.None);

        controller.ReleaseFirstMinimize.TrySetResult();
        var firstResult = await first;
        var secondResult = await second;

        Assert.False(firstResult.Succeeded);
        Assert.Contains("newer", firstResult.Error, StringComparison.OrdinalIgnoreCase);
        Assert.True(secondResult.Succeeded);
    }

    private sealed class FakeController : IWorkspaceWindowController
    {
        public List<long> MinimizeCalls { get; } = [];

        public List<long> RestoreCalls { get; } = [];

        public HashSet<long> ClosedWindows { get; } = [];

        public HashSet<long> MinimizeFailures { get; } = [];

        public bool IsWindowAvailable(long handle) => !ClosedWindows.Contains(handle);

        public bool Minimize(long handle)
        {
            MinimizeCalls.Add(handle);
            return !MinimizeFailures.Contains(handle);
        }

        public bool Restore(long handle)
        {
            RestoreCalls.Add(handle);
            return true;
        }
    }

    private sealed class BlockingController : IWorkspaceWindowController
    {
        public TaskCompletionSource FirstMinimizeStarted { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource ReleaseFirstMinimize { get; } =
            new(TaskCreationOptions.RunContinuationsAsynchronously);

        private int _calls;

        public bool IsWindowAvailable(long handle) => true;

        public bool Minimize(long handle)
        {
            if (Interlocked.Increment(ref _calls) == 1)
            {
                FirstMinimizeStarted.TrySetResult();
                ReleaseFirstMinimize.Task.GetAwaiter().GetResult();
            }

            return true;
        }

        public bool Restore(long handle) => true;
    }
}
