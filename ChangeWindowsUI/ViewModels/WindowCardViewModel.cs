using ChangeWindowsUI.Core.Shell;

namespace ChangeWindowsUI.ViewModels;

internal sealed class WindowCardViewModel
{
    internal WindowCardViewModel(WindowSnapshot snapshot, string workspaceId)
    {
        Handle = snapshot.Handle;
        Title = string.IsNullOrWhiteSpace(snapshot.Title)
            ? snapshot.AppId
            : snapshot.Title;
        ApplicationName = snapshot.AppId.Split(':', 2).Last();
        WorkspaceId = workspaceId;
        IsMinimizedByUser = snapshot.IsMinimized;
    }

    public long Handle { get; }

    public string Title { get; }

    public string ApplicationName { get; }

    public string WorkspaceId { get; internal set; }

    public bool IsMinimizedByUser { get; internal set; }

    public bool IsMinimizedByShell { get; internal set; }

    public string Initial => string.IsNullOrWhiteSpace(ApplicationName)
        ? "?"
        : ApplicationName[..1].ToUpperInvariant();

    public string Status => IsMinimizedByUser || IsMinimizedByShell
        ? "已最小化"
        : "运行中";

    internal void Update(WindowSnapshot snapshot, string workspaceId)
    {
        WorkspaceId = workspaceId;
        IsMinimizedByUser = snapshot.IsMinimized && !IsMinimizedByShell;
    }
}
