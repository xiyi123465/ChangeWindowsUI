using System.Diagnostics;
using System.IO.Pipes;
using System.Text.Json;
using ChangeWindowsUI.Broker;
using ChangeWindowsUI.Core.Shell;

namespace ChangeWindowsUI.Core.Tests;

[Collection("Broker process integration")]
public sealed class BrokerProcessTests
{
    [Fact]
    public async Task Real_broker_process_completes_handshake_and_heartbeat()
    {
        var pipeName = CreatePipeName();
        await using var broker = await BrokerProcess.StartAsync(pipeName);
        await using var client = new ShellBrokerClient(pipeName);

        var session = await client.ConnectAsync();
        var heartbeat = await client.SendAsync(
            BrokerMessageType.Heartbeat,
            new HeartbeatMessage(DateTimeOffset.UtcNow));

        Assert.Equal(broker.ProcessId, session.BrokerProcessId);
        Assert.Equal(BrokerMessageType.Heartbeat, heartbeat.Type);
        Assert.True(client.IsConnected);
    }

    [Fact]
    public async Task Broker_rejects_a_duplicate_process()
    {
        var pipeName = CreatePipeName();
        await using var first = await BrokerProcess.StartAsync(pipeName);
        using var second = BrokerProcess.Create(pipeName);
        second.Start();

        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        await second.WaitForExitAsync(timeout.Token);

        Assert.Equal(2, second.ExitCode);
    }

    [Fact]
    public async Task Client_connect_can_be_cancelled()
    {
        var client = new ShellBrokerClient(CreatePipeName());
        using var timeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(150));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => client.ConnectAsync(timeout.Token));

        await client.DisposeAsync();
    }

    [Fact]
    public async Task Invalid_protocol_version_returns_a_protocol_error()
    {
        var pipeName = CreatePipeName();
        await using var broker = await BrokerProcess.StartAsync(pipeName);
        await using var pipe = new NamedPipeClientStream(
            ".",
            pipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous);
        await pipe.ConnectAsync(3000);

        var json = JsonSerializer.SerializeToUtf8Bytes(new
        {
            protocolVersion = BrokerProtocol.CurrentVersion + 1,
            requestId = Guid.NewGuid().ToString("N"),
            type = "heartbeat",
            payload = new { },
        });
        var frame = new byte[sizeof(int) + json.Length];
        BitConverter.TryWriteBytes(frame.AsSpan(0, sizeof(int)), json.Length);
        json.CopyTo(frame.AsSpan(sizeof(int)));
        await pipe.WriteAsync(frame);
        await pipe.FlushAsync();

        var decoder = new BrokerFrameCodec();
        var buffer = new byte[4096];
        var count = await pipe.ReadAsync(buffer);
        decoder.Append(buffer.AsSpan(0, count));
        Assert.True(decoder.TryRead(out var response));
        Assert.Equal(BrokerMessageType.Error, response!.Type);
        var error = response.Payload.Deserialize<BrokerErrorMessage>(
            BrokerProtocol.SerializerOptions);
        Assert.Equal("protocol", error!.Code);
    }

    [Fact]
    public async Task Broker_accepts_a_new_client_after_the_first_disconnects()
    {
        var pipeName = CreatePipeName();
        await using var broker = await BrokerProcess.StartAsync(pipeName);

        await using (var first = new ShellBrokerClient(pipeName))
        {
            await first.ConnectAsync();
        }

        await using var second = new ShellBrokerClient(pipeName);
        var session = await second.ConnectAsync();

        Assert.Equal(broker.ProcessId, session.BrokerProcessId);
    }

    [Fact]
    public async Task Broker_returns_a_window_catalog_snapshot()
    {
        var pipeName = CreatePipeName();
        await using var broker = await BrokerProcess.StartAsync(pipeName);
        await using var client = new ShellBrokerClient(pipeName);
        await client.ConnectAsync();

        var response = await client.SendAsync(
            BrokerMessageType.WindowSnapshot,
            new { });
        var snapshot = response.Payload.Deserialize<WindowSnapshotMessage>(
            BrokerProtocol.SerializerOptions);

        Assert.Equal(BrokerMessageType.WindowSnapshot, response.Type);
        Assert.NotNull(snapshot);
    }

    [Fact]
    public async Task Workspace_transaction_ignores_a_closed_window()
    {
        var pipeName = CreatePipeName();
        await using var broker = await BrokerProcess.StartAsync(pipeName);
        await using var client = new ShellBrokerClient(pipeName);
        await client.ConnectAsync();

        var response = await client.SendAsync(
            BrokerMessageType.WorkspaceSwitch,
            new WorkspaceSwitchMessage(1, [long.MaxValue], []));
        var result = response.Payload.Deserialize<WorkspaceSwitchResult>(
            BrokerProtocol.SerializerOptions);

        Assert.Equal(BrokerMessageType.WorkspaceSwitch, response.Type);
        Assert.True(result!.Succeeded);
        Assert.Empty(result.MinimizedWindows);
    }

    private static string CreatePipeName()
    {
        return $"{BrokerPipeNames.GetForCurrentUser()}.Test.{Guid.NewGuid():N}";
    }

    private sealed class BrokerProcess : IAsyncDisposable
    {
        private BrokerProcess(Process process, string? readyPath)
        {
            Process = process;
            ReadyPath = readyPath;
        }

        private Process Process { get; }

        private string? ReadyPath { get; }

        public int ProcessId => Process.Id;

        public static Process Create(string pipeName)
        {
            var brokerExecutable = FindBrokerExecutable();
            var startInfo = new ProcessStartInfo(brokerExecutable)
            {
                UseShellExecute = false,
                CreateNoWindow = true,
            };
            startInfo.ArgumentList.Add("--pipe-name");
            startInfo.ArgumentList.Add(pipeName);
            startInfo.ArgumentList.Add("--parent-pid");
            startInfo.ArgumentList.Add(Environment.ProcessId.ToString());
            return new Process { StartInfo = startInfo };
        }

        private static string FindBrokerExecutable()
        {
            var directory = new DirectoryInfo(AppContext.BaseDirectory);

            while (directory is not null
                   && !File.Exists(Path.Combine(directory.FullName, "ChangeWindowsUI.slnx")))
            {
                directory = directory.Parent;
            }

            if (directory is null)
            {
                throw new FileNotFoundException("Could not locate the repository root.");
            }

            var candidates = new[]
            {
                Path.Combine(
                    directory.FullName,
                    "ChangeWindowsUI.Broker",
                    "bin",
                    "x64",
                    "Debug",
                    "net10.0-windows10.0.26100.0",
                    "win-x64",
                    "ChangeWindowsUI.Broker.exe"),
                Path.Combine(
                    directory.FullName,
                    "ChangeWindowsUI.Broker",
                    "bin",
                    "Debug",
                    "net10.0-windows10.0.26100.0",
                    "win-x64",
                    "ChangeWindowsUI.Broker.exe"),
            };

            return candidates.FirstOrDefault(File.Exists)
                ?? throw new FileNotFoundException(
                    "Could not locate the built broker executable.");
        }

        public static async Task<BrokerProcess> StartAsync(string pipeName)
        {
            var readyPath = Path.Combine(
                Path.GetTempPath(),
                $"ChangeWindowsUI.Broker.{Guid.NewGuid():N}.ready");
            var process = Create(pipeName);
            process.StartInfo.ArgumentList.Add("--ready-path");
            process.StartInfo.ArgumentList.Add(readyPath);
            process.Start();
            var wrapper = new BrokerProcess(process, readyPath);

            try
            {
                await WaitForReadyMarkerAsync(process, readyPath);
                return wrapper;
            }
            catch
            {
                await wrapper.DisposeAsync();
                throw;
            }
        }

        public async ValueTask DisposeAsync()
        {
            if (!Process.HasExited)
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(3));

                try
                {
                    await using var client = new ShellBrokerClient(
                        Process.StartInfo.ArgumentList[2]);
                    await client.ConnectAsync(timeout.Token);
                    await client.SendAsync(
                        BrokerMessageType.Shutdown,
                        new BrokerErrorMessage("test", "Test completed."),
                        timeout.Token);
                    await Process.WaitForExitAsync(timeout.Token);
                }
                catch
                {
                    if (!Process.HasExited)
                    {
                        Process.Kill(entireProcessTree: true);
                    }
                }
            }

            Process.Dispose();

            if (!string.IsNullOrWhiteSpace(ReadyPath) && File.Exists(ReadyPath))
            {
                File.Delete(ReadyPath);
            }
        }

        private static async Task WaitForReadyMarkerAsync(Process process, string readyPath)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));

            while (!timeout.IsCancellationRequested)
            {
                if (File.Exists(readyPath))
                {
                    return;
                }

                if (process.HasExited)
                {
                    throw new InvalidOperationException(
                        $"Broker exited before becoming ready with code {process.ExitCode}.");
                }

                await Task.Delay(50, timeout.Token);
            }
        }
    }
}
