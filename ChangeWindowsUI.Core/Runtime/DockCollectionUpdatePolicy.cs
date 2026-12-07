namespace ChangeWindowsUI.Core.Runtime;

public static class DockCollectionUpdatePolicy
{
    public static bool RequiresReset(
        IReadOnlyList<string> existingIds,
        IReadOnlyList<string> desiredIds)
    {
        if (existingIds.Count != desiredIds.Count)
        {
            return true;
        }

        for (var index = 0; index < existingIds.Count; index++)
        {
            if (!string.Equals(
                existingIds[index],
                desiredIds[index],
                StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }
}
