using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;

namespace ChangeWindowsUI.Interop;

internal static class ShellIconExtractor
{
    private const uint ShgfiIcon = 0x00000100;
    private const uint ShgfiLargeIcon = 0x00000000;
    private const uint DibRgbColors = 0;
    private const uint DiNormal = 0x0003;

    internal static async Task<SoftwareBitmapSource?> TryLoadAsync(
        string path,
        int targetSize = 64)
    {
        if (string.IsNullOrWhiteSpace(path) || !File.Exists(path))
        {
            return null;
        }

        var fileInfo = new ShellFileInfo();
        var result = SHGetFileInfo(
            path,
            FileAttributes.Normal,
            ref fileInfo,
            (uint)Marshal.SizeOf<ShellFileInfo>(),
            ShgfiIcon | ShgfiLargeIcon);

        if (result == nint.Zero || fileInfo.IconHandle == nint.Zero)
        {
            return null;
        }

        try
        {
            var pixels = RenderIcon(fileInfo.IconHandle, targetSize);

            if (pixels is null)
            {
                return null;
            }

            using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(
                pixels.AsBuffer(),
                BitmapPixelFormat.Bgra8,
                targetSize,
                targetSize,
                BitmapAlphaMode.Premultiplied);
            var source = new SoftwareBitmapSource();
            await source.SetBitmapAsync(bitmap);
            return source;
        }
        finally
        {
            DestroyIcon(fileInfo.IconHandle);
        }
    }

    private static byte[]? RenderIcon(nint iconHandle, int size)
    {
        var screenDc = GetDC(nint.Zero);

        if (screenDc == nint.Zero)
        {
            return null;
        }

        nint memoryDc = nint.Zero;
        nint dib = nint.Zero;
        nint previousObject = nint.Zero;

        try
        {
            var bitmapInfo = new BitmapInfo
            {
                Header = new BitmapInfoHeader
                {
                    Size = (uint)Marshal.SizeOf<BitmapInfoHeader>(),
                    Width = size,
                    Height = -size,
                    Planes = 1,
                    BitCount = 32,
                    Compression = 0,
                },
            };

            memoryDc = CreateCompatibleDC(screenDc);
            dib = CreateDIBSection(
                screenDc,
                ref bitmapInfo,
                DibRgbColors,
                out var bits,
                nint.Zero,
                0);

            if (memoryDc == nint.Zero || dib == nint.Zero || bits == nint.Zero)
            {
                return null;
            }

            previousObject = SelectObject(memoryDc, dib);
            var length = size * size * 4;
            var transparent = new byte[length];
            Marshal.Copy(transparent, 0, bits, length);

            if (!DrawIconEx(
                memoryDc,
                0,
                0,
                iconHandle,
                size,
                size,
                0,
                nint.Zero,
                DiNormal))
            {
                return null;
            }

            var pixels = new byte[length];
            Marshal.Copy(bits, pixels, 0, length);
            NormalizeAlpha(pixels);
            return pixels;
        }
        finally
        {
            if (previousObject != nint.Zero)
            {
                SelectObject(memoryDc, previousObject);
            }

            if (dib != nint.Zero)
            {
                DeleteObject(dib);
            }

            if (memoryDc != nint.Zero)
            {
                DeleteDC(memoryDc);
            }

            ReleaseDC(nint.Zero, screenDc);
        }
    }

    private static void NormalizeAlpha(byte[] bgraPixels)
    {
        var hasAlpha = false;

        for (var index = 3; index < bgraPixels.Length; index += 4)
        {
            if (bgraPixels[index] != 0)
            {
                hasAlpha = true;
                break;
            }
        }

        if (hasAlpha)
        {
            return;
        }

        for (var index = 0; index < bgraPixels.Length; index += 4)
        {
            var hasColor = bgraPixels[index] != 0
                || bgraPixels[index + 1] != 0
                || bgraPixels[index + 2] != 0;
            bgraPixels[index + 3] = hasColor ? byte.MaxValue : byte.MinValue;
        }
    }

    [StructLayout(LayoutKind.Sequential, CharSet = CharSet.Unicode)]
    private struct ShellFileInfo
    {
        internal nint IconHandle;
        internal int IconIndex;
        internal uint Attributes;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 260)]
        internal string DisplayName;

        [MarshalAs(UnmanagedType.ByValTStr, SizeConst = 80)]
        internal string TypeName;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfo
    {
        internal BitmapInfoHeader Header;
        internal uint Colors;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct BitmapInfoHeader
    {
        internal uint Size;
        internal int Width;
        internal int Height;
        internal ushort Planes;
        internal ushort BitCount;
        internal uint Compression;
        internal uint SizeImage;
        internal int XPelsPerMeter;
        internal int YPelsPerMeter;
        internal uint ColorsUsed;
        internal uint ColorsImportant;
    }

    [DllImport("shell32.dll", CharSet = CharSet.Unicode)]
    private static extern nint SHGetFileInfo(
        string path,
        FileAttributes fileAttributes,
        ref ShellFileInfo fileInfo,
        uint fileInfoSize,
        uint flags);

    [DllImport("user32.dll")]
    private static extern nint GetDC(nint windowHandle);

    [DllImport("user32.dll")]
    private static extern int ReleaseDC(nint windowHandle, nint deviceContext);

    [DllImport("gdi32.dll")]
    private static extern nint CreateCompatibleDC(nint deviceContext);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteDC(nint deviceContext);

    [DllImport("gdi32.dll")]
    private static extern nint CreateDIBSection(
        nint deviceContext,
        ref BitmapInfo bitmapInfo,
        uint usage,
        out nint bits,
        nint section,
        uint offset);

    [DllImport("gdi32.dll")]
    private static extern nint SelectObject(nint deviceContext, nint gdiObject);

    [DllImport("gdi32.dll")]
    private static extern bool DeleteObject(nint gdiObject);

    [DllImport("user32.dll")]
    private static extern bool DrawIconEx(
        nint deviceContext,
        int x,
        int y,
        nint iconHandle,
        int width,
        int height,
        uint step,
        nint flickerFreeBrush,
        uint flags);

    [DllImport("user32.dll")]
    private static extern bool DestroyIcon(nint iconHandle);
}
