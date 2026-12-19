using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using TinyVolt.Business.DTOs;

namespace TinyVolt.Business.Services;

public class SnapEventsService
{
    private readonly SnapSettings _settings;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<SnapEventsService> _log;

    public SnapEventsService(SnapSettings settings, IHttpClientFactory http, ILogger<SnapEventsService> log)
    {
        _settings = settings;
        _http = http;
        _log = log;
    }

    public async Task SendPurchaseAsync(OrderDto order, string ip, string? userAgent, string? clickId, string? cookie1, string? pageUrl)
    {
        if (!_settings.IsConfigured)
        {
            _log.LogWarning("Snap PURCHASE {OrderNumber} skipped: Snap access token is not set.", order.OrderNumber);
            return;
        }

        var user = new JsonObject();
        var phone = NormalizePhone(order.Phone);

        if (phone is not null)
        {
            user["ph"] = new JsonArray(Hash(phone));
        }

        if (!string.IsNullOrWhiteSpace(order.Email) && order.Email.Contains('@'))
        {
            user["em"] = new JsonArray(Hash(order.Email.Trim().ToLowerInvariant()));
        }

        if (!string.IsNullOrWhiteSpace(ip) && ip != "unknown")
        {
            user["client_ip_address"] = ip;
        }

        if (!string.IsNullOrWhiteSpace(userAgent))
        {
            user["client_user_agent"] = userAgent.Length > 500 ? userAgent[..500] : userAgent;
        }

        var click = string.IsNullOrWhiteSpace(clickId) ? ClickFromUrl(pageUrl) : clickId.Trim();

        if (!string.IsNullOrWhiteSpace(click))
        {
            user["sc_click_id"] = click;
        }

        if (!string.IsNullOrWhiteSpace(cookie1))
        {
            user["sc_cookie1"] = cookie1.Trim();
        }

        var contents = new JsonArray();
        var ids = new JsonArray();

        foreach (var item in order.Items.Take(8))
        {
            var id = item.Color + "|" + item.Capacity;
            ids.Add(id);
            contents.Add(new JsonObject
            {
                ["id"] = id,
                ["quantity"] = item.Quantity,
                ["item_price"] = JsonValue.Create(item.UnitPrice)
            });
        }

        var data = new JsonObject
        {
            ["event_name"] = "PURCHASE",
            ["event_time"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["event_id"] = order.OrderNumber,
            ["action_source"] = "WEB",
            ["event_source_url"] = SafeUrl(pageUrl),
            ["user_data"] = user,
            ["custom_data"] = new JsonObject
            {
                ["currency"] = order.Currency,
                ["value"] = JsonValue.Create(order.Total),
                ["order_id"] = order.OrderNumber,
                ["content_ids"] = ids,
                ["contents"] = contents,
                ["num_items"] = order.Items.Sum(i => i.Quantity)
            }
        };

        var body = new JsonObject { ["data"] = new JsonArray(data) };
        var endpoint = $"https://tr.snapchat.com/v3/{_settings.PixelId}/events?access_token={Uri.EscapeDataString(_settings.AccessToken)}";

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var client = _http.CreateClient();
            using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(endpoint, content, timeout.Token);
            var text = await response.Content.ReadAsStringAsync(timeout.Token);

            _log.LogInformation(
                "Snap PURCHASE {OrderNumber} responded {StatusCode} click {HasClick} body {Body}",
                order.OrderNumber,
                (int)response.StatusCode,
                !string.IsNullOrWhiteSpace(click),
                text.Length > 300 ? text[..300] : text);
        }
        catch (Exception)
        {
            _log.LogWarning("Snap PURCHASE {OrderNumber} was not sent.", order.OrderNumber);
        }
    }

    // Bag adds and checkout starts, sent from the server too (the browser pixel can be blocked).
    // event_id matches the browser pixel's client_dedup_id, so Snap counts each one once.
    public async Task SendBrowserEventAsync(TikTokBrowserEvent request, string ip, string? userAgent)
    {
        var name = request.Event switch
        {
            "AddToCart" => "ADD_CART",
            "InitiateCheckout" => "START_CHECKOUT",
            _ => null
        };

        if (name is null || !_settings.IsConfigured)
        {
            return;
        }

        var user = new JsonObject();

        if (!string.IsNullOrWhiteSpace(ip) && ip != "unknown")
        {
            user["client_ip_address"] = ip;
        }

        if (!string.IsNullOrWhiteSpace(userAgent))
        {
            user["client_user_agent"] = userAgent.Length > 500 ? userAgent[..500] : userAgent;
        }

        var click = string.IsNullOrWhiteSpace(request.ScClickId) ? ClickFromUrl(request.Url) : request.ScClickId.Trim();

        if (!string.IsNullOrWhiteSpace(click))
        {
            user["sc_click_id"] = click;
        }

        if (!string.IsNullOrWhiteSpace(request.ScCookie1))
        {
            user["sc_cookie1"] = request.ScCookie1.Trim();
        }

        var phone = NormalizePhone(request.Phone);

        if (phone is not null)
        {
            user["ph"] = new JsonArray(Hash(phone));
        }

        var ids = new JsonArray();
        var contents = new JsonArray();

        foreach (var item in request.Contents.Take(8))
        {
            ids.Add(item.Id);
            contents.Add(new JsonObject
            {
                ["id"] = item.Id,
                ["quantity"] = item.Quantity,
                ["item_price"] = JsonValue.Create(item.Price)
            });
        }

        var data = new JsonObject
        {
            ["event_name"] = name,
            ["event_time"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["event_id"] = request.EventId,
            ["action_source"] = "WEB",
            ["event_source_url"] = SafeUrl(request.Url),
            ["user_data"] = user,
            ["custom_data"] = new JsonObject
            {
                ["currency"] = request.Currency ?? "SAR",
                ["value"] = JsonValue.Create(request.Value ?? 0),
                ["content_ids"] = ids,
                ["contents"] = contents,
                ["num_items"] = request.Contents.Sum(i => i.Quantity)
            }
        };

        var body = new JsonObject { ["data"] = new JsonArray(data) };
        var endpoint = $"https://tr.snapchat.com/v3/{_settings.PixelId}/events?access_token={Uri.EscapeDataString(_settings.AccessToken)}";

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var client = _http.CreateClient();
            using var content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(endpoint, content, timeout.Token);
            var text = await response.Content.ReadAsStringAsync(timeout.Token);

            _log.LogInformation(
                "Snap {Event} responded {StatusCode} click {HasClick} body {Body}",
                name,
                (int)response.StatusCode,
                !string.IsNullOrWhiteSpace(click),
                text.Length > 200 ? text[..200] : text);
        }
        catch (Exception)
        {
            _log.LogWarning("Snap {Event} was not sent.", name);
        }
    }

    private string SafeUrl(string? url)
    {
        if (!string.IsNullOrWhiteSpace(url)
            && Uri.TryCreate(url, UriKind.Absolute, out var parsed)
            && parsed.Host.Equals(new Uri(_settings.SiteUrl).Host, StringComparison.OrdinalIgnoreCase))
        {
            return parsed.ToString();
        }

        return _settings.SiteUrl.TrimEnd('/');
    }

    private static string? ClickFromUrl(string? url)
    {
        if (string.IsNullOrWhiteSpace(url) || !Uri.TryCreate(url, UriKind.Absolute, out var parsed))
        {
            return null;
        }

        foreach (var part in parsed.Query.TrimStart('?').Split('&', StringSplitOptions.RemoveEmptyEntries))
        {
            var pieces = part.Split('=', 2);

            if (pieces.Length == 2 && pieces[0].Equals("ScCid", StringComparison.OrdinalIgnoreCase))
            {
                return Uri.UnescapeDataString(pieces[1]);
            }
        }

        return null;
    }

    private static string Hash(string value)
    {
        return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    }

    private static string? NormalizePhone(string? phone)
    {
        if (string.IsNullOrWhiteSpace(phone))
        {
            return null;
        }

        var digits = new string(phone.Where(char.IsDigit).ToArray());

        if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }

        if (digits.StartsWith("05", StringComparison.Ordinal) && digits.Length == 10)
        {
            digits = "966" + digits[1..];
        }

        return digits.Length >= 8 ? digits : null;
    }
}
