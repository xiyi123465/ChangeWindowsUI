namespace ChangeWindowsUI.Core.Shell;

public enum BrokerMessageType
{
    Hello,
    Welcome,
    Heartbeat,
    WindowSnapshot,
    MenuSnapshot,
    MenuInvoke,
    WorkspaceSwitch,
    SystemState,
    Error,
    Shutdown,
}
