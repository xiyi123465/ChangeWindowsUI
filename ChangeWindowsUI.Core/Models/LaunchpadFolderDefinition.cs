namespace ChangeWindowsUI.Core.Models;

public sealed record LaunchpadFolderDefinition(
    string Id,
    string Name,
    IReadOnlyList<string> AppIds)
{
    public bool Equals(LaunchpadFolderDefinition? other)
    {
        return other is not null
            && string.Equals(Id, other.Id, StringComparison.Ordinal)
            && string.Equals(Name, other.Name, StringComparison.Ordinal)
            && AppIds.SequenceEqual(other.AppIds, StringComparer.Ordinal);
    }

    public override int GetHashCode()
    {
        var hash = new HashCode();
        hash.Add(Id, StringComparer.Ordinal);
        hash.Add(Name, StringComparer.Ordinal);

        foreach (var appId in AppIds)
        {
            hash.Add(appId, StringComparer.Ordinal);
        }

        return hash.ToHashCode();
    }
}
