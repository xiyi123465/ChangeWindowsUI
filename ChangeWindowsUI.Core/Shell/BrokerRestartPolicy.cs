namespace ChangeWindowsUI.Core.Shell;

public static class BrokerRestartPolicy
{
    public static bool ShouldRestartShell(
        bool parentExited,
        bool shutdownRequested,
        string? restartAumid)
    {
        return parentExited
            && !shutdownRequested
            && !string.IsNullOrWhiteSpace(restartAumid);
    }
}
