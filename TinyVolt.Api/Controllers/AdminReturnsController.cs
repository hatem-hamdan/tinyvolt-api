using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyVolt.Business.Services;

namespace TinyVolt.Api.Controllers;

[ApiController]
[Authorize]
[EnableRateLimiting("returns")]
[Route("api/admin/returns")]
public class AdminReturnsController : ControllerBase
{
    private readonly ReturnService _returns;

    public AdminReturnsController(ReturnService returns)
    {
        _returns = returns;
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var (items, error) = await _returns.ListAsync(userId);

        if (items is null)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = error });
        }

        return Ok(items);
    }

    [HttpPost("{returnNumber}/reject")]
    public async Task<IActionResult> Reject(string returnNumber)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var (ok, error) = await _returns.RejectAsync(userId, returnNumber);

        return Result(ok, error);
    }

    [HttpPost("{returnNumber}/refund")]
    public async Task<IActionResult> Refund(string returnNumber)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var (ok, error) = await _returns.RefundAsync(userId, returnNumber);

        return Result(ok, error);
    }

    private IActionResult Result(bool ok, string? error)
    {
        if (ok)
        {
            return Ok(new { message = "Updated." });
        }

        if (error == "Not allowed.")
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = error });
        }

        if (error == "Return not found.")
        {
            return NotFound(new { message = error });
        }

        return BadRequest(new { message = error });
    }

    private bool TryGetUserId(out int userId)
    {
        return int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
    }
}
