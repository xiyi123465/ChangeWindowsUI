using System.Security.Cryptography;
using System.Security.Principal;
using System.Text;

namespace ChangeWindowsUI.Core.Shell;

public sealed record HelloMessage(
    string ClientName,
    string ClientVersion,
    Guid InstanceId);

public sealed record WelcomeMessage(
    int BrokerProcessId,
    DateTimeOffset StartedAt,
    IReadOnlyList<string> Capabilities);

public sealed record BrokerErrorMessage(
    string Code,
    string Message);

public sealed record BrokerSession(
    string PipeName,
    int BrokerProcessId,
    DateTimeOffset StartedAt,
    IReadOnlyList<string> Capabilities);

public interface IShellBrokerClient : IAsyncDisposable
{
    event EventHandler? Disconnected;

    bool IsConnected { get; }

    BrokerSession? Session { get; }

    Task<BrokerSession> ConnectAsync(CancellationToken cancellationToken = default);

    Task<BrokerEnvelope> SendAsync(
        BrokerMessageType type,
        object payload,
        CancellationToken cancellationToken = default);
}

public static class BrokerPipeNames
{
    public static string GetForCurrentUser()
    {
        var identity = WindowsIdentity.GetCurrent();
        var user = identity.User?.Value;

        if (string.IsNullOrWhiteSpace(user))
        {
            var fallback = $"{Environment.UserDomainName}\\{Environment.UserName}";
            user = Convert.ToHexString(
                SHA256.HashData(Encoding.UTF8.GetBytes(fallback)))[..16];
        }

        return $"ChangeWindowsUI.Shell.{user.Replace('\\', '_')}";
    }
}
