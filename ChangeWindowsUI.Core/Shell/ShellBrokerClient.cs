using System.Collections.Concurrent;
using System.IO.Pipes;
using System.Text.Json;

namespace ChangeWindowsUI.Core.Shell;

public sealed class ShellBrokerClient : IShellBrokerClient
{
    private readonly ConcurrentDictionary<string, TaskCompletionSource<BrokerEnvelope>> _pending =
        new(StringComparer.Ordinal);
    private readonly SemaphoreSlim _writeLock = new(1, 1);
    private NamedPipeClientStream? _pipe;
    private CancellationTokenSource? _readCancellation;
    private Task? _readTask;
    private bool _disposed;

    public ShellBrokerClient(string? pipeName = null)
    {
        PipeName = pipeName ?? BrokerPipeNames.GetForCurrentUser();
    }

    public event EventHandler? Disconnected;

    public string PipeName { get; }

    public bool IsConnected => _pipe?.IsConnected == true;

    public BrokerSession? Session { get; private set; }

    public async Task<BrokerSession> ConnectAsync(
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        if (IsConnected && Session is not null)
        {
            return Session;
        }

        await DisconnectPipeAsync();

        var pipe = new NamedPipeClientStream(
            ".",
            PipeName,
            PipeDirection.InOut,
            PipeOptions.Asynchronous);

        try
        {
            using var connectTimeout = CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);
            connectTimeout.CancelAfter(TimeSpan.FromSeconds(10));

            while (true)
            {
                try
                {
                    await pipe.ConnectAsync(500, connectTimeout.Token);
                    break;
                }
                catch (TimeoutException) when (!connectTimeout.IsCancellationRequested)
                {
                    await Task.Delay(100, connectTimeout.Token);
                }
            }

            _pipe = pipe;
            _readCancellation = new CancellationTokenSource();
            _readTask = ReadLoopAsync(_readCancellation.Token);

            var response = await SendAsync(
                BrokerMessageType.Hello,
                new HelloMessage(
                    "ChangeWindowsUI",
                    typeof(ShellBrokerClient).Assembly.GetName().Version?.ToString() ?? "1.0",
                    Guid.NewGuid()),
                cancellationToken);

            if (response.Type == BrokerMessageType.Error)
            {
                var error = response.Payload.Deserialize<BrokerErrorMessage>(
                    BrokerProtocol.SerializerOptions);
                throw new InvalidOperationException(
                    error?.Message ?? "The broker rejected the client handshake.");
            }

            var welcome = response.Payload.Deserialize<WelcomeMessage>(
                BrokerProtocol.SerializerOptions)
                ?? throw new InvalidDataException("The broker returned an empty welcome message.");

            Session = new BrokerSession(
                PipeName,
                welcome.BrokerProcessId,
                welcome.StartedAt,
                welcome.Capabilities);
            return Session;
        }
        catch
        {
            await DisconnectPipeAsync();
            throw;
        }
    }

    public async Task<BrokerEnvelope> SendAsync(
        BrokerMessageType type,
        object payload,
        CancellationToken cancellationToken = default)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(payload);

        var pipe = _pipe;

        if (pipe is null || !pipe.IsConnected)
        {
            throw new InvalidOperationException("The shell broker is not connected.");
        }

        var envelope = BrokerEnvelope.Create(type, payload);
        var completion = new TaskCompletionSource<BrokerEnvelope>(
            TaskCreationOptions.RunContinuationsAsynchronously);

        if (!_pending.TryAdd(envelope.RequestId, completion))
        {
            throw new InvalidOperationException("A duplicate request ID was generated.");
        }

        try
        {
            var frame = BrokerFrameCodec.Encode(envelope);
            await _writeLock.WaitAsync(cancellationToken);

            try
            {
                await pipe.WriteAsync(frame, cancellationToken);
                await pipe.FlushAsync(cancellationToken);
            }
            finally
            {
                _writeLock.Release();
            }

            return await completion.Task.WaitAsync(
                TimeSpan.FromSeconds(10),
                cancellationToken);
        }
        finally
        {
            _pending.TryRemove(envelope.RequestId, out _);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        await DisconnectPipeAsync();
        _writeLock.Dispose();
    }

    private async Task ReadLoopAsync(CancellationToken cancellationToken)
    {
        var codec = new BrokerFrameCodec();
        var buffer = new byte[16 * 1024];

        try
        {
            while (!cancellationToken.IsCancellationRequested && _pipe is { IsConnected: true } pipe)
            {
                var count = await pipe.ReadAsync(buffer, cancellationToken);

                if (count == 0)
                {
                    break;
                }

                codec.Append(buffer.AsSpan(0, count));

                while (codec.TryRead(out var response))
                {
                    if (response is null)
                    {
                        continue;
                    }

                    if (_pending.TryGetValue(response.RequestId, out var completion))
                    {
                        completion.TrySetResult(response);
                    }
                }
            }
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
        catch (Exception exception) when (
            exception is IOException
            or ObjectDisposedException
            or InvalidDataException)
        {
            FailPending(exception);
        }
        finally
        {
            if (!_disposed)
            {
                FailPending(new IOException("The shell broker disconnected."));
                Disconnected?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    private void FailPending(Exception exception)
    {
        foreach (var completion in _pending.Values)
        {
            completion.TrySetException(exception);
        }
    }

    private async Task DisconnectPipeAsync()
    {
        _readCancellation?.Cancel();
        _readCancellation?.Dispose();
        _readCancellation = null;

        if (_pipe is not null)
        {
            await _pipe.DisposeAsync();
            _pipe = null;
        }

        if (_readTask is not null)
        {
            try
            {
                await _readTask;
            }
            catch
            {
            }

            _readTask = null;
        }

        Session = null;
    }
}
