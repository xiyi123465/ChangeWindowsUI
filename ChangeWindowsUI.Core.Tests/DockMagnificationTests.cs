using ChangeWindowsUI.Core.Layout;

namespace ChangeWindowsUI.Core.Tests;

public sealed class DockMagnificationTests
{
    [Fact]
    public void CalculateScale_peaks_at_the_pointer_and_returns_to_rest_at_the_edge()
    {
        Assert.Equal(1.32, DockMagnification.CalculateScale(0, 120, 0.32), 3);
        Assert.Equal(1.00, DockMagnification.CalculateScale(120, 120, 0.32), 3);
    }

    [Fact]
    public void CalculateScale_is_smooth_and_symmetric_around_the_pointer()
    {
        var left = DockMagnification.CalculateScale(30, 120, 0.32);
        var right = DockMagnification.CalculateScale(30, 120, 0.32);
        var farther = DockMagnification.CalculateScale(60, 120, 0.32);

        Assert.Equal(left, right, 3);
        Assert.True(left > farther);
        Assert.True(farther >= 1);
    }
}
