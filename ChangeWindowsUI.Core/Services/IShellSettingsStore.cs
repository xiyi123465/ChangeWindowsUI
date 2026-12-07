using ChangeWindowsUI.Core.Models;

namespace ChangeWindowsUI.Core.Services;

public interface IShellSettingsStore
{
    Task<ShellSettings> LoadAsync(
        string path,
        CancellationToken cancellationToken = default);

    Task SaveAsync(
        string path,
        ShellSettings settings,
        CancellationToken cancellationToken = default);
}
