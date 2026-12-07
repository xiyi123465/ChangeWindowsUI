namespace ChangeWindowsUI.Core.Workspaces;

public sealed record ManagedWindow(
    long Handle,
    string WorkspaceId,
    bool IsVisible,
    bool IsMinimized,
    bool IsMinimizedByShell);

public sealed record WorkspaceDefinition(string Id, string Name);

public sealed record WorkspaceSwitchPlan(
    long Epoch,
    string FromWorkspaceId,
    string ToWorkspaceId,
    IReadOnlyList<long> WindowsToMinimize,
    IReadOnlyList<long> WindowsToRestore);

public interface IWorkspaceWindowController
{
    bool IsWindowAvailable(long handle);

    bool Minimize(long handle);

    bool Restore(long handle);
}
