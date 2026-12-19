using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyVolt.Business.DTOs;
using TinyVolt.Business.Services;
using TinyVolt.Api;

namespace TinyVolt.Api.Controllers;

[ApiController]
[EnableRateLimiting("activity")]
[Route("api/tiktok")]
public class TikTokController : ControllerBase
{
    private readonly TikTokEventsService _tiktok;
    private readonly SnapEventsService _snap;
    private readonly ActivityService _activity;

    public TikTokController(TikTokEventsService tiktok, SnapEventsService snap, ActivityService activity)
    {
        _tiktok = tiktok;
        _snap = snap;
        _activity = activity;
    }

    [HttpPost("events")]
    public async Task<IActionResult> Events(TikTokBrowserEvent request)
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        var externalId = string.IsNullOrWhiteSpace(email) ? User.FindFirstValue(ClaimTypes.NameIdentifier) : email;
        var ip = ClientIp.Of(HttpContext);
        var userAgent = Request.Headers.UserAgent.ToString();
        int? userId = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : null;

        // The owner's own tests are not customers: send nothing to the ads.
        if (await _activity.IsOwnerAsync(ip, userId))
        {
            return Ok(new { message = "Saved." });
        }

        await Task.WhenAll(
            _tiktok.SendBrowserEventAsync(request, email, externalId, ip, userAgent),
            _snap.SendBrowserEventAsync(request, ip, userAgent));
        return Ok(new { message = "Saved." });
    }
}
