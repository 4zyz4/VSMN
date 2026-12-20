using VSMN.Core.Audio;

namespace VSMN.Core.Routing;

/// <summary>Keeps routes meaningful when the virtual layout changes. Channel
/// indices shift between layouts (4.0's index 2 is rear-left while 5.1's
/// index 2 is center), so a layout switch remaps every route by speaker role
/// instead of by raw index.</summary>
public static class RouteRemapper
{
    public static List<AudioRoute> Remap(ChannelLayout oldLayout, ChannelLayout newLayout, IEnumerable<AudioRoute> routes)
    {
        var result = new List<AudioRoute>();
        foreach (var route in routes)
        {
            var oldChannel = oldLayout.FindChannel(route.VirtualChannel);
            if (oldChannel == null) continue;
            var newIndex = newLayout.IndexOfRole(oldChannel.Role);
            if (newIndex < 0) continue;
            result.Add(route with { VirtualChannel = newIndex });
        }
        return result;
    }
}
