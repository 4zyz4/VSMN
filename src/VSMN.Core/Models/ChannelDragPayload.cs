using System.Text.Json;
using VSMN.Core.Routing;

namespace VSMN.Core.Models;

/// <summary>Text payload carried by a channel-card drag operation.</summary>
public sealed record ChannelDragPayload(DestinationKind Kind, string DeviceId, int ChannelIndex)
{
    public const string Prefix = "vs-channel:";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        PropertyNameCaseInsensitive = true,
    };

    public string Encode() => Prefix + JsonSerializer.Serialize(this, JsonOptions);

    public static string Encode(DestinationKind kind, string deviceId, int channelIndex) =>
        new ChannelDragPayload(kind, deviceId, channelIndex).Encode();

    public static bool TryDecode(string? text, out ChannelDragPayload? payload)
    {
        payload = null;
        if (string.IsNullOrEmpty(text) || !text.StartsWith(Prefix, StringComparison.Ordinal)) return false;
        try
        {
            var decoded = JsonSerializer.Deserialize<ChannelDragPayload>(text[Prefix.Length..], JsonOptions);
            if (decoded == null || string.IsNullOrWhiteSpace(decoded.DeviceId) || decoded.ChannelIndex < 0) return false;
            payload = decoded;
            return true;
        }
        catch (JsonException)
        {
            return false;
        }
    }
}
