namespace ChangeWindowsUI.Core.Runtime;

public static class StartMenuSearchOptions
{
    public static EnumerationOptions Create()
    {
        return new EnumerationOptions
        {
            IgnoreInaccessible = true,
            RecurseSubdirectories = true,
            AttributesToSkip = FileAttributes.ReparsePoint,
        };
    }
}
