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

    public double IconSize { get; init; } = 56;

    public double ItemSpacing { get; init; } = 8;

    public AnimationIntensity AnimationIntensity { get; init; } = AnimationIntensity.Balanced;

    public bool DockAutoHide { get; init; }

    public bool TaskbarAutoHide { get; init; }

    public bool StartWithWindows { get; init; }

    public bool ReduceMotion { get; init; }

    public bool HasCompletedFirstRun { get; init; }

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
            && HasCompletedFirstRun == other.HasCompletedFirstRun;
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
        hash.Add(HasCompletedFirstRun);
        return hash.ToHashCode();
    }
}
