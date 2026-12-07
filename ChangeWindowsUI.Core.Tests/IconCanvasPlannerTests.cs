using ChangeWindowsUI.Core.Layout;

namespace ChangeWindowsUI.Core.Tests;

public sealed class IconCanvasPlannerTests
{
    [Fact]
    public void Wide_icon_is_centered_on_a_square_canvas()
    {
        var layout = IconCanvasPlanner.Calculate(100, 40);

        Assert.Equal(109, layout.CanvasSize);
        Assert.Equal(4, layout.Left);
        Assert.Equal(34, layout.Top);
    }

    [Fact]
    public void Tall_icon_is_centered_on_a_square_canvas()
    {
        var layout = IconCanvasPlanner.Calculate(40, 100);

        Assert.Equal(109, layout.CanvasSize);
        Assert.Equal(34, layout.Left);
        Assert.Equal(4, layout.Top);
    }

    [Fact]
    public void Square_icon_retains_uniform_padding()
    {
        var layout = IconCanvasPlanner.Calculate(100, 100);

        Assert.Equal(109, layout.CanvasSize);
        Assert.Equal(4, layout.Left);
        Assert.Equal(4, layout.Top);
    }
}
