using System.Collections.ObjectModel;
using ChangeWindowsUI.Core.Layout;
using ChangeWindowsUI.Core.Models;

namespace ChangeWindowsUI.ViewModels;

internal sealed class LaunchpadViewModel
{
    private const int PageCapacity = 28;
    private readonly DockViewModel _dockViewModel;
    private readonly Dictionary<string, AppDescriptor> _appsById =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, AppPickerItemViewModel> _appItems =
        new(StringComparer.OrdinalIgnoreCase);
    private readonly List<LaunchpadTileViewModel> _tiles = [];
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
        _appsById.Clear();

        foreach (var app in apps)
        {
            _appsById[app.Id] = app;
        }

        _tiles.Clear();

        if (string.IsNullOrWhiteSpace(query))
        {
            BuildFolderAwareTiles(apps);
        }
        else
        {
            _tiles.AddRange(OrderApps(apps).Select(GetOrCreateAppTile));
        }

        RebuildPages();
    }

    internal async Task LaunchAsync(LaunchpadTileViewModel tile)
    {
        if (tile.App is not null)
        {
            await _dockViewModel.LaunchAppAsync(tile.App);
        }
    }

    internal async Task AddToDockAsync(LaunchpadTileViewModel tile)
    {
        if (tile.App is not null)
        {
            await _dockViewModel.AddPinnedAppAsync(tile.App);
        }
    }

    internal async Task MoveAsync(
        string sourceId,
        string targetId,
        CancellationToken cancellationToken = default)
    {
        var targetTile = _tiles.FirstOrDefault(tile => tile.Id == targetId);

        if (targetTile is null || sourceId == targetId)
        {
            return;
        }

        if (targetTile.IsFolder)
        {
            await AddToFolderAsync(sourceId, targetTile.Id, cancellationToken);
            return;
        }

        if (_appsById.ContainsKey(sourceId) && targetTile.App is not null)
        {
            await CreateFolderAsync(sourceId, targetTile.Id, cancellationToken);
            return;
        }

        await ReorderAsync(sourceId, targetId, cancellationToken);
    }

    internal async Task CreateFolderAsync(
        string appId,
        string targetAppId,
        CancellationToken cancellationToken = default)
    {
        if (!_appsById.ContainsKey(appId)
            || !_appsById.ContainsKey(targetAppId)
            || appId == targetAppId)
        {
            return;
        }

        var folder = new LaunchpadFolderDefinition(
            $"folder-{Guid.NewGuid():N}",
            "新建文件夹",
            new[] { targetAppId, appId });
        var folders = _dockViewModel.Settings.LaunchpadFolders
            .Where(existing => !existing.AppIds.Contains(appId, StringComparer.OrdinalIgnoreCase))
            .Append(folder)
            .ToArray();
        await _dockViewModel.UpdateLaunchpadFoldersAsync(folders, cancellationToken);
    }

    internal async Task CreateFolderWithAppAsync(
        string appId,
        CancellationToken cancellationToken = default)
    {
        if (!_appsById.ContainsKey(appId))
        {
            return;
        }

        var folder = new LaunchpadFolderDefinition(
            $"folder-{Guid.NewGuid():N}",
            "新建文件夹",
            new[] { appId });
        var folders = _dockViewModel.Settings.LaunchpadFolders
            .Where(existing => !existing.AppIds.Contains(appId, StringComparer.OrdinalIgnoreCase))
            .Append(folder)
            .ToArray();
        await _dockViewModel.UpdateLaunchpadFoldersAsync(folders, cancellationToken);
    }

    internal async Task AddToFolderAsync(
        string appId,
        string folderId,
        CancellationToken cancellationToken = default)
    {
        var folders = _dockViewModel.Settings.LaunchpadFolders.ToArray();
        var folderIndex = Array.FindIndex(folders, folder => folder.Id == folderId);

        if (folderIndex < 0 || folders.Any(folder =>
                folder.Id != folderId
                && folder.AppIds.Contains(appId, StringComparer.OrdinalIgnoreCase)))
        {
            return;
        }

        var folder = folders[folderIndex];

        if (folder.AppIds.Contains(appId, StringComparer.OrdinalIgnoreCase))
        {
            return;
        }

        folders[folderIndex] = folder with
        {
            AppIds = folder.AppIds.Append(appId).ToArray(),
        };
        await _dockViewModel.UpdateLaunchpadFoldersAsync(folders, cancellationToken);
    }

    internal async Task RenameFolderAsync(
        string folderId,
        string name,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            return;
        }

        var folders = _dockViewModel.Settings.LaunchpadFolders
            .Select(folder => folder.Id == folderId
                ? folder with { Name = name.Trim() }
                : folder)
            .ToArray();
        await _dockViewModel.UpdateLaunchpadFoldersAsync(folders, cancellationToken);
    }

    internal async Task DissolveFolderAsync(
        string folderId,
        CancellationToken cancellationToken = default)
    {
        var folders = _dockViewModel.Settings.LaunchpadFolders
            .Where(folder => folder.Id != folderId)
            .ToArray();
        await _dockViewModel.UpdateLaunchpadFoldersAsync(folders, cancellationToken);
    }

    internal async Task RemoveFromFolderAsync(
        string folderId,
        string appId,
        CancellationToken cancellationToken = default)
    {
        var folders = _dockViewModel.Settings.LaunchpadFolders
            .Select(folder => folder.Id == folderId
                ? folder with
                {
                    AppIds = folder.AppIds
                        .Where(id => id != appId)
                        .ToArray(),
                }
                : folder)
            .Where(folder => folder.AppIds.Count > 0)
            .ToArray();
        await _dockViewModel.UpdateLaunchpadFoldersAsync(folders, cancellationToken);
    }

    internal IReadOnlyList<LaunchpadTileViewModel> GetPageItems(int pageIndex)
    {
        return pageIndex >= 0 && pageIndex < Pages.Count
            ? Pages[pageIndex].Items
            : [];
    }

    internal async Task LoadPageIconsAsync(
        int pageIndex,
        CancellationToken cancellationToken = default)
    {
        foreach (var tile in GetPageItems(pageIndex)
                     .Where(tile =>
                         !tile.IsFolder
                         && tile.Icon is null
                         && tile.App is not null))
        {
            cancellationToken.ThrowIfCancellationRequested();

            try
            {
                tile.Icon = await _dockViewModel.LoadIconAsync(
                    tile.App!,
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

    private void BuildFolderAwareTiles(IReadOnlyList<AppDescriptor> apps)
    {
        var orderedApps = OrderApps(apps);
        var consumedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        foreach (var app in orderedApps)
        {
            var folder = _dockViewModel.Settings.LaunchpadFolders
                .FirstOrDefault(candidate =>
                    candidate.AppIds.Contains(app.Id, StringComparer.OrdinalIgnoreCase));

            if (folder is not null && consumedFolders.Add(folder.Id))
            {
                var folderItems = folder.AppIds
                    .Where(_appsById.ContainsKey)
                    .Select(GetOrCreateAppItem)
                    .ToArray();

                if (folderItems.Length > 0)
                {
                    _tiles.Add(LaunchpadTileViewModel.FolderTile(folder, folderItems));
                    continue;
                }
            }

            if (!_dockViewModel.Settings.LaunchpadFolders.Any(candidate =>
                    candidate.AppIds.Contains(app.Id, StringComparer.OrdinalIgnoreCase)))
            {
                _tiles.Add(LaunchpadTileViewModel.AppTile(app));
            }
        }
    }

    private LaunchpadTileViewModel GetOrCreateAppTile(AppDescriptor app)
    {
        return LaunchpadTileViewModel.AppTile(app);
    }

    private AppPickerItemViewModel GetOrCreateAppItem(string appId)
    {
        if (_appItems.TryGetValue(appId, out var item))
        {
            return item;
        }

        item = new AppPickerItemViewModel(_appsById[appId]);
        _appItems[appId] = item;
        return item;
    }

    private async Task ReorderAsync(
        string sourceId,
        string targetId,
        CancellationToken cancellationToken)
    {
        var orderedIds = _dockViewModel.Settings.LaunchpadAppIds.ToList();

        if (orderedIds.Count == 0)
        {
            orderedIds.AddRange(_appsById.Keys);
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

    private void RebuildPages()
    {
        var pageSizes = LaunchpadPagePlanner.CalculatePageSizes(_tiles.Count, PageCapacity);
        Pages.Clear();
        var offset = 0;

        for (var pageIndex = 0; pageIndex < pageSizes.Count; pageIndex++)
        {
            var pageItems = _tiles
                .Skip(offset)
                .Take(pageSizes[pageIndex])
                .ToArray();
            Pages.Add(new LaunchpadPageViewModel(pageIndex + 1, pageItems));
            offset += pageItems.Length;
        }
    }
}
