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

    [Theory]
    [InlineData("Progman")]
    [InlineData("WorkerW")]
    [InlineData("SHELLDLL_DefView")]
    [InlineData("Shell_TrayWnd")]
    [InlineData("Shell_SecondaryTrayWnd")]
    public void Windows_desktop_shell_classes_are_never_treated_as_fullscreen(
        string className)
    {
        Assert.False(FullscreenVisibilityPolicy.IsExclusiveFullscreen(
            coversMonitor: true,
            hasCaption: false,
            isMaximized: false,
            isShellWindow: FullscreenVisibilityPolicy.IsDesktopShellClass(className)));
    }

    [Fact]
    public void A_fullscreen_application_can_still_hide_the_dock()
    {
        Assert.True(FullscreenVisibilityPolicy.IsExclusiveFullscreen(
            coversMonitor: true,
            hasCaption: false,
            isMaximized: false,
            isShellWindow: false));
    }
}
