using System.Buffers.Binary;
using VSMN.Core.Models;
using VSMN.Core.Protocol;
using VSMN.Core.Routing;

namespace VSMN.Core.Tests;

public class ProtocolTests
{
    [Fact]
    public void AudioPacket_HeaderRoundTrips()
    {
        var buffer = new byte[AudioPacket.HeaderSize + 4 * 3 * 2];
        var written = AudioPacket.WriteHeader(buffer, channels: 4, sequence: 0x01020304, frameCount: 3, flags: 7);
        Assert.Equal(AudioPacket.HeaderSize, written);

        Assert.Equal((byte)'V', buffer[0]);
        Assert.Equal((byte)'S', buffer[1]);
        Assert.Equal(1, buffer[2]);
        Assert.Equal(4, buffer[3]);
        Assert.Equal(0x01020304u, BinaryPrimitives.ReadUInt32LittleEndian(buffer.AsSpan(4, 4)));
        Assert.Equal((ushort)3, BinaryPrimitives.ReadUInt16LittleEndian(buffer.AsSpan(8, 2)));

        Assert.True(AudioPacket.TryParseHeader(buffer, out var header));
        Assert.Equal(new AudioPacketHeader(1, 4, 0x01020304, 3, 7), header);
    }

    [Fact]
    public void AudioPacket_RejectsBadMagicVersionAndTruncatedPayload()
    {
        var buffer = new byte[AudioPacket.HeaderSize + 2 * 2 * 2];
        AudioPacket.WriteHeader(buffer, channels: 2, sequence: 9, frameCount: 2);

        Assert.False(AudioPacket.TryParseHeader(buffer.AsSpan(0, AudioPacket.HeaderSize - 1), out _));

        buffer[0] = (byte)'X';
        Assert.False(AudioPacket.TryParseHeader(buffer, out _));

        AudioPacket.WriteHeader(buffer, channels: 2, sequence: 9, frameCount: 2);
        buffer[2] = 2;
        Assert.False(AudioPacket.TryParseHeader(buffer, out _));

        AudioPacket.WriteHeader(buffer, channels: 2, sequence: 9, frameCount: 2);
        Assert.False(AudioPacket.TryParseHeader(buffer.AsSpan(0, buffer.Length - 1), out _));

        buffer[3] = 0;
        Assert.False(AudioPacket.TryParseHeader(buffer, out _));
    }

    [Fact]
    public void AudioPacket_WriteHeaderValidatesArguments()
    {
        var small = new byte[AudioPacket.HeaderSize - 1];
        Assert.Throws<ArgumentException>(() => AudioPacket.WriteHeader(small, 2, 0, 1));
        var ok = new byte[64];
        Assert.Throws<ArgumentOutOfRangeException>(() => AudioPacket.WriteHeader(ok, 0, 0, 1));
        Assert.Throws<ArgumentOutOfRangeException>(() => AudioPacket.WriteHeader(ok, 2, 0, -1));
        Assert.Equal(16, AudioPacket.PayloadBytes(2, 4));
    }

    [Fact]
    public void DragPayload_RoundTripsLocalAndWebChannels()
    {
        var local = ChannelDragPayload.Encode(DestinationKind.Local, "{0.0.0.00000000}.{2df84682-1412-4e02-8765-65493e276338}", 1);
        Assert.StartsWith("vs-channel:", local);
        Assert.True(ChannelDragPayload.TryDecode(local, out var decodedLocal));
        Assert.NotNull(decodedLocal);
        Assert.Equal(DestinationKind.Local, decodedLocal!.Kind);
        Assert.Equal("{0.0.0.00000000}.{2df84682-1412-4e02-8765-65493e276338}", decodedLocal.DeviceId);
        Assert.Equal(1, decodedLocal.ChannelIndex);

        var web = ChannelDragPayload.Encode(DestinationKind.Web, "685c6a521691", 3);
        Assert.True(ChannelDragPayload.TryDecode(web, out var decodedWeb));
        Assert.Equal(new ChannelDragPayload(DestinationKind.Web, "685c6a521691", 3), decodedWeb);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("not-a-payload")]
    [InlineData("vs-channel:{bad json")]
    [InlineData("vs-channel:{\"kind\":0,\"deviceId\":\"\",\"channelIndex\":0}")]
    [InlineData("vs-channel:{\"kind\":0,\"deviceId\":\"dev\",\"channelIndex\":-1}")]
    public void DragPayload_RejectsInvalidText(string? text)
    {
        Assert.False(ChannelDragPayload.TryDecode(text, out _));
    }
}
