using ChangeWindowsUI.Core.Models;
using ChangeWindowsUI.Interop;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using Windows.Storage;
using Windows.Storage.FileProperties;

namespace ChangeWindowsUI.Services;

internal sealed class AppIconLoader
{
    private readonly Dictionary<string, ImageSource?> _cache =
        new(StringComparer.OrdinalIgnoreCase);

    internal async Task<ImageSource?> LoadAsync(AppDescriptor app)
    {
        if (_cache.TryGetValue(app.Id, out var cached))
        {
            return cached;
        }

        ImageSource? image = null;
        var path = app.IconPath ?? app.ExecutablePath ?? app.ShortcutPath;

        if (!string.IsNullOrWhiteSpace(path) && File.Exists(path))
        {
            try
            {
                var file = await StorageFile.GetFileFromPathAsync(path);
                using var thumbnail = await file.GetThumbnailAsync(
                    ThumbnailMode.SingleItem,
                    128,
                    ThumbnailOptions.ResizeThumbnail);
                var bitmap = new BitmapImage();
                await bitmap.SetSourceAsync(thumbnail);
                image = bitmap;
            }
            catch (Exception)
            {
            }

            if (image is null)
            {
                try
                {
                    image = await ShellIconExtractor.TryLoadAsync(path, 128);
                }
                catch (Exception exception)
                {
                    AppLog.Write("icon-load-failed", $"{app.Id}: {exception.Message}");
                }
            }
        }

        _cache[app.Id] = image;
        return image;
    }
}
