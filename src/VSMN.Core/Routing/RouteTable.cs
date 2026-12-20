namespace VSMN.Core.Routing;

/// <summary>Thread-safe routing table. Each virtual channel has at most one
/// destination; several virtual channels may target the same physical channel
/// (they are mixed by the router).</summary>
public sealed class RouteTable
{
    private readonly object _lock = new();
    private readonly Dictionary<int, AudioRoute> _routes = new();

    /// <summary>Raised after any mutation, outside the internal lock.</summary>
    public event Action? Changed;

    public static string KeyOf(DestinationKind kind, string deviceId) =>
        (kind == DestinationKind.Local ? "local:" : "web:") + deviceId;

    public IReadOnlyList<AudioRoute> Snapshot()
    {
        lock (_lock)
            return _routes.Values.OrderBy(r => r.VirtualChannel).ToArray();
    }

    public int Count
    {
        get { lock (_lock) return _routes.Count; }
    }

    public AudioRoute? FindByVirtualChannel(int virtualChannel)
    {
        lock (_lock)
            return _routes.TryGetValue(virtualChannel, out var route) ? route : null;
    }

    /// <summary>Assign or replace the destination of one virtual channel.</summary>
    public bool Assign(AudioRoute route)
    {
        ArgumentNullException.ThrowIfNull(route);
        if (route.VirtualChannel < 0 || route.DestinationChannel < 0)
            throw new ArgumentOutOfRangeException(nameof(route), "Channel indices must not be negative.");
        if (string.IsNullOrWhiteSpace(route.DeviceId))
            throw new ArgumentException("A route needs a destination device.", nameof(route));

        bool changed;
        lock (_lock)
        {
            changed = !_routes.TryGetValue(route.VirtualChannel, out var existing) || existing != route;
            if (changed) _routes[route.VirtualChannel] = route;
        }
        if (changed) Changed?.Invoke();
        return changed;
    }

    public bool RemoveVirtualChannel(int virtualChannel)
    {
        bool removed;
        lock (_lock)
            removed = _routes.Remove(virtualChannel);
        if (removed) Changed?.Invoke();
        return removed;
    }

    /// <summary>Drop every route whose virtual channel index is outside the
    /// active layout.</summary>
    public bool PruneVirtualChannels(int channelCount)
    {
        bool removed = false;
        lock (_lock)
        {
            foreach (var key in _routes.Keys.Where(k => k < 0 || k >= channelCount).ToArray())
                removed |= _routes.Remove(key);
        }
        if (removed) Changed?.Invoke();
        return removed;
    }

    /// <summary>Drop routes targeting channels a destination no longer has
    /// (for example a web client switched from stereo to mono).</summary>
    public bool PruneDestination(DestinationKind kind, string deviceId, int channelCount)
    {
        bool removed = false;
        lock (_lock)
        {
            foreach (var pair in _routes.ToArray())
            {
                var route = pair.Value;
                if (route.Kind == kind && route.DeviceId == deviceId && route.DestinationChannel >= channelCount)
                    removed |= _routes.Remove(pair.Key);
            }
        }
        if (removed) Changed?.Invoke();
        return removed;
    }

    public bool RemoveDestination(DestinationKind kind, string deviceId)
    {
        bool removed = false;
        lock (_lock)
        {
            foreach (var pair in _routes.ToArray())
            {
                if (pair.Value.Kind == kind && pair.Value.DeviceId == deviceId)
                    removed |= _routes.Remove(pair.Key);
            }
        }
        if (removed) Changed?.Invoke();
        return removed;
    }

    public bool Clear()
    {
        bool had;
        lock (_lock)
        {
            had = _routes.Count > 0;
            _routes.Clear();
        }
        if (had) Changed?.Invoke();
        return had;
    }

    /// <summary>Replace the complete table (used when loading settings).</summary>
    public void ReplaceAll(IEnumerable<AudioRoute> routes)
    {
        lock (_lock)
        {
            _routes.Clear();
            foreach (var route in routes)
            {
                if (route.VirtualChannel < 0 || route.DestinationChannel < 0 || string.IsNullOrWhiteSpace(route.DeviceId))
                    continue;
                _routes[route.VirtualChannel] = route;
            }
        }
        Changed?.Invoke();
    }
}
