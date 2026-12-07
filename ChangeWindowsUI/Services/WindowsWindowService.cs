using System.Text;
using System.Runtime.InteropServices;
using ChangeWindowsUI.Core.Layout;
using ChangeWindowsUI.Core.Models;
using ChangeWindowsUI.Core.Runtime;
using ChangeWindowsUI.Core.Services;
using ChangeWindowsUI.Interop;

namespace ChangeWindowsUI.Services;

internal sealed class WindowsWindowService : IWindowService
{
    private readonly IAppCatalogService _catalog;
    private readonly NativeMethods.EnumWindowsProc _enumWindowsCallback;
    private readonly NativeMethods.WinEventDelegate _winEventCallback;
    private readonly List<nint> _eventHooks = [];
    private readonly Dictionary<nint, long> _activationSequences = [];
    private long _activationClock;
    private bool _disposed;

    internal WindowsWindowService(IAppCatalogService catalog)
    {
        _catalog = catalog;
        _enumWindowsCallback = OnEnumWindow;
        _winEventCallback = OnWinEvent;

        _eventHooks.Add(NativeMethods.SetWinEventHook(
            NativeMethods.EventSystemForeground,
            NativeMethods.EventSystemForeground,
            nint.Zero,
            _winEventCallback,
            0,
            0,
            NativeMethods.WineventOutOfContext | NativeMethods.WineventSkipOwnProcess));

        _eventHooks.Add(NativeMethods.SetWinEventHook(
            NativeMethods.EventObjectCreate,
            NativeMethods.EventObjectHide,
            nint.Zero,
            _winEventCallback,
            0,
            0,
            NativeMethods.WineventOutOfContext | NativeMethods.WineventSkipOwnProcess));
    }

    public event EventHandler? WindowsChanged;

    public nint ForegroundWindow => NativeMethods.GetForegroundWindow();

    public IReadOnlyList<WindowDescriptor> GetWindows()
    {
        var windows = new List<WindowDescriptor>();
        NativeMethods.EnumWindows(_enumWindowsCallback, nint.Zero);
        windows.AddRange(_bufferedWindows);
        _bufferedWindows.Clear();
        return windows;
    }

    private readonly List<WindowDescriptor> _bufferedWindows = [];

    public bool IsForegroundWindowFullscreen()
    {
        var foreground = ForegroundWindow;

        if (foreground == nint.Zero)
        {
            return false;
        }

        if (!NativeMethods.GetWindowRect(foreground, out var windowRect))
        {
            return false;
        }

        var monitor = NativeMethods.MonitorFromWindow(
            foreground,
            NativeMethods.MonitorDefaultToNearest);
        var monitorInfo = new NativeMethods.MonitorInfo
        {
            Size = Marshal.SizeOf<NativeMethods.MonitorInfo>(),
        };

        if (monitor == nint.Zero
            || !NativeMethods.GetMonitorInfo(monitor, ref monitorInfo))
        {
            return false;
        }

        const int tolerance = 2;
        var coversMonitor = Math.Abs(windowRect.Left - monitorInfo.Monitor.Left) <= tolerance
            && Math.Abs(windowRect.Top - monitorInfo.Monitor.Top) <= tolerance
            && Math.Abs(windowRect.Right - monitorInfo.Monitor.Right) <= tolerance
            && Math.Abs(windowRect.Bottom - monitorInfo.Monitor.Bottom) <= tolerance;
        var style = NativeMethods.GetWindowLongPtr(
            foreground,
            NativeMethods.GwlStyle).ToInt64();
        var hasCaption = (style & NativeMethods.WsCaption) != 0;
        var placement = new NativeMethods.WindowPlacement
        {
            Size = (uint)Marshal.SizeOf<NativeMethods.WindowPlacement>(),
        };
        var isMaximized = NativeMethods.GetWindowPlacement(foreground, ref placement)
            && placement.ShowCommand == NativeMethods.SwShowMaximized;
        var className = GetWindowClassName(foreground);
        return FullscreenVisibilityPolicy.IsExclusiveFullscreen(
            coversMonitor,
            hasCaption,
            isMaximized,
            FullscreenVisibilityPolicy.IsDesktopShellClass(className));
    }

    public void Activate(WindowDescriptor window)
    {
        if (NativeMethods.IsIconic(window.Handle))
        {
            NativeMethods.ShowWindow(window.Handle, NativeMethods.SwRestore);
        }

        if (NativeMethods.SetForegroundWindow(window.Handle))
        {
            return;
        }

        var foregroundThread = NativeMethods.GetWindowThreadProcessId(
            ForegroundWindow,
            out _);
        var targetThread = NativeMethods.GetWindowThreadProcessId(window.Handle, out _);

        if (foregroundThread == targetThread
            || !NativeMethods.AttachThreadInput(
                NativeMethods.GetCurrentThreadId(),
                targetThread,
                true))
        {
            return;
        }

        try
        {
            NativeMethods.ShowWindow(window.Handle, NativeMethods.SwRestore);
            NativeMethods.SetForegroundWindow(window.Handle);
            NativeMethods.SetFocus(window.Handle);
        }
        finally
        {
            NativeMethods.AttachThreadInput(
                NativeMethods.GetCurrentThreadId(),
                targetThread,
                false);
        }
    }

    public void Restore(WindowDescriptor window)
    {
        NativeMethods.ShowWindow(window.Handle, NativeMethods.SwRestore);
        Activate(window);
    }

    public void Minimize(WindowDescriptor window)
    {
        NativeMethods.ShowWindow(window.Handle, NativeMethods.SwMinimize);
    }

    public void Close(WindowDescriptor window)
    {
        NativeMethods.PostMessage(
            window.Handle,
            NativeMethods.WmClose,
            nint.Zero,
            nint.Zero);
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        foreach (var hook in _eventHooks.Where(hook => hook != nint.Zero))
        {
            NativeMethods.UnhookWinEvent(hook);
        }

        _eventHooks.Clear();
        _disposed = true;
    }

    private bool OnEnumWindow(nint handle, nint parameter)
    {
        if (!NativeMethods.IsWindowVisible(handle)
            || NativeMethods.DwmGetWindowAttribute(
                handle,
                NativeMethods.DwmwaCloaked,
                out var cloaked,
                sizeof(int)) != 0
            || cloaked != 0)
        {
            return true;
        }

        var extendedStyle = NativeMethods.GetWindowLongPtr(handle, NativeMethods.GwlExStyle).ToInt64();

        if ((extendedStyle & NativeMethods.WsExToolWindow) != 0)
        {
            return true;
        }

        var titleLength = NativeMethods.GetWindowTextLength(handle);

        if (titleLength <= 0)
        {
            return true;
        }

        NativeMethods.GetWindowThreadProcessId(handle, out var processId);

        if (processId == Environment.ProcessId)
        {
            return true;
        }

        var title = new StringBuilder(titleLength + 1);
        NativeMethods.GetWindowText(handle, title, title.Capacity);
        var processPath = TryGetProcessPath(processId);
        var packageFamilyName = TryGetPackageFamilyName(processId);
        var appId = _catalog.ResolveAppId(processPath ?? string.Empty, packageFamilyName);

        _bufferedWindows.Add(new WindowDescriptor(
            handle,
            (int)processId,
            appId,
            title.ToString(),
            NativeMethods.IsIconic(handle),
            GetActivationSequence(handle))
        {
            ExecutablePath = processPath,
            ProcessName = string.IsNullOrWhiteSpace(processPath)
                ? null
                : Path.GetFileNameWithoutExtension(processPath),
        });

        return true;
    }

    private void OnWinEvent(
        nint hookHandle,
        uint eventType,
        nint windowHandle,
        int objectId,
        int childId,
        uint eventThread,
        uint eventTime)
    {
        var isForegroundEvent = eventType == NativeMethods.EventSystemForeground;

        if (!DockWindowEventFilter.ShouldRefresh(
            isForegroundEvent,
            objectId,
            childId,
            windowHandle))
        {
            return;
        }

        if (isForegroundEvent)
        {
            lock (_activationSequences)
            {
                _activationSequences[windowHandle] = ++_activationClock;
            }
        }

        WindowsChanged?.Invoke(this, EventArgs.Empty);
    }

    private long GetActivationSequence(nint windowHandle)
    {
        lock (_activationSequences)
        {
            return _activationSequences.TryGetValue(windowHandle, out var sequence)
                ? sequence
                : 0;
        }
    }

    private static string? TryGetProcessPath(uint processId)
    {
        var processHandle = NativeMethods.OpenProcess(
            NativeMethods.ProcessQueryLimitedInformation,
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

            return NativeMethods.QueryFullProcessImageName(
                processHandle,
                0,
                path,
                ref capacity)
                ? path.ToString()
                : null;
        }
        finally
        {
            NativeMethods.CloseHandle(processHandle);
        }
    }

    private static string? GetWindowClassName(nint windowHandle)
    {
        var className = new StringBuilder(256);
        return NativeMethods.GetClassName(windowHandle, className, className.Capacity) > 0
            ? className.ToString()
            : null;
    }

    private static string? TryGetPackageFamilyName(uint processId)
    {
        var processHandle = NativeMethods.OpenProcess(
            NativeMethods.ProcessQueryLimitedInformation,
            false,
            processId);

        if (processHandle == nint.Zero)
        {
            return null;
        }

        try
        {
            var length = 0u;
            var result = NativeMethods.GetPackageFamilyName(processHandle, ref length, null);

            if (result != 122 || length == 0)
            {
                return null;
            }

            var value = new StringBuilder((int)length);

            return NativeMethods.GetPackageFamilyName(processHandle, ref length, value) == 0
                ? value.ToString()
                : null;
        }
        finally
        {
            NativeMethods.CloseHandle(processHandle);
        }
    }
}
