using ChangeWindowsUI.Core.Models;

namespace ChangeWindowsUI.Core.Services;

public interface IAppCatalogService
{
    IReadOnlyList<AppDescriptor> GetKnownApps();

    Task<IReadOnlyList<AppDescriptor>> SearchAsync(
        string query,
        CancellationToken cancellationToken = default);

    string ResolveAppId(string executablePath, string? packageFamilyName);

    Task LaunchAsync(
        AppDescriptor app,
        CancellationToken cancellationToken = default);
}
