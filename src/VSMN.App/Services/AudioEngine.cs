using System.Buffers;
using VSMN.Core.Routing;

namespace VSMN.App.Services;

/// <summary>Routes frames from the GKMD virtual audio device to local WASAPI
/// sinks and web clients according to the RouteTable.</summary>
public sealed class AudioEngine : IDisposable
{
    private readonly RouteTable _routes;
    private readonly ChannelVolumeTable _volumes;
    private readonly LocalAudioService _local;
    private readonly WebServerService _web;
    private readonly SemaphoreSlim _syncGate = new(1, 1);
    private readonly object _sinkLock = new();
    private readonly Dictionary<string, LocalAudioSink> _sinks = new();
    private readonly List<AudioRoute> _group = new(4);

    private int _activeChannels;
    private int _activeSampleRate;
    private bool _disposed;

    public AudioEngine(
        RouteTable routes,
        ChannelVolumeTable volumes,
        VirtualDeviceService virtualDevice,
        LocalAudioService localAudio,
        WebServerService webServer,
        int initialChannels,
        int initialSampleRate)
    {
        _routes = routes;
        _volumes = volumes;
        _local = localAudio;
        _web = webServer;
        _activeChannels = initialChannels;
        _activeSampleRate = initialSampleRate;

        _routes.Changed += OnRoutesChanged;
        _local.DevicesChanged += OnDevicesChanged;
        virtualDevice.FramesReceived += OnVirtualFrames;
        virtualDevice.FormatChanging += OnFormatChanging;
        virtualDevice.FormatApplied += OnFormatApplied;
    }

    public int ActiveChannels => Volatile.Read(ref _activeChannels);
    public int ActiveSampleRate => Volatile.Read(ref _activeSampleRate);

    /// <summary>Raised when a local sink fails to open or stops unexpectedly
    /// (deviceId, message).</summary>
    public event Action<string, string>? SinkFaulted;

    /// <summary>Preview mode only (no GKMD controller): apply the new virtual
    /// format directly so local sinks and web clients follow the selection.</summary>
    public void ApplyExternalFormat(int channels, int rate)
    {
        OnFormatChanging(channels, rate);
        OnFormatApplied(channels, rate);
    }

    private void OnRoutesChanged() => _ = SyncSinksAsync();

    private void OnDevicesChanged() => _ = SyncSinksAsync();

    private void OnFormatChanging(int newChannels, int newRate)
    {
        Volatile.Write(ref _activeChannels, newChannels);
        Volatile.Write(ref _activeSampleRate, newRate);
        // Sinks are bound to the old virtual clock. Drop them before GKMD
        // replaces the device so no new-format frames can enter an old sink.
        _syncGate.Wait();
        try
        {
            DisposeAllSinksLocked();
        }
        finally
        {
            _syncGate.Release();
        }
    }

    private void OnFormatApplied(int channels, int rate)
    {
        Volatile.Write(ref _activeChannels, channels);
        Volatile.Write(ref _activeSampleRate, rate);
        // Browsers learn the sample rate in their welcome message, so they
        // reconnect after a format change to pick up the new value.
        _web.DropAllClients();
        _ = SyncSinksAsync();
    }

    private async Task SyncSinksAsync()
    {
        if (_disposed) return;
        try
        {
            await _syncGate.WaitAsync().ConfigureAwait(false);
        }
        catch (ObjectDisposedException)
        {
            return;
        }

        try
        {
            if (_disposed) return;

            var virtualChannels = ActiveChannels;
            var virtualRate = ActiveSampleRate;
            var routes = _routes.Snapshot();

            var needed = new Dictionary<string, LocalAudioDevice>();
            foreach (var route in routes)
            {
                if (route.Kind != DestinationKind.Local) continue;
                if (route.VirtualChannel < 0 || route.VirtualChannel >= virtualChannels) continue;
                var device = _local.FindDevice(route.DeviceId);
                if (device == null) continue;
                if (route.DestinationChannel < 0 || route.DestinationChannel >= device.Channels) continue;
                needed[device.Id] = device;
            }

            var toDispose = new List<LocalAudioSink>();
            lock (_sinkLock)
            {
                foreach (var pair in _sinks.ToArray())
                {
                    var stale = !needed.TryGetValue(pair.Key, out var device)
                                || pair.Value.Channels != device.Channels
                                || pair.Value.VirtualSampleRate != virtualRate;
                    if (!stale) continue;
                    _sinks.Remove(pair.Key);
                    toDispose.Add(pair.Value);
                }
            }
            foreach (var sink in toDispose) DisposeSink(sink);

            foreach (var device in needed.Values)
            {
                lock (_sinkLock)
                {
                    if (_sinks.ContainsKey(device.Id)) continue;
                }

                try
                {
                    var sink = _local.OpenSink(device.Id, virtualRate);
                    sink.Failed += OnSinkFailed;

                    var reject = false;
                    lock (_sinkLock)
                    {
                        if (_disposed || _sinks.ContainsKey(device.Id))
                            reject = true;
                        else
                            _sinks[device.Id] = sink;
                    }
                    if (reject)
                    {
                        sink.Failed -= OnSinkFailed;
                        DisposeSink(sink);
                    }
                }
                catch (Exception ex)
                {
                    SinkFaulted?.Invoke(device.Id, ex.GetBaseException().Message);
                }
            }
        }
        finally
        {
            _syncGate.Release();
        }
    }

    private void OnSinkFailed(LocalAudioSink sink, Exception? exception)
    {
        bool removed = false;
        lock (_sinkLock)
        {
            if (_sinks.TryGetValue(sink.DeviceId, out var current) && ReferenceEquals(current, sink))
                removed = _sinks.Remove(sink.DeviceId);
        }
        if (!removed) return;

        sink.Failed -= OnSinkFailed;
        DisposeSink(sink);
        var message = exception != null ? exception.GetBaseException().Message : "输出设备已停止";
        SinkFaulted?.Invoke(sink.DeviceId, message);
    }

    private void OnVirtualFrames(float[] pcm, int frameCount, int inputChannels, int sampleRate)
    {
        if (_disposed || frameCount <= 0) return;
        var routes = _routes.Snapshot();
        if (routes.Count == 0) return;

        LocalAudioSink[] sinkSnapshot;
        lock (_sinkLock) sinkSnapshot = _sinks.Values.ToArray();

        for (var i = 0; i < routes.Count; i++)
        {
            var key = routes[i].DestinationKey;
            var firstForDestination = true;
            for (var j = 0; j < i; j++)
            {
                if (routes[j].DestinationKey != key) continue;
                firstForDestination = false;
                break;
            }
            if (!firstForDestination) continue;

            _group.Clear();
            for (var j = i; j < routes.Count; j++)
                if (routes[j].DestinationKey == key) _group.Add(routes[j]);

            LocalAudioSink? sink = null;
            WebClientSession? session = null;
            var destinationChannels = 0;

            if (routes[i].Kind == DestinationKind.Local)
            {
                var deviceId = routes[i].DeviceId;
                for (var s = 0; s < sinkSnapshot.Length; s++)
                {
                    if (sinkSnapshot[s].DeviceId != deviceId) continue;
                    sink = sinkSnapshot[s];
                    break;
                }
                if (sink == null || sink.IsDisposed) continue;
                destinationChannels = sink.Channels;
            }
            else
            {
                session = _web.GetSession(routes[i].DeviceId);
                if (session == null || !session.AudioReady) continue;
                destinationChannels = session.Channels;
            }

            if (destinationChannels <= 0) continue;
            var sampleCount = frameCount * destinationChannels;
            var buffer = ArrayPool<float>.Shared.Rent(sampleCount);
            try
            {
                if (sink != null)
                {
                    // Local cards control the real Windows endpoint volume via
                    // WASAPI, so their mix stays at unity (no software gain).
                    RouteMixer.MixRoutesInto(
                        pcm.AsSpan(0, frameCount * inputChannels),
                        inputChannels,
                        frameCount,
                        destinationChannels,
                        _group,
                        buffer.AsSpan(0, sampleCount));
                    sink.Push(buffer.AsSpan(0, sampleCount), frameCount);
                }
                else if (session != null)
                {
                    // Web cards still use persisted software gains (copy-on-write
                    // snapshot, no lock on the audio thread).
                    var gains = _volumes.GetGains(routes[i].Kind, routes[i].DeviceId);
                    RouteMixer.MixRoutesInto(
                        pcm.AsSpan(0, frameCount * inputChannels),
                        inputChannels,
                        frameCount,
                        destinationChannels,
                        _group,
                        gains,
                        buffer.AsSpan(0, sampleCount));
                    session.PushAudio(buffer.AsSpan(0, sampleCount), frameCount);
                }
            }
            finally
            {
                ArrayPool<float>.Shared.Return(buffer);
            }
        }
    }

    private void DisposeAllSinksLocked()
    {
        LocalAudioSink[] sinks;
        lock (_sinkLock)
        {
            sinks = _sinks.Values.ToArray();
            _sinks.Clear();
        }
        foreach (var sink in sinks) DisposeSink(sink);
    }

    private static void DisposeSink(LocalAudioSink sink)
    {
        try { sink.Dispose(); } catch { }
    }

#if DEBUG
    private CancellationTokenSource? _debugToneCts;

    /// <summary>Developer aid (Debug builds, --demo-audio): synthesizes a quiet
    /// multi-channel tone at the active virtual cadence so routing to local
    /// sinks and browser nodes can be exercised without an elevated GKMD device.</summary>
    public void StartDebugTone()
    {
        if (_debugToneCts != null) return;
        var cts = new CancellationTokenSource();
        _debugToneCts = cts;
        _ = Task.Run(async () =>
        {
            long frameCounter = 0;
            while (!cts.IsCancellationRequested)
            {
                var channels = Math.Max(1, ActiveChannels);
                var rate = Math.Max(8000, ActiveSampleRate);
                var frames = Math.Max(1, rate / 50);
                var buffer = new float[frames * channels];
                for (var n = 0; n < frames; n++)
                {
                    var t = (frameCounter + n) / (double)rate;
                    for (var c = 0; c < channels; c++)
                    {
                        var freq = 220.0 + c * 110.0;
                        buffer[n * channels + c] = (float)(0.06 * Math.Sin(2 * Math.PI * freq * t));
                    }
                }
                frameCounter += frames;
                OnVirtualFrames(buffer, frames, channels, rate);
                try { await Task.Delay(20, cts.Token).ConfigureAwait(false); }
                catch (OperationCanceledException) { break; }
            }
        });
    }
#endif

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
#if DEBUG
        try { _debugToneCts?.Cancel(); } catch { }
#endif
        _routes.Changed -= OnRoutesChanged;
        _local.DevicesChanged -= OnDevicesChanged;

        _syncGate.Wait();
        try
        {
            DisposeAllSinksLocked();
        }
        finally
        {
            _syncGate.Release();
        }
    }
}
