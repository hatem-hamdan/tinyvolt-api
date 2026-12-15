using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Text.Json.Nodes;
using Microsoft.AspNetCore.RateLimiting;
using TinyVolt.Api;
using TinyVolt.Business;
using TinyVolt.Business.Services;

namespace TinyVolt.Api.Controllers;

[ApiController]
[AllowAnonymous]
[Route("api/webhooks")]
public class WebhooksController : ControllerBase
{
    private readonly TuwaiqPayService _tuwaiq;
    private readonly TuwaiqPaySettings _settings;
    private readonly ShipmentService _shipments;
    private readonly OrderLinks _links;
    private readonly ILogger<WebhooksController> _log;

    public WebhooksController(
        TuwaiqPayService tuwaiq,
        TuwaiqPaySettings settings,
        ShipmentService shipments,
        OrderLinks links,
        ILogger<WebhooksController> log)
    {
        _tuwaiq = tuwaiq;
        _settings = settings;
        _shipments = shipments;
        _links = links;
        _log = log;
    }

    // Mapit shipment notices. The x-api-key header must carry the key shown in the admin
    // board. No rate limit: Mapit sends every notice once and from the same servers.
    [HttpPost("mapit")]
    public async Task<IActionResult> Mapit()
    {
        Request.Headers.TryGetValue("x-api-key", out var key);

        if (!_links.VerifyMapitWebhook(key.ToString()))
        {
            return Unauthorized(new { message = "Unauthorized" });
        }

        using var reader = new StreamReader(Request.Body);
        var raw = await reader.ReadToEndAsync();

        try
        {
            var payload = JsonNode.Parse(raw);

            if (payload is not null)
            {
                await _shipments.ApplyWebhookAsync(payload);
            }
        }
        catch (Exception ex)
        {
            // Answer 200 anyway: Mapit would not resend, and the log keeps the reason.
            _log.LogWarning(ex, "Mapit notice could not be applied: {Raw}", raw.Length > 500 ? raw[..500] : raw);
        }

        return Ok(new { message = "ok" });
    }

    [EnableRateLimiting("pay")]
    [HttpPost("tuwaiqpay")]
    public async Task<IActionResult> TuwaiqPay()
    {
        using var reader = new StreamReader(Request.Body);
        var raw = await reader.ReadToEndAsync();
        var headerName = string.IsNullOrWhiteSpace(_settings.WebhookHeaderName) ? "x-signature" : _settings.WebhookHeaderName;
        Request.Headers.TryGetValue(headerName, out var signature);

        var (ok, error) = await _tuwaiq.HandleWebhookAsync(
            signature.ToString(),
            raw,
            ClientIp.Of(HttpContext),
            Request.Headers.UserAgent.ToString());

        if (!ok)
        {
            if (string.Equals(error, "Unauthorized", StringComparison.Ordinal))
            {
                return Unauthorized(new { message = error });
            }

            return BadRequest(new { message = error ?? "Webhook failed" });
        }

        return Ok(new { message = "ok" });
    }
}
