using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyVolt.Api;
using TinyVolt.Business.Services;

namespace TinyVolt.Api.Controllers;

[ApiController]
[Authorize]
[EnableRateLimiting("admin")]
[Route("api/admin/activity")]
public class AdminActivityController : ControllerBase
{
    private readonly ActivityService _activity;

    public AdminActivityController(ActivityService activity)
    {
        _activity = activity;
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Unauthorized();
        }

        var activity = await _activity.ListAsync(userId, ClientIp.Of(HttpContext));

        if (activity is null)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Not allowed." });
        }

        return Ok(activity);
    }
}
