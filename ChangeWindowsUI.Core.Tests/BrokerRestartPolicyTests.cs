using ChangeWindowsUI.Core.Shell;

namespace ChangeWindowsUI.Core.Tests;

public sealed class BrokerRestartPolicyTests
{
    [Fact]
    public void Restarts_the_shell_when_the_ui_process_disappears_unexpectedly()
    {
        Assert.True(BrokerRestartPolicy.ShouldRestartShell(
            parentExited: true,
            shutdownRequested: false,
            restartAumid: "ChangeWindowsUI!App"));
    }

    [Fact]
    public void Does_not_restart_after_an_intentional_shutdown()
    {
        Assert.False(BrokerRestartPolicy.ShouldRestartShell(
            parentExited: true,
            shutdownRequested: true,
            restartAumid: "ChangeWindowsUI!App"));
    }

    [Fact]
    public void Does_not_restart_without_a_packaged_application_id()
    {
        Assert.False(BrokerRestartPolicy.ShouldRestartShell(
            parentExited: true,
            shutdownRequested: false,
            restartAumid: " "));
    }
}
