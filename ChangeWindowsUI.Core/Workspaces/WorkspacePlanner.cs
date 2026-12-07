namespace ChangeWindowsUI.Core.Workspaces;

public static class WorkspacePlanner
{
    public static WorkspaceSwitchPlan CreateSwitchPlan(
        string fromWorkspaceId,
        string toWorkspaceId,
        long epoch,
        IReadOnlyList<ManagedWindow> windows)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(fromWorkspaceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(toWorkspaceId);
        ArgumentNullException.ThrowIfNull(windows);

        var minimize = windows
            .Where(window =>
                !string.Equals(
                    window.WorkspaceId,
                    toWorkspaceId,
                    StringComparison.Ordinal)
                && window.IsVisible
                && !window.IsMinimized
                && !window.IsMinimizedByShell)
            .Select(window => window.Handle)
            .Distinct()
            .ToArray();
        var restore = windows
            .Where(window =>
                string.Equals(
                    window.WorkspaceId,
                    toWorkspaceId,
                    StringComparison.Ordinal)
                && window.IsMinimizedByShell)
            .Select(window => window.Handle)
            .Distinct()
            .ToArray();

        return new WorkspaceSwitchPlan(
            epoch,
            fromWorkspaceId,
            toWorkspaceId,
            minimize,
            restore);
    }
}
