using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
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

    public WebhooksController(TuwaiqPayService tuwaiq, TuwaiqPaySettings settings)
    {
        _tuwaiq = tuwaiq;
        _settings = settings;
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
