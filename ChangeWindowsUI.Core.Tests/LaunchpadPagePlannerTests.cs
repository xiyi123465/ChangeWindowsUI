using ChangeWindowsUI.Core.Layout;

namespace ChangeWindowsUI.Core.Tests;

public sealed class LaunchpadPagePlannerTests
{
    [Fact]
    public void Empty_launchpad_still_has_one_page()
    {
        Assert.Equal([0], LaunchpadPagePlanner.CalculatePageSizes(0, 28));
    }

    [Fact]
    public void Items_are_split_at_grid_capacity()
    {
        Assert.Equal([28, 1], LaunchpadPagePlanner.CalculatePageSizes(29, 28));
    }

    [Fact]
    public void Exact_capacity_does_not_add_an_empty_page()
    {
        Assert.Equal([28, 28], LaunchpadPagePlanner.CalculatePageSizes(56, 28));
    }

    [Theory]
    [InlineData(-1, 28)]
    [InlineData(20, 0)]
    public void Invalid_capacity_is_rejected(int itemCount, int capacity)
    {
        Assert.Throws<ArgumentOutOfRangeException>(
            () => LaunchpadPagePlanner.CalculatePageSizes(itemCount, capacity));
    }
}
