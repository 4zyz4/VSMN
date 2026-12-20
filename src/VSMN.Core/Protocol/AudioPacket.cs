using System.Buffers.Binary;

namespace VSMN.Core.Protocol;

public readonly record struct AudioPacketHeader(byte Version, int Channels, uint Sequence, int FrameCount, ushort Flags);

/// <summary>Binary WebSocket audio packet: 12-byte little-endian header
/// ("VS", version, channels, sequence, frame count, flags) followed by
/// interleaved signed 16-bit PCM at the sample rate announced in the JSON
/// welcome message. Keep in sync with src/VSMN.App/Web/app.js.</summary>
public static class AudioPacket
{
    public const int HeaderSize = 12;
    public const byte Version = 1;
    public const byte Magic0 = (byte)'V';
    public const byte Magic1 = (byte)'S';

    public static int PayloadBytes(int channels, int frameCount) => checked(channels * frameCount * 2);

    public static int WriteHeader(Span<byte> destination, int channels, uint sequence, int frameCount, ushort flags = 0)
    {
        if (destination.Length < HeaderSize) throw new ArgumentException("Header buffer too small.", nameof(destination));
        if (channels is < 1 or > 255) throw new ArgumentOutOfRangeException(nameof(channels));
        if (frameCount is < 0 or > ushort.MaxValue) throw new ArgumentOutOfRangeException(nameof(frameCount));

        destination[0] = Magic0;
        destination[1] = Magic1;
        destination[2] = Version;
        destination[3] = (byte)channels;
        BinaryPrimitives.WriteUInt32LittleEndian(destination[4..8], sequence);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[8..10], (ushort)frameCount);
        BinaryPrimitives.WriteUInt16LittleEndian(destination[10..12], flags);
        return HeaderSize;
    }

    public static bool TryParseHeader(ReadOnlySpan<byte> source, out AudioPacketHeader header)
    {
        header = default;
        if (source.Length < HeaderSize) return false;
        if (source[0] != Magic0 || source[1] != Magic1 || source[2] != Version) return false;

        var channels = source[3];
        var sequence = BinaryPrimitives.ReadUInt32LittleEndian(source[4..8]);
        var frameCount = BinaryPrimitives.ReadUInt16LittleEndian(source[8..10]);
        var flags = BinaryPrimitives.ReadUInt16LittleEndian(source[10..12]);
        if (channels == 0) return false;
        if (source.Length < HeaderSize + PayloadBytes(channels, frameCount)) return false;

        header = new AudioPacketHeader(Version, channels, sequence, frameCount, flags);
        return true;
    }
}
