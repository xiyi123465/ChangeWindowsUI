namespace ChangeWindowsUI.Interop;

internal static class WindowChrome
{
    internal static void RemoveSystemBorder(nint windowHandle)
    {
        var borderColor = NativeMethods.DwmwaColorNone;
        NativeMethods.DwmSetWindowAttribute(
            windowHandle,
            NativeMethods.DwmwaBorderColor,
            ref borderColor,
            sizeof(uint));

        var cornerPreference = (uint)NativeMethods.DwmwcpDoNotRound;
        NativeMethods.DwmSetWindowAttribute(
            windowHandle,
            NativeMethods.DwmwaWindowCornerPreference,
            ref cornerPreference,
            sizeof(uint));
    }
}
