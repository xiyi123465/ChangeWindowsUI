namespace ChangeWindowsUI.Core.Models;

public sealed record AppDescriptor(string Id, string DisplayName)
{
    public string? ExecutablePath { get; init; }

    public string? ShortcutPath { get; init; }

    public string? Aumid { get; init; }

    public string? Uri { get; init; }

    public string? IconPath { get; init; }

    public string? IconGlyph { get; init; }

    public string? ProcessName { get; init; }

    public string? PackageFamilyName { get; init; }

    public bool IsPinned { get; init; }
}
