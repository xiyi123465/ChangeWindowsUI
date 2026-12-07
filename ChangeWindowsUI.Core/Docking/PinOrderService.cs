namespace ChangeWindowsUI.Core.Docking;

public sealed class PinOrderService
{
    public IReadOnlyList<string> Move(
        IReadOnlyList<string> pinnedAppIds,
        string appId,
        int targetIndex)
    {
        var reordered = pinnedAppIds
            .Where(id => !string.Equals(id, appId, StringComparison.OrdinalIgnoreCase))
            .ToList();

        var clampedIndex = Math.Clamp(targetIndex, 0, reordered.Count);
        reordered.Insert(clampedIndex, appId);
        return reordered;
    }
}
