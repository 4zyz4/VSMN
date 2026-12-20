using System.Collections.Concurrent;

namespace VSMN.Core.Routing;

/// <summary>Thread-safe per-destination-channel output gains (0..1, default 1).
/// Gains are stored copy-on-write per destination so the audio callback can
/// read a consistent gain array without locking or allocating.</summary>
public sealed class ChannelVolumeTable
{
    public const int MaxChannels = 32;
    public const float DefaultVolume = 1f;

    private static readonly float[] UnitGains = CreateUnitGains();
    private readonly ConcurrentDictionary<(DestinationKind Kind, string DeviceId), float[]> _gains = new();

    private static float[] CreateUnitGains()
    {
        var gains = new float[MaxChannels];
        Array.Fill(gains, DefaultVolume);
        return gains;
    }

    public float Get(DestinationKind kind, string deviceId, int channel)
    {
        if (channel < 0 || channel >= MaxChannels) return DefaultVolume;
        return GetGains(kind, deviceId)[channel];
    }

    /// <summary>Returns the gain array for a destination. The returned array is
    /// never mutated in place; readers may inspect it without locking.</summary>
    public float[] GetGains(DestinationKind kind, string deviceId)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return UnitGains;
        return _gains.TryGetValue((kind, deviceId), out var gains) ? gains : UnitGains;
    }

    /// <summary>Sets one channel gain (clamped to 0..1). Returns true when the
    /// stored value changed.</summary>
    public bool Set(DestinationKind kind, string deviceId, int channel, float volume)
    {
        if (string.IsNullOrWhiteSpace(deviceId)) return false;
        if (channel < 0 || channel >= MaxChannels) return false;
        if (!float.IsFinite(volume)) volume = DefaultVolume;
        volume = Math.Clamp(volume, 0f, 1f);

        var key = (kind, deviceId);
        while (true)
        {
            _gains.TryGetValue(key, out var existing);
            var current = existing ?? UnitGains;
            if (Math.Abs(current[channel] - volume) < 0.0001f) return false;

            var updated = (float[])current.Clone();
            updated[channel] = volume;

            var allDefault = true;
            for (var i = 0; i < updated.Length; i++)
            {
                if (Math.Abs(updated[i] - DefaultVolume) > 0.0001f)
                {
                    allDefault = false;
                    break;
                }
            }

            if (allDefault)
            {
                if (existing == null) return false;
                if (_gains.TryRemove(new KeyValuePair<(DestinationKind, string), float[]>(key, existing)))
                    return true;
                continue;
            }

            if (existing == null)
            {
                if (_gains.TryAdd(key, updated)) return true;
            }
            else
            {
                if (_gains.TryUpdate(key, updated, existing)) return true;
            }
        }
    }

    /// <summary>Replaces the complete table (used when loading settings).</summary>
    public void ReplaceAll(IEnumerable<ChannelVolume>? volumes)
    {
        _gains.Clear();
        if (volumes == null) return;
        foreach (var volume in volumes)
        {
            if (volume == null) continue;
            Set(volume.Kind, volume.DeviceId, volume.Channel, volume.Volume);
        }
    }

    /// <summary>Returns only channels whose gain differs from the default.</summary>
    public IReadOnlyList<ChannelVolume> Snapshot()
    {
        var list = new List<ChannelVolume>();
        foreach (var pair in _gains.ToArray())
        {
            var gains = pair.Value;
            for (var channel = 0; channel < gains.Length; channel++)
            {
                if (Math.Abs(gains[channel] - DefaultVolume) < 0.0001f) continue;
                list.Add(new ChannelVolume
                {
                    Kind = pair.Key.Kind,
                    DeviceId = pair.Key.DeviceId,
                    Channel = channel,
                    Volume = gains[channel],
                });
            }
        }

        list.Sort((a, b) =>
        {
            var kindOrder = a.Kind.CompareTo(b.Kind);
            if (kindOrder != 0) return kindOrder;
            var deviceOrder = string.CompareOrdinal(a.DeviceId, b.DeviceId);
            return deviceOrder != 0 ? deviceOrder : a.Channel.CompareTo(b.Channel);
        });
        return list;
    }
}
