using ChangeWindowsUI.Core.Workspaces;

namespace ChangeWindowsUI.Broker.Windows;

public sealed class NativeWorkspaceWindowController : IWorkspaceWindowController
{
    public bool IsWindowAvailable(long handle)
    {
        return handle != 0 && BrokerNativeMethods.IsWindow(new nint(handle));
    }

    public bool Minimize(long handle)
    {
        return BrokerNativeMethods.ShowWindow(
            new nint(handle),
            BrokerNativeMethods.SwMinimize);
    }

    public bool Restore(long handle)
    {
        return BrokerNativeMethods.ShowWindow(
            new nint(handle),
            BrokerNativeMethods.SwRestore);
    }
}
