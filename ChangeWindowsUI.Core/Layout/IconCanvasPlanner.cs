namespace ChangeWindowsUI.Core.Layout;

public sealed record IconCanvasLayout(int CanvasSize, int Left, int Top);

public static class IconCanvasPlanner
{
    private const double ContentScale = 0.92;

    public static IconCanvasLayout Calculate(int contentWidth, int contentHeight)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(contentWidth);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(contentHeight);

        var canvasSize = Math.Max(
            contentWidth,
            checked((int)Math.Ceiling(Math.Max(contentWidth, contentHeight) / ContentScale)));
        var left = (canvasSize - contentWidth) / 2;
        var top = (canvasSize - contentHeight) / 2;
        return new IconCanvasLayout(canvasSize, left, top);
    }
}
