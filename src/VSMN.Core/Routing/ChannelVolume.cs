namespace VSMN.Core.Routing;

/// <summary>Persisted output gain (0..1) for one channel of a destination
/// device. Missing entries use the default gain of 1.</summary>
public sealed class ChannelVolume
{
    public DestinationKind Kind { get; set; }
    public string DeviceId { get; set; } = "";
    public int Channel { get; set; }
    public float Volume { get; set; } = 1f;
}
