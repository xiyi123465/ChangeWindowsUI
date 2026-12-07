using System.Text.Json;

namespace ChangeWindowsUI.Broker;

internal static class BrokerLog
{
    private static readonly object SyncRoot = new();
    private static readonly string LogPath = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
        "ChangeWindowsUI",
        "broker.log");

    internal static void Write(string eventName, string? detail = null)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(LogPath)!);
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
