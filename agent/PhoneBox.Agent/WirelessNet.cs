using System.Net;
using System.Net.NetworkInformation;
using System.Net.Sockets;

namespace PhoneBox.Agent;

/// <summary>One network adapter as the wireless listener sees it: a stable id and its unicast addresses with their prefix lengths.</summary>
internal sealed record WirelessAdapter(string Id, string Name, bool Suggested, IReadOnlyList<(IPAddress Address, int Prefix)> Addresses);

/// <summary>
/// Which peers the dedicated wireless listener (Phase 11) may talk to. The listener binds to the wildcard address, because a
/// DHCP lease changes the computer's address, so the restriction is applied to every accepted connection instead: the
/// connection must arrive on an address of an adapter the owner explicitly permitted, and the peer must be a private /
/// link-local / unique-local address on that same subnet (never loopback, public, multicast or routed from elsewhere).
/// Everything here is a pure function of its inputs so it can be tested without a network.
/// </summary>
internal static class WirelessNet
{
    internal static IPAddress Unmap(IPAddress a) => a.IsIPv4MappedToIPv6 ? a.MapToIPv4() : a;

    /// <summary>RFC 1918 and link-local IPv4, link-local (fe80::/10) and unique-local (fc00::/7) IPv6. Never loopback or public.</summary>
    internal static bool IsHomeRange(IPAddress address)
    {
        var a = Unmap(address);
        if (IPAddress.IsLoopback(a)) return false;
        var b = a.GetAddressBytes();
        if (a.AddressFamily == AddressFamily.InterNetwork)
            return b[0] == 10 || (b[0] == 172 && b[1] is >= 16 and <= 31) || (b[0] == 192 && b[1] == 168) || (b[0] == 169 && b[1] == 254);
        return a.AddressFamily == AddressFamily.InterNetworkV6 && (a.IsIPv6LinkLocal || (b[0] & 0xFE) == 0xFC);
    }

    internal static bool SamePrefix(IPAddress a, IPAddress b, int prefix)
    {
        var x = a.GetAddressBytes();
        var y = b.GetAddressBytes();
        if (x.Length != y.Length || prefix < 0 || prefix > x.Length * 8) return false;
        for (var i = 0; i < prefix / 8; i++) if (x[i] != y[i]) return false;
        var rest = prefix % 8;
        return rest == 0 || ((x[prefix / 8] ^ y[prefix / 8]) >> (8 - rest)) == 0;
    }

    /// <summary>True when the connection from <paramref name="remote"/> to <paramref name="local"/> is on a permitted adapter's own subnet.</summary>
    internal static bool Permitted(IPAddress local, IPAddress remote, IReadOnlyCollection<string> allowedAdapters, IReadOnlyList<WirelessAdapter> adapters)
    {
        local = Unmap(local);
        remote = Unmap(remote);
        if (!IsHomeRange(remote) || local.AddressFamily != remote.AddressFamily) return false;
        var localBytes = local.GetAddressBytes();
        foreach (var adapter in adapters)
        {
            if (!allowedAdapters.Contains(adapter.Id)) continue;
            foreach (var (address, prefix) in adapter.Addresses)
                if (address.AddressFamily == local.AddressFamily && address.GetAddressBytes().AsSpan().SequenceEqual(localBytes) && SamePrefix(address, remote, prefix))
                    return true;
        }
        return false;
    }

    /// <summary>Physical Ethernet / Wi-Fi adapters that are up and carry a home address; virtual, VPN and Tailscale adapters are not suggested.</summary>
    internal static IReadOnlyList<WirelessAdapter> Adapters()
    {
        var list = new List<WirelessAdapter>();
        try
        {
            foreach (var ni in NetworkInterface.GetAllNetworkInterfaces())
            {
                if (ni.OperationalStatus != OperationalStatus.Up || ni.NetworkInterfaceType is NetworkInterfaceType.Loopback or NetworkInterfaceType.Tunnel) continue;
                var props = ni.GetIPProperties();
                var addresses = props.UnicastAddresses.Where(u => IsHomeRange(u.Address)).Select(u => (u.Address, u.PrefixLength)).ToList();
                if (addresses.Count == 0) continue;
                var desc = ni.Description + " " + ni.Name;
                var hasGateway = props.GatewayAddresses.Any(g => g.Address.AddressFamily == AddressFamily.InterNetwork);
                var physical = ni.NetworkInterfaceType is NetworkInterfaceType.Ethernet or NetworkInterfaceType.GigabitEthernet or NetworkInterfaceType.Wireless80211;
                var suggested = physical && hasGateway && !desc.Contains("Tailscale", StringComparison.OrdinalIgnoreCase) && !Lan.ShouldSkipAdapter(desc, hasGateway);
                list.Add(new WirelessAdapter(ni.Id, ni.Name, suggested, addresses));
            }
        }
        catch (NetworkInformationException) { }
        return list;
    }

    private static readonly Lock CacheGate = new();
    private static IReadOnlyList<WirelessAdapter> _cached = [];
    private static long _cachedAt;

    /// <summary>The adapters, re-read at most every five seconds (the connection filter asks on every accepted connection).</summary>
    internal static IReadOnlyList<WirelessAdapter> AdaptersCached()
    {
        lock (CacheGate)
        {
            var now = Environment.TickCount64;
            if (_cachedAt == 0 || now - _cachedAt > 5000) { _cached = Adapters(); _cachedAt = now; }
            return _cached;
        }
    }

    /// <summary>The IPv4 addresses the phone is offered at pairing: those of the permitted adapters only.</summary>
    internal static IReadOnlyList<string> PairingHosts(IReadOnlyCollection<string> allowedAdapters, IReadOnlyList<WirelessAdapter> adapters) =>
        adapters.Where(a => allowedAdapters.Contains(a.Id)).SelectMany(a => a.Addresses)
            .Where(x => x.Address.AddressFamily == AddressFamily.InterNetwork).Select(x => x.Address.ToString()).Distinct().ToList();
}
