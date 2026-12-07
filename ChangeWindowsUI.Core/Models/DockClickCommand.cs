namespace ChangeWindowsUI.Core.Models;

public sealed record DockClickCommand(
    DockActionKind Kind,
    AppDescriptor App,
    WindowDescriptor? TargetWindow = null);
