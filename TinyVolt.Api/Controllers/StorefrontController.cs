using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyVolt.Business.Services;

namespace TinyVolt.Api.Controllers;

[ApiController]
[Route("api/storefront")]
public class StorefrontController : ControllerBase
{
    private readonly StorefrontService _storefront;

    public StorefrontController(StorefrontService storefront)
    {
        _storefront = storefront;
    }

    [HttpGet]
    public async Task<IActionResult> Get()
    {
        var info = await _storefront.GetInfoAsync();
        return Ok(new
        {
            mode = info.Mode,
            soldCount = info.SoldCount,
            rating = info.Rating,
            reviewCount = info.ReviewCount,
        });
    }

    [Authorize]
    [EnableRateLimiting("admin")]
    [HttpPost]
    public async Task<IActionResult> Set([FromBody] StorefrontRequest request)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Unauthorized();
        }

        var (mode, error) = await _storefront.SetAsync(userId, request.Mode);

        if (mode is null)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = error });
        }

        return Ok(new { mode });
    }
}

public class StorefrontRequest
{
    public string Mode { get; set; } = StorefrontService.Main;
}
