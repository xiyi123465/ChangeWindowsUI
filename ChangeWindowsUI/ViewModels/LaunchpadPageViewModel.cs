namespace ChangeWindowsUI.ViewModels;

internal sealed class LaunchpadPageViewModel(
    int pageNumber,
    IReadOnlyList<LaunchpadTileViewModel> items)
{
    public int PageNumber { get; } = pageNumber;

    public IReadOnlyList<LaunchpadTileViewModel> Items { get; } = items;
}
