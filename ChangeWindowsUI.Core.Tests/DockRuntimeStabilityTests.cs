using ChangeWindowsUI.Core.Runtime;

namespace ChangeWindowsUI.Core.Tests;

public sealed class DockRuntimeStabilityTests
{
    [Fact]
    public void Collection_does_not_reset_when_ids_are_unchanged()
    {
        Assert.False(DockCollectionUpdatePolicy.RequiresReset(
            ["files", "settings", "edge"],
            ["FILES", "settings", "edge"]));
    }

    [Fact]
    public void Collection_resets_when_order_changes()
    {
        Assert.True(DockCollectionUpdatePolicy.RequiresReset(
            ["files", "settings", "edge"],
            ["settings", "files", "edge"]));
    }

    [Fact]
    public void Window_event_filter_ignores_child_and_tooltip_objects()
    {
        Assert.False(DockWindowEventFilter.ShouldRefresh(
            isForegroundEvent: false,
            objectId: 7,
            childId: 0,
            windowHandle: (nint)10));
    }

    [Fact]
    public void Window_event_filter_accepts_top_level_and_foreground_events()
    {
        Assert.True(DockWindowEventFilter.ShouldRefresh(
            isForegroundEvent: false,
            objectId: 0,
            childId: 0,
            windowHandle: (nint)10));
        Assert.True(DockWindowEventFilter.ShouldRefresh(
            isForegroundEvent: true,
            objectId: 7,
            childId: 0,
            windowHandle: (nint)10));
    }
}
