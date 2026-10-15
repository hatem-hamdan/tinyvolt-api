using System.Globalization;
using System.Net.Http.Headers;
using System.Text;
using System.Text.RegularExpressions;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using TinyVolt.Business.DTOs;

namespace TinyVolt.Business.Services;

public class PayPalService
{
    private readonly IHttpClientFactory _http;
    private readonly PayPalSettings _settings;
    private readonly OrderService _orders;
    private readonly ILogger<PayPalService> _log;

    public PayPalService(IHttpClientFactory http, PayPalSettings settings, OrderService orders, ILogger<PayPalService> log)
    {
        _http = http;
        _settings = settings;
        _orders = orders;
        _log = log;
    }

    public async Task<(string? PaypalOrderId, string? Error)> StartAsync(int userId, CreateOrderRequest request)
    {
        var (total, error) = await _orders.QuoteAsync(userId, request);

        if (total is null)
        {
            return (null, error);
        }

        var body = new JsonObject
        {
            ["intent"] = "CAPTURE",
            ["purchase_units"] = new JsonArray
            {
                new JsonObject
                {
                    ["custom_id"] = userId.ToString(CultureInfo.InvariantCulture),
                    ["amount"] = new JsonObject
                    {
                        ["currency_code"] = request.Currency,
                        ["value"] = Money(total.Value)
                    }
                }
            }
        };

        var created = await SendAsync(HttpMethod.Post, "/v2/checkout/orders", body);

        if (created is null)
        {
            return (null, "PayPal could not start the payment. Try again.");
        }

        var id = created["id"]?.GetValue<string>();

        return string.IsNullOrWhiteSpace(id)
            ? (null, "PayPal could not start the payment. Try again.")
            : (id, null);
    }

    public async Task<(OrderDto? Order, string? Error)> CaptureAsync(int userId, CapturePayPalRequest request)
    {
        if (!Regex.IsMatch(request.PaypalOrderId, "^[A-Za-z0-9]+$"))
        {
            return (null, "The PayPal payment does not match this order.");
        }

        var (total, error) = await _orders.QuoteAsync(userId, request);

        if (total is null)
        {
            return (null, error);
        }

        var remote = await SendAsync(HttpMethod.Get, "/v2/checkout/orders/" + request.PaypalOrderId, null);

        if (remote is null || !Matches(remote, userId, request.Currency, total.Value))
        {
            return (null, "The PayPal payment does not match this order.");
        }

        if (remote["status"]?.GetValue<string>() != "COMPLETED")
        {
            var captured = await SendAsync(HttpMethod.Post, "/v2/checkout/orders/" + request.PaypalOrderId + "/capture", new JsonObject());

            if (captured is null)
            {
                return (null, "PayPal did not confirm the payment.");
            }

            remote = await SendAsync(HttpMethod.Get, "/v2/checkout/orders/" + request.PaypalOrderId, null) ?? captured;
        }

        if (remote["status"]?.GetValue<string>() != "COMPLETED" || !Matches(remote, userId, request.Currency, total.Value))
        {
            return (null, "PayPal did not confirm the payment.");
        }

        var (order, saveError) = await _orders.SavePaidAsync(userId, request, request.PaypalOrderId);

        if (order is not null || saveError == "This payment is already used.")
        {
            return (order, saveError);
        }

        var (refunded, refundError) = await RefundAsync(request.PaypalOrderId, total.Value, request.Currency);
        _log.LogError(
            "PayPal {PaypalOrderId} was captured but the order was not saved. Refund succeeded: {Refunded}. {RefundError}",
            request.PaypalOrderId,
            refunded,
            refundError);

        return refunded
            ? (null, saveError)
            : (null, "The payment went through, but the order was not saved. Contact the store with your PayPal receipt.");
    }

    public async Task<(bool Ok, string? Error)> RefundAsync(string paypalOrderId, decimal amount, string currency)
    {
        var remote = await SendAsync(HttpMethod.Get, "/v2/checkout/orders/" + paypalOrderId, null);
        string? captureId = null;

        try
        {
            captureId = remote?["purchase_units"]?.AsArray().FirstOrDefault()?["payments"]?["captures"]?.AsArray().FirstOrDefault()?["id"]?.GetValue<string>();
        }
        catch (InvalidOperationException)
        {
            captureId = null;
        }

        if (string.IsNullOrWhiteSpace(captureId))
        {
            return (false, "PayPal could not find this payment.");
        }

        var body = new JsonObject
        {
            ["amount"] = new JsonObject
            {
                ["currency_code"] = currency,
                ["value"] = Money(amount)
            }
        };

        var refund = await SendAsync(HttpMethod.Post, "/v2/payments/captures/" + captureId + "/refund", body);
        var status = refund?["status"]?.GetValue<string>();

        if (status is "COMPLETED" or "PENDING")
        {
            _log.LogInformation("PayPal refund {Status} for {Amount} {Currency}", status, Money(amount), currency);
            return (true, null);
        }

        return (false, "PayPal could not refund this payment.");
    }

    private async Task<JsonNode?> SendAsync(HttpMethod method, string path, JsonNode? body)
    {
        var token = await TokenAsync();

        if (token is null)
        {
            return null;
        }

        var client = _http.CreateClient();
        var message = new HttpRequestMessage(method, _settings.BaseUrl + path);
        message.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);

        if (body is not null)
        {
            message.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        using var response = await client.SendAsync(message);

        if (!response.IsSuccessStatusCode)
        {
            _log.LogWarning("PayPal {Method} {Path} returned {Status}", method.Method, path, (int)response.StatusCode);
            return null;
        }

        return JsonNode.Parse(await response.Content.ReadAsStringAsync());
    }

    private async Task<string?> TokenAsync()
    {
        var client = _http.CreateClient();
        var message = new HttpRequestMessage(HttpMethod.Post, _settings.BaseUrl + "/v1/oauth2/token");
        var raw = Encoding.UTF8.GetBytes(_settings.ClientId + ":" + _settings.Secret);
        message.Headers.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(raw));
        message.Content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["grant_type"] = "client_credentials"
        });

        using var response = await client.SendAsync(message);

        if (!response.IsSuccessStatusCode)
        {
            _log.LogWarning("PayPal token request returned {Status}", (int)response.StatusCode);
            return null;
        }

        var json = JsonNode.Parse(await response.Content.ReadAsStringAsync());

        return json?["access_token"]?.GetValue<string>();
    }

    private static bool Matches(JsonNode order, int userId, string currency, decimal total)
    {
        try
        {
            var unit = order["purchase_units"]?.AsArray().FirstOrDefault();
            var amount = unit?["amount"];
            var value = amount?["value"]?.GetValue<string>();

            return unit?["custom_id"]?.GetValue<string>() == userId.ToString(CultureInfo.InvariantCulture)
                && amount?["currency_code"]?.GetValue<string>() == currency
                && decimal.TryParse(value, NumberStyles.Number, CultureInfo.InvariantCulture, out var paid)
                && paid == decimal.Round(total, 2);
        }
        catch (InvalidOperationException)
        {
            return false;
        }
    }

    private static string Money(decimal total) => decimal.Round(total, 2).ToString("0.00", CultureInfo.InvariantCulture);
}
