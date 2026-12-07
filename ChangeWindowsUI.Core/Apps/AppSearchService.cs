using ChangeWindowsUI.Core.Models;

namespace ChangeWindowsUI.Core.Apps;

public sealed class AppSearchService
{
    public IReadOnlyList<AppDescriptor> Search(
        IEnumerable<AppDescriptor> apps,
        string? query)
    {
        var normalizedQuery = query?.Trim() ?? string.Empty;
        var uniqueApps = apps
            .Where(app => !string.IsNullOrWhiteSpace(app.Id))
            .DistinctBy(app => app.Id, StringComparer.OrdinalIgnoreCase);

        if (normalizedQuery.Length == 0)
        {
            return uniqueApps
                .OrderByDescending(app => app.IsPinned)
                .ThenBy(app => app.DisplayName, StringComparer.CurrentCultureIgnoreCase)
                .ToArray();
        }

        return uniqueApps
            .Where(app => app.DisplayName.Contains(
                normalizedQuery,
                StringComparison.CurrentCultureIgnoreCase))
            .OrderByDescending(app => app.DisplayName.StartsWith(
                normalizedQuery,
                StringComparison.CurrentCultureIgnoreCase))
            .ThenBy(app => app.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }
}
