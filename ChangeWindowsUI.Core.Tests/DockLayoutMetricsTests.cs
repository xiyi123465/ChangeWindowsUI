using ChangeWindowsUI.Core.Layout;

namespace ChangeWindowsUI.Core.Tests;

public sealed class DockLayoutMetricsTests
{
    [Fact]
    public void Calculate_includes_every_item_padding_separator_and_add_button()
    {
        var metrics = DockLayoutMetrics.Calculate(itemCount: 5, iconSize: 56, itemSpacing: 8);

        Assert.Equal(68, metrics.ItemHitSize);
        Assert.Equal(453, metrics.Width);
        Assert.Equal(86, metrics.Height);
    }

    [Fact]
    public void Calculate_clamps_small_icon_sizes_to_a_usable_desktop_target()
    {
        var metrics = DockLayoutMetrics.Calculate(itemCount: 3, iconSize: 20, itemSpacing: 4);

        Assert.Equal(40, metrics.IconSize);
        Assert.Equal(52, metrics.ItemHitSize);
        Assert.True(metrics.Height >= 72);
    }
}
