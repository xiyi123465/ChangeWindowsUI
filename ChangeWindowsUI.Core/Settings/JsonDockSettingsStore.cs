using System.Text.Json;
using ChangeWindowsUI.Core.Models;
using ChangeWindowsUI.Core.Services;

namespace ChangeWindowsUI.Core.Settings;

public sealed class JsonDockSettingsStore : ISettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
    };

    public async Task<DockSettings> LoadAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        if (!File.Exists(path))
        {
            return DockSettings.CreateDefault();
        }

        try
        {
            await using var stream = File.OpenRead(path);
            var settings = await JsonSerializer.DeserializeAsync<DockSettings>(
                stream,
                SerializerOptions,
                cancellationToken);

            return Normalize(settings);
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or JsonException)
        {
            return DockSettings.CreateDefault();
        }
    }

    public async Task SaveAsync(
        string path,
        DockSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        ArgumentNullException.ThrowIfNull(settings);

        var directory = Path.GetDirectoryName(path);

        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var temporaryPath = $"{path}.{Guid.NewGuid():N}.tmp";

        try
        {
            await using (var stream = File.Create(temporaryPath))
            {
                await JsonSerializer.SerializeAsync(
                    stream,
                    Normalize(settings),
                    SerializerOptions,
                    cancellationToken);
            }

            File.Move(temporaryPath, path, overwrite: true);
        }
        finally
        {
            if (File.Exists(temporaryPath))
            {
                File.Delete(temporaryPath);
            }
        }
    }

    private static DockSettings Normalize(DockSettings? settings)
    {
        var defaults = DockSettings.CreateDefault();

        if (settings is null)
        {
            return defaults;
        }

        var isLegacy = settings.SchemaVersion < DockSettings.CurrentSchemaVersion;
        return settings with
        {
            SchemaVersion = DockSettings.CurrentSchemaVersion,
            PinnedAppIds = (settings.PinnedAppIds ?? [])
                .Where(appId => !string.IsNullOrWhiteSpace(appId))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            IconSize = isLegacy
                ? defaults.IconSize
                : Math.Clamp(settings.IconSize, 48, 96),
            MaxIconSize = isLegacy
                ? defaults.MaxIconSize
                : Math.Clamp(settings.MaxIconSize, 64, 160),
            ItemSpacing = Math.Clamp(settings.ItemSpacing, 6, 24),
            WorkspaceNames = (settings.WorkspaceNames ?? [])
                .Where(name => !string.IsNullOrWhiteSpace(name))
                .Distinct(StringComparer.CurrentCultureIgnoreCase)
                .DefaultIfEmpty("工作区 1")
                .ToArray(),
            LaunchpadAppIds = (settings.LaunchpadAppIds ?? [])
                .Where(appId => !string.IsNullOrWhiteSpace(appId))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            LaunchpadFolders = NormalizeFolders(settings.LaunchpadFolders),
        };
    }

    private static IReadOnlyList<LaunchpadFolderDefinition> NormalizeFolders(
        IReadOnlyList<LaunchpadFolderDefinition>? folders)
    {
        return (folders ?? [])
            .Where(folder => !string.IsNullOrWhiteSpace(folder.Id))
            .Select(folder => folder with
            {
                Name = string.IsNullOrWhiteSpace(folder.Name) ? "文件夹" : folder.Name.Trim(),
                AppIds = (folder.AppIds ?? [])
                    .Where(appId => !string.IsNullOrWhiteSpace(appId))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToArray(),
            })
            .Where(folder => folder.AppIds.Count > 0)
            .ToArray();
    }
}
