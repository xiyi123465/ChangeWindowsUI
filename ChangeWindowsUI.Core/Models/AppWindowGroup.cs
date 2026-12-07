namespace ChangeWindowsUI.Core.Models;

public sealed record AppWindowGroup(string AppId, IReadOnlyList<WindowDescriptor> Windows)
{
    public WindowDescriptor MostRecentWindow => Windows[0];
}
