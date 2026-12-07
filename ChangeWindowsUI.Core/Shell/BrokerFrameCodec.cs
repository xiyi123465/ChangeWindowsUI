using System.Buffers.Binary;
using System.Text.Json;

namespace ChangeWindowsUI.Core.Shell;

public sealed class BrokerFrameCodec
{
    public const int MaximumFrameBytes = 1024 * 1024;

    private byte[] _buffer = new byte[8192];
    private int _count;

    public static byte[] Encode(BrokerEnvelope envelope)
    {
        ArgumentNullException.ThrowIfNull(envelope);

        if (envelope.ProtocolVersion != BrokerProtocol.CurrentVersion)
        {
            throw new InvalidDataException(
                $"Unsupported protocol version {envelope.ProtocolVersion}.");
        }

        if (string.IsNullOrWhiteSpace(envelope.RequestId))
        {
            throw new InvalidDataException("The broker envelope requires a request ID.");
        }

        var payload = JsonSerializer.SerializeToUtf8Bytes(
            envelope,
            BrokerProtocol.SerializerOptions);

        if (payload.Length > MaximumFrameBytes)
        {
            throw new InvalidDataException(
                $"The frame exceeds the maximum size of {MaximumFrameBytes} bytes.");
        }

        var frame = new byte[sizeof(int) + payload.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, payload.Length);
        payload.CopyTo(frame.AsSpan(sizeof(int)));
        return frame;
    }

    public void Append(ReadOnlySpan<byte> data)
    {
        EnsureCapacity(_count + data.Length);
        data.CopyTo(_buffer.AsSpan(_count));
        _count += data.Length;
        ValidatePrefix();
    }

    public bool TryRead(out BrokerEnvelope? envelope)
    {
        envelope = null;

        if (_count < sizeof(int))
        {
            return false;
        }

        var payloadLength = BinaryPrimitives.ReadInt32LittleEndian(_buffer);
        ValidateLength(payloadLength);

        if (_count < sizeof(int) + payloadLength)
        {
            return false;
        }

        try
        {
            envelope = JsonSerializer.Deserialize<BrokerEnvelope>(
                _buffer.AsSpan(sizeof(int), payloadLength),
                BrokerProtocol.SerializerOptions)
                ?? throw new InvalidDataException("The broker frame contains no envelope.");
        }
        catch (JsonException exception)
        {
            throw new InvalidDataException("The broker frame contains invalid JSON.", exception);
        }

        if (envelope.ProtocolVersion != BrokerProtocol.CurrentVersion)
        {
            throw new InvalidDataException(
                $"Unsupported protocol version {envelope.ProtocolVersion}.");
        }

        if (string.IsNullOrWhiteSpace(envelope.RequestId))
        {
            throw new InvalidDataException("The broker envelope has no request ID.");
        }

        var consumed = sizeof(int) + payloadLength;
        _count -= consumed;

        if (_count > 0)
        {
            _buffer.AsSpan(consumed, _count).CopyTo(_buffer);
        }

        return true;
    }

    private void ValidatePrefix()
    {
        if (_count >= sizeof(int))
        {
            ValidateLength(BinaryPrimitives.ReadInt32LittleEndian(_buffer));
        }
    }

    private static void ValidateLength(int payloadLength)
    {
        if (payloadLength <= 0 || payloadLength > MaximumFrameBytes)
        {
            throw new InvalidDataException(
                $"The frame exceeds the maximum size of {MaximumFrameBytes} bytes or is empty.");
        }
    }

    private void EnsureCapacity(int required)
    {
        if (required <= _buffer.Length)
        {
            return;
        }

        var nextLength = _buffer.Length;

        while (nextLength < required)
        {
            nextLength = checked(nextLength * 2);
        }

        Array.Resize(ref _buffer, nextLength);
    }
}
