using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using ChangeWindowsUI.Broker.Windows;
using ChangeWindowsUI.Core.Shell;
using ChangeWindowsUI.Core.Workspaces;

namespace ChangeWindowsUI.Broker;

public static class BrokerRuntime
{
    private static readonly DateTimeOffset StartedAt = DateTimeOffset.UtcNow;
    private static readonly WindowsWindowCatalog WindowCatalog = new();
    private static readonly WorkspaceTransactionExecutor WorkspaceExecutor = new();
    private static readonly NativeWorkspaceWindowController WindowController = new();

    public static async Task<int> RunAsync(string[] args)
    {
        var options = BrokerOptions.Parse(args);
        using var mutex = new Mutex(
            initiallyOwned: true,
            $@"Local\{options.PipeName}.Mutex",
            out var isFirstInstance);

        if (!isFirstInstance)
        {
            return 2;
        }

        using var cancellation = new CancellationTokenSource();
        using var parentMonitor = StartParentMonitor(options.ParentProcessId, cancellation);

        try
        {
            while (!cancellation.IsCancellationRequested)
            {
                await using var pipe = new NamedPipeServerStream(
                    options.PipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                await pipe.WaitForConnectionAsync(cancellation.Token);
                var shutdown = await HandleConnectionAsync(pipe, cancellation.Token);

                if (shutdown)
                {
                    break;
                }
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }

        return 0;
    }

    private static async Task<bool> HandleConnectionAsync(
        NamedPipeServerStream pipe,
        CancellationToken cancellationToken)
    {
        var decoder = new BrokerFrameCodec();
        var buffer = new byte[16 * 1024];

        while (!cancellationToken.IsCancellationRequested && pipe.IsConnected)
        {
            int count;

            try
            {
                count = await pipe.ReadAsync(buffer, cancellationToken);
            }
            catch (IOException)
            {
                return false;
            }

            if (count == 0)
            {
                return false;
            }

            BrokerEnvelope? request = null;

            try
            {
                decoder.Append(buffer.AsSpan(0, count));
                decoder.TryRead(out request);
            }
            catch (InvalidDataException exception)
            {
                await WriteAsync(
                    pipe,
                    BrokerEnvelope.Create(
                        BrokerMessageType.Error,
                        new BrokerErrorMessage("protocol", exception.Message)),
                    cancellationToken);
                continue;
            }

            if (request is null)
            {
                continue;
            }

            var response = request.Type switch
            {
                BrokerMessageType.Hello => BrokerEnvelope.Create(
                    BrokerMessageType.Welcome,
                    new WelcomeMessage(
                        Environment.ProcessId,
                        StartedAt,
                        ["window-catalog", "workspaces", "menu-uia", "system-restore"]),
                    request.RequestId),
                BrokerMessageType.Heartbeat => BrokerEnvelope.Create(
                    BrokerMessageType.Heartbeat,
                    new HeartbeatMessage(DateTimeOffset.UtcNow),
                    request.RequestId),
                BrokerMessageType.WindowSnapshot => BrokerEnvelope.Create(
                    BrokerMessageType.WindowSnapshot,
                    WindowCatalog.GetSnapshot(),
                    request.RequestId),
                BrokerMessageType.WorkspaceSwitch => await SwitchWorkspaceAsync(
                    request,
                    cancellationToken),
                BrokerMessageType.Shutdown => BrokerEnvelope.Create(
                    BrokerMessageType.Shutdown,
                    new BrokerErrorMessage("shutdown", "Broker shutdown accepted."),
                    request.RequestId),
                _ => BrokerEnvelope.Create(
                    BrokerMessageType.Error,
                    new BrokerErrorMessage(
                        "unsupported",
                        $"Unsupported request type {request.Type}."),
                    request.RequestId),
            };

            await WriteAsync(pipe, response, cancellationToken);

            if (request.Type == BrokerMessageType.Shutdown)
            {
                return true;
            }
        }

        return false;
    }

    private static async Task WriteAsync(
        Stream stream,
        BrokerEnvelope envelope,
        CancellationToken cancellationToken)
    {
        await stream.WriteAsync(BrokerFrameCodec.Encode(envelope), cancellationToken);
        await stream.FlushAsync(cancellationToken);
    }

    private static async Task<BrokerEnvelope> SwitchWorkspaceAsync(
        BrokerEnvelope request,
        CancellationToken cancellationToken)
    {
        var message = request.Payload.Deserialize<WorkspaceSwitchMessage>(
            BrokerProtocol.SerializerOptions);

        if (message is null)
        {
            return BrokerEnvelope.Create(
                BrokerMessageType.Error,
                new BrokerErrorMessage("invalid-workspace-plan", "The workspace plan is empty."),
                request.RequestId);
        }

        var result = await WorkspaceExecutor.ExecuteAsync(
            new WorkspaceSwitchPlan(
                message.Epoch,
                string.Empty,
                string.Empty,
                message.WindowsToMinimize,
                message.WindowsToRestore),
            WindowController,
            cancellationToken);
        return BrokerEnvelope.Create(
            result.Succeeded ? BrokerMessageType.WorkspaceSwitch : BrokerMessageType.Error,
            result,
            request.RequestId);
    }

    private static IDisposable? StartParentMonitor(
        int? parentProcessId,
        CancellationTokenSource cancellation)
    {
        if (parentProcessId is null)
        {
            return null;
        }

        try
        {
            var parent = Process.GetProcessById(parentProcessId.Value);
            parent.EnableRaisingEvents = true;
            parent.Exited += (_, _) => cancellation.Cancel();
            return parent;
        }
        catch (ArgumentException)
        {
            cancellation.Cancel();
            return null;
        }
    }

    private sealed record BrokerOptions(string PipeName, int? ParentProcessId)
    {
        public static BrokerOptions Parse(string[] args)
        {
            string? pipeName = null;
            int? parentProcessId = null;

            for (var index = 0; index < args.Length; index++)
            {
                switch (args[index])
                {
                    case "--pipe-name" when index + 1 < args.Length:
                        pipeName = args[++index];
                        break;
                    case "--parent-pid" when index + 1 < args.Length:
                        parentProcessId = int.Parse(args[++index]);
                        break;
                }
            }

            return new BrokerOptions(
                string.IsNullOrWhiteSpace(pipeName)
                    ? BrokerPipeNames.GetForCurrentUser()
                    : pipeName,
                parentProcessId);
        }
    }
}
