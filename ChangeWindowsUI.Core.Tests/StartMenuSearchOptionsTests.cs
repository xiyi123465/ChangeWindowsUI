using ChangeWindowsUI.Core.Runtime;

namespace ChangeWindowsUI.Core.Tests;

public sealed class StartMenuSearchOptionsTests
{
    [Fact]
    public void Create_skips_inaccessible_directories_and_reparse_points()
    {
        var options = StartMenuSearchOptions.Create();

        Assert.True(options.IgnoreInaccessible);
        Assert.True(options.RecurseSubdirectories);
        Assert.Equal(FileAttributes.ReparsePoint, options.AttributesToSkip);
    }
}
