using System.Buffers.Binary;
using System.Text;
using System.Text.Json;
using ChangeWindowsUI.Core.Shell;

namespace ChangeWindowsUI.Core.Tests;

public sealed class BrokerProtocolTests
{
    [Fact]
    public void Encode_then_decode_round_trips_an_envelope()
    {
        var expected = BrokerEnvelope.Create(
            BrokerMessageType.WindowSnapshot,
            new WindowSnapshotMessage(42, [new WindowSnapshot(
                0x1234,
                7,
                "notepad",
                "Untitled",
                1,
                10,
                20,
                800,
                600,
                true,
                false,
                false,
                false)]));

        var frame = BrokerFrameCodec.Encode(expected);
        var decoder = new BrokerFrameCodec();
        decoder.Append(frame);

        Assert.True(decoder.TryRead(out var actual));
        Assert.Equal(expected.RequestId, actual!.RequestId);
        Assert.Equal(expected.Type, actual.Type);

        var payload = actual.Payload.Deserialize<WindowSnapshotMessage>(
            BrokerProtocol.SerializerOptions);
        Assert.Equal(42, payload!.ForegroundProcessId);
        Assert.Single(payload.Windows);
        Assert.Equal("Untitled", payload.Windows[0].Title);
    }

    [Fact]
    public void Decoder_accepts_a_fragment_is_split_across_writes()
    {
        var expected = BrokerEnvelope.Create(
            BrokerMessageType.Heartbeat,
            new HeartbeatMessage(DateTimeOffset.UnixEpoch));
        var frame = BrokerFrameCodec.Encode(expected);
        var decoder = new BrokerFrameCodec();

        decoder.Append(frame.AsSpan(0, 3));
        Assert.False(decoder.TryRead(out _));

        decoder.Append(frame.AsSpan(3, 9));
        Assert.False(decoder.TryRead(out _));

        decoder.Append(frame.AsSpan(12));
        Assert.True(decoder.TryRead(out var actual));
        Assert.Equal(BrokerMessageType.Heartbeat, actual!.Type);
    }

    [Fact]
    public void Decoder_rejects_a_frame_larger_than_the_limit()
    {
        var decoder = new BrokerFrameCodec();
        var prefix = new byte[sizeof(int)];
        BinaryPrimitives.WriteInt32LittleEndian(
            prefix,
            BrokerFrameCodec.MaximumFrameBytes + 1);

        var exception = Assert.Throws<InvalidDataException>(
            () => decoder.Append(prefix));

        Assert.Contains("maximum", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Decoder_rejects_an_unsupported_protocol_version()
    {
        var json = JsonSerializer.SerializeToUtf8Bytes(new
        {
            protocolVersion = BrokerProtocol.CurrentVersion + 1,
            requestId = Guid.NewGuid().ToString("N"),
            type = "heartbeat",
            payload = new { },
        });
        var frame = new byte[sizeof(int) + json.Length];
        BinaryPrimitives.WriteInt32LittleEndian(frame, json.Length);
        json.CopyTo(frame.AsSpan(sizeof(int)));
        var decoder = new BrokerFrameCodec();
        decoder.Append(frame);

        var exception = Assert.Throws<InvalidDataException>(
            () => decoder.TryRead(out _));

        Assert.Contains("version", exception.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Encode_rejects_an_oversized_payload()
    {
        var payload = JsonSerializer.SerializeToElement(
            new { value = new string('x', BrokerFrameCodec.MaximumFrameBytes) });
        var envelope = new BrokerEnvelope(
            BrokerProtocol.CurrentVersion,
            Guid.NewGuid().ToString("N"),
            BrokerMessageType.Error,
            payload);

        var exception = Assert.Throws<InvalidDataException>(
            () => BrokerFrameCodec.Encode(envelope));

        Assert.Contains("maximum", exception.Message, StringComparison.OrdinalIgnoreCase);
    }
}
