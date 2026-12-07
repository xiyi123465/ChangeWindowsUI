namespace ChangeWindowsUI.Core.Runtime;

public static class DockWindowEventFilter
{
    public static bool ShouldRefresh(
        bool isForegroundEvent,
        int objectId,
        int childId,
        nint windowHandle)
    {
        if (windowHandle == nint.Zero)
        {
            return false;
        }

        return isForegroundEvent || (objectId == 0 && childId == 0);
    }
}
