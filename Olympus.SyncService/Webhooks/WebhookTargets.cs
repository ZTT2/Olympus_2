using System.Net;
using System.Net.Sockets;

namespace Olympus.SyncService.Webhooks;

/// <summary>
/// Where a webhook may post (B3.30), against server-side request forgery: an absolute <c>https</c> address with a host name or a
/// public address, no user name or password in it, and never a private, loopback, link-local, shared (CGNAT), multicast or
/// reserved address. The address is checked when the hook is saved and again on every connection, against each address the
/// name resolves to at that moment (<see cref="HttpWebhookTransport"/>), so a name that later resolves inside the network is refused.
/// </summary>
public static class WebhookTargets
{
    public const int MaxUrlLength = 500;

    /// <summary>Why the address can't be a webhook's, or null when it can.</summary>
    public static string? Problem(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || url.Length > MaxUrlLength) return "invalid_url";
        if (!Uri.TryCreate(url.Trim(), UriKind.Absolute, out var uri)) return "invalid_url";
        if (uri.Scheme != Uri.UriSchemeHttps) return "https_required";
        if (!string.IsNullOrEmpty(uri.UserInfo) || !string.IsNullOrEmpty(uri.Fragment)) return "invalid_url";
        var host = uri.IdnHost.TrimEnd('.');
        if (host.Length == 0) return "invalid_url";
        if (IPAddress.TryParse(host.Trim('[', ']'), out var literal)) return IsBlocked(literal) ? "blocked_address" : null;
        if (host.Equals("localhost", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".localhost", StringComparison.OrdinalIgnoreCase)
            || host.EndsWith(".local", StringComparison.OrdinalIgnoreCase) || host.EndsWith(".internal", StringComparison.OrdinalIgnoreCase)
            || !host.Contains('.'))
            return "blocked_address";
        return null;
    }

    /// <summary>True for an address a webhook must never reach: anything that is not a public unicast address.</summary>
    public static bool IsBlocked(IPAddress address)
    {
        if (address.IsIPv4MappedToIPv6) address = address.MapToIPv4();
        if (IPAddress.IsLoopback(address)) return true;
        if (address.AddressFamily == AddressFamily.InterNetwork)
        {
            var b = address.GetAddressBytes();
            return b[0] switch
            {
                0 or 10 or 127 => true,                               // "this network", private, loopback
                100 => b[1] >= 64 && b[1] <= 127,                     // shared address space (CGNAT) 100.64/10
                169 => b[1] == 254,                                    // link-local, cloud metadata
                172 => b[1] >= 16 && b[1] <= 31,                       // private
                192 => (b[1] == 168) || (b[1] == 0 && b[2] is 0 or 2) || (b[1] == 88 && b[2] == 99),   // private, IETF, TEST-NET-1, 6to4 relay
                198 => b[1] is 18 or 19 || (b[1] == 51 && b[2] == 100),   // benchmarking, TEST-NET-2
                203 => b[1] == 0 && b[2] == 113,                       // TEST-NET-3
                >= 224 => true,                                        // multicast, reserved, broadcast
                _ => false
            };
        }

        if (address.AddressFamily != AddressFamily.InterNetworkV6) return true;
        // IPv6: only global unicast (2000::/3) is allowed, less the ranges in it that tunnel to or embed another address.
        var v6 = address.GetAddressBytes();
        // Loopback, ::/80 embedded IPv4, NAT64 64:ff9b::/32, unique local fc00::/7, link-local and multicast all fall outside it.
        if ((v6[0] & 0xE0) != 0x20) return true;                                                // not 2000::/3
        if (v6[0] == 0x20 && v6[1] == 0x01 && v6[2] == 0x00 && v6[3] == 0x00) return true;     // Teredo 2001::/32
        if (v6[0] == 0x20 && v6[1] == 0x01 && v6[2] == 0x00 && (v6[3] & 0xF0) is 0x10 or 0x20) return true;   // ORCHID 2001:10::/28, ORCHIDv2 2001:20::/28
        if (v6[0] == 0x20 && v6[1] == 0x01 && v6[2] == 0x0D && v6[3] == 0xB8) return true;     // documentation 2001:db8::/32
        if (v6[0] == 0x20 && v6[1] == 0x02) return true;                                        // 6to4 2002::/16 (embeds an IPv4 address)
        return false;
    }
}
