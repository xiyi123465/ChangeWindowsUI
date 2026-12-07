using ChangeWindowsUI.Core.Models;

namespace ChangeWindowsUI.Core.Services;

public interface ISettingsStore
{
    Task<DockSettings> LoadAsync(
        string path,
        CancellationToken cancellationToken = default);

    Task SaveAsync(
        string path,
        DockSettings settings,
        CancellationToken cancellationToken = default);
}
