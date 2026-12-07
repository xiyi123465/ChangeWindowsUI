namespace ChangeWindowsUI.Core.Shell;

public sealed record HeartbeatMessage(DateTimeOffset SentAt);

public sealed record WindowSnapshotMessage(
    int ForegroundProcessId,
    IReadOnlyList<WindowSnapshot> Windows);

public sealed record WindowSnapshot(
    long Handle,
    int ProcessId,
    string AppId,
    string Title,
    int DisplayId,
    int Left,
    int Top,
    int Width,
    int Height,
    bool IsVisible,
    bool IsMinimized,
    bool IsFullscreen,
    bool IsCloaked);

public sealed record MenuItemSnapshot(
    string Id,
    string Label,
    bool IsEnabled,
    IReadOnlyList<MenuItemSnapshot> Children);

public sealed record MenuSnapshotMessage(
    string ApplicationName,
    int ProcessId,
    IReadOnlyList<MenuItemSnapshot> Items,
    bool IsFallback,
    string? Reason);

public sealed record WorkspaceSwitchMessage(
    long Epoch,
    IReadOnlyList<long> WindowsToMinimize,
    IReadOnlyList<long> WindowsToRestore);

public sealed record WorkspaceSwitchResult(
    long Epoch,
    bool Succeeded,
    IReadOnlyList<long> MinimizedWindows,
    IReadOnlyList<long> RestoredWindows,
    string? Error);

public sealed record SystemStateMessage(
    bool TaskbarAutoHideApplied,
    bool DesktopIconsHidden,
    string RecoveryJournalPath);
