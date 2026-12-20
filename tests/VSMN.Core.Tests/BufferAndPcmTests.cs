using VSMN.Core.Audio;

namespace VSMN.Core.Tests;

public class BufferAndPcmTests
{
    [Fact]
    public void RingBuffer_RoundTripsInterleavedFramesAcrossWrapAround()
    {
        var ring = new InterleavedRingBuffer(channels: 2, capacityFrames: 4);
        Assert.Equal(0, ring.BufferedFrames);

        // Write 3 stereo frames: (1,2) (3,4) (5,6)
        Assert.Equal(3, ring.Write([1, 2, 3, 4, 5, 6], 3));
        Assert.Equal(3, ring.BufferedFrames);

        var first = new float[4];
        Assert.Equal(2, ring.Read(first, 2));
        Assert.Equal([1f, 2f, 3f, 4f], first);
        Assert.Equal(1, ring.BufferedFrames);

        // Wrap around: two more frames fill indices 4 and 0.
        Assert.Equal(2, ring.Write([7, 8, 9, 10], 2));
        Assert.Equal(3, ring.BufferedFrames);

        var second = new float[8];
        Assert.Equal(3, ring.Read(second, 4));
        Assert.Equal([5f, 6f, 7f, 8f, 9f, 10f, 0f, 0f], second);
        Assert.Equal(0, ring.BufferedFrames);
        Assert.Equal(0, ring.Read(second, 4));
    }

    [Fact]
    public void RingBuffer_OverflowDropsOldestFrames()
    {
        var ring = new InterleavedRingBuffer(channels: 1, capacityFrames: 4);
        ring.Write([1, 2, 3], 3);
        ring.Write([4, 5, 6], 3); // 1 and 2 are dropped

        var output = new float[4];
        Assert.Equal(4, ring.Read(output, 4));
        Assert.Equal([3f, 4f, 5f, 6f], output);
    }

    [Fact]
    public void RingBuffer_WriteLargerThanCapacityKeepsNewestFrames()
    {
        var ring = new InterleavedRingBuffer(channels: 2, capacityFrames: 2);
        ring.Write([1, 10, 2, 20, 3, 30, 4, 40], 4);

        Assert.Equal(2, ring.BufferedFrames);
        var output = new float[4];
        Assert.Equal(2, ring.Read(output, 2));
        Assert.Equal([3f, 30f, 4f, 40f], output);
    }

    [Fact]
    public void RingBuffer_DropOldestAndClear()
    {
        var ring = new InterleavedRingBuffer(channels: 1, capacityFrames: 8);
        ring.Write([1, 2, 3, 4, 5], 5);
        Assert.Equal(2, ring.DropOldest(2));
        Assert.Equal(3, ring.DropOldest(99));
        Assert.Equal(0, ring.BufferedFrames);

        ring.Write([9], 1);
        ring.Clear();
        Assert.Equal(0, ring.BufferedFrames);
        Assert.Equal(0, ring.DropOldest(1));
    }

    [Fact]
    public void RingBuffer_TrimOldestDropsBacklogToTarget()
    {
        var ring = new InterleavedRingBuffer(channels: 1, capacityFrames: 8);
        ring.Write([1, 2, 3, 4, 5, 6], 6);

        Assert.Equal(0, ring.TrimOldest(thresholdFrames: 6, targetFrames: 2));
        Assert.Equal(6, ring.BufferedFrames);

        Assert.Equal(4, ring.TrimOldest(thresholdFrames: 5, targetFrames: 2));
        Assert.Equal(2, ring.BufferedFrames);

        var output = new float[4];
        Assert.Equal(2, ring.Read(output, 2));
        Assert.Equal([5f, 6f, 0f, 0f], output);
    }

    [Fact]
    public void RingBuffer_TrimOldestKeepsNewestAcrossWrapAround()
    {
        var ring = new InterleavedRingBuffer(channels: 2, capacityFrames: 4);
        ring.Write([1, 10, 2, 20, 3, 30], 3);
        var head = new float[4];
        Assert.Equal(2, ring.Read(head, 2));

        // Ring now holds frame 3 at index 2; write frames 4 and 5 across the wrap.
        ring.Write([4, 40, 5, 50], 2);
        Assert.Equal(3, ring.BufferedFrames);

        Assert.Equal(2, ring.TrimOldest(thresholdFrames: 2, targetFrames: 1));
        Assert.Equal(1, ring.BufferedFrames);

        var output = new float[2];
        Assert.Equal(1, ring.Read(output, 2));
        Assert.Equal([5f, 50f], output);
    }

    [Fact]
    public void RingBuffer_TrimOldestRejectsInvalidArguments()
    {
        var ring = new InterleavedRingBuffer(channels: 1, capacityFrames: 4);
        Assert.Throws<ArgumentOutOfRangeException>(() => ring.TrimOldest(-1, 0));
        Assert.Throws<ArgumentOutOfRangeException>(() => ring.TrimOldest(2, -1));
        Assert.Throws<ArgumentOutOfRangeException>(() => ring.TrimOldest(2, 3));
    }

    [Fact]
    public void RingBuffer_RejectsInvalidConstructionAndPartialFrames()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => new InterleavedRingBuffer(0, 4));
        Assert.Throws<ArgumentOutOfRangeException>(() => new InterleavedRingBuffer(2, 0));

        var ring = new InterleavedRingBuffer(channels: 2, capacityFrames: 4);
        // 5 samples = 2 complete stereo frames + 1 dangling sample.
        Assert.Equal(2, ring.Write([1, 2, 3, 4, 99], frames: 3));
        var output = new float[4];
        Assert.Equal(2, ring.Read(output, 2));
        Assert.Equal([1f, 2f, 3f, 4f], output);
    }

    [Fact]
    public void PcmRoundTrip_StaysWithinOneLsb()
    {
        float[] source = [-1f, -0.5f, 0f, 0.25f, 0.999f, 0.5f, 1f, 0.1234f];
        var bytes = new byte[source.Length * 2];

        PcmConvert.EncodeInt16(source, bytes);
        var decoded = new float[source.Length];
        PcmConvert.DecodeInt16(bytes, decoded);

        for (var i = 0; i < source.Length; i++)
            Assert.InRange(Math.Abs(decoded[i] - source[i]), 0, 0.0001f);
    }

    [Fact]
    public void PcmEncode_ClampsAndTreatsNaNAsSilence()
    {
        var bytes = new byte[4 * 2];
        PcmConvert.EncodeInt16([2f, -2f, float.NaN, float.PositiveInfinity], bytes);
        var decoded = new float[4];
        PcmConvert.DecodeInt16(bytes, decoded);

        Assert.InRange(decoded[0], 0.999f, 1f);
        Assert.InRange(decoded[1], -1f, -0.999f);
        Assert.Equal(0f, decoded[2]);
        Assert.InRange(decoded[3], 0.999f, 1f);
    }

    [Fact]
    public void PcmConversions_HandleShortBuffersAndTruncatedByteCounts()
    {
        var bytes = new byte[5]; // 2 complete samples + 1 dangling byte
        PcmConvert.EncodeInt16([0.5f, -0.5f, 0.9f], bytes);
        var decoded = new float[4];
        PcmConvert.DecodeInt16(bytes, decoded); // only the first two samples are decoded
        Assert.InRange(decoded[0], 0.49f, 0.51f);
        Assert.InRange(decoded[1], -0.51f, -0.49f);
        Assert.Equal(0f, decoded[2]);
    }
}
