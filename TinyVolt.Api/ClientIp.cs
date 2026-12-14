using System.Net;
using System.Net.Sockets;

namespace TinyVolt.Api;

public static class ClientIp
{
    // How a request reaches us (checked with a probe on Render, Dec 2026):
    //   through the site:  phone -> Vercel -> Cloudflare -> Render. Vercel drops any
    //                      X-Forwarded-For the sender wrote and puts the real IP in
    //                      X-Vercel-Forwarded-For. CF-Connecting-IP is then Vercel's IP.
    //   straight to Render: phone -> Cloudflare -> Render. X-Forwarded-For starts with
    //                      whatever the sender wrote; CF-Connecting-IP is the real IP
    //                      (Cloudflare sets it, the sender cannot).
    // So the first X-Forwarded-For entry must never be trusted.
    public static string Of(HttpContext http)
    {
        var headers = http.Request.Headers;

        // Note: a request sent straight to Render can still write this header itself.
        // Closing that fully needs a secret shared between Vercel and Render.
        var viaVercel = FirstPublic(headers["X-Vercel-Forwarded-For"].ToString());

        if (viaVercel is not null)
        {
            return viaVercel;
        }

        var cloudflare = FirstPublic(headers["CF-Connecting-IP"].ToString());

        if (cloudflare is not null)
        {
            return cloudflare;
        }

        var remote = http.Connection.RemoteIpAddress;
        return remote?.ToString() ?? "unknown";
    }

    private static string? FirstPublic(string value)
    {
        foreach (var part in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
        {
            if (IPAddress.TryParse(part, out var parsed) && !IsPrivate(parsed))
            {
                return parsed.ToString();
            }
        }

        return null;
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
