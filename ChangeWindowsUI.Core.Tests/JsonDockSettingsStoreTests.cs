using ChangeWindowsUI.Core.Models;
using ChangeWindowsUI.Core.Settings;

namespace ChangeWindowsUI.Core.Tests;

public sealed class JsonDockSettingsStoreTests
{
    [Fact]
    public async Task Load_returns_defaults_when_the_file_is_missing()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "settings.json");
        var store = new JsonDockSettingsStore();

        var settings = await store.LoadAsync(path);

        Assert.Equal(DockSettings.CreateDefault(), settings);
    }

    [Fact]
    public async Task Save_and_load_round_trips_customized_settings()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "settings.json");
        var store = new JsonDockSettingsStore();
        var settings = DockSettings.CreateDefault() with
        {
            PinnedAppIds = ["files", "edge"],
            IconSize = 64,
            DockAutoHide = true,
            AnimationIntensity = AnimationIntensity.Dramatic,
            SystemSurfacesEnabled = true,
            WorkspaceNames = ["工作区 1", "开发"],
        };

        try
        {
            await store.SaveAsync(path, settings);
            var loaded = await store.LoadAsync(path);

            Assert.Equal(settings, loaded);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }

    [Fact]
    public async Task Load_returns_defaults_when_the_file_is_corrupt()
    {
        var directory = Path.Combine(Path.GetTempPath(), Guid.NewGuid().ToString("N"));
        var path = Path.Combine(directory, "settings.json");
        Directory.CreateDirectory(directory);
        await File.WriteAllTextAsync(path, "{not-json");
        var store = new JsonDockSettingsStore();

        try
        {
            var settings = await store.LoadAsync(path);

            Assert.Equal(DockSettings.CreateDefault(), settings);
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
