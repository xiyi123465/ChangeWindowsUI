namespace ChangeWindowsUI.Core.Models;

public enum AnimationIntensity
{
    Subtle,
    Balanced,
    Dramatic,
}

public sealed record DockSettings
{
    public const int CurrentSchemaVersion = 1;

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

    public bool SystemSurfacesEnabled { get; init; }

    public IReadOnlyList<string> WorkspaceNames { get; init; } = ["工作区 1"];

    public static DockSettings CreateDefault() => new();

    public bool Equals(DockSettings? other)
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
            && SystemSurfacesEnabled == other.SystemSurfacesEnabled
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

        hash.Add(IconSize);
        hash.Add(ItemSpacing);
        hash.Add(AnimationIntensity);
        hash.Add(DockAutoHide);
        hash.Add(TaskbarAutoHide);
        hash.Add(StartWithWindows);
        hash.Add(ReduceMotion);
        hash.Add(SystemSurfacesEnabled);

        foreach (var workspaceName in WorkspaceNames)
        {
            hash.Add(workspaceName, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }
}
