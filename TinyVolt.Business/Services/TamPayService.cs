using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using TinyVolt.Business.DTOs;

namespace TinyVolt.Business.Services;

public class TamPayService
{
    private readonly IHttpClientFactory _http;
    private readonly TamPaySettings _settings;
    private readonly OrderService _orders;
    private readonly ILogger<TamPayService> _log;

    public TamPayService(IHttpClientFactory http, TamPaySettings settings, OrderService orders, ILogger<TamPayService> log)
    {
        _http = http;
        _settings = settings;
        _orders = orders;
        _log = log;
    }

    public async Task<(string? Url, string? TampayOrderId, string? Error)> StartAsync(int userId, CreateOrderRequest request)
    {
        var (total, error) = await _orders.QuoteAsync(userId, request);

        if (total is null)
        {
            return (null, null, error);
        }

        var email = await _orders.GetEmailAsync(userId);

        if (string.IsNullOrWhiteSpace(email))
        {
            return (null, null, "User not found.");
        }

        var orderId = "TV-" + Guid.NewGuid().ToString("N")[..16];
        var redirect = _settings.SiteUrl.TrimEnd('/') + "/checkout?lang=ar&tampay=" + Uri.EscapeDataString(orderId);
        var body = new JsonObject
        {
            ["title"] = "TINYVOLT Keychain Power Bank",
            ["amount"] = decimal.Round(total.Value, 2),
            ["currency"] = request.Currency,
            ["orderId"] = orderId,
            ["paymentMethod"] = _settings.PaymentMethod,
            ["paymentMethodId"] = _settings.PaymentMethod,
            ["description"] = "TINYVOLT keychain power bank",
            ["buyerPaysFee"] = false,
            ["redirectUrl"] = redirect,
            ["customer"] = new JsonObject
            {
                ["name"] = request.FullName.Trim(),
                ["email"] = email,
                ["phone"] = request.Phone.Trim(),
                ["city"] = request.City.Trim(),
                ["country"] = request.Country == "United Kingdom" ? "GB" : "US"
            }
        };

        var created = await SendAsync(HttpMethod.Post, "/v1/payment-links/one-time", body);

        if (created is null)
        {
            return (null, null, "Could not start the payment. Try again.");
        }

        var url = Text(created, "url");
        var remoteId = Text(created, "orderId") ?? orderId;

        if (string.IsNullOrWhiteSpace(url))
        {
            return (null, null, "Could not start the payment. Try again.");
        }

        return (url, remoteId, null);
    }

    public async Task<(OrderDto? Order, string? Error)> ConfirmAsync(int userId, ConfirmTamPayRequest request)
    {
        var (total, error) = await _orders.QuoteAsync(userId, request);

        if (total is null)
        {
            return (null, error);
        }

        var remote = await SendAsync(HttpMethod.Get, "/v1/one-time-links/" + Uri.EscapeDataString(request.TampayOrderId), null);

        if (remote is null || !IsPaid(remote) || !Matches(remote, request.Currency, total.Value))
        {
            return (null, "The payment is not confirmed yet.");
        }

        return await _orders.SavePaidTamPayAsync(userId, request, request.TampayOrderId);
    }

    private async Task<JsonNode?> SendAsync(HttpMethod method, string path, JsonNode? body)
    {
        var client = _http.CreateClient();
        client.Timeout = TimeSpan.FromSeconds(15);
        var message = new HttpRequestMessage(method, _settings.BaseUrl.TrimEnd('/') + path);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);

        if (body is not null)
        {
            message.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(message);
        var text = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            _log.LogWarning("TamPay {Method} {Path} returned {Status}", method.Method, path, (int)response.StatusCode);
            return null;
        }

        try
        {
            return JsonNode.Parse(text);
        }
        catch (Exception)
        {
            _log.LogWarning("TamPay {Path} returned a reply that could not be read.", path);
            return null;
        }
    }

    private static bool IsPaid(JsonNode remote)
    {
        var status = (Text(remote, "status") ?? Text(remote["transaction"], "status") ?? "").ToLowerInvariant();
        return status is "paid" or "success" or "completed" or "complete";
    }

    private static bool Matches(JsonNode remote, string currency, decimal total)
    {
        var paidCurrency = Text(remote, "currency") ?? Text(remote["transaction"], "currency");
        var raw = remote["amount"] ?? remote["transaction"]?["amount"];
        decimal paid = 0;
        var ok = raw is JsonValue value
            && (value.TryGetValue(out paid) || decimal.TryParse(value.ToString(), NumberStyles.Number, CultureInfo.InvariantCulture, out paid));

        return ok
            && string.Equals(paidCurrency, currency, StringComparison.OrdinalIgnoreCase)
            && decimal.Round(paid, 2) == decimal.Round(total, 2);
    }

    private static string? Text(JsonNode? node, string name)
    {
        try
        {
            return node?[name]?.GetValue<string>();
        }
        catch (InvalidOperationException)
        {
            return node?[name]?.ToString();
        }
    }
}
