using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using TinyVolt.Business.DTOs;

namespace TinyVolt.Business.Services;

public class TikTokEventsService
{
    private const string Endpoint = "https://business-api.tiktok.com/open_api/v1.3/event/track/";

    private readonly TikTokSettings _settings;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<TikTokEventsService> _log;

    public TikTokEventsService(TikTokSettings settings, IHttpClientFactory http, ILogger<TikTokEventsService> log)
    {
        _settings = settings;
        _http = http;
        _log = log;
    }

    public Task SendBrowserEventAsync(TikTokBrowserEvent request, string? email, string? externalId, string ip, string? userAgent)
    {
        return SendAsync(
            request.Event,
            request.EventId,
            request.Url,
            request.Currency,
            request.Value,
            request.Contents,
            email,
            request.Phone,
            externalId,
            ip,
            userAgent,
            request.Ttclid,
            request.Ttp);
    }

    public Task SendPurchaseAsync(OrderDto order, string ip, string? userAgent, string? ttclid, string? ttp, string? pageUrl)
    {
        var contents = order.Items.Select(item => new TikTokContent
        {
            Id = item.Color + "|" + item.Capacity,
            Name = (item.Capacity is not null && item.Capacity.StartsWith("1500", StringComparison.Ordinal) ? "Mini Power Bank" : "Keychain Power Bank") + " " + item.Color + " " + item.Capacity,
            Quantity = item.Quantity,
            Price = item.UnitPrice
        }).ToList();

        return SendAsync(
            "Purchase",
            order.OrderNumber,
            pageUrl,
            order.Currency,
            order.Total,
            contents,
            order.Email,
            order.Phone,
            order.Email,
            ip,
            userAgent,
            ttclid,
            ttp);
    }

    private async Task SendAsync(
        string name,
        string eventId,
        string? url,
        string? currency,
        decimal? value,
        IReadOnlyList<TikTokContent> contents,
        string? email,
        string? phone,
        string? externalId,
        string ip,
        string? userAgent,
        string? ttclid,
        string? ttp)
    {
        if (!_settings.IsConfigured)
        {
            return;
        }

        var user = new JsonObject();
        AddHash(user, "email", NormalizeEmail(email));
        AddHash(user, "phone", NormalizePhone(phone));
        AddHash(user, "external_id", string.IsNullOrWhiteSpace(externalId) ? null : externalId.Trim());

        if (!string.IsNullOrWhiteSpace(ip) && ip != "unknown")
        {
            user["ip"] = ip;
        }

        if (!string.IsNullOrWhiteSpace(userAgent))
        {
            user["user_agent"] = userAgent.Length > 500 ? userAgent[..500] : userAgent;
        }

        if (!string.IsNullOrWhiteSpace(ttclid))
        {
            user["ttclid"] = ttclid.Trim();
        }

        if (!string.IsNullOrWhiteSpace(ttp))
        {
            user["ttp"] = ttp.Trim();
        }

        var properties = new JsonObject
        {
            ["content_type"] = "product"
        };

        if (currency is "USD" or "GBP" or "SAR")
        {
            properties["currency"] = currency;
        }

        if (value is >= 0 and <= 10000)
        {
            properties["value"] = JsonValue.Create(value.Value);
        }

        if (contents.Count > 0)
        {
            var list = new JsonArray();

            foreach (var item in contents.Take(8))
            {
                list.Add(new JsonObject
                {
                    ["content_id"] = item.Id,
                    ["content_name"] = item.Name,
                    ["content_type"] = "product",
                    ["price"] = JsonValue.Create(item.Price),
                    ["quantity"] = item.Quantity
                });
            }

            properties["contents"] = list;
        }

        var data = new JsonObject
        {
            ["event"] = name,
            ["event_time"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(),
            ["event_id"] = eventId,
            ["user"] = user,
            ["properties"] = properties,
            ["page"] = new JsonObject
            {
                ["url"] = SafeUrl(url)
            }
        };

        var body = new JsonObject
        {
            ["event_source"] = "web",
            ["event_source_id"] = _settings.PixelId,
            ["data"] = new JsonArray(data)
        };

        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(8));
            var client = _http.CreateClient();
            using var message = new HttpRequestMessage(HttpMethod.Post, Endpoint);
            message.Headers.TryAddWithoutValidation("Access-Token", _settings.AccessToken);
            message.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
            message.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");
            using var response = await client.SendAsync(message, timeout.Token);
            var text = await response.Content.ReadAsStringAsync(timeout.Token);
            var tiktokCode = "";
            var tiktokMessage = "";

            try
            {
                var node = JsonNode.Parse(text);
                tiktokCode = node?["code"]?.ToString() ?? "";
                tiktokMessage = node?["message"]?.ToString() ?? "";
            }
            catch (System.Text.Json.JsonException)
            {
                tiktokMessage = "unreadable";
            }

            _log.LogInformation(
                "TikTok {Event} responded {StatusCode} code {TikTokCode} message {TikTokMessage}. Token length {TokenLength}.",
                name,
                (int)response.StatusCode,
                tiktokCode,
                tiktokMessage,
                _settings.AccessToken.Length);
        }
        catch (Exception)
        {
            _log.LogWarning("TikTok {Event} was not sent.", name);
        }
    }

    private string SafeUrl(string? url)
    {
        if (!string.IsNullOrWhiteSpace(url)
            && Uri.TryCreate(url, UriKind.Absolute, out var parsed)
            && (parsed.Host.Equals("tinyvolt-web-eight.vercel.app", StringComparison.OrdinalIgnoreCase)
                || parsed.Host.Equals("localhost", StringComparison.OrdinalIgnoreCase)))
        {
            return parsed.GetLeftPart(UriPartial.Path);
        }

        return _settings.SiteUrl.TrimEnd('/');
    }

    private static void AddHash(JsonObject user, string key, string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        user[key] = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value))).ToLowerInvariant();
    }

    private static string? NormalizeEmail(string? email)
    {
        if (string.IsNullOrWhiteSpace(email) || !email.Contains('@'))
        {
            return null;
        }

        return email.Trim().ToLowerInvariant();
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

        return digits.Length >= 8 ? digits : null;
    }
}
