using ChangeWindowsUI.Core.Docking;
using ChangeWindowsUI.Core.Models;

namespace ChangeWindowsUI.Core.Tests;

public sealed class DockClickPlannerTests
{
    private readonly DockClickPlanner _planner = new();
    private readonly AppDescriptor _app = new("notepad", "Notepad");

    [Fact]
    public void Plan_launches_when_the_app_has_no_windows()
    {
        var command = _planner.Plan(_app, [], nint.Zero);

        Assert.Equal(DockActionKind.Launch, command.Kind);
        Assert.Same(_app, command.App);
        Assert.Null(command.TargetWindow);
    }

    [Fact]
    public void Plan_restores_the_most_recent_minimized_window()
    {
        var windows = new[]
        {
            Window("notepad", 11, minimized: true, sequence: 20),
            Window("notepad", 12, minimized: true, sequence: 30),
        };

        var command = _planner.Plan(_app, windows, (nint)99);

        Assert.Equal(DockActionKind.Restore, command.Kind);
        Assert.Equal((nint)12, command.TargetWindow?.Handle);
    }

    [Fact]
    public void Plan_activates_the_most_recent_window_when_app_is_not_foreground()
    {
        var windows = new[]
        {
            Window("notepad", 11, minimized: false, sequence: 20),
            Window("notepad", 12, minimized: false, sequence: 30),
        };

        var command = _planner.Plan(_app, windows, (nint)99);

        Assert.Equal(DockActionKind.Activate, command.Kind);
        Assert.Equal((nint)12, command.TargetWindow?.Handle);
    }

    [Fact]
    public void Plan_cycles_to_the_next_window_when_app_is_foreground()
    {
        var windows = new[]
        {
            Window("notepad", 11, minimized: false, sequence: 20),
            Window("notepad", 12, minimized: false, sequence: 30),
        };

        var command = _planner.Plan(_app, windows, (nint)12);

        Assert.Equal(DockActionKind.CycleWindow, command.Kind);
        Assert.Equal((nint)11, command.TargetWindow?.Handle);
    }

    [Fact]
    public void Plan_minimizes_a_single_foreground_window()
    {
        var windows = new[]
        {
            Window("notepad", 11, minimized: false, sequence: 20),
        };

        var command = _planner.Plan(_app, windows, (nint)11);

        Assert.Equal(DockActionKind.Minimize, command.Kind);
        Assert.Equal((nint)11, command.TargetWindow?.Handle);
    }

    private static WindowDescriptor Window(
        string appId,
        long handle,
        bool minimized,
        long sequence)
    {
        return new WindowDescriptor(
            (nint)handle,
            100,
            appId,
            $"Window {handle}",
            minimized,
            sequence);
    }
}
