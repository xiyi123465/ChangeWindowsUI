namespace ChangeWindowsUI.Core.Layout;

public static class FullscreenVisibilityPolicy
{
    public static bool IsExclusiveFullscreen(
        bool coversMonitor,
        bool hasCaption,
        bool isMaximized,
        bool isShellWindow = false)
    {
        return coversMonitor && !hasCaption && !isMaximized && !isShellWindow;
    }

    public static bool IsDesktopShellClass(string? className)
    {
        return className is
            "Progman" or
            "WorkerW" or
            "SHELLDLL_DefView" or
            "Shell_TrayWnd" or
            "Shell_SecondaryTrayWnd" or
            "NotifyIconOverflowWindow";
    }
}
