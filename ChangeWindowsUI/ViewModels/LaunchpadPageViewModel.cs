namespace ChangeWindowsUI.ViewModels;

internal sealed class LaunchpadPageViewModel(
    int pageNumber,
    IReadOnlyList<AppPickerItemViewModel> items)
{
    public int PageNumber { get; } = pageNumber;

    public IReadOnlyList<AppPickerItemViewModel> Items { get; } = items;
}
