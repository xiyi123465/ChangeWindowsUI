using System.Collections.ObjectModel;
using ChangeWindowsUI.Core.Layout;
using ChangeWindowsUI.Core.Models;

namespace ChangeWindowsUI.ViewModels;

internal sealed class LaunchpadViewModel
{
    private const int PageCapacity = 28;
    private readonly DockViewModel _dockViewModel;
    private readonly List<AppPickerItemViewModel> _allItems = [];
    private CancellationTokenSource? _refreshCancellation;

    internal LaunchpadViewModel(DockViewModel dockViewModel)
    {
        _dockViewModel = dockViewModel;
    }

    internal ObservableCollection<LaunchpadPageViewModel> Pages { get; } = [];

    internal int PageCount => Pages.Count;

    internal async Task RefreshAsync(
        string query,
        CancellationToken cancellationToken = default)
    {
        _refreshCancellation?.Cancel();
        _refreshCancellation?.Dispose();
        _refreshCancellation = CancellationTokenSource.CreateLinkedTokenSource(
            cancellationToken);
        var refreshCancellation = _refreshCancellation;
        var apps = string.IsNullOrWhiteSpace(query)
            ? await _dockViewModel.GetAllAppsAsync(refreshCancellation.Token)
            : await _dockViewModel.SearchAppsAsync(query, refreshCancellation.Token);
        var ids = apps.Select(app => app.Id).ToHashSet(StringComparer.OrdinalIgnoreCase);
        var retained = _allItems
            .Where(item => ids.Contains(item.App.Id))
            .ToDictionary(item => item.App.Id, StringComparer.OrdinalIgnoreCase);
        var orderedApps = OrderApps(apps);
        var items = orderedApps
            .Select(app => retained.TryGetValue(app.Id, out var item)
                ? item
                : new AppPickerItemViewModel(app))
            .ToArray();
        _allItems.Clear();
        _allItems.AddRange(items);
        RebuildPages(items);
    }

    internal async Task LaunchAsync(AppPickerItemViewModel item)
    {
        await _dockViewModel.LaunchAppAsync(item.App);
    }

    internal async Task AddToDockAsync(AppPickerItemViewModel item)
    {
        await _dockViewModel.AddPinnedAppAsync(item.App);
    }

    internal async Task MoveAsync(
        string sourceId,
        string targetId,
        CancellationToken cancellationToken = default)
    {
        var orderedIds = _dockViewModel.Settings.LaunchpadAppIds.ToList();

        if (orderedIds.Count == 0)
        {
            orderedIds.AddRange(_allItems.Select(item => item.App.Id));
        }

        var sourceIndex = orderedIds.FindIndex(
            id => string.Equals(id, sourceId, StringComparison.OrdinalIgnoreCase));
        var targetIndex = orderedIds.FindIndex(
            id => string.Equals(id, targetId, StringComparison.OrdinalIgnoreCase));

        if (sourceIndex < 0 || targetIndex < 0 || sourceIndex == targetIndex)
        {
            return;
        }

        var movedId = orderedIds[sourceIndex];
        orderedIds.RemoveAt(sourceIndex);
        orderedIds.Insert(targetIndex, movedId);
        await _dockViewModel.UpdateLaunchpadOrderAsync(orderedIds, cancellationToken);
    }

    internal IReadOnlyList<AppPickerItemViewModel> GetPageItems(int pageIndex)
    {
        return pageIndex >= 0 && pageIndex < Pages.Count
            ? Pages[pageIndex].Items
            : [];
    }

    internal async Task LoadPageIconsAsync(
        int pageIndex,
        CancellationToken cancellationToken = default)
    {
        foreach (var item in GetPageItems(pageIndex).Where(item => item.Icon is null))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                item.Icon = await _dockViewModel.LoadIconAsync(
                    item.App,
                    cancellationToken);
            }
            catch (OperationCanceledException)
            {
            }
            catch (Exception)
            {
            }
        }
    }

    private IReadOnlyList<AppDescriptor> OrderApps(IReadOnlyList<AppDescriptor> apps)
    {
        var order = _dockViewModel.Settings.LaunchpadAppIds
            .Select((id, index) => (id, index))
            .ToDictionary(entry => entry.id, entry => entry.index, StringComparer.OrdinalIgnoreCase);

        return apps
            .OrderBy(app => order.TryGetValue(app.Id, out var index) ? index : int.MaxValue)
            .ThenBy(app => app.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    private void RebuildPages(IReadOnlyList<AppPickerItemViewModel> items)
    {
        var pageSizes = LaunchpadPagePlanner.CalculatePageSizes(items.Count, PageCapacity);
        Pages.Clear();
        var offset = 0;

        for (var pageIndex = 0; pageIndex < pageSizes.Count; pageIndex++)
        {
            var pageItems = items
                .Skip(offset)
                .Take(pageSizes[pageIndex])
                .ToArray();
            Pages.Add(new LaunchpadPageViewModel(pageIndex + 1, pageItems));
            offset += pageItems.Length;
        }
    }

}
