#pragma warning disable CS0618 // WasapiOut is still the stable IWaveProvider player in NAudio 3.4; WasapiPlayer is callback-based.
using System.Runtime.InteropServices;
using NAudio.CoreAudioApi;
using NAudio.Wave;
using VSMN.Core.Audio;

namespace VSMN.App.Services;

/// <summary>One opened local WASAPI render endpoint. Incoming mapped frames
/// are written to a bounded ring; a WasapiOut pulls them through a float32
/// provider. NAudio's shared-mode AutoConvertPcm/SRC handles conversion from
/// the virtual clock to the endpoint's mix format, so every channel stays in
/// its own physical slot.
///
/// <para>The ring is kept at a small target with a closed-loop resampler
/// (the same idea as the browser client): the virtual USB clock and the
/// physical endpoint crystal drift apart, so without rate compensation the
/// backlog would grow to hundreds of milliseconds.</para></summary>
public sealed class LocalAudioSink : IDisposable
{
    // Shared-mode buffers below this may be rejected by some drivers; walk up
    // until the endpoint accepts one.
    private static readonly int[] WasapiLatencyCandidatesMs = [20, 30, 40, 60, 80];

    private readonly WasapiOut _output;
    private readonly MMDevice _device;
    private readonly InterleavedRingBuffer _ring;
    private readonly int _channels;
    private readonly int _virtualSampleRate;
    private readonly int _targetFrames;
    private readonly int _prebufferFrames;
    private readonly int _trimThresholdFrames;
    private readonly int _trimTargetFrames;
    private readonly float[] _prevFrame;
    private readonly float[] _nextFrame;
    private float[] _readScratch = Array.Empty<float>();
    private bool _started;
    private bool _havePrev;
    private bool _haveNext;
    private double _phase;
    private volatile bool _disposed;
    private long _underrunFrames;

    public LocalAudioSink(LocalAudioDevice info, MMDevice device, int virtualSampleRate)
    {
        DeviceId = info.Id;
        DeviceName = info.Name;
        _channels = info.Channels;
        _virtualSampleRate = virtualSampleRate;
        _device = device;
        _prevFrame = new float[_channels];
        _nextFrame = new float[_channels];

        // Keep only a small backlog: aim for ~30 ms in steady state and only
        // trim hard when a long stall (system suspend etc.) backs it up.
        var capacityFrames = Math.Max(virtualSampleRate * 2, 48000);
        _ring = new InterleavedRingBuffer(_channels, capacityFrames);
        _targetFrames = Math.Max(1, (int)(virtualSampleRate * 0.030));
        _prebufferFrames = _targetFrames;
        _trimThresholdFrames = Math.Max(_targetFrames * 2, (int)(virtualSampleRate * 0.100));
        _trimTargetFrames = _targetFrames;

        var waveFormat = WaveFormat.CreateIeeeFloatWaveFormat(virtualSampleRate, _channels);
        var provider = new SinkWaveProvider(this, waveFormat);

        WasapiOut? output = null;
        Exception? lastError = null;
        foreach (var latencyMs in WasapiLatencyCandidatesMs)
        {
            WasapiOut? candidate = null;
            try
            {
                candidate = new WasapiOut(device, AudioClientShareMode.Shared, useEventSync: true, latency: latencyMs);
                candidate.PlaybackStopped += OnPlaybackStopped;
                candidate.Init(provider);
                candidate.Play();
                output = candidate;
                break;
            }
            catch (Exception ex)
            {
                lastError = ex;
                if (candidate != null)
                {
                    candidate.PlaybackStopped -= OnPlaybackStopped;
                    try { candidate.Dispose(); } catch { }
                }
            }
        }

        if (output == null)
        {
            try { device.Dispose(); } catch { }
            throw lastError ?? new InvalidOperationException("无法打开本机音频输出设备。");
        }
        _output = output;
    }

    public string DeviceId { get; }
    public string DeviceName { get; }
    public int Channels => _channels;
    public int VirtualSampleRate => _virtualSampleRate;
    public bool IsDisposed => _disposed;
    public long UnderrunFrames => Interlocked.Read(ref _underrunFrames);
    public int BufferedFrames => _ring.BufferedFrames;

    /// <summary>Raised when WASAPI stops unexpectedly. A null exception means
    /// the device stopped on its own (for example it was unplugged).</summary>
    public event Action<LocalAudioSink, Exception?>? Failed;

    /// <summary>Queue mapped, interleaved float frames (destination channel
    /// order, virtual sample-rate cadence) for playback.</summary>
    public void Push(ReadOnlySpan<float> interleavedFrames, int frameCount)
    {
        if (_disposed || frameCount <= 0) return;
        _ring.Write(interleavedFrames, frameCount);
        _ring.TrimOldest(_trimThresholdFrames, _trimTargetFrames);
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

        // Wait for the prebuffer before starting playback so the endpoint does
        // not immediately run dry while the first 30 ms of audio accumulates.
        if (!_started)
        {
            if (_ring.BufferedFrames < _prebufferFrames)
            {
                Array.Clear(_readScratch, 0, sampleCount);
                CopyToBuffer(buffer, sampleCount, frameBytes, count);
                return count;
            }
            _started = true;
            _havePrev = false;
            _haveNext = false;
            _phase = 0;
        }

        // Closed-loop rate compensation: consume ring frames slightly faster
        // when the backlog is above target, slightly slower when below it.
        // Covers far more crystal drift than real endpoints have; the pitch
        // shift in steady state is a few hundredths of a percent.
        var buffered = _ring.BufferedFrames;
        var adjust = (buffered - _targetFrames) / (double)_virtualSampleRate * 0.25;
        if (adjust > 0.005) adjust = 0.005;
        else if (adjust < -0.005) adjust = -0.005;
        var step = 1.0 + adjust;

        var underruns = 0;
        for (var n = 0; n < framesWanted; n++)
        {
            var o = n * _channels;
            if (!_havePrev)
            {
                if (!TryReadFrame(_prevFrame))
                {
                    ZeroFrame(_readScratch, o);
                    underruns++;
                    continue;
                }
                _havePrev = true;
                _phase = 0;
            }
            if (!_haveNext)
            {
                if (!TryReadFrame(_nextFrame))
                {
                    ZeroFrame(_readScratch, o);
                    underruns++;
                    continue;
                }
                _haveNext = true;
            }

            // Linear interpolation between the two neighbouring ring frames.
            var t = (float)_phase;
            for (var c = 0; c < _channels; c++)
            {
                var a = _prevFrame[c];
                _readScratch[o + c] = a + (_nextFrame[c] - a) * t;
            }

            _phase += step;
            while (_phase >= 1.0)
            {
                _phase -= 1.0;
                Array.Copy(_nextFrame, _prevFrame, _channels);
                // With step > 1 a single output frame occasionally consumes two
                // input frames, which is how the backlog is drained.
                if (!TryReadFrame(_nextFrame))
                {
                    _haveNext = false;
                    break;
                }
            }
        }

        if (underruns > 0) Interlocked.Add(ref _underrunFrames, underruns);
        CopyToBuffer(buffer, sampleCount, frameBytes, count);
        return count;
    }

    private bool TryReadFrame(float[] destination) => _ring.Read(destination, 1) == 1;

    private void ZeroFrame(float[] destination, int offset)
    {
        for (var c = 0; c < _channels; c++) destination[offset + c] = 0f;
    }

    private void CopyToBuffer(Span<byte> buffer, int sampleCount, int frameBytes, int count)
    {
        var written = sampleCount * sizeof(float);
        MemoryMarshal.AsBytes(_readScratch.AsSpan(0, sampleCount)).CopyTo(buffer);
        if (written < count)
            buffer[written..].Clear();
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
