using System.Text.Json;

namespace ChangeWindowsUI.Services;

internal static class AppLog
{
    private static readonly object SyncRoot = new();
    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ChangeWindowsUI",
        "app.log");

    internal static void Write(string eventName, string? detail = null)
    {
        try
        {
            var directory = Path.GetDirectoryName(LogPath);

            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var line = JsonSerializer.Serialize(new
            {
                timestamp = DateTimeOffset.UtcNow,
                eventName,
                detail,
            });

            lock (SyncRoot)
            {
                File.AppendAllText(LogPath, $"{line}{Environment.NewLine}");
            }
        }
        catch (Exception exception) when (
            exception is IOException
            or UnauthorizedAccessException)
        {
        }
    }
}
