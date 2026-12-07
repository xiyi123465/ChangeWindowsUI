using System.Diagnostics;
using System.Globalization;
using ChangeWindowsUI.Core.Apps;
using ChangeWindowsUI.Core.Models;
using ChangeWindowsUI.Core.Runtime;
using ChangeWindowsUI.Core.Services;
using Windows.Management.Deployment;

namespace ChangeWindowsUI.Services;

internal sealed class WindowsAppCatalogService : IAppCatalogService
{
    private readonly AppSearchService _searchService = new();
    private readonly List<AppDescriptor> _knownApps;
    private readonly SemaphoreSlim _loadLock = new(1, 1);
    private IReadOnlyList<AppDescriptor>? _startMenuApps;

    internal WindowsAppCatalogService()
    {
        _knownApps = CreateDefaultApps();
    }

    public IReadOnlyList<AppDescriptor> GetKnownApps()
    {
        return _knownApps
            .Concat(_startMenuApps ?? [])
            .DistinctBy(app => app.Id, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<IReadOnlyList<AppDescriptor>> SearchAsync(
        string query,
        CancellationToken cancellationToken = default)
    {
        await EnsureStartMenuAppsLoadedAsync(cancellationToken);
        return _searchService.Search(GetKnownApps(), query);
    }

    public string ResolveAppId(string executablePath, string? packageFamilyName)
    {
        var knownApp = GetKnownApps().FirstOrDefault(app =>
            (!string.IsNullOrWhiteSpace(packageFamilyName)
                && string.Equals(
                    app.PackageFamilyName,
                    packageFamilyName,
                    StringComparison.OrdinalIgnoreCase))
            || (!string.IsNullOrWhiteSpace(executablePath)
                && !string.IsNullOrWhiteSpace(app.ExecutablePath)
                && string.Equals(
                    Path.GetFullPath(app.ExecutablePath),
                    Path.GetFullPath(executablePath),
                    StringComparison.OrdinalIgnoreCase))
            || (!string.IsNullOrWhiteSpace(executablePath)
                && !string.IsNullOrWhiteSpace(app.ProcessName)
                && string.Equals(
                    app.ProcessName,
                    Path.GetFileNameWithoutExtension(executablePath),
                    StringComparison.OrdinalIgnoreCase)));

        if (knownApp is not null)
        {
            return knownApp.Id;
        }

        var processName = string.IsNullOrWhiteSpace(executablePath)
            ? "other"
            : Path.GetFileNameWithoutExtension(executablePath).ToLowerInvariant();

        return $"unknown:{processName}";
    }

    public Task LaunchAsync(
        AppDescriptor app,
        CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var target = app.Aumid is not null
            ? $"shell:AppsFolder\\{app.Aumid}"
            : app.Uri ?? app.ShortcutPath ?? app.ExecutablePath;

        if (string.IsNullOrWhiteSpace(target))
        {
            throw new InvalidOperationException($"应用“{app.DisplayName}”没有可用的启动目标。");
        }

        Process.Start(new ProcessStartInfo(target)
        {
            UseShellExecute = true,
        });

        return Task.CompletedTask;
    }

    private async Task EnsureStartMenuAppsLoadedAsync(CancellationToken cancellationToken)
    {
        if (_startMenuApps is not null)
        {
            return;
        }

        await _loadLock.WaitAsync(cancellationToken);

        try
        {
            if (_startMenuApps is not null)
            {
                return;
            }

            var shortcutApps = await Task.Run(ReadStartMenuApps, cancellationToken);
            var packagedApps = await ReadPackagedAppsAsync(cancellationToken);
            _startMenuApps = shortcutApps
                .Concat(packagedApps)
                .DistinctBy(app => app.Id, StringComparer.OrdinalIgnoreCase)
                .ToArray();
        }
        finally
        {
            _loadLock.Release();
        }
    }

    private static async Task<IReadOnlyList<AppDescriptor>> ReadPackagedAppsAsync(
        CancellationToken cancellationToken)
    {
        var apps = new List<AppDescriptor>();

        try
        {
            var packageManager = new PackageManager();
            var packages = packageManager.FindPackagesForUser(string.Empty);

            foreach (var package in packages)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (package.IsFramework || package.IsResourcePackage)
                {
                    continue;
                }

                try
                {
                    var entries = await package.GetAppListEntriesAsync();

                    foreach (var entry in entries)
                    {
                        var displayName = entry.DisplayInfo.DisplayName;

                        if (string.IsNullOrWhiteSpace(displayName)
                            || string.IsNullOrWhiteSpace(entry.AppUserModelId))
                        {
                            continue;
                        }

                        apps.Add(new AppDescriptor(
                            $"aumid:{entry.AppUserModelId}",
                            displayName)
                        {
                            Aumid = entry.AppUserModelId,
                            PackageFamilyName = package.Id.FamilyName,
                        });
                    }
                }
                catch (Exception exception)
                {
                    AppLog.Write(
                        "packaged-app-read-failed",
                        $"{package.Id.FullName}: {exception.Message}");
                }
            }
        }
        catch (Exception exception)
        {
            AppLog.Write("packaged-app-enumeration-failed", exception.Message);
        }

        return apps;
    }

    private static IReadOnlyList<AppDescriptor> ReadStartMenuApps()
    {
        var apps = new List<AppDescriptor>();
        var shortcutPaths = new List<string>();

        foreach (var root in new[]
                 {
                     Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                     Environment.GetFolderPath(Environment.SpecialFolder.CommonStartMenu),
                 })
        {
            if (!Directory.Exists(root))
            {
                continue;
            }

            try
            {
                shortcutPaths.AddRange(Directory.EnumerateFiles(
                    root,
                    "*.lnk",
                    StartMenuSearchOptions.Create()));
            }
            catch (Exception exception)
            {
                AppLog.Write("start-menu-enumeration-failed", $"{root}: {exception.Message}");
            }
        }

        foreach (var shortcutPath in shortcutPaths.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            try
            {
                var targetPath = TryResolveShortcutTarget(shortcutPath);
                var displayName = Path.GetFileNameWithoutExtension(shortcutPath);
                var stablePath = targetPath ?? shortcutPath;
                var stableIdPrefix = targetPath is null ? "shortcut" : "exe";
                var normalizedId = stablePath.Replace('\\', '/').ToLowerInvariant();

                apps.Add(new AppDescriptor($"{stableIdPrefix}:{normalizedId}", displayName)
                {
                    ShortcutPath = shortcutPath,
                    ExecutablePath = targetPath,
                    ProcessName = string.IsNullOrWhiteSpace(targetPath)
                        ? null
                        : Path.GetFileNameWithoutExtension(targetPath),
                    IconPath = targetPath ?? shortcutPath,
                });
            }
            catch (Exception exception)
            {
                AppLog.Write("shortcut-read-failed", $"{shortcutPath}: {exception.Message}");
            }
        }

        return apps
            .OrderBy(app => app.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .ToArray();
    }

    private static string? TryResolveShortcutTarget(string shortcutPath)
    {
        var shellType = Type.GetTypeFromProgID("WScript.Shell");

        if (shellType is null)
        {
            return null;
        }

        dynamic shell = Activator.CreateInstance(shellType)!;
        dynamic shortcut = shell.CreateShortcut(shortcutPath);
        string targetPath = shortcut.TargetPath;
        return string.IsNullOrWhiteSpace(targetPath) ? null : targetPath;
    }

    private static List<AppDescriptor> CreateDefaultApps()
    {
        var windowsPath = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        var systemPath = Environment.SystemDirectory;
        var localAppData = Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData);
        var settingsPath = Path.Combine(
            windowsPath,
            "ImmersiveControlPanel",
            "SystemSettings.exe");
        var apps = new List<AppDescriptor>
        {
            new("files", "File Explorer")
            {
                ExecutablePath = Path.Combine(windowsPath, "explorer.exe"),
                ProcessName = "explorer",
                IconPath = Path.Combine(windowsPath, "explorer.exe"),
                IsPinned = true,
            },
            new("settings", "Settings")
            {
                Uri = "ms-settings:",
                ExecutablePath = settingsPath,
                ProcessName = "SystemSettings",
                IconPath = settingsPath,
                IconGlyph = "\uE713",
                IsPinned = true,
            },
            new("notepad", "Notepad")
            {
                ExecutablePath = Path.Combine(systemPath, "notepad.exe"),
                ProcessName = "notepad",
                IconPath = Path.Combine(systemPath, "notepad.exe"),
                IsPinned = true,
            },
        };

        var terminalPath = Path.Combine(localAppData, "Microsoft", "WindowsApps", "wt.exe");

        apps.Add(File.Exists(terminalPath)
            ? new AppDescriptor("terminal", "Terminal")
            {
                ExecutablePath = terminalPath,
                ProcessName = "wt",
                IconPath = terminalPath,
                IconGlyph = "\uE756",
                IsPinned = true,
            }
            : new AppDescriptor("terminal", "PowerShell")
            {
                ExecutablePath = Path.Combine(systemPath, "WindowsPowerShell", "v1.0", "powershell.exe"),
                ProcessName = "powershell",
                IconGlyph = "\uE756",
                IsPinned = true,
            });

        var browserCandidates = new[]
        {
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFilesX86),
                "Microsoft",
                "Edge",
                "Application",
                "msedge.exe"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Microsoft",
                "Edge",
                "Application",
                "msedge.exe"),
            Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles),
                "Google",
                "Chrome",
                "Application",
                "chrome.exe"),
        };
        var browserPath = browserCandidates.FirstOrDefault(File.Exists);

        if (browserPath is not null)
        {
            var browserProcessName = Path.GetFileNameWithoutExtension(browserPath);
            var browserDisplayName = browserProcessName.ToLowerInvariant() switch
            {
                "msedge" => "Microsoft Edge",
                "chrome" => "Google Chrome",
                _ => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(browserProcessName),
            };

            apps.Add(new AppDescriptor("browser", browserDisplayName)
            {
                ExecutablePath = browserPath,
                ProcessName = browserProcessName,
                IconPath = browserPath,
                IsPinned = true,
            });
        }

        return apps;
    }
}
