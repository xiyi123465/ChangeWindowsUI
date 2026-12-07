using System.Runtime.InteropServices;

namespace ChangeWindowsUI.Broker.System;

public sealed class NativeSystemSurfaceAdapter : ISystemSurfaceAdapter
{
    private const uint AbsAutoHide = 0x00000001;
    private const uint AbmGetState = 0x00000004;
    private const uint AbmSetState = 0x0000000A;
    private const int SwHide = 0;
    private const int SwShow = 5;

    public SystemSurfaceSnapshot Capture()
    {
        var data = CreateAppBarData();
        var state = (uint)SHAppBarMessage(AbmGetState, ref data);
        var desktopIcons = FindDesktopIconList();
        return new SystemSurfaceSnapshot(
            (state & AbsAutoHide) != 0,
            desktopIcons != nint.Zero && !IsWindowVisible(desktopIcons));
    }

    public bool SetTaskbarAutoHide(bool enabled)
    {
        var currentData = CreateAppBarData();
        var current = (int)SHAppBarMessage(AbmGetState, ref currentData);
        var target = enabled
            ? (int)((current & ~3) | AbsAutoHide)
            : current & ~(int)AbsAutoHide;
        var targetData = CreateAppBarData();
        targetData.Parameter = target;
        return SHAppBarMessage(AbmSetState, ref targetData) != 0;
    }

    public bool SetDesktopIconsHidden(bool hidden)
    {
        var desktopIcons = FindDesktopIconList();

        if (desktopIcons == nint.Zero)
        {
            return false;
        }

        ShowWindow(desktopIcons, hidden ? SwHide : SwShow);
        return IsWindowVisible(desktopIcons) != hidden;
    }

    public bool Restore(SystemSurfaceSnapshot snapshot)
    {
        var taskbar = SetTaskbarAutoHide(snapshot.TaskbarAutoHide);
        var desktop = SetDesktopIconsHidden(snapshot.DesktopIconsHidden);
        return taskbar && desktop;
    }

    private static nint FindDesktopIconList()
    {
        var progman = FindWindow("Progman", null);
        var view = progman == nint.Zero
            ? nint.Zero
            : FindWindowEx(progman, nint.Zero, "SHELLDLL_DefView", null);

        if (view == nint.Zero)
        {
            var worker = nint.Zero;

            while ((worker = FindWindowEx(nint.Zero, worker, "WorkerW", null)) != nint.Zero)
            {
                view = FindWindowEx(worker, nint.Zero, "SHELLDLL_DefView", null);

                if (view != nint.Zero)
                {
                    break;
                }
            }
        }

        return view == nint.Zero
            ? nint.Zero
            : FindWindowEx(view, nint.Zero, "SysListView32", null);
    }

    private static AppBarData CreateAppBarData()
    {
        return new AppBarData
        {
            Size = (uint)Marshal.SizeOf<AppBarData>(),
        };
    }

    [DllImport("shell32.dll")]
    private static extern nuint SHAppBarMessage(uint message, ref AppBarData data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindow(string className, string? windowName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint FindWindowEx(
        nint parent,
        nint childAfter,
        string className,
        string? windowName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool IsWindowVisible(nint windowHandle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint windowHandle, int command);

    [StructLayout(LayoutKind.Sequential)]
    private struct AppBarData
    {
        internal uint Size;
        internal nint WindowHandle;
        internal uint CallbackMessage;
        internal uint Edge;
        internal Rect Rectangle;
        internal nint Parameter;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct Rect
    {
        internal int Left;
        internal int Top;
        internal int Right;
        internal int Bottom;
    }
}
