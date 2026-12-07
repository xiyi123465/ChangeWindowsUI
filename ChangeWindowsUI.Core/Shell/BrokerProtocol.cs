using System.Text.Json;
using System.Text.Json.Serialization;

namespace ChangeWindowsUI.Core.Shell;

public static class BrokerProtocol
{
    public const int CurrentVersion = 1;

    public static JsonSerializerOptions SerializerOptions { get; } = new(JsonSerializerDefaults.Web)
    {
        PropertyNameCaseInsensitive = true,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) },
    };
}
