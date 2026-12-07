using System.Runtime.InteropServices;

namespace ChangeWindowsUI.Services;

internal sealed class TrayIconService : IDisposable
{
    private const uint NimAdd = 0x00000000;
    private const uint NimDelete = 0x00000002;
    private const uint NifMessage = 0x00000001;
    private const uint NifIcon = 0x00000002;
    private const uint NifTip = 0x00000004;
    private const uint WmApp = 0x8000;
    private const uint WmNull = 0x0000;
    private const uint WmRButtonUp = 0x0205;
    private const uint WmLButtonDblClk = 0x0203;
    private const uint TpmReturnCommand = 0x0100;
    private const uint TpmRightButton = 0x0002;
    private const uint TpmBottomAlign = 0x0020;
    private const uint MfString = 0x00000000;
    private const uint MfSeparator = 0x00000800;
    private const uint ImageIcon = 1;
    private const uint LrLoadFromFile = 0x00000010;
    private const uint LrDefaultSize = 0x00000040;
    private const int IdShowDock = 1001;
    private const int IdSettings = 1002;
    private const int IdToggleAnimations = 1003;
    private const int IdExit = 1004;
    private const int IdRestoreWindows = 1005;
    private const int IdLaunchpad = 1006;
    private static readonly nint HwndMessage = new(-3);

    private readonly WndProcDelegate _windowProcedure;
    private readonly uint _taskbarCreatedMessage;
    private readonly string _windowClassName = $"ChangeWindowsUITray-{Guid.NewGuid():N}";
    private NotifyIconData _iconData;
    private nint _windowHandle;
    private nint _iconHandle;
    private bool _disposed;
    private bool _animationsPaused;

    internal TrayIconService(string iconPath)
    {
        _windowProcedure = WindowProcedure;
        _taskbarCreatedMessage = RegisterWindowMessage("TaskbarCreated");
        CreateMessageWindow();
        _iconHandle = LoadIconHandle(iconPath);
        AddIcon();
    }

    internal event EventHandler? ShowDockRequested;

    internal event EventHandler? SettingsRequested;

    internal event EventHandler<bool>? AnimationsToggled;

    internal event EventHandler? ExitRequested;

    internal event EventHandler? RestoreWindowsRequested;

    internal event EventHandler? LaunchpadRequested;

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_iconData.Size > 0)
        {
            Shell_NotifyIcon(NimDelete, ref _iconData);
        }

        if (_windowHandle != nint.Zero)
        {
            DestroyWindow(_windowHandle);
        }

        if (_iconHandle != nint.Zero)
        {
            DestroyIcon(_iconHandle);
        }

        _disposed = true;
    }

    private void CreateMessageWindow()
    {
        var moduleHandle = GetModuleHandle(null);
        var windowClass = new WindowClassEx
        {
            Size = (uint)Marshal.SizeOf<WindowClassEx>(),
            Instance = moduleHandle,
            ClassName = _windowClassName,
            WindowProcedure = _windowProcedure,
        };

        if (RegisterClassEx(ref windowClass) == 0)
        {
            throw new InvalidOperationException("无法注册托盘消息窗口。");
        }

        _windowHandle = CreateWindowEx(
            0,
            _windowClassName,
            "ChangeWindowsUI tray",
            0,
            0,
            0,
            0,
            0,
            HwndMessage,
            nint.Zero,
            moduleHandle,
            nint.Zero);

        if (_windowHandle == nint.Zero)
        {
            throw new InvalidOperationException("无法创建托盘消息窗口。");
        }
    }

    private void AddIcon()
    {
        _iconData = new NotifyIconData
        {
            Size = (uint)Marshal.SizeOf<NotifyIconData>(),
            WindowHandle = _windowHandle,
            Id = 1,
            Flags = NifMessage | NifIcon | NifTip,
            CallbackMessage = WmApp + 20,
            Icon = _iconHandle,
            Tip = "ChangeWindowsUI Dock",
        };

        var registered = Shell_NotifyIcon(NimAdd, ref _iconData);
        AppLog.Write("tray-icon-registered", registered.ToString());
    }

    private nint WindowProcedure(
        nint windowHandle,
        uint message,
        nint wordParameter,
        nint longParameter)
    {
        if (message == _taskbarCreatedMessage)
        {
            AddIcon();
            return nint.Zero;
        }

        if (message == WmApp + 20)
        {
            var notification = (uint)(longParameter.ToInt64() & 0xFFFF);

            if (notification == WmLButtonDblClk)
            {
                ShowDockRequested?.Invoke(this, EventArgs.Empty);
                return nint.Zero;
            }

            if (notification == WmRButtonUp)
            {
                ShowContextMenu();
                return nint.Zero;
            }
        }

        return DefWindowProc(windowHandle, message, wordParameter, longParameter);
    }

    private void ShowContextMenu()
    {
        GetCursorPos(out var cursorPosition);
        var menu = CreatePopupMenu();

        if (menu == nint.Zero)
        {
            return;
        }

        try
        {
            AppendMenu(menu, MfString, IdShowDock, "显示 Dock");
            AppendMenu(menu, MfString, IdLaunchpad, "打开启动台");
            AppendMenu(menu, MfString, IdSettings, "设置");
            AppendMenu(menu, MfString, IdRestoreWindows, "暂停外壳并恢复 Windows");
            AppendMenu(
                menu,
                MfString,
                IdToggleAnimations,
                _animationsPaused ? "恢复动画" : "暂停动画");
            AppendMenu(menu, MfSeparator, 0, null);
            AppendMenu(menu, MfString, IdExit, "退出");

            SetForegroundWindow(_windowHandle);
            var command = TrackPopupMenu(
                menu,
                TpmReturnCommand | TpmRightButton | TpmBottomAlign,
                cursorPosition.X,
                cursorPosition.Y,
                0,
                _windowHandle,
                nint.Zero);
            PostMessage(_windowHandle, WmNull, nint.Zero, nint.Zero);

            switch (command)
            {
                case IdShowDock:
                    ShowDockRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case IdLaunchpad:
                    LaunchpadRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case IdSettings:
                    SettingsRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case IdRestoreWindows:
                    RestoreWindowsRequested?.Invoke(this, EventArgs.Empty);
                    break;
                case IdToggleAnimations:
                    _animationsPaused = !_animationsPaused;
                    AnimationsToggled?.Invoke(this, _animationsPaused);
                    break;
                case IdExit:
                    ExitRequested?.Invoke(this, EventArgs.Empty);
                    break;
            }
        }
        finally
        {
            DestroyMenu(menu);
        }
    }

    private static nint LoadIconHandle(string iconPath)
    {
        if (File.Exists(iconPath))
        {
            var icon = LoadImage(
                nint.Zero,
                iconPath,
                ImageIcon,
                0,
                0,
                LrLoadFromFile | LrDefaultSize);

            if (icon != nint.Zero)
            {
                return icon;
            }
        }

        return LoadIcon(nint.Zero, new nint(32512));
    }

    private delegate nint WndProcDelegate(
        nint windowHandle,
        uint message,
        nint wordParameter,
        nint longParameter);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClassEx
    {
        internal uint Size;
        internal uint Style;
        internal WndProcDelegate WindowProcedure;
        internal int ClassExtra;
        internal int WindowExtra;
        internal nint Instance;
        internal nint Icon;
        internal nint Cursor;
        internal nint Background;
        internal string? MenuName;
        internal string ClassName;
        internal nint SmallIcon;
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct NotifyIconData
    {
        internal uint Size;
        internal nint WindowHandle;
        internal uint Id;
        internal uint Flags;
        internal uint CallbackMessage;
        internal nint Icon;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 128)]
        internal string Tip;

        internal uint State;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 256)]
        internal string Info;

        internal uint TimeoutOrVersion;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 64)]
        internal string InfoTitle;

        internal uint InfoFlags;
        internal Guid GuidItem;
        internal nint BalloonIcon;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct CursorPoint
    {
        internal int X;
        internal int Y;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern nint GetModuleHandle(string? moduleName);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern ushort RegisterClassEx(ref WindowClassEx windowClass);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint CreateWindowEx(
        uint extendedStyle,
        string className,
        string windowName,
        uint style,
        int x,
        int y,
        int width,
        int height,
        nint parent,
        nint menu,
        nint instance,
        nint parameter);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyWindow(nint windowHandle);

    [DllImport("user32.dll")]
    private static extern nint DefWindowProc(
        nint windowHandle,
        uint message,
        nint wordParameter,
        nint longParameter);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern uint RegisterWindowMessage(string message);

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool Shell_NotifyIcon(uint message, ref NotifyIconData data);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern nint LoadImage(
        nint instance,
        string imageName,
        uint imageType,
        int width,
        int height,
        uint flags);

    [DllImport("user32.dll")]
    private static extern nint LoadIcon(nint instance, nint iconName);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyIcon(nint iconHandle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool GetCursorPos(out CursorPoint point);

    [DllImport("user32.dll")]
    private static extern nint CreatePopupMenu();

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool AppendMenu(
        nint menu,
        uint flags,
        int menuId,
        string? item);

    [DllImport("user32.dll")]
    internal static extern int TrackPopupMenu(
        nint menu,
        uint flags,
        int x,
        int y,
        int reserved,
        nint windowHandle,
        nint rectangle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool DestroyMenu(nint menu);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool SetForegroundWindow(nint windowHandle);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostMessage(
        nint windowHandle,
        uint message,
        nint wordParameter,
        nint longParameter);
}
