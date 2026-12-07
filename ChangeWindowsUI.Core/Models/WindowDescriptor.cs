namespace ChangeWindowsUI.Core.Models;

public sealed record WindowDescriptor(
    nint Handle,
    int ProcessId,
    string AppId,
    string Title,
    bool IsMinimized,
    long ActivationSequence)
{
    public string? ExecutablePath { get; init; }

    public string? ProcessName { get; init; }
}
