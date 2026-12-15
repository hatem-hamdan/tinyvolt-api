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
        SendAsync(HttpMethod.Get, "/api/v1/rest/city?page=1&limit=20&searchKey=" + Uri.EscapeDataString(search), null);

    // Mapit names found for our Arabic city names, kept for the life of the server.
    private static readonly ConcurrentDictionary<string, string> CityCache = new();

    // Our store saves the city in Arabic ("ينبع البحر"); Mapit wants its own English
    // name_en ("Yanbu Al Baher"), exactly. Search by the Arabic name and keep only an
    // exact match, so a wrong city is never sent.
    public async Task<(string? NameEn, string? Error)> FindCityAsync(string arabicName)
    {
        var key = NormalizeArabic(arabicName);

        if (key.Length < 3)
        {
            return (null, $"City \"{arabicName}\" is too short to look up.");
        }

        if (CityCache.TryGetValue(key, out var cached))
        {
            return (cached, null);
        }

        var (body, error) = await SearchCitiesAsync(arabicName.Trim());

        if (body is null)
        {
            return (null, error);
        }

        foreach (var city in body["docs"]?.AsArray() ?? new JsonArray())
        {
            var nameAr = city?["name_ar"]?.ToString() ?? "";
            var nameEn = city?["name_en"]?.ToString();

            if (!string.IsNullOrWhiteSpace(nameEn) && NormalizeArabic(nameAr) == key)
            {
                CityCache[key] = nameEn;
                return (nameEn, null);
            }
        }

        return (null, $"City \"{arabicName}\" was not found in Mapit's city list.");
    }

    // Same letters written differently count as the same: أ إ آ -> ا, ة -> ه, ى -> ي.
    public static string NormalizeArabic(string? text)
    {
        var value = (text ?? "").Trim()
            .Replace('أ', 'ا').Replace('إ', 'ا').Replace('آ', 'ا')
            .Replace('ة', 'ه').Replace('ى', 'ي');

        return string.Join(' ', value.Split(' ', StringSplitOptions.RemoveEmptyEntries));
    }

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
