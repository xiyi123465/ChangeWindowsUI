using System.Diagnostics;
using System.Text;
using ChangeWindowsUI.Broker.Windows;
using ChangeWindowsUI.Core.Shell;

namespace ChangeWindowsUI.Broker.Automation;

public sealed class MenuMirrorService
{
    private const uint MfByPosition = 0x00000400;
    private const uint MfSeparator = 0x00000800;
    private const uint MfDisabled = 0x00000001;
    private const uint MfPopup = 0x00000010;
    private const uint WmCommand = 0x0111;

    public MenuSnapshotMessage Capture(long windowHandle)
    {
        var handle = new nint(windowHandle);
        var foreground = handle == nint.Zero
            ? BrokerNativeMethods.GetForegroundWindow()
            : handle;

        if (foreground == nint.Zero || !BrokerNativeMethods.IsWindow(foreground))
        {
            return Fallback("No foreground window is available.");
        }

        BrokerNativeMethods.GetWindowThreadProcessId(foreground, out var processId);
        var applicationName = GetApplicationName(processId);
        var menu = BrokerNativeMethods.GetMenu(foreground);

        if (menu == nint.Zero)
        {
            return new MenuSnapshotMessage(
                applicationName,
                checked((int)processId),
                [],
                true,
                "The foreground application does not expose a Win32 menu bar.");
        }

        try
        {
            var items = CaptureMenu(menu, 0, "root");
            return new MenuSnapshotMessage(
                applicationName,
                checked((int)processId),
                items,
                false,
                null);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException
            or ArgumentOutOfRangeException)
        {
            return new MenuSnapshotMessage(
                applicationName,
                checked((int)processId),
                [],
                true,
                exception.Message);
        }
    }

    public MenuInvokeResult Invoke(long windowHandle, uint commandId)
    {
        var handle = new nint(windowHandle);

        if (handle == nint.Zero || !BrokerNativeMethods.IsWindow(handle))
        {
            return new MenuInvokeResult(false, "The target window is no longer available.");
        }

        var posted = BrokerNativeMethods.PostMessage(
            handle,
            WmCommand,
            new nint(commandId),
            nint.Zero);
        return posted
            ? new MenuInvokeResult(true, null)
            : new MenuInvokeResult(false, "Windows rejected the menu command.");
    }

    private static IReadOnlyList<MenuItemSnapshot> CaptureMenu(
        nint menu,
        int depth,
        string path)
    {
        if (depth > 3)
        {
            return [];
        }

        var count = BrokerNativeMethods.GetMenuItemCount(menu);

        if (count < 0 || count > 256)
        {
            throw new InvalidOperationException("The application menu has an invalid item count.");
        }

        var items = new List<MenuItemSnapshot>(count);

        for (var index = 0; index < count; index++)
        {
            var state = BrokerNativeMethods.GetMenuState(
                menu,
                checked((uint)index),
                MfByPosition);

            if ((state & MfSeparator) != 0)
            {
                continue;
            }

            var length = BrokerNativeMethods.GetMenuString(
                menu,
                checked((uint)index),
                null,
                0,
                MfByPosition);
            var label = new StringBuilder(Math.Max(1, length + 1));
            BrokerNativeMethods.GetMenuString(
                menu,
                checked((uint)index),
                label,
                label.Capacity,
                MfByPosition);
            var normalizedLabel = label
                .ToString()
                .Replace("&", string.Empty, StringComparison.Ordinal)
                .Replace("\t", "  ", StringComparison.Ordinal);
            var commandId = state & 0xFFFF;
            var childMenu = (state & MfPopup) != 0
                ? BrokerNativeMethods.GetSubMenu(menu, checked((uint)index))
                : nint.Zero;
            var children = childMenu == nint.Zero
                ? []
                : CaptureMenu(childMenu, depth + 1, $"{path}.{index}");

            items.Add(new MenuItemSnapshot(
                $"{path}.{index}",
                normalizedLabel,
                (state & MfDisabled) == 0,
                children,
                commandId));
        }

        return items;
    }

    private static string GetApplicationName(uint processId)
    {
        try
        {
            using var process = Process.GetProcessById(checked((int)processId));
            return process.ProcessName;
        }
        catch (ArgumentException)
        {
            return "Application";
        }
    }

    private static MenuSnapshotMessage Fallback(string reason)
    {
        return new MenuSnapshotMessage("Windows", 0, [], true, reason);
    }
}
