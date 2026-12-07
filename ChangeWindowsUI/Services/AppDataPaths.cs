namespace ChangeWindowsUI.Services;

internal static class AppDataPaths
{
    private static readonly string RootPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ChangeWindowsUI");

    internal static string SettingsPath => Path.Combine(RootPath, "dock-settings.json");

    internal static string TaskbarRecoveryPath => Path.Combine(RootPath, "taskbar-recovery.json");
}
