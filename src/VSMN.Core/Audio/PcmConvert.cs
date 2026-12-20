using System.Runtime.InteropServices;

namespace VSMN.Core.Audio;

/// <summary>Fast conversions between interleaved 16-bit little-endian PCM and
/// normalized float samples in [-1, 1].</summary>
public static class PcmConvert
{
    public static void DecodeInt16(ReadOnlySpan<byte> pcm, Span<float> destination)
    {
        var count = Math.Min(destination.Length, pcm.Length / 2);
        if (count == 0) return;
        var source = MemoryMarshal.Cast<byte, short>(pcm[..(count * 2)]);
        for (var i = 0; i < count; i++)
            destination[i] = source[i] * (1f / 32768f);
    }

    public static void EncodeInt16(ReadOnlySpan<float> source, Span<byte> pcm)
    {
        var count = Math.Min(source.Length, pcm.Length / 2);
        if (count == 0) return;
        var destination = MemoryMarshal.Cast<byte, short>(pcm[..(count * 2)]);
        for (var i = 0; i < count; i++)
        {
            var value = source[i];
            if (float.IsNaN(value)) value = 0f;
            value = Math.Clamp(value, -1f, 1f);
            destination[i] = (short)MathF.Round(value * 32767f);
        }
    }
}
