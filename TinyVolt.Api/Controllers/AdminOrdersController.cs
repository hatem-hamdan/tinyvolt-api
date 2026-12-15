using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyVolt.Business;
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
    private readonly ShipmentService _shipments;
    private readonly OrderLinks _links;

    public AdminOrdersController(OrderService orders, ShipmentService shipments, OrderLinks links)
    {
        _orders = orders;
        _shipments = shipments;
        _links = links;
    }

    // Free test of the shipping steps on Mapit; nothing is charged or saved on the order.
    [HttpPost("{orderNumber}/ship-test")]
    public async Task<IActionResult> ShipTest(string orderNumber)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        if (!await _shipments.IsAdminAsync(userId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Not allowed." });
        }

        return Ok(await _shipments.DryRunAsync(orderNumber));
    }

    // What to paste in Mapit (Account > Settings > Webhook): the URL and the API key.
    // Shown only to the admin; the key is made from the server's own secret.
    [HttpGet("mapit-webhook")]
    public async Task<IActionResult> MapitWebhook()
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        if (!await _shipments.IsAdminAsync(userId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Not allowed." });
        }

        return Ok(new
        {
            url = "https://tinyvolt-api.onrender.com/api/webhooks/mapit",
            key = _links.MapitWebhookKey()
        });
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

        // Cancelled here: cancel the shipment on Mapit too (it records its own problems).
        if (request.Status == "Cancelled")
        {
            await _shipments.CancelForOrderAsync(order.OrderNumber);
            (order, _) = await _orders.GetByNumberForAdminAsync(userId, orderNumber);
        }

        return Ok(order);
    }

    // The "create shipment" button: sends the order to Mapit and books the carrier.
    [HttpPost("{orderNumber}/ship")]
    public async Task<IActionResult> Ship(string orderNumber)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        if (!await _shipments.IsAdminAsync(userId))
        {
            return StatusCode(StatusCodes.Status403Forbidden, new { message = "Not allowed." });
        }

        var (order, error) = await _shipments.ShipAsync(orderNumber);

        if (error is not null)
        {
            return BadRequest(new { message = error, order });
        }

        return Ok(order);
    }

    private bool TryGetUserId(out int userId)
    {
        return int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
    }
}
