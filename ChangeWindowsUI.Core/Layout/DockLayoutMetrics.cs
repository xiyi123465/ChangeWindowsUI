namespace ChangeWindowsUI.Core.Layout;

public sealed record DockLayoutMetrics(
    int IconSize,
    int ItemHitSize,
    int ItemSpacing,
    int Width,
    int Height)
{
    public const int SurfaceCornerRadius = 20;
    private const int HorizontalPadding = 12;
    private const int AddButtonSize = 36;
    private const int SeparatorArea = 21;
    private const int ItemIconInset = 12;
    private const int MinimumHeight = 84;
    private const int VerticalPadding = 24;

    public static DockLayoutMetrics Calculate(
        int itemCount,
        double iconSize,
        double itemSpacing,
        int utilityButtonCount = 1)
    {
        var safeItemCount = Math.Max(0, itemCount);
        var clampedIconSize = (int)Math.Clamp(iconSize, 48, 96);
        var clampedSpacing = (int)Math.Clamp(itemSpacing, 6, 24);
        var itemHitSize = clampedIconSize + ItemIconInset;
        var itemGaps = Math.Max(0, safeItemCount - 1) * clampedSpacing;
        var utilityWidth = Math.Max(1, utilityButtonCount) * AddButtonSize;
        var width = HorizontalPadding * 2
            + safeItemCount * itemHitSize
            + itemGaps
            + SeparatorArea
            + utilityWidth;
        var height = Math.Max(MinimumHeight, itemHitSize + VerticalPadding);

        return new DockLayoutMetrics(
            clampedIconSize,
            itemHitSize,
            clampedSpacing,
            width,
            height);
    }
}
