using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyVolt.Business.DTOs;
using TinyVolt.Business.Services;

namespace TinyVolt.Api.Controllers;

[ApiController]
[Authorize]
[EnableRateLimiting("admin")]
[Route("api/admin/orders")]
public class AdminOrdersController : ControllerBase
{
    private readonly OrderService _orders;

    public AdminOrdersController(OrderService orders)
    {
        _orders = orders;
    }

    [HttpGet]
    public async Task<IActionResult> List()
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var (orders, error) = await _orders.GetAllForAdminAsync(userId);

        if (orders is null)
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = error });
        }

        return Ok(orders);
    }

    [HttpGet("{orderNumber}")]
    public async Task<IActionResult> GetByNumber(string orderNumber)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var (order, error) = await _orders.GetByNumberForAdminAsync(userId, orderNumber);

        if (order is null)
        {
            return error == "Not allowed."
                ? StatusCode(StatusCodes.Status403Forbidden, new { message = error })
                : NotFound(new { message = error });
        }

        return Ok(order);
    }

    [HttpPatch("{orderNumber}")]
    public async Task<IActionResult> Update(string orderNumber, UpdateOrderAdminRequest request)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var (order, error) = await _orders.UpdateForAdminAsync(userId, orderNumber, request);

        if (order is null)
        {
            return error switch
            {
                "Not allowed." => StatusCode(StatusCodes.Status403Forbidden, new { message = error }),
                "Order not found." => NotFound(new { message = error }),
                _ => BadRequest(new { message = error })
            };
        }

        return Ok(order);
    }

    private bool TryGetUserId(out int userId)
    {
        return int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
    }
}
