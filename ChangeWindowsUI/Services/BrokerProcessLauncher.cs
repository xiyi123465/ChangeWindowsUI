using System.Diagnostics;
using ChangeWindowsUI.Core.Shell;
using Windows.ApplicationModel;

namespace ChangeWindowsUI.Services;

internal sealed class BrokerProcessLauncher : IAsyncDisposable
{
    private Process? _brokerProcess;

    internal async Task<IShellBrokerClient?> StartAsync(
        CancellationToken cancellationToken = default)
    {
        var executable = FindBrokerExecutable();

        if (executable is null)
        {
            AppLog.Write("broker-not-found", AppContext.BaseDirectory);
            return null;
        }

        var startInfo = new ProcessStartInfo(executable)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            WorkingDirectory = Path.GetDirectoryName(executable)!,
        };
        startInfo.ArgumentList.Add("--parent-pid");
        startInfo.ArgumentList.Add(Environment.ProcessId.ToString());

        try
        {
            startInfo.ArgumentList.Add("--restart-aumid");
            startInfo.ArgumentList.Add(AppInfo.Current.AppUserModelId);
        }
        catch (InvalidOperationException)
        {
        }

        _brokerProcess = Process.Start(startInfo);

        if (_brokerProcess is null)
        {
            return null;
        }

        var client = new ShellBrokerClient();

        try
        {
            await client.ConnectAsync(cancellationToken);
            AppLog.Write("broker-connected", _brokerProcess.Id.ToString());
            return client;
        }
        catch (Exception exception) when (
            exception is IOException
            or OperationCanceledException
            or InvalidOperationException
            or TimeoutException)
        {
            AppLog.Write("broker-connect-failed", exception.ToString());

            if (_brokerProcess.HasExited)
            {
                var error = await _brokerProcess.StandardError.ReadToEndAsync();
                var output = await _brokerProcess.StandardOutput.ReadToEndAsync();
                AppLog.Write(
                    "broker-exited",
                    $"code={_brokerProcess.ExitCode},stdout={output},stderr={error}");
            }

            await client.DisposeAsync();
            StopBroker();
            return null;
        }
    }

    public async ValueTask DisposeAsync()
    {
        StopBroker();
        await Task.CompletedTask;
    }

    private void StopBroker()
    {
        if (_brokerProcess is null)
        {
            return;
        }

        try
        {
            if (!_brokerProcess.HasExited)
            {
                _brokerProcess.Kill(entireProcessTree: true);
                _brokerProcess.WaitForExit(1500);
            }
        }
        catch (InvalidOperationException)
        {
        }
        finally
        {
            _brokerProcess.Dispose();
            _brokerProcess = null;
        }
    }

    private static string? FindBrokerExecutable()
    {
        var baseDirectory = Path.TrimEndingDirectorySeparator(AppContext.BaseDirectory);
        var parentDirectory = Path.GetDirectoryName(baseDirectory);
        var candidates = new[]
        {
            Path.Combine(
                AppContext.BaseDirectory,
                "Broker",
                "ChangeWindowsUI.Broker.exe"),
            Path.Combine(
                AppContext.BaseDirectory,
                "ChangeWindowsUI.Broker.exe"),
            Path.Combine(
                parentDirectory ?? AppContext.BaseDirectory,
                "Broker",
                "ChangeWindowsUI.Broker.exe"),
        };

        return candidates.FirstOrDefault(File.Exists);
    }
}
