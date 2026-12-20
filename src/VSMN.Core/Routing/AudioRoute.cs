using System.Text.Json.Serialization;

namespace VSMN.Core.Routing;

public enum DestinationKind
{
    Local = 0,
    Web = 1,
}

/// <summary>One wiring: virtual channel (by index in the active layout) is
/// forwarded to one physical channel of a local endpoint or a web client.</summary>
public sealed record AudioRoute
{
    public int VirtualChannel { get; init; }
    public DestinationKind Kind { get; init; }
    public string DeviceId { get; init; } = "";
    public int DestinationChannel { get; init; }

    [JsonIgnore]
    public string DestinationKey => RouteTable.KeyOf(Kind, DeviceId);
}
