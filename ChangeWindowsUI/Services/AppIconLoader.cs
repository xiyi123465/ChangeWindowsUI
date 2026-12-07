using ChangeWindowsUI.Core.Models;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace ChangeWindowsUI.Services;

internal sealed class AppIconLoader
{
    private readonly Dictionary<string, BitmapImage?> _cache =
        new(StringComparer.OrdinalIgnoreCase);

    internal async Task<BitmapImage?> LoadAsync(AppDescriptor app)
    {
        if (_cache.TryGetValue(app.Id, out var cached))
        {
            return cached;
        }

        BitmapImage? image = null;
        var path = app.IconPath ?? app.ExecutablePath ?? app.ShortcutPath;

        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            try
            {
                var file = await StorageFile.GetFileFromPathAsync(path);
                using var thumbnail = await file.GetThumbnailAsync(
                    ThumbnailMode.SingleItem,
                    64,
                    ThumbnailOptions.UseCurrentScale);
                image = new BitmapImage();
                await image.SetSourceAsync(thumbnail);
            }
            catch (Exception exception) when (
                exception is IOException
                or UnauthorizedAccessException
                or ArgumentException
                or InvalidOperationException)
            {
            }
        }

        _cache[app.Id] = image;
        return image;
    }
}
