namespace ChangeWindowsUI.Core.Shell;

public enum BrokerMessageType
{
    Hello,
    Welcome,
    Heartbeat,
    WindowSnapshot,
    MenuSnapshot,
    WorkspaceSwitch,
    SystemState,
    Error,
    Shutdown,
}
