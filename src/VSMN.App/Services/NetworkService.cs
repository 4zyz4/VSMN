using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace VSMN.App.Services;

public sealed record NicOption(
    string Id,
    string Name,
    string Description,
    string Address,
    bool HasGateway,
    string InterfaceType)
{
    public string Label => $"{Name} {Address}";
    public string Detail => string.IsNullOrWhiteSpace(Description) ? InterfaceType : Description;
    public bool IsLoopbackFallback => Address == "127.0.0.1";
}

/// <summary>Enumerates active IPv4 adapters so the user can pick which NIC
/// hosts the web server and which URL/QR code is advertised.</summary>
public static class NetworkService
{
    public static IReadOnlyList<NicOption> GetOptions()
    {
        var options = new List<NicOption>();
        try
        {
            foreach (var nic in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (nic.OperationalStatus != OperationalStatus.Up) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Loopback) continue;
                if (nic.NetworkInterfaceType == NetworkInterfaceType.Tunnel) continue;

                IPInterfaceProperties properties;
                try { properties = nic.GetIPProperties(); }
                catch { continue; }

                var hasGateway = properties.GatewayAddresses.Any(g =>
                    g.Address.AddressFamily == AddressFamily.InterNetwork &&
                    !g.Address.Equals(IPAddress.Any) &&
                    !g.Address.Equals(IPAddress.None));

                foreach (var unicast in properties.UnicastAddresses)
                {
                    if (unicast.Address.AddressFamily != AddressFamily.InterNetwork) continue;
                    var address = unicast.Address.ToString();
                    if (address.StartsWith("169.254.", StringComparison.Ordinal)) continue; // APIPA
                    options.Add(new NicOption(
                        nic.Id,
                        nic.Name,
                        nic.Description,
                        address,
                        hasGateway,
                        nic.NetworkInterfaceType.ToString()));
                }
            }
        }
        catch
        {
            // Fall through to loopback below.
        }

        if (options.Count == 0)
        {
            options.Add(new NicOption(
                "loopback",
                "仅本机",
                "未发现活动的局域网适配器（手机无法访问）",
                "127.0.0.1",
                false,
                "Loopback"));
        }

        return options
            .OrderByDescending(o => o.HasGateway)
            .ThenByDescending(o => o.InterfaceType is "Ethernet" or "Wireless80211" or "Wifi" or "FastEthernetFx" or "FastEthernetT" or "GigabitEthernet")
            .ThenBy(o => o.Name, StringComparer.CurrentCultureIgnoreCase)
            .ToList();
    }

    public static NicOption? FindPreferred(IReadOnlyList<NicOption> options, string? preferredId)
    {
        if (!string.IsNullOrEmpty(preferredId))
        {
            var match = options.FirstOrDefault(o => o.Id == preferredId);
            if (match != null) return match;
        }
        return options.FirstOrDefault();
    }
}
