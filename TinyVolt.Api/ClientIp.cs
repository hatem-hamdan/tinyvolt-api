using System.Net;
using System.Net.Sockets;

namespace TinyVolt.Api;

public static class ClientIp
{
    public static string Of(HttpContext http)
    {
        var remote = http.Connection.RemoteIpAddress;

        if (remote is not null && !IsPrivate(remote))
        {
            return remote.ToString();
        }

        var forwarded = http.Request.Headers["X-Forwarded-For"].ToString();

        if (!string.IsNullOrWhiteSpace(forwarded))
        {
            var first = forwarded.Split(',')[0].Trim();

            if (first.Length is > 0 and <= 45)
            {
                return first;
            }
        }

        return remote?.ToString() ?? "unknown";
    }

    private static bool IsPrivate(IPAddress ip)
    {
        if (IPAddress.IsLoopback(ip))
        {
            return true;
        }

        if (ip.AddressFamily == AddressFamily.InterNetworkV6 && ip.IsIPv4MappedToIPv6)
        {
            ip = ip.MapToIPv4();
        }

        var bytes = ip.GetAddressBytes();

        if (bytes.Length != 4)
        {
            return false;
        }

        return bytes[0] == 10
            || (bytes[0] == 172 && bytes[1] >= 16 && bytes[1] <= 31)
            || (bytes[0] == 192 && bytes[1] == 168);
    }
}
