using System.Text.Json;

namespace ChangeWindowsUI.Core.Shell;

public sealed record BrokerEnvelope(
    int ProtocolVersion,
    string RequestId,
    BrokerMessageType Type,
    JsonElement Payload)
{
    public static BrokerEnvelope Create<T>(
        BrokerMessageType type,
        T payload,
        string? requestId = null)
    {
        ArgumentNullException.ThrowIfNull(payload);

        return new BrokerEnvelope(
            BrokerProtocol.CurrentVersion,
            requestId ?? Guid.NewGuid().ToString("N"),
            type,
            JsonSerializer.SerializeToElement(payload, BrokerProtocol.SerializerOptions));
    }
}
