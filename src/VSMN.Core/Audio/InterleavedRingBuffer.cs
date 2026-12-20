namespace VSMN.Core.Audio;

/// <summary>Thread-safe fixed-capacity ring buffer for interleaved float frames.
/// The writer (audio callback / router) and the reader (WASAPI provider / web
/// sender) may run on different threads. When the buffer overflows the oldest
/// frames are dropped so latency stays bounded.</summary>
public sealed class InterleavedRingBuffer
{
    private readonly object _lock = new();
    private readonly float[] _buffer;
    private readonly int _channels;
    private readonly int _capacityFrames;
    private int _readFrame;
    private int _writeFrame;
    private int _countFrames;

    public InterleavedRingBuffer(int channels, int capacityFrames)
    {
        if (channels <= 0) throw new ArgumentOutOfRangeException(nameof(channels));
        if (capacityFrames <= 0) throw new ArgumentOutOfRangeException(nameof(capacityFrames));
        _channels = channels;
        _capacityFrames = capacityFrames;
        _buffer = new float[checked(channels * capacityFrames)];
    }

    public int Channels => _channels;
    public int CapacityFrames => _capacityFrames;

    public int BufferedFrames
    {
        get { lock (_lock) return _countFrames; }
    }

    public void Clear()
    {
        lock (_lock)
        {
            _readFrame = _writeFrame = _countFrames = 0;
        }
    }

    /// <summary>Write whole interleaved frames. Input longer than the buffer
    /// keeps only its newest frames. Returns the number of frames retained.</summary>
    public int Write(ReadOnlySpan<float> interleaved, int frames)
    {
        if (frames <= 0) return 0;
        var frameSize = _channels;
        var available = interleaved.Length / frameSize;
        if (frames > available) frames = available;
        if (frames <= 0) return 0;

        lock (_lock)
        {
            var sourceFrameOffset = 0;
            if (frames >= _capacityFrames)
            {
                sourceFrameOffset = frames - _capacityFrames;
                frames = _capacityFrames;
                _readFrame = _writeFrame = _countFrames = 0;
            }
            else if (_countFrames + frames > _capacityFrames)
            {
                var drop = _countFrames + frames - _capacityFrames;
                _readFrame = (_readFrame + drop) % _capacityFrames;
                _countFrames -= drop;
            }

            var remaining = frames;
            var srcSample = sourceFrameOffset * frameSize;
            while (remaining > 0)
            {
                var first = Math.Min(remaining, _capacityFrames - _writeFrame);
                interleaved.Slice(srcSample, first * frameSize)
                    .CopyTo(_buffer.AsSpan(_writeFrame * frameSize, first * frameSize));
                srcSample += first * frameSize;
                _writeFrame = (_writeFrame + first) % _capacityFrames;
                remaining -= first;
            }

            _countFrames += frames;
            return frames;
        }
    }

    /// <summary>Read up to maxFrames whole frames without blocking. Unread
    /// destination samples are left untouched.</summary>
    public int Read(Span<float> destination, int maxFrames)
    {
        if (maxFrames <= 0) return 0;
        var frameSize = _channels;
        var capacity = destination.Length / frameSize;
        if (maxFrames > capacity) maxFrames = capacity;
        if (maxFrames <= 0) return 0;

        lock (_lock)
        {
            var frames = Math.Min(maxFrames, _countFrames);
            if (frames == 0) return 0;
            var remaining = frames;
            var dstSample = 0;
            while (remaining > 0)
            {
                var first = Math.Min(remaining, _capacityFrames - _readFrame);
                _buffer.AsSpan(_readFrame * frameSize, first * frameSize)
                    .CopyTo(destination.Slice(dstSample, first * frameSize));
                dstSample += first * frameSize;
                _readFrame = (_readFrame + first) % _capacityFrames;
                remaining -= first;
            }
            _countFrames -= frames;
            return frames;
        }
    }

    /// <summary>Drop up to <paramref name="frames"/> of the oldest buffered
    /// frames. Returns the number actually dropped.</summary>
    public int DropOldest(int frames)
    {
        if (frames <= 0) return 0;
        lock (_lock)
        {
            var drop = Math.Min(frames, _countFrames);
            _readFrame = (_readFrame + drop) % _capacityFrames;
            _countFrames -= drop;
            return drop;
        }
    }

    /// <summary>Bound the backlog: when more than
    /// <paramref name="thresholdFrames"/> are buffered, drop the oldest frames
    /// down to <paramref name="targetFrames"/>. This keeps latency low after a
    /// stalled reader instead of flushing stale audio in one burst. Returns
    /// the number of frames dropped.</summary>
    public int TrimOldest(int thresholdFrames, int targetFrames)
    {
        if (thresholdFrames < 0) throw new ArgumentOutOfRangeException(nameof(thresholdFrames));
        if (targetFrames < 0) throw new ArgumentOutOfRangeException(nameof(targetFrames));
        if (targetFrames > thresholdFrames)
            throw new ArgumentOutOfRangeException(nameof(targetFrames), "Target must not exceed threshold.");

        lock (_lock)
        {
            if (_countFrames <= thresholdFrames) return 0;
            var keep = Math.Min(_countFrames, targetFrames);
            var drop = _countFrames - keep;
            _readFrame = (_readFrame + drop) % _capacityFrames;
            _countFrames = keep;
            return drop;
        }
    }
}
