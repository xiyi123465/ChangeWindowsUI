using ChangeWindowsUI.Core.Models;

namespace ChangeWindowsUI.Core.Docking;

public sealed class WindowGroupingService
{
    public IReadOnlyList<AppWindowGroup> Group(IEnumerable<WindowDescriptor> windows)
    {
        return windows
            .Where(window => !string.IsNullOrWhiteSpace(window.AppId))
            .GroupBy(window => window.AppId, StringComparer.OrdinalIgnoreCase)
            .Select(group => new AppWindowGroup(
                group.Key,
                group.OrderByDescending(window => window.ActivationSequence).ToArray()))
            .OrderByDescending(group => group.MostRecentWindow.ActivationSequence)
            .ToArray();
    }
}
