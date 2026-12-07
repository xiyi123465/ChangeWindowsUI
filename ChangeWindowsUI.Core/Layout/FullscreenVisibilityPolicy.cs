namespace ChangeWindowsUI.Core.Layout;

public static class FullscreenVisibilityPolicy
{
    public static bool IsExclusiveFullscreen(
        bool coversMonitor,
        bool hasCaption,
        bool isMaximized)
    {
        return coversMonitor && !hasCaption && !isMaximized;
    }
}
