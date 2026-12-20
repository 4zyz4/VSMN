#pragma warning disable CS0618 // WasapiOut is still the stable IWaveProvider player in NAudio 3.4; WasapiPlayer is callback-based.
using NAudio.CoreAudioApi;
using NAudio.Wave;
using VSMN.Core.Audio;

namespace VSMN.App.Services;

/// <summary>One opened local WASAPI render endpoint. Incoming mapped frames
/// are written to a bounded ring; a WasapiOut pulls them through a float32
/// provider. NAudio's shared-mode AutoConvertPcm/SRC handles conversion from
/// the virtual clock to the endpoint's mix format, so every channel stays in
/// its own physical slot.</summary>
public sealed class LocalAudioSink : IDisposable
{
    private readonly WasapiOut _output;
    private readonly MMDevice _device;
    private readonly InterleavedRingBuffer _ring;
    private readonly int _channels;
    private readonly int _virtualSampleRate;
    private readonly int _trimThresholdFrames;
    private readonly int _trimTargetFrames;
    private float[] _readScratch = Array.Empty<float>();
    private volatile bool _disposed;
    private long _underrunFrames;

    public LocalAudioSink(LocalAudioDevice info, MMDevice device, int virtualSampleRate)
    {
        DeviceId = info.Id;
        DeviceName = info.Name;
        _channels = info.Channels;
        _virtualSampleRate = virtualSampleRate;
        _device = device;

        // Two seconds of headroom; the writer trims faster than that so the
        // steady-state latency stays close to the WASAPI buffer.
        var capacityFrames = Math.Max(virtualSampleRate * 2, 48000);
        _ring = new InterleavedRingBuffer(_channels, capacityFrames);
        _trimThresholdFrames = (int)(virtualSampleRate * 0.50);
        _trimTargetFrames = (int)(virtualSampleRate * 0.22);

        var waveFormat = WaveFormat.CreateIeeeFloatWaveFormat(virtualSampleRate, _channels);
        var provider = new SinkWaveProvider(this, waveFormat);
        try
        {
            _output = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: true, latency: 80);
            _output.PlaybackStopped += OnPlaybackStopped;
            _output.Init(provider);
            _output.Play();
        }
        catch
        {
            try { _output?.Dispose(); } catch { }
            try { device.Dispose(); } catch { }
            throw;
        }
    }

    public string DeviceId { get; }
    public string DeviceName { get; }
    public int Channels => _channels;
    public int VirtualSampleRate => _virtualSampleRate;
    public bool IsDisposed => _disposed;
    public long UnderrunFrames => Interlocked.Read(ref _underrunFrames);

    /// <summary>Raised when WASAPI stops unexpectedly. A null exception means
    /// the device stopped on its own (for example it was unplugged).</summary>
    public event Action<LocalAudioSink, Exception?>? Failed;

    /// <summary>Queue mapped, interleaved float frames (destination channel
    /// order, virtual sample-rate cadence) for playback.</summary>
    public void Push(ReadOnlySpan<float> interleavedFrames, int frameCount)
    {
        if (_disposed || frameCount <= 0) return;
        _ring.Write(interleavedFrames, frameCount);
        var buffered = _ring.BufferedFrames;
        if (buffered > _trimThresholdFrames)
            _ring.DropOldest(buffered - _trimTargetFrames);
    }

    internal int Read(Span<byte> buffer)
    {
        var count = buffer.Length;
        var frameBytes = _channels * sizeof(float);
        var framesWanted = count / frameBytes;
        var sampleCount = framesWanted * _channels;
        if (sampleCount == 0 || _disposed)
        {
            buffer.Clear();
            return count;
        }

        if (_readScratch.Length < sampleCount)
            _readScratch = new float[sampleCount];

        var got = _ring.Read(_readScratch, framesWanted);
        if (got < framesWanted)
        {
            Array.Clear(_readScratch, got * _channels, (framesWanted - got) * _channels);
            Interlocked.Add(ref _underrunFrames, framesWanted - got);
        }

        var written = sampleCount * sizeof(float);
        System.Runtime.InteropServices.MemoryMarshal.AsBytes(_readScratch.AsSpan(0, sampleCount)).CopyTo(buffer);
        if (written < count)
            buffer[written..].Clear();
        return count;
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        if (_disposed) return;
        Failed?.Invoke(this, e.Exception);
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _output.PlaybackStopped -= OnPlaybackStopped;
        try { _output.Dispose(); } catch { }
        try { _device.Dispose(); } catch { }
    }

    private sealed class SinkWaveProvider : IWaveProvider
    {
        private readonly LocalAudioSink _sink;

        public SinkWaveProvider(LocalAudioSink sink, WaveFormat waveFormat)
        {
            _sink = sink;
            WaveFormat = waveFormat;
        }

        public WaveFormat WaveFormat { get; }

        public int Read(Span<byte> buffer) => _sink.Read(buffer);
    }
}
