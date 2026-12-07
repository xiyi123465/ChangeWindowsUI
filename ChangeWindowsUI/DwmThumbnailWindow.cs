using System.Runtime.InteropServices;
using ChangeWindowsUI.Interop;

namespace ChangeWindowsUI;

internal sealed class DwmThumbnailWindow : IDisposable
{
    private const uint WsChild = 0x40000000;
    private const uint WsPopup = 0x80000000;
    private const uint WsVisible = 0x10000000;
    private const uint WsExTopmost = 0x00000008;
    private const int SwShowNoActivate = 4;
    private static readonly object ClassLock = new();
    private static readonly WindowProcedureDelegate WindowProcedure = DefWindowProc;
    private static string? _className;
    private readonly bool _topLevel;
    private nint _thumbnail;
    private nint _window;
    private bool _disposed;

    internal DwmThumbnailWindow(
        nint parentWindow,
        long sourceHandle,
        bool topLevel = false)
    {
        _topLevel = topLevel;
        EnsureWindowClass();
        _window = CreateWindowEx(
            (uint)(NativeMethods.WsExNoActivate
                | NativeMethods.WsExTransparent
                | (topLevel
                    ? NativeMethods.WsExToolWindow | WsExTopmost
                    : 0)),
            _className!,
            string.Empty,
            (topLevel ? WsPopup : WsChild) | WsVisible,
            0,
            0,
            1,
            1,
            parentWindow,
            nint.Zero,
            GetModuleHandle(null),
            nint.Zero);

        if (_window == nint.Zero)
        {
            return;
        }

        if (NativeMethods.DwmRegisterThumbnail(
            _window,
            new nint(sourceHandle),
            out _thumbnail) != 0)
        {
            _thumbnail = nint.Zero;
        }

        ShowWindow(_window, SwShowNoActivate);
    }

    internal void Place(int x, int y, int width, int height)
    {
        if (_window == nint.Zero)
        {
            return;
        }

        NativeMethods.SetWindowPos(
            _window,
            _topLevel ? NativeMethods.HwndTopmost : nint.Zero,
            x,
            y,
            width,
            height,
            NativeMethods.SwpNoActivate
                | NativeMethods.SwpShowWindow
                | NativeMethods.SwpNoZOrder);

        if (_thumbnail == nint.Zero)
        {
            return;
        }

        var properties = new NativeMethods.DwmThumbnailProperties
        {
            Flags = NativeMethods.DwmTnpRectDestination
                | NativeMethods.DwmTnpVisible
                | NativeMethods.DwmTnpSourceClientAreaOnly,
            Destination = new NativeMethods.Rect
            {
                Left = 0,
                Top = 0,
                Right = width,
                Bottom = height,
            },
            Opacity = 255,
        };
        NativeMethods.DwmUpdateThumbnailProperties(_thumbnail, ref properties);
    }

    internal bool IsAvailable => _window != nint.Zero && _thumbnail != nint.Zero;

    internal void Hide()
    {
        if (_window != nint.Zero)
        {
            ShowWindow(_window, 0);
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        if (_thumbnail != nint.Zero)
        {
            NativeMethods.DwmUnregisterThumbnail(_thumbnail);
            _thumbnail = nint.Zero;
        }

        if (_window != nint.Zero)
        {
            DestroyWindow(_window);
            _window = nint.Zero;
        }

        _disposed = true;
    }

    private static void EnsureWindowClass()
    {
        lock (ClassLock)
        {
            if (_className is not null)
            {
                return;
            }

            _className = $"ChangeWindowsUI.Thumbnail.{Guid.NewGuid():N}";
            var windowClass = new WindowClassEx
            {
                Size = (uint)Marshal.SizeOf<WindowClassEx>(),
                Instance = GetModuleHandle(null),
                WindowProcedure = WindowProcedure,
                ClassName = _className,
            };

            if (RegisterClassEx(ref windowClass) == 0)
            {
                throw new InvalidOperationException("Unable to register the thumbnail window class.");
            }
        }
    }

    private delegate nint WindowProcedureDelegate(
        nint windowHandle,
        uint message,
        nint wordParameter,
        nint longParameter);

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct WindowClassEx
    {
        internal uint Size;
        internal uint Style;
        internal WindowProcedureDelegate WindowProcedure;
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

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool ShowWindow(nint windowHandle, int command);
}
