namespace ChangeWindowsUI.Core.Layout;

public static class LaunchpadPagePlanner
{
    public static IReadOnlyList<int> CalculatePageSizes(
        int itemCount,
        int capacity)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(itemCount);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(capacity);

        if (itemCount == 0)
        {
            return [0];
        }

        var pageCount = (itemCount + capacity - 1) / capacity;
        var pages = new int[pageCount];

        for (var index = 0; index < pageCount; index++)
        {
            pages[index] = Math.Min(capacity, itemCount - index * capacity);
        }

        return pages;
    }
}
