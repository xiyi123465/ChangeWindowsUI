namespace ChangeWindowsUI.Core.Models;

public sealed record ShellSettings
{
    public const int CurrentSchemaVersion = 2;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public IReadOnlyList<string> PinnedAppIds { get; init; } =
        ["files", "settings", "notepad", "terminal", "browser"];

    public double IconSize { get; init; } = 52;

    public double ItemSpacing { get; init; } = 6;

    public AnimationIntensity AnimationIntensity { get; init; } = AnimationIntensity.Balanced;

    public bool DockAutoHide { get; init; }

    public bool TaskbarAutoHide { get; init; }

    public bool StartWithWindows { get; init; }

    public bool ReduceMotion { get; init; }

    public bool MenuBarEnabled { get; init; } = true;

    public bool SystemSurfacesEnabled { get; init; }

    public bool HideDesktopIcons { get; init; }

    public bool OnboardingCompleted { get; init; }

    public IReadOnlyList<string> WorkspaceNames { get; init; } = ["工作区 1"];

    public static ShellSettings CreateDefault() => new();

    public static ShellSettings FromDockSettings(DockSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.SchemaVersion != DockSettings.CurrentSchemaVersion)
        {
            throw new InvalidDataException(
                $"Unsupported dock schema version {settings.SchemaVersion}.");
        }

        return new ShellSettings
        {
            PinnedAppIds = settings.PinnedAppIds.ToArray(),
            IconSize = settings.IconSize,
            ItemSpacing = settings.ItemSpacing,
            AnimationIntensity = settings.AnimationIntensity,
            DockAutoHide = settings.DockAutoHide,
            TaskbarAutoHide = settings.TaskbarAutoHide,
            StartWithWindows = settings.StartWithWindows,
            ReduceMotion = settings.ReduceMotion,
            SystemSurfacesEnabled = settings.SystemSurfacesEnabled,
            HideDesktopIcons = settings.SystemSurfacesEnabled,
            WorkspaceNames = settings.WorkspaceNames.ToArray(),
        };
    }

    public bool Equals(ShellSettings? other)
    {
        return other is not null
            && SchemaVersion == other.SchemaVersion
            && PinnedAppIds.SequenceEqual(other.PinnedAppIds, StringComparer.Ordinal)
            && IconSize.Equals(other.IconSize)
            && ItemSpacing.Equals(other.ItemSpacing)
            && AnimationIntensity == other.AnimationIntensity
            && DockAutoHide == other.DockAutoHide
            && TaskbarAutoHide == other.TaskbarAutoHide
            && StartWithWindows == other.StartWithWindows
            && ReduceMotion == other.ReduceMotion
            && MenuBarEnabled == other.MenuBarEnabled
            && SystemSurfacesEnabled == other.SystemSurfacesEnabled
            && HideDesktopIcons == other.HideDesktopIcons
            && OnboardingCompleted == other.OnboardingCompleted
            && WorkspaceNames.SequenceEqual(other.WorkspaceNames, StringComparer.Ordinal);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(SchemaVersion);

        foreach (var appId in PinnedAppIds)
        {
            hash.Add(appId, StringComparer.Ordinal);
        }

        foreach (var workspaceName in WorkspaceNames)
        {
            hash.Add(workspaceName, StringComparer.Ordinal);
        }

        hash.Add(IconSize);
        hash.Add(ItemSpacing);
        hash.Add(AnimationIntensity);
        hash.Add(DockAutoHide);
        hash.Add(TaskbarAutoHide);
        hash.Add(StartWithWindows);
        hash.Add(ReduceMotion);
        hash.Add(MenuBarEnabled);
        hash.Add(SystemSurfacesEnabled);
        hash.Add(HideDesktopIcons);
        hash.Add(OnboardingCompleted);
        return hash.ToHashCode();
    }
}
