namespace ChangeWindowsUI.Core.Models;

public sealed record ShellSettings
{
    public const int CurrentSchemaVersion = 3;

    public int SchemaVersion { get; init; } = CurrentSchemaVersion;

    public IReadOnlyList<string> PinnedAppIds { get; init; } =
        ["files", "settings", "notepad", "terminal", "browser"];

    public double IconSize { get; init; } = 64;

    public double MaxIconSize { get; init; } = 128;

    public double ItemSpacing { get; init; } = 6;

    public AnimationIntensity AnimationIntensity { get; init; } = AnimationIntensity.Balanced;

    public bool DockAutoHide { get; init; }

    public DockDisplayMode DockDisplayMode { get; init; } = DockDisplayMode.Normal;

    public bool ShowRunningIndicators { get; init; } = true;

    public bool ShowRunAppSeparator { get; init; } = true;

    public bool EnableWindowPreviews { get; init; } = true;

    public bool EnableGenieMinimize { get; init; } = true;

    public bool TaskbarAutoHide { get; init; }

    public bool StartWithWindows { get; init; }

    public bool ReduceMotion { get; init; }

    public bool MenuBarEnabled { get; init; } = true;

    public bool SystemSurfacesEnabled { get; init; }

    public bool HideDesktopIcons { get; init; }

    public bool OnboardingCompleted { get; init; }

    public IReadOnlyList<string> WorkspaceNames { get; init; } = ["工作区 1"];

    public IReadOnlyList<string> LaunchpadAppIds { get; init; } = [];

    public IReadOnlyList<LaunchpadFolderDefinition> LaunchpadFolders { get; init; } = [];

    public static ShellSettings CreateDefault() => new();

    public static ShellSettings FromDockSettings(DockSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.SchemaVersion is < 1 or > DockSettings.CurrentSchemaVersion)
        {
            throw new InvalidDataException(
                $"Unsupported dock schema version {settings.SchemaVersion}.");
        }

        return new ShellSettings
        {
            PinnedAppIds = settings.PinnedAppIds.ToArray(),
            IconSize = settings.IconSize,
            MaxIconSize = settings.MaxIconSize,
            ItemSpacing = settings.ItemSpacing,
            AnimationIntensity = settings.AnimationIntensity,
            DockAutoHide = settings.DockAutoHide,
            DockDisplayMode = settings.DockDisplayMode,
            ShowRunningIndicators = settings.ShowRunningIndicators,
            ShowRunAppSeparator = settings.ShowRunAppSeparator,
            EnableWindowPreviews = settings.EnableWindowPreviews,
            EnableGenieMinimize = settings.EnableGenieMinimize,
            TaskbarAutoHide = settings.TaskbarAutoHide,
            StartWithWindows = settings.StartWithWindows,
            ReduceMotion = settings.ReduceMotion,
            SystemSurfacesEnabled = settings.SystemSurfacesEnabled,
            HideDesktopIcons = settings.SystemSurfacesEnabled,
            WorkspaceNames = settings.WorkspaceNames.ToArray(),
            LaunchpadFolders = settings.LaunchpadFolders.ToArray(),
        };
    }

    public bool Equals(ShellSettings? other)
    {
        return other is not null
            && SchemaVersion == other.SchemaVersion
            && PinnedAppIds.SequenceEqual(other.PinnedAppIds, StringComparer.Ordinal)
            && IconSize.Equals(other.IconSize)
            && MaxIconSize.Equals(other.MaxIconSize)
            && ItemSpacing.Equals(other.ItemSpacing)
            && AnimationIntensity == other.AnimationIntensity
            && DockAutoHide == other.DockAutoHide
            && DockDisplayMode == other.DockDisplayMode
            && ShowRunningIndicators == other.ShowRunningIndicators
            && ShowRunAppSeparator == other.ShowRunAppSeparator
            && EnableWindowPreviews == other.EnableWindowPreviews
            && EnableGenieMinimize == other.EnableGenieMinimize
            && TaskbarAutoHide == other.TaskbarAutoHide
            && StartWithWindows == other.StartWithWindows
            && ReduceMotion == other.ReduceMotion
            && MenuBarEnabled == other.MenuBarEnabled
            && SystemSurfacesEnabled == other.SystemSurfacesEnabled
            && HideDesktopIcons == other.HideDesktopIcons
            && OnboardingCompleted == other.OnboardingCompleted
            && WorkspaceNames.SequenceEqual(other.WorkspaceNames, StringComparer.Ordinal)
            && LaunchpadAppIds.SequenceEqual(other.LaunchpadAppIds, StringComparer.Ordinal)
            && LaunchpadFolders.SequenceEqual(other.LaunchpadFolders);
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
        hash.Add(MaxIconSize);
        hash.Add(ItemSpacing);
        hash.Add(AnimationIntensity);
        hash.Add(DockAutoHide);
        hash.Add(DockDisplayMode);
        hash.Add(ShowRunningIndicators);
        hash.Add(ShowRunAppSeparator);
        hash.Add(EnableWindowPreviews);
        hash.Add(EnableGenieMinimize);
        hash.Add(TaskbarAutoHide);
        hash.Add(StartWithWindows);
        hash.Add(ReduceMotion);
        hash.Add(MenuBarEnabled);
        hash.Add(SystemSurfacesEnabled);
        hash.Add(HideDesktopIcons);
        hash.Add(OnboardingCompleted);

        foreach (var launchpadAppId in LaunchpadAppIds)
        {
            hash.Add(launchpadAppId, StringComparer.Ordinal);
        }

        foreach (var folder in LaunchpadFolders)
        {
            hash.Add(folder);
        }
        return hash.ToHashCode();
    }
}
