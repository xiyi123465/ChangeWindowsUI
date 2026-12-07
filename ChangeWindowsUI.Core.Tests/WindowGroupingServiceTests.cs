using ChangeWindowsUI.Core.Docking;
using ChangeWindowsUI.Core.Models;

namespace ChangeWindowsUI.Core.Tests;

public sealed class WindowGroupingServiceTests
{
    private readonly WindowGroupingService _service = new();

    [Fact]
    public void Group_orders_groups_and_windows_by_recent_activation()
    {
        var windows = new[]
        {
            new WindowDescriptor(11, 101, "notepad", "Notes", false, 10),
            new WindowDescriptor(21, 201, "edge", "Home", false, 30),
            new WindowDescriptor(22, 202, "edge", "Docs", false, 20),
        };

        var groups = _service.Group(windows);

        Assert.Equal(["edge", "notepad"], groups.Select(group => group.AppId));
        Assert.Equal([30L, 20L], groups[0].Windows.Select(window => window.ActivationSequence));
        Assert.Equal(21L, groups[0].MostRecentWindow.Handle);
    }

    [Fact]
    public void Group_ignores_windows_without_an_app_identity()
    {
        var windows = new[]
        {
            new WindowDescriptor(1, 10, "", "Untracked", false, 1),
            new WindowDescriptor(2, 20, "notepad", "Notes", false, 2),
        };

        var groups = _service.Group(windows);

        var group = Assert.Single(groups);
        Assert.Equal("notepad", group.AppId);
    }
}
