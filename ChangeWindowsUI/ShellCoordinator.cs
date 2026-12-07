using ChangeWindowsUI.Core.Services;
using ChangeWindowsUI.ViewModels;

namespace ChangeWindowsUI;

internal sealed class ShellCoordinator : IDisposable
{
    private readonly DockWindow _dockWindow;
    private readonly MenuBarWindow _menuBarWindow;
    private readonly MissionControlWindow _missionControlWindow;
    private readonly LaunchpadWindow _launchpadWindow;
    private bool _disposed;

    internal ShellCoordinator(
        DockWindow dockWindow,
        MenuBarWindow menuBarWindow,
        WorkspaceShellViewModel workspaceViewModel,
        DockViewModel dockViewModel,
        IWindowService windowService,
        ChangeWindowsUI.Core.Shell.IShellBrokerClient? brokerClient)
    {
        _dockWindow = dockWindow;
        _menuBarWindow = menuBarWindow;
        _missionControlWindow = new MissionControlWindow(
            workspaceViewModel,
            windowService,
            brokerClient);
        _launchpadWindow = new LaunchpadWindow(dockViewModel, windowService);
        _dockWindow.MissionControlRequested += (_, _) => ShowMissionControl();
        _dockWindow.WorkspacesRequested += (_, _) => ShowMissionControl();
        _dockWindow.LaunchpadRequested += (_, _) => ShowLaunchpad();
        _menuBarWindow.MissionControlRequested += (_, _) => ShowMissionControl();
        _menuBarWindow.WorkspacesRequested += (_, _) => ShowMissionControl();
        _menuBarWindow.LaunchpadRequested += (_, _) => ShowLaunchpad();
    }

    internal void Show()
    {
        _dockWindow.ShowDock();
        _menuBarWindow.ShowMenuBar();
    }

    internal void Hide()
    {
        _menuBarWindow.AppWindow.Hide();
        _missionControlWindow.HideMissionControl();
        _launchpadWindow.HideLaunchpad();
        _dockWindow.HideDock();
    }

    internal async void ShowMissionControl()
    {
        _menuBarWindow.HideApplicationMenu();
        await _missionControlWindow.ShowMissionControlAsync();
    }

    internal async void ShowLaunchpad()
    {
        _menuBarWindow.HideApplicationMenu();
        _missionControlWindow.HideMissionControl();
        await _launchpadWindow.ShowLaunchpadAsync();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _menuBarWindow.AppWindow.Hide();
        _missionControlWindow.HideMissionControl();
        _launchpadWindow.HideLaunchpad();
        _disposed = true;
    }
}
