using NAudio.CoreAudioApi;
using NAudio.Wave;
using VSMN.Core.Audio;

namespace VSMN.App.Services;

/// <summary>Enumerates active local WASAPI render endpoints and opens playback
/// sinks on demand. The GKMD virtual endpoint itself is filtered out so it is
/// never shown as a "physical" destination (which would create a loop).</summary>
public sealed class LocalAudioService
{
    private readonly object _lock = new();
    private List<LocalAudioDevice> _devices = new();
    private Dictionary<string, float[]> _volumes = new(StringComparer.Ordinal);
    private readonly Dictionary<(string DeviceId, int Channel), float> _pendingVolumeWrites = new();
    private bool _volumeWorkerRunning;
    private long _volumeWriteVersion;
    private string _signature = "";

    public event Action? DevicesChanged;

    public IReadOnlyList<LocalAudioDevice> Devices
    {
        get { lock (_lock) return _devices.ToArray(); }
    }

    public LocalAudioDevice? FindDevice(string id)
    {
        lock (_lock)
            return _devices.FirstOrDefault(d => d.Id == id);
    }

    /// <summary>Returns the cached Windows endpoint volume scalar (0..1) for
    /// one physical channel of a local render device.</summary>
    public float GetChannelVolume(string deviceId, int channel)
    {
        lock (_lock)
        {
            if (!_volumes.TryGetValue(deviceId, out var volumes) || volumes.Length == 0)
                return 1f;
            if (channel < 0 || channel >= volumes.Length)
                return volumes[0];
            return volumes[channel];
        }
    }

    /// <summary>Sets the real Windows endpoint volume of one channel on a
    /// local render device through WASAPI. Writes are coalesced and executed
    /// on a background worker so slider drags never block the UI thread.</summary>
    public void SetChannelVolume(string deviceId, int channel, float volume)
    {
        if (string.IsNullOrWhiteSpace(deviceId) || channel < 0) return;
        if (!float.IsFinite(volume)) return;
        volume = Math.Clamp(volume, 0f, 1f);

        var key = (DeviceId: deviceId, Channel: channel);
        lock (_lock)
        {
            if (_volumes.TryGetValue(deviceId, out var current) && channel < current.Length)
            {
                var updated = (float[])current.Clone();
                updated[channel] = volume;
                _volumes[deviceId] = updated;
            }

            _volumeWriteVersion++;
            _pendingVolumeWrites[key] = volume;
            if (_volumeWorkerRunning) return;
            _volumeWorkerRunning = true;
        }

        _ = Task.Run(ProcessVolumeWrites);
    }

    private void ProcessVolumeWrites()
    {
        while (true)
        {
            List<KeyValuePair<(string DeviceId, int Channel), float>> batch;
            lock (_lock)
            {
                if (_pendingVolumeWrites.Count == 0)
                {
                    _volumeWorkerRunning = false;
                    return;
                }
                batch = _pendingVolumeWrites.ToList();
            }

            ApplyVolumeWrites(batch);

            lock (_lock)
            {
                foreach (var item in batch)
                {
                    if (_pendingVolumeWrites.TryGetValue(item.Key, out var latest) &&
                        Math.Abs(latest - item.Value) < 0.0001f)
                    {
                        _pendingVolumeWrites.Remove(item.Key);
                    }
                }
            }
        }
    }

    private static void ApplyVolumeWrites(List<KeyValuePair<(string DeviceId, int Channel), float>> batch)
    {
        foreach (var group in batch.GroupBy(item => item.Key.DeviceId))
        {
            MMDeviceEnumerator? enumerator = null;
            MMDevice? device = null;
            try
            {
                enumerator = new MMDeviceEnumerator();
                device = enumerator.GetDevice(group.Key);
                var endpoint = device.AudioEndpointVolume;
                var endpointChannels = endpoint.Channels.Count;

                foreach (var item in group)
                {
                    var channel = item.Key.Channel;
                    var volume = item.Value;
                    if (channel >= 0 && channel < endpointChannels)
                    {
                        try
                        {
                            endpoint.Channels[channel].VolumeLevelScalar = volume;
                            continue;
                        }
                        catch
                        {
                            // Some drivers reject per-channel writes; fall back to master.
                        }
                    }

                    try { endpoint.MasterVolumeLevelScalar = volume; } catch { }
                }
            }
            catch
            {
                // Device went offline or volume control is unavailable; keep UI responsive.
            }
            finally
            {
                try { device?.Dispose(); } catch { }
                try { enumerator?.Dispose(); } catch { }
            }
        }
    }

    /// <summary>Rescan active render endpoints. Returns true when the list changed.</summary>
    public bool Refresh()
    {
        long versionAtStart;
        lock (_lock) versionAtStart = _volumeWriteVersion;

        List<LocalAudioDevice> scanned;
        Dictionary<string, float[]> scannedVolumes;
        try
        {
            (scanned, scannedVolumes) = Scan();
        }
        catch
        {
            return false;
        }

        var signature = string.Join("\n", scanned.Select(d => d.Signature));
        bool changed;
        lock (_lock)
        {
            // Keep the last known volume for devices whose endpoint read failed,
            // and never let a poll overwrite a pending/optimistic slider value.
            var presentIds = new HashSet<string>(scanned.Select(d => d.Id), StringComparer.Ordinal);
            var merged = new Dictionary<string, float[]>(StringComparer.Ordinal);
            foreach (var pair in _volumes)
            {
                if (presentIds.Contains(pair.Key))
                    merged[pair.Key] = pair.Value;
            }

            // A slider write that landed while Scan() was running may have read
            // the old device value; skip replacing existing entries this round.
            var volumesStable = versionAtStart == _volumeWriteVersion;
            foreach (var pair in scannedVolumes)
            {
                if (!volumesStable && merged.ContainsKey(pair.Key)) continue;
                merged[pair.Key] = pair.Value;
            }

            foreach (var key in _pendingVolumeWrites.Keys)
            {
                if (!merged.TryGetValue(key.DeviceId, out var scannedArray)) continue;
                if (key.Channel < 0 || key.Channel >= scannedArray.Length) continue;
                if (!_volumes.TryGetValue(key.DeviceId, out var cached) || key.Channel >= cached.Length) continue;
                if (Math.Abs(scannedArray[key.Channel] - cached[key.Channel]) < 0.0001f) continue;
                var updated = (float[])scannedArray.Clone();
                updated[key.Channel] = cached[key.Channel];
                merged[key.DeviceId] = updated;
            }
            _volumes = merged;

            changed = signature != _signature;
            if (changed)
            {
                _devices = scanned;
                _signature = signature;
            }
        }

        if (changed)
        {
            try { DevicesChanged?.Invoke(); } catch { }
        }
        return changed;
    }

    /// <summary>Open a fresh WASAPI sink for a device. The caller owns the sink.</summary>
    public LocalAudioSink OpenSink(string deviceId, int virtualSampleRate)
    {
        var info = FindDevice(deviceId)
            ?? throw new InvalidOperationException("音频输出设备已离线。");
        var enumerator = new MMDeviceEnumerator();
        MMDevice? device = null;
        try
        {
            device = enumerator.GetDevice(deviceId);
            return new LocalAudioSink(info, device, virtualSampleRate);
        }
        catch
        {
            try { device?.Dispose(); } catch { }
            throw;
        }
        finally
        {
            try { enumerator.Dispose(); } catch { }
        }
    }

    private static (List<LocalAudioDevice> Devices, Dictionary<string, float[]> Volumes) Scan()
    {
        var result = new List<LocalAudioDevice>();
        var volumes = new Dictionary<string, float[]>(StringComparer.Ordinal);
        using var enumerator = new MMDeviceEnumerator();
        using var collection = enumerator.EnumerateAudioEndPoints(DataFlow.Render, DeviceState.Active);
        for (var i = 0; i < collection.Count; i++)
        {
            MMDevice? device = null;
            try
            {
                device = collection[i];
                if (device.State != DeviceState.Active) continue;

                var friendly = SafeTrim(device.FriendlyName);
                var adapter = SafeTrim(device.DeviceFriendlyName);
                // Exclude the virtual endpoint created by GKMD; it is shown on
                // the right-hand side, never among physical destinations.
                if (friendly.Contains(VirtualDeviceService.ProductName, StringComparison.OrdinalIgnoreCase) ||
                    adapter.Contains(VirtualDeviceService.ProductName, StringComparison.OrdinalIgnoreCase))
                    continue;

                using var audioClient = device.CreateAudioClient();
                var mix = audioClient.MixFormat;
                var channels = Math.Max(1, mix.Channels);
                var rate = mix.SampleRate;
                var bits = mix.BitsPerSample;
                uint mask = 0;
                if (mix is WaveFormatExtensible extensible) mask = unchecked((uint)extensible.ChannelMask);

                var channelDefinitions = ChannelLayouts.ForEndpoint(channels, mask);
                var shortName = ExtractShortName(friendly);
                var formatLabel = $"共享模式 {rate / 1000.0:0.#} kHz {bits}-bit {channels} 声道";
                result.Add(new LocalAudioDevice(
                    device.ID,
                    friendly,
                    adapter,
                    shortName,
                    channels,
                    rate,
                    bits,
                    formatLabel,
                    channelDefinitions));

                var channelVolumes = TryReadChannelVolumes(device, channels);
                if (channelVolumes != null) volumes[device.ID] = channelVolumes;
            }
            catch
            {
                // A device can disappear between enumeration and property read.
            }
            finally
            {
                try { device?.Dispose(); } catch { }
            }
        }

        return (result, volumes);
    }

    private static float[]? TryReadChannelVolumes(MMDevice device, int channels)
    {
        try
        {
            var endpoint = device.AudioEndpointVolume;
            var endpointChannels = endpoint.Channels.Count;
            float? master = null;
            var result = new float[channels];
            for (var ch = 0; ch < channels; ch++)
            {
                float value;
                if (ch < endpointChannels)
                {
                    try
                    {
                        value = endpoint.Channels[ch].VolumeLevelScalar;
                    }
                    catch
                    {
                        master ??= endpoint.MasterVolumeLevelScalar;
                        value = master.Value;
                    }
                }
                else
                {
                    master ??= endpoint.MasterVolumeLevelScalar;
                    value = master.Value;
                }

                result[ch] = float.IsFinite(value) ? Math.Clamp(value, 0f, 1f) : 1f;
            }
            return result;
        }
        catch
        {
            return null;
        }
    }

    private static string SafeTrim(string? value) => (value ?? "").Trim();

    private static string ExtractShortName(string friendly)
    {
        // "扬声器 (Realtek(R) Audio)" -> "Realtek(R) Audio"
        var open = friendly.IndexOf('(');
        var close = friendly.LastIndexOf(')');
        if (open >= 0 && close > open + 1)
        {
            var inner = friendly.Substring(open + 1, close - open - 1).Trim();
            if (inner.Length > 0) return inner;
        }
        return friendly;
    }
}
