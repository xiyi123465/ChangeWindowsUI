using ChangeWindowsUI.Core.Apps;
using ChangeWindowsUI.Core.Models;

namespace ChangeWindowsUI.Core.Tests;

public sealed class AppSearchServiceTests
{
    private readonly AppSearchService _service = new();

    [Fact]
    public void Search_deduplicates_apps_and_prioritizes_name_prefixes()
    {
        var apps = new[]
        {
            new AppDescriptor("settings", "Settings"),
            new AppDescriptor("edge", "Microsoft Edge"),
            new AppDescriptor("edge", "Microsoft Edge"),
            new AppDescriptor("terminal", "Terminal"),
        };

        var result = _service.Search(apps, "microsoft");

        var app = Assert.Single(result);
        Assert.Equal("edge", app.Id);
    }

    [Fact]
    public void Search_ranks_prefix_matches_before_substring_matches()
    {
        var apps = new[]
        {
            new AppDescriptor("settings", "Windows Settings"),
            new AppDescriptor("notepad", "Notepad"),
            new AppDescriptor("edge", "Microsoft Edge"),
        };

        var result = _service.Search(apps, "note");

        Assert.Equal(["notepad"], result.Select(app => app.Id));
    }
}
