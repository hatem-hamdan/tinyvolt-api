using System.Collections.Concurrent;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json.Nodes;
using Microsoft.Extensions.Logging;

namespace TinyVolt.Business.Services;

// Talks to the Mapit Ship REST API (docs: documenter.getpostman.com/view/18648785/2sBYB2qSmk).
// Every answer has { status, success, message, body }; the HTTP code is not reliable,
// so success and status are read from the body.
public class MapitService
{
    private readonly MapitSettings _settings;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<MapitService> _log;

    public MapitService(MapitSettings settings, IHttpClientFactory http, ILogger<MapitService> log)
    {
        _settings = settings;
        _http = http;
        _log = log;
    }

    public bool IsConfigured => !string.IsNullOrWhiteSpace(_settings.ApiKey);

    public Task<(JsonNode? Body, string? Error)> GetWarehousesAsync() =>
        SendAsync(HttpMethod.Get, "/api/v1/rest/warehouse?page=1&limit=100", null);

    public Task<(JsonNode? Body, string? Error)> SearchCitiesAsync(string search) =>
        SendAsync(HttpMethod.Get, "/api/v1/rest/city?page=1&limit=100&searchKey=" + Uri.EscapeDataString(search), null);

    // Mapit names found for our Arabic city names, kept for the life of the server.
    private static readonly ConcurrentDictionary<string, string> CityCache = new();

    // Our store saves the city in Arabic ("ينبع البحر"); Mapit wants its own English
    // name_en ("Yanbu Al Baher"), exactly. Search by the Arabic name and keep only an
    // exact match, so a wrong city is never sent.
    // Store names that Mapit writes differently (checked against Mapit's list, Dec 2026).
    private static readonly Dictionary<string, string> CityAliases = new()
    {
        ["محايل عسير"] = "محايل",
        ["العويقيلة"] = "العويقيلية",
        ["الشنان"] = "الشنانه",
    };

    public async Task<(string? NameEn, string? Error)> FindCityAsync(string arabicName)
    {
        var wanted = CityAliases.TryGetValue(arabicName.Trim(), out var alias) ? alias : arabicName.Trim();
        var key = NormalizeArabic(wanted);

        if (key.Length < 3)
        {
            return (null, $"City \"{arabicName}\" is too short to look up.");
        }

        if (CityCache.TryGetValue(key, out var cached))
        {
            return (cached, null);
        }

        // Mapit's search is a plain "contains", so a spelling difference hides the city:
        // try the name as written, then normalized, then a short start of it.
        var core = StripAl(key);
        var searches = new[] { wanted, key, core.Length >= 3 ? core[..3] : key }
            .Distinct()
            .ToList();
        string? lastError = null;

        foreach (var search in searches)
        {
            var (body, error) = await SearchCitiesAsync(search);
            lastError = error ?? lastError;

            foreach (var city in body?["docs"]?.AsArray() ?? new JsonArray())
            {
                var nameAr = NormalizeArabic(city?["name_ar"]?.ToString());
                var nameEn = city?["name_en"]?.ToString();

                if (!string.IsNullOrWhiteSpace(nameEn) && SameCity(nameAr, key))
                {
                    CityCache[key] = nameEn;
                    return (nameEn, null);
                }
            }
        }

        return (null, lastError ?? $"City \"{arabicName}\" was not found in Mapit's city list.");
    }

    // Same letters written differently count as the same: أ إ آ -> ا, ة -> ه, ى -> ي,
    // and a hamza on its own (عيون الجواء / عيون الجوا) is dropped.
    public static string NormalizeArabic(string? text)
    {
        var value = (text ?? "").Trim()
            .Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا')
            .Replace('ة', 'ه').Replace('ى', 'ي')
            .Replace("ء", "");

        return string.Join(' ', value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

    // Equal after dropping a leading "ال" and the spaces (ابو عريش / ابوعريش).
    private static bool SameCity(string left, string right) =>
        StripAl(left).Replace(" ", "") == StripAl(right).Replace(" ", "");

    // "اليدمة" and "يدمة" are the same place.
    private static string StripAl(string value) =>
        value.StartsWith("ال", StringComparison.Ordinal) && value.Length > 4 ? value[2..] : value;

    public Task<(JsonNode? Body, string? Error)> PricesAsync(string origin, string destination)
    {
        var body = new JsonObject
        {
            ["origin"] = origin,
            ["destination"] = destination,
            ["boxes"] = new JsonArray(Box())
        };

        return SendAsync(HttpMethod.Post, "/api/v1/rest/order/price-calculator", body);
    }

    // Creates the order on Mapit (status PENDING, no shipment yet). Returns Mapit's orderId.
    public async Task<(string? OrderId, string? Error)> CreateOrderAsync(JsonObject order)
    {
        order["warehouse"] = _settings.WarehouseId;
        order["boxes"] = new JsonArray(Box());
        var (body, error) = await SendAsync(HttpMethod.Post, "/api/v1/rest/order", order);
        return (body?["orderId"]?.ToString(), error ?? (body?["orderId"] is null ? "Mapit returned no order id." : null));
    }

    // The carriers that can take this order, cheapest first.
    public async Task<(JsonArray? Options, string? Error)> DeliveryOptionsAsync(string mapitOrderId)
    {
        var (body, error) = await SendAsync(HttpMethod.Get, $"/api/v1/rest/order/{Uri.EscapeDataString(mapitOrderId)}/delivery-options?serviceType=express", null);
        return (body?["deliveryCompany"] as JsonArray, error);
    }

    public async Task<string?> CreateShipmentAsync(string mapitOrderId, JsonNode deliveryOptionId)
    {
        var body = new JsonObject
        {
            ["orderId"] = mapitOrderId,
            ["deliveryOptionId"] = deliveryOptionId.DeepClone()
        };

        var (_, error) = await SendAsync(HttpMethod.Post, "/api/v1/rest/shipment", body);
        return error;
    }

    // Only before the carrier picks it up (else Mapit answers 764).
    public async Task<string?> CancelShipmentAsync(string shipmentIdOrTracking)
    {
        var (_, error) = await SendAsync(HttpMethod.Put, "/api/v1/rest/shipment/cancel", new JsonObject { ["shipmentId"] = shipmentIdOrTracking });
        return error;
    }

    // Only for an order with no shipment.
    public async Task<string?> CancelOrderAsync(string mapitOrderId)
    {
        var (_, error) = await SendAsync(HttpMethod.Put, "/api/v1/rest/order/cancel", new JsonObject { ["orderId"] = mapitOrderId });
        return error;
    }

    // The carrier to use: the preferred one (J&T by default) when it is offered,
    // otherwise the cheapest one that can collect the amount. The list is already door
    // delivery only (asked with ?serviceType=express): the serviceType in the answer is a
    // display name in the request's language (Arabic here), so it is not compared.
    public JsonNode? PickOption(JsonArray options, decimal amountToCollect)
    {
        bool CanCollect(JsonNode? o) =>
            amountToCollect <= 0
            || o?["maxCODValue"] is null
            || (decimal.TryParse(o["maxCODValue"]!.ToString(), out var max) && max >= amountToCollect);

        var express = options.Where(CanCollect).ToList();

        return express.FirstOrDefault(o => string.Equals(o?["deliveryCompanyName"]?.ToString(), _settings.PreferredCompany, StringComparison.OrdinalIgnoreCase))
            ?? express.FirstOrDefault();
    }

    private JsonObject Box() => new()
    {
        ["dimensions"] = new JsonObject
        {
            ["width"] = _settings.BoxWidth,
            ["length"] = _settings.BoxLength,
            ["height"] = _settings.BoxHeight
        },
        ["weight"] = _settings.BoxWeight
    };

    private async Task<(JsonNode? Body, string? Error)> SendAsync(HttpMethod method, string path, JsonNode? body)
    {
        if (!IsConfigured)
        {
            return (null, "Mapit API key is not set.");
        }

        using var request = new HttpRequestMessage(method, _settings.BaseUrl.TrimEnd('/') + path);
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", _settings.ApiKey);
        request.Headers.TryAddWithoutValidation("Accept-Language", "ar-SA");

        if (body is not null)
        {
            request.Content = new StringContent(body.ToJsonString(), Encoding.UTF8, "application/json");
        }

        try
        {
            var client = _http.CreateClient();
            client.Timeout = TimeSpan.FromSeconds(30);
            using var response = await client.SendAsync(request);
            var text = await response.Content.ReadAsStringAsync();
            var root = JsonNode.Parse(text);

            if (root?["success"]?.GetValue<bool>() == true)
            {
                return (root["body"], null);
            }

            var status = root?["status"]?.ToString() ?? ((int)response.StatusCode).ToString();
            var message = root?["message"]?.ToString() ?? "Mapit request failed.";
            _log.LogWarning("Mapit {Method} {Path} failed: {Status} {Message}", method, path, status, message);
            return (null, $"{status}: {message}");
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Mapit {Method} {Path} threw", method, path);
            return (null, "Could not reach Mapit.");
        }
    }
}
