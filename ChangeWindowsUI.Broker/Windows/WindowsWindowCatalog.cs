using System.Text;
using ChangeWindowsUI.Core.Shell;

namespace ChangeWindowsUI.Broker.Windows;

public sealed class WindowsWindowCatalog
{
    private readonly BrokerNativeMethods.EnumWindowsProc _callback;
    private readonly List<WindowSnapshot> _windows = [];

    public WindowsWindowCatalog()
    {
        _callback = OnEnumWindow;
    }

    public WindowSnapshotMessage GetSnapshot()
    {
        _windows.Clear();
        BrokerNativeMethods.EnumWindows(_callback, nint.Zero);

        var foreground = BrokerNativeMethods.GetForegroundWindow();
        BrokerNativeMethods.GetWindowThreadProcessId(foreground, out var foregroundProcessId);
        return new WindowSnapshotMessage(
            checked((int)foregroundProcessId),
            _windows.ToArray());
    }

    private bool OnEnumWindow(nint windowHandle, nint parameter)
    {
        if (!BrokerNativeMethods.IsWindowVisible(windowHandle)
            || BrokerNativeMethods.DwmGetWindowAttribute(
                windowHandle,
                BrokerNativeMethods.DwmwaCloaked,
                out var cloaked,
                sizeof(int)) != 0
            || cloaked != 0)
        {
            return true;
        }

        var extendedStyle = BrokerNativeMethods.GetWindowLongPtr(
            windowHandle,
            BrokerNativeMethods.GwlExStyle).ToInt64();

        if ((extendedStyle & BrokerNativeMethods.WsExToolWindow) != 0)
        {
            return true;
        }

        var titleLength = BrokerNativeMethods.GetWindowTextLength(windowHandle);

        if (titleLength <= 0)
        {
            return true;
        }

        BrokerNativeMethods.GetWindowThreadProcessId(windowHandle, out var processId);

        if (processId == Environment.ProcessId)
        {
            return true;
        }

        var title = new StringBuilder(titleLength + 1);
        BrokerNativeMethods.GetWindowText(windowHandle, title, title.Capacity);
        BrokerNativeMethods.GetWindowRect(windowHandle, out var rectangle);
        var processPath = TryGetProcessPath(processId);
        var executableName = string.IsNullOrWhiteSpace(processPath)
            ? $"process-{processId}"
            : Path.GetFileNameWithoutExtension(processPath);

        if (string.Equals(
            executableName,
            "ChangeWindowsUI",
            StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var monitor = BrokerNativeMethods.MonitorFromWindow(
            windowHandle,
            BrokerNativeMethods.MonitorDefaultToNearest);
        var width = Math.Max(0, rectangle.Right - rectangle.Left);
        var height = Math.Max(0, rectangle.Bottom - rectangle.Top);

        _windows.Add(new WindowSnapshot(
            windowHandle.ToInt64(),
            checked((int)processId),
            $"exe:{executableName}".ToLowerInvariant(),
            title.ToString(),
            unchecked((int)monitor.ToInt64()),
            rectangle.Left,
            rectangle.Top,
            width,
            height,
            true,
            BrokerNativeMethods.IsIconic(windowHandle),
            false,
            false));
        return true;
    }

    private static string? TryGetProcessPath(uint processId)
    {
        var processHandle = BrokerNativeMethods.OpenProcess(
            BrokerNativeMethods.ProcessQueryLimitedInformation,
            false,
            processId);

        if (processHandle == nint.Zero)
        {
            return null;
        }

        try
        {
            var capacity = 1024u;
            var path = new StringBuilder((int)capacity);
            return BrokerNativeMethods.QueryFullProcessImageName(
                processHandle,
                0,
                path,
                ref capacity)
                ? path.ToString()
                : null;
        }
        finally
        {
            BrokerNativeMethods.CloseHandle(processHandle);
        }
    }
}
