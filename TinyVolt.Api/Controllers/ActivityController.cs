using System.Security.Claims;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyVolt.Business.DTOs;
using TinyVolt.Business.Services;
using TinyVolt.Api;

namespace TinyVolt.Api.Controllers;

[ApiController]
[EnableRateLimiting("activity")]
[Route("api/activity")]
public class ActivityController : ControllerBase
{
    private readonly ActivityService _activity;

    public ActivityController(ActivityService activity)
    {
        _activity = activity;
    }

    [HttpPost("visits")]
    public async Task<IActionResult> Visit()
    {
        await _activity.RecordVisitAsync(ClientIp.Of(HttpContext), CurrentUserId());
        return Ok(new { message = "Saved." });
    }

    [HttpGet("pixel")]
    public async Task<IActionResult> VisitPixel()
    {
        await _activity.RecordVisitAsync(ClientIp.Of(HttpContext), CurrentUserId());
        return File(PixelGif, "image/gif");
    }

    [HttpPost("cart")]
    public async Task<IActionResult> Cart(CartEventRequest request)
    {
        var (ok, error) = await _activity.RecordCartAsync(request, ClientIp.Of(HttpContext), CurrentUserId());

        if (!ok)
        {
            return BadRequest(new { message = error });
        }

        return Ok(new { message = "Saved." });
    }

    [HttpGet("cart-pixel")]
    public async Task<IActionResult> CartPixel([FromQuery] int variantId, [FromQuery] int quantity = 1)
    {
        await _activity.RecordCartAsync(
            new CartEventRequest { VariantID = variantId, Quantity = Math.Max(1, quantity) },
            ClientIp.Of(HttpContext),
            CurrentUserId());
        return File(PixelGif, "image/gif");
    }

    private static readonly byte[] PixelGif = Convert.FromBase64String("R0lGODlhAQABAIAAAAAAAP///yH5BAEAAAAALAAAAAABAAEAAAIBRAA7");

    private int? CurrentUserId()
    {
        var value = User.FindFirstValue(ClaimTypes.NameIdentifier);
        return int.TryParse(value, out var userId) ? userId : null;
    }
}
