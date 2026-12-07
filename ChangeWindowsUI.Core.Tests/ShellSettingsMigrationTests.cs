using ChangeWindowsUI.Core.Models;
using ChangeWindowsUI.Core.Settings;

namespace ChangeWindowsUI.Core.Tests;

public sealed class ShellSettingsMigrationTests
{
    [Fact]
    public async Task Loading_version_one_settings_preserves_existing_preferences()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "shell.json");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(
            path,
            """
            {
              "schemaVersion": 1,
              "pinnedAppIds": ["files", "terminal"],
              "iconSize": 62,
              "itemSpacing": 12,
              "animationIntensity": "Dramatic",
              "dockAutoHide": true,
              "taskbarAutoHide": true,
              "startWithWindows": true,
              "reduceMotion": true
            }
            """);
        var store = new JsonShellSettingsStore();

        try
        {
            var settings = await store.LoadAsync(path);

            Assert.Equal(ShellSettings.CurrentSchemaVersion, settings.SchemaVersion);
            Assert.Equal(["files", "terminal"], settings.PinnedAppIds);
            Assert.Equal(62, settings.IconSize);
            Assert.Equal(12, settings.ItemSpacing);
            Assert.Equal(AnimationIntensity.Dramatic, settings.AnimationIntensity);
            Assert.True(settings.DockAutoHide);
            Assert.True(settings.TaskbarAutoHide);
            Assert.True(settings.StartWithWindows);
            Assert.True(settings.ReduceMotion);
            Assert.False(settings.SystemSurfacesEnabled);
            Assert.True(settings.MenuBarEnabled);
            Assert.Equal(62, settings.IconSize);
            Assert.Equal(128, settings.MaxIconSize);
            Assert.Equal(DockDisplayMode.Normal, settings.DockDisplayMode);
            Assert.True(settings.EnableWindowPreviews);
            Assert.True(settings.EnableGenieMinimize);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Saving_and_loading_version_two_round_trips_customized_settings()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "shell.json");
        var store = new JsonShellSettingsStore();
        var expected = ShellSettings.CreateDefault() with
        {
            PinnedAppIds = ["files", "browser"],
            SystemSurfacesEnabled = true,
            HideDesktopIcons = true,
            MenuBarEnabled = true,
            WorkspaceNames = ["工作区 1", "开发"],
            MaxIconSize = 140,
            DockDisplayMode = DockDisplayMode.AlwaysVisible,
            ShowRunningIndicators = false,
            ShowRunAppSeparator = false,
            EnableWindowPreviews = false,
            EnableGenieMinimize = false,
            LaunchpadAppIds = ["files", "notepad"],
            LaunchpadFolders =
            [
                new LaunchpadFolderDefinition(
                    "folder-1",
                    "工具",
                    ["files", "notepad"]),
            ],
        };

        try
        {
            await store.SaveAsync(path, expected);
            var actual = await store.LoadAsync(path);

            Assert.Equal(expected, actual);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(999)]
    [InlineData(-2)]
    public void Migration_rejects_unsupported_schema_versions(int version)
    {
        var dock = DockSettings.CreateDefault() with
        {
            SchemaVersion = version,
        };

        var exception = Assert.Throws<InvalidDataException>(
            () => ShellSettings.FromDockSettings(dock));

        Assert.Contains("schema", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
