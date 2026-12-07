using ChangeWindowsUI.Broker.Automation;

namespace ChangeWindowsUI.Core.Tests;

public sealed class MenuMirrorServiceTests
{
    [Fact]
    public void Missing_window_returns_an_application_identity_fallback()
    {
        var service = new MenuMirrorService();

        var snapshot = service.Capture(0);

        Assert.True(snapshot.IsFallback);
        Assert.NotEmpty(snapshot.ApplicationName);
        Assert.Empty(snapshot.Items);
        Assert.NotNull(snapshot.Reason);
    }

    [Fact]
    public void Invoking_a_menu_command_for_a_closed_window_fails_without_throwing()
    {
        var service = new MenuMirrorService();

        var result = service.Invoke(0, 100);

        Assert.False(result.Success);
        Assert.False(string.IsNullOrWhiteSpace(result.Error));
    }
}
