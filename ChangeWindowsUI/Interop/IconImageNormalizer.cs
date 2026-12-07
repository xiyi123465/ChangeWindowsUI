using System.Runtime.InteropServices.WindowsRuntime;
using ChangeWindowsUI.Core.Layout;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Graphics.Imaging;
using Windows.Storage.Streams;

namespace ChangeWindowsUI.Interop;

internal static class IconImageNormalizer
{
    internal static async Task<SoftwareBitmapSource?> NormalizeAsync(
        IRandomAccessStream stream)
    {
        stream.Seek(0);
        var decoder = await BitmapDecoder.CreateAsync(stream);
        using var bitmap = await decoder.GetSoftwareBitmapAsync(
            BitmapPixelFormat.Bgra8,
            BitmapAlphaMode.Premultiplied);

        var width = bitmap.PixelWidth;
        var height = bitmap.PixelHeight;

        if (width <= 0 || height <= 0)
        {
            return null;
        }

        var pixelBuffer = new byte[width * height * 4].AsBuffer();
        bitmap.CopyToBuffer(pixelBuffer);
        var pixels = pixelBuffer.ToArray();

        var left = width;
        var top = height;
        var right = -1;
        var bottom = -1;

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var alpha = pixels[(y * width + x) * 4 + 3];

                if (alpha <= 8)
                {
                    continue;
                }

                left = Math.Min(left, x);
                top = Math.Min(top, y);
                right = Math.Max(right, x);
                bottom = Math.Max(bottom, y);
            }
        }

        if (right < left || bottom < top)
        {
            return null;
        }

        var croppedWidth = right - left + 1;
        var croppedHeight = bottom - top + 1;
        var croppedPixels = new byte[croppedWidth * croppedHeight * 4];

        for (var y = 0; y < croppedHeight; y++)
        {
            System.Buffer.BlockCopy(
                pixels,
                ((top + y) * width + left) * 4,
                croppedPixels,
                y * croppedWidth * 4,
                croppedWidth * 4);
        }

        using var croppedBitmap = SoftwareBitmap.CreateCopyFromBuffer(
            croppedPixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            croppedWidth,
            croppedHeight,
            BitmapAlphaMode.Premultiplied);
        var layout = IconCanvasPlanner.Calculate(croppedWidth, croppedHeight);
        var canvasPixels = new byte[layout.CanvasSize * layout.CanvasSize * 4];

        for (var y = 0; y < croppedHeight; y++)
        {
            System.Buffer.BlockCopy(
                croppedPixels,
                y * croppedWidth * 4,
                canvasPixels,
                ((layout.Top + y) * layout.CanvasSize + layout.Left) * 4,
                croppedWidth * 4);
        }

        using var canvasBitmap = SoftwareBitmap.CreateCopyFromBuffer(
            canvasPixels.AsBuffer(),
            BitmapPixelFormat.Bgra8,
            layout.CanvasSize,
            layout.CanvasSize,
            BitmapAlphaMode.Premultiplied);
        var source = new SoftwareBitmapSource();
        await source.SetBitmapAsync(canvasBitmap);
        return source;
    }
}
