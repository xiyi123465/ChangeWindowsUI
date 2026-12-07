using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using ChangeWindowsUI.Broker.Automation;
using ChangeWindowsUI.Broker.System;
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
    private static readonly MenuMirrorService MenuMirror = new();
    private static readonly SystemSurfaceController SystemSurfaces = new(
        new NativeSystemSurfaceAdapter(),
        Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "ChangeWindowsUI",
            "broker-recovery.json"));

    public static async Task<int> RunAsync(string[] args)
    {
        var options = BrokerOptions.Parse(args);
        BrokerLog.Write(
            "started",
            $"pipe={options.PipeName},parent={options.ParentProcessId},restart={options.RestartAumid}");
        using var mutex = new Mutex(
            initiallyOwned: true,
            $@"Local\{options.PipeName}.Mutex",
            out var isFirstInstance);

        if (!isFirstInstance)
        {
            BrokerLog.Write("duplicate-instance");
            return 2;
        }

        using var cancellation = new CancellationTokenSource();
        using var parentMonitor = StartParentMonitor(options.ParentProcessId, cancellation);
        var shutdownRequested = false;

        try
        {
            await SystemSurfaces.RecoverInterruptedStateAsync(cancellation.Token);

            while (!cancellation.IsCancellationRequested)
            {
                await using var pipe = new NamedPipeServerStream(
                    options.PipeName,
                    PipeDirection.InOut,
                    maxNumberOfServerInstances: 1,
                    PipeTransmissionMode.Byte,
                    PipeOptions.Asynchronous | PipeOptions.CurrentUserOnly);

                WriteReadyMarker(options.ReadyPath);
                await pipe.WaitForConnectionAsync(cancellation.Token);
                var shutdown = await HandleConnectionAsync(pipe, cancellation.Token);

                if (shutdown)
                {
                    shutdownRequested = true;
                    break;
                }

                await SystemSurfaces.RestoreAsync(cancellation.Token);
            }
        }
        catch (OperationCanceledException) when (cancellation.IsCancellationRequested)
        {
        }
        finally
        {
            using var restoreTimeout = new CancellationTokenSource(TimeSpan.FromSeconds(2));
            await SystemSurfaces.RestoreAsync(restoreTimeout.Token);
            TryDeleteReadyMarker(options.ReadyPath);
            BrokerLog.Write(
                "stopping",
                $"parentExited={parentMonitor?.ParentExited},shutdown={shutdownRequested}");

            if (BrokerRestartPolicy.ShouldRestartShell(
                parentMonitor?.ParentExited == true,
                shutdownRequested,
                options.RestartAumid))
            {
                TryRestartShell(options.RestartAumid!);
            }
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
                BrokerMessageType.MenuSnapshot => CaptureMenu(request),
                BrokerMessageType.MenuInvoke => InvokeMenu(request),
                BrokerMessageType.WorkspaceSwitch => await SwitchWorkspaceAsync(
                    request,
                    cancellationToken),
                BrokerMessageType.SystemState => await SetSystemStateAsync(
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

    private static BrokerEnvelope CaptureMenu(BrokerEnvelope request)
    {
        var message = request.Payload.Deserialize<MenuSnapshotRequest>(
            BrokerProtocol.SerializerOptions) ?? new MenuSnapshotRequest(0);
        return BrokerEnvelope.Create(
            BrokerMessageType.MenuSnapshot,
            MenuMirror.Capture(message.WindowHandle),
            request.RequestId);
    }

    private static BrokerEnvelope InvokeMenu(BrokerEnvelope request)
    {
        var message = request.Payload.Deserialize<MenuInvokeMessage>(
            BrokerProtocol.SerializerOptions);

        if (message is null)
        {
            return BrokerEnvelope.Create(
                BrokerMessageType.Error,
                new BrokerErrorMessage("invalid-menu-command", "The menu command is empty."),
                request.RequestId);
        }

        return BrokerEnvelope.Create(
            BrokerMessageType.MenuInvoke,
            MenuMirror.Invoke(message.WindowHandle, message.CommandId),
            request.RequestId);
    }

    private static async Task<BrokerEnvelope> SetSystemStateAsync(
        BrokerEnvelope request,
        CancellationToken cancellationToken)
    {
        var message = request.Payload.Deserialize<SystemSurfaceControlMessage>(
            BrokerProtocol.SerializerOptions);

        if (message is null)
        {
            return BrokerEnvelope.Create(
                BrokerMessageType.Error,
                new BrokerErrorMessage("invalid-system-state", "The system state is empty."),
                request.RequestId);
        }

        var result = await SystemSurfaces.SetEnabledAsync(
            message.Enabled,
            cancellationToken);
        return BrokerEnvelope.Create(
            result.Succeeded ? BrokerMessageType.SystemState : BrokerMessageType.Error,
            result,
            request.RequestId);
    }

    private static ParentProcessMonitor? StartParentMonitor(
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
            var monitor = new ParentProcessMonitor(parent, cancellation);
            parent.EnableRaisingEvents = true;
            parent.Exited += (_, _) =>
            {
                monitor.ParentExited = true;
                BrokerLog.Write("parent-exited");
                cancellation.Cancel();
            };
            return monitor;
        }
        catch (ArgumentException)
        {
            cancellation.Cancel();
            return null;
        }
    }

    private static void TryRestartShell(string aumid)
    {
        try
        {
            var restartGuardPath = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "ChangeWindowsUI",
                "shell-restart.guard");

            if (File.Exists(restartGuardPath)
                && DateTime.UtcNow - File.GetLastWriteTimeUtc(restartGuardPath)
                    < TimeSpan.FromSeconds(30))
            {
                BrokerLog.Write("shell-restart-throttled", restartGuardPath);
                return;
            }

            Directory.CreateDirectory(Path.GetDirectoryName(restartGuardPath)!);
            File.WriteAllText(restartGuardPath, DateTimeOffset.UtcNow.ToString("O"));
            var startInfo = new ProcessStartInfo("explorer.exe")
            {
                UseShellExecute = true,
            };
            startInfo.ArgumentList.Add($"shell:AppsFolder\\{aumid}");
            Process.Start(startInfo);
            BrokerLog.Write("shell-restart-requested", aumid);
        }
        catch (Exception exception) when (
            exception is InvalidOperationException
            or global::System.ComponentModel.Win32Exception)
        {
            BrokerLog.Write("shell-restart-failed", exception.ToString());
        }
    }

    private static void WriteReadyMarker(string? readyPath)
    {
        if (string.IsNullOrWhiteSpace(readyPath))
        {
            return;
        }

        Directory.CreateDirectory(Path.GetDirectoryName(readyPath)!);
        File.WriteAllText(readyPath, Environment.ProcessId.ToString());
    }

    private static void TryDeleteReadyMarker(string? readyPath)
    {
        if (!string.IsNullOrWhiteSpace(readyPath) && File.Exists(readyPath))
        {
            File.Delete(readyPath);
        }
    }

    private sealed record BrokerOptions(
        string PipeName,
        int? ParentProcessId,
        string? ReadyPath,
        string? RestartAumid)
    {
        public static BrokerOptions Parse(string[] args)
        {
            string? pipeName = null;
            int? parentProcessId = null;
            string? readyPath = null;
            string? restartAumid = null;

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
                    case "--ready-path" when index + 1 < args.Length:
                        readyPath = args[++index];
                        break;
                    case "--restart-aumid" when index + 1 < args.Length:
                        restartAumid = args[++index];
                        break;
                }
            }

            return new BrokerOptions(
                string.IsNullOrWhiteSpace(pipeName)
                    ? BrokerPipeNames.GetForCurrentUser()
                    : pipeName,
                parentProcessId,
                readyPath,
                restartAumid);
        }
    }

    private sealed class ParentProcessMonitor(
        Process process,
        CancellationTokenSource cancellation) : IDisposable
    {
        internal bool ParentExited { get; set; }

        public void Dispose()
        {
            process.Dispose();
            cancellation.Dispose();
        }
    }
}
