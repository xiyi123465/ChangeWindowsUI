using System.Text.Json;
using System.Text.Json.Serialization;
using ChangeWindowsUI.Core.Models;
using ChangeWindowsUI.Core.Services;

namespace ChangeWindowsUI.Core.Settings;

public sealed class JsonShellSettingsStore : IShellSettingsStore
{
    private static readonly JsonSerializerOptions SerializerOptions = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };

    public async Task<ShellSettings> LoadAsync(
        string path,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);

        if (!File.Exists(path))
        {
            return ShellSettings.CreateDefault();
        }

        try
        {
            await using var stream = File.OpenRead(path);
            using var document = await JsonDocument.ParseAsync(
                stream,
                cancellationToken: cancellationToken);
            var version = document.RootElement.TryGetProperty("schemaVersion", out var property)
                ? property.GetInt32()
                : 1;

            if (version <= DockSettings.CurrentSchemaVersion)
            {
                var dockSettings = document.RootElement.Deserialize<DockSettings>(
                    SerializerOptions) ?? DockSettings.CreateDefault();
                return Normalize(ShellSettings.FromDockSettings(dockSettings));
            }

            if (version != ShellSettings.CurrentSchemaVersion)
            {
                return ShellSettings.CreateDefault();
            }

            var settings = document.RootElement.Deserialize<ShellSettings>(
                SerializerOptions);
            return Normalize(settings);
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException
            or JsonException
            or InvalidOperationException
            or InvalidDataException)
        {
            return ShellSettings.CreateDefault();
        }
    }

    public async Task SaveAsync(
        string path,
        ShellSettings settings,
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

    private static ShellSettings Normalize(ShellSettings? settings)
    {
        var defaults = ShellSettings.CreateDefault();

        if (settings is null)
        {
            return defaults;
        }

        var workspaceNames = (settings.WorkspaceNames ?? [])
            .Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .ToArray();

        return settings with
        {
            SchemaVersion = ShellSettings.CurrentSchemaVersion,
            PinnedAppIds = (settings.PinnedAppIds ?? [])
                .Where(appId => !string.IsNullOrWhiteSpace(appId))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            IconSize = Math.Clamp(settings.IconSize, 48, 96),
            MaxIconSize = Math.Clamp(settings.MaxIconSize, 64, 160),
            ItemSpacing = Math.Clamp(settings.ItemSpacing, 6, 24),
            WorkspaceNames = workspaceNames.Length == 0
                ? defaults.WorkspaceNames
                : workspaceNames,
            LaunchpadAppIds = (settings.LaunchpadAppIds ?? [])
                .Where(appId => !string.IsNullOrWhiteSpace(appId))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            LaunchpadFolders = (settings.LaunchpadFolders ?? [])
                .Where(folder => !string.IsNullOrWhiteSpace(folder.Id))
                .Select(folder => folder with
                {
                    Name = string.IsNullOrWhiteSpace(folder.Name)
                        ? "文件夹"
                        : folder.Name.Trim(),
                    AppIds = (folder.AppIds ?? [])
                        .Where(appId => !string.IsNullOrWhiteSpace(appId))
                        .Distinct(StringComparer.OrdinalIgnoreCase)
                        .ToArray(),
                })
                .Where(folder => folder.AppIds.Count > 0)
                .ToArray(),
        };
    }
}
