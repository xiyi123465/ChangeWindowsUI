using ChangeWindowsUI.Core.Layout;

namespace ChangeWindowsUI.Core.Tests;

public sealed class FullscreenVisibilityPolicyTests
{
    [Fact]
    public void Maximized_captioned_desktop_windows_are_not_treated_as_fullscreen()
    {
        Assert.False(FullscreenVisibilityPolicy.IsExclusiveFullscreen(
            coversMonitor: true,
            hasCaption: true,
            isMaximized: false));
    }

    [Fact]
    public void Maximized_windows_with_custom_chrome_are_not_treated_as_fullscreen()
    {
        Assert.False(FullscreenVisibilityPolicy.IsExclusiveFullscreen(
            coversMonitor: true,
            hasCaption: false,
            isMaximized: true));
    }

    [Fact]
    public void Borderless_windows_covering_the_monitor_are_treated_as_fullscreen()
    {
        Assert.True(FullscreenVisibilityPolicy.IsExclusiveFullscreen(
            coversMonitor: true,
            hasCaption: false,
            isMaximized: false));
    }
}
