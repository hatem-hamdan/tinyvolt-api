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

    public TikTokController(TikTokEventsService tiktok)
    {
        _tiktok = tiktok;
    }

    [HttpPost("events")]
    public async Task<IActionResult> Events(TikTokBrowserEvent request)
    {
        var email = User.FindFirstValue(ClaimTypes.Email);
        var externalId = string.IsNullOrWhiteSpace(email) ? User.FindFirstValue(ClaimTypes.NameIdentifier) : email;
        await _tiktok.SendBrowserEventAsync(request, email, externalId, ClientIp.Of(HttpContext), Request.Headers.UserAgent.ToString());
        return Ok(new { message = "Saved." });
    }
}
