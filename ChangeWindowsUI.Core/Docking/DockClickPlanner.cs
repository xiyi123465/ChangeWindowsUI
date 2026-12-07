using ChangeWindowsUI.Core.Models;

namespace ChangeWindowsUI.Core.Docking;

public sealed class DockClickPlanner
{
    public DockClickCommand Plan(
        AppDescriptor app,
        IEnumerable<WindowDescriptor> windows,
        nint foregroundWindow)
    {
        var appWindows = windows
            .Where(window => string.Equals(window.AppId, app.Id, StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(window => window.ActivationSequence)
            .ToArray();

        if (appWindows.Length == 0)
        {
            return new DockClickCommand(DockActionKind.Launch, app);
        }

        if (appWindows.All(window => window.IsMinimized))
        {
            return new DockClickCommand(DockActionKind.Restore, app, appWindows[0]);
        }

        var visibleWindows = appWindows.Where(window => !window.IsMinimized).ToArray();
        var foregroundIndex = Array.FindIndex(visibleWindows, window => window.Handle == foregroundWindow);

        if (foregroundIndex < 0)
        {
            return new DockClickCommand(DockActionKind.Activate, app, visibleWindows[0]);
        }

        if (visibleWindows.Length == 1)
        {
            return new DockClickCommand(DockActionKind.Minimize, app, visibleWindows[0]);
        }

        var nextWindow = visibleWindows[(foregroundIndex + 1) % visibleWindows.Length];
        return new DockClickCommand(DockActionKind.CycleWindow, app, nextWindow);
    }
}
