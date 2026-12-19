using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;
using TinyVolt.Business.DTOs;

namespace TinyVolt.Business.Services;

public class TuwaiqPayService
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly TuwaiqPaySettings _settings;
    private readonly OrderService _orders;
    private readonly TikTokEventsService _tiktok;
    private readonly SnapEventsService _snap;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<TuwaiqPayService> _log;
    private readonly ShipmentService _shipments;
    private readonly ActivityService _activity;

    public TuwaiqPayService(
        TuwaiqPaySettings settings,
        OrderService orders,
        TikTokEventsService tiktok,
        SnapEventsService snap,
        IHttpClientFactory http,
        ILogger<TuwaiqPayService> log,
        ShipmentService shipments,
        ActivityService activity)
    {
        _activity = activity;
        _shipments = shipments;
        _settings = settings;
        _orders = orders;
        _tiktok = tiktok;
        _snap = snap;
        _http = http;
        _log = log;
    }

    public async Task<(string? PaymentLink, OrderDto? Order, string? Error)> StartAsync(int? userId, CreateOrderRequest request)
    {
        if (!_settings.IsConfigured)
        {
            return (null, null, "Card payment is not configured yet.");
        }

        var (pending, error) = await _orders.CreateTuwaiqPendingAsync(userId, request);

        if (pending is null)
        {
            return (null, null, error);
        }

        try
        {
            var token = await AuthenticateAsync();
            var bill = await CreateBillAsync(token, pending, request);
            var saved = await _orders.AttachTuwaiqBillAsync(
                pending.OrderNumber,
                bill.TransactionId,
                bill.MerchantTransactionId,
                bill.BillId);

            if (saved is null)
            {
                return (null, null, "Could not save the payment bill.");
            }

            return (bill.Link, saved, null);
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "TuwaiqPay start failed for {OrderNumber}", pending.OrderNumber);
            return (null, null, "Could not start card payment. Try again or use cash on delivery.");
        }
    }

    public async Task<(OrderDto? Order, string? Error)> ConfirmAsync(string orderNumber, string? phone)
    {
        return await _orders.GetTuwaiqPaidAsync(orderNumber, phone);
    }

    public async Task<(bool Ok, string? Error)> HandleWebhookAsync(
        string? signatureHeader,
        string rawBody,
        string ip,
        string? userAgent)
    {
        if (!string.IsNullOrWhiteSpace(_settings.WebhookSecret))
        {
            if (!string.Equals(signatureHeader?.Trim(), _settings.WebhookSecret.Trim(), StringComparison.Ordinal))
            {
                _log.LogWarning("TuwaiqPay webhook rejected: bad signature from {Ip}", ip);
                return (false, "Unauthorized");
            }
        }

        JsonNode? root;

        try
        {
            root = JsonNode.Parse(rawBody);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "TuwaiqPay webhook invalid JSON");
            return (false, "Invalid payload");
        }

        var details = root?["transactionDetails"];
        var transactionId = details?["transactionId"]?.GetValue<string>();
        var merchantTransactionId = details?["merchantTransactionId"]?.GetValue<string>();
        var status = details?["transactionStatus"]?.GetValue<string>() ?? "";
        var bill = details?["bill"];
        var billId = bill?["id"]?.GetValue<long?>();
        var amount = bill?["amount"]?.GetValue<decimal?>();
        var billStatus = bill?["status"]?.GetValue<string>() ?? "";

        var paid =
            billStatus.Equals("PAID", StringComparison.OrdinalIgnoreCase)
            || status.Equals("PENDING_SETTLEMENT", StringComparison.OrdinalIgnoreCase)
            || status.Equals("SETTLED", StringComparison.OrdinalIgnoreCase)
            || status.Equals("APPROVED", StringComparison.OrdinalIgnoreCase);

        if (!paid)
        {
            _log.LogInformation("TuwaiqPay webhook ignored status {Status} bill {BillStatus}", status, billStatus);
            return (true, null);
        }

        var (order, ads, error) = await _orders.MarkTuwaiqPaidAsync(transactionId, merchantTransactionId, billId, amount);

        if (order is null)
        {
            _log.LogWarning("TuwaiqPay webhook order miss tx={Tx} mtx={Mtx} err={Error}", transactionId, merchantTransactionId, error);
            return (false, error ?? "Order not found");
        }

        try
        {
            // The owner's test payments are not reported as sales to the ads.
            if (!await _activity.IsOwnerOrderAsync(order.OrderNumber, ip))
            {
                await Task.WhenAll(
                    _tiktok.SendPurchaseAsync(order, ip, userAgent, ads?.Ttclid, ads?.Ttp, ads?.PageUrl),
                    _snap.SendPurchaseAsync(order, ip, userAgent, ads?.ScClickId, ads?.ScCookie1, ads?.PageUrl));
            }
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "TuwaiqPay ads tracking failed for {OrderNumber}", order.OrderNumber);
        }

        // Paid, so the order is real: book the carrier now. A failure is saved on the
        // order for the admin and never turns the payment notice into an error.
        if (_shipments.AutoShipPaid)
        {
            try
            {
                await _shipments.ShipAsync(order.OrderNumber);
            }
            catch (Exception ex)
            {
                _log.LogWarning(ex, "Auto shipment failed for {OrderNumber}", order.OrderNumber);
            }
        }

        return (true, null);
    }

    private async Task<string> AuthenticateAsync()
    {
        var client = _http.CreateClient();
        var body = new
        {
            username = _settings.Username,
            userNameType = string.IsNullOrWhiteSpace(_settings.UserNameType) ? "MOBILE" : _settings.UserNameType,
            password = _settings.Password
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{_settings.BaseUrl.TrimEnd('/')}/api/v1/auth/authenticate")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        request.Headers.TryAddWithoutValidation("X-Language", "ar");

        using var response = await client.SendAsync(request);
        var text = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("TuwaiqPay auth failed: " + text);
        }

        var json = JsonNode.Parse(text);
        var token = json?["data"]?["access_token"]?.GetValue<string>();

        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException("TuwaiqPay auth missing token: " + text);
        }

        return token;
    }

    private async Task<TuwaiqBillResult> CreateBillAsync(string token, OrderDto order, CreateOrderRequest request)
    {
        var phone = NormalizeMobile(request.Phone);
        var redirect = $"{_settings.SiteUrl.TrimEnd('/')}/checkout?tuwaiq=done&order={Uri.EscapeDataString(order.OrderNumber)}";
        var body = new
        {
            amount = order.Total,
            supportedPaymentMethods = _settings.PaymentMethods?.Length > 0
                ? _settings.PaymentMethods
                : ["VISA", "MASTER", "MADA", "AMEX"],
            description = $"Order {order.OrderNumber}",
            customerName = request.FullName.Trim(),
            customerMobilePhone = phone,
            includeVat = false,
            continueWithMaxCharge = false,
            english = false,
            redirectUrl = redirect
        };

        var client = _http.CreateClient();
        using var httpRequest = new HttpRequestMessage(HttpMethod.Post, $"{_settings.BaseUrl.TrimEnd('/')}/api/v1/integration/bills")
        {
            Content = new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json")
        };
        httpRequest.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        httpRequest.Headers.TryAddWithoutValidation("X-Language", "ar");

        using var response = await client.SendAsync(httpRequest);
        var text = await response.Content.ReadAsStringAsync();

        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException("TuwaiqPay create bill failed: " + text);
        }

        var json = JsonNode.Parse(text)?["data"];
        var link = json?["link"]?.GetValue<string>();
        var transactionId = json?["transactionId"]?.GetValue<string>();
        var merchantTransactionId = json?["merchantTransactionId"]?.GetValue<string>();
        var billId = json?["billId"]?.GetValue<long?>();

        if (string.IsNullOrWhiteSpace(link) || string.IsNullOrWhiteSpace(transactionId))
        {
            throw new InvalidOperationException("TuwaiqPay create bill missing link: " + text);
        }

        return new TuwaiqBillResult(link, transactionId, merchantTransactionId ?? "", billId);
    }

    private static string NormalizeMobile(string? phone)
    {
        var digits = OrderService.NormalizePhone(phone);

        if (digits.StartsWith("966", StringComparison.Ordinal))
        {
            return "+" + digits;
        }

        if (digits.Length >= 9)
        {
            return "+966" + digits[^9..];
        }

        return string.IsNullOrWhiteSpace(phone) ? "+966500000000" : phone.Trim();
    }

    private sealed record TuwaiqBillResult(string Link, string TransactionId, string MerchantTransactionId, long? BillId);
}
