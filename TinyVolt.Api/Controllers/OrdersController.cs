using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyVolt.Api;
using TinyVolt.Business;
using TinyVolt.Business.DTOs;
using TinyVolt.Business.Services;

namespace TinyVolt.Api.Controllers;

[ApiController]
[Authorize]
[Route("api/orders")]
public class OrdersController : ControllerBase
{
    private readonly OrderService _orders;
    private readonly PayPalService _paypal;
    private readonly PayPalSettings _paypalSettings;
    private readonly TamPayService _tampay;
    private readonly TamPaySettings _tampaySettings;
    private readonly ReturnService _returns;
    private readonly TikTokEventsService _tiktok;

    public OrdersController(
        OrderService orders,
        PayPalService paypal,
        PayPalSettings paypalSettings,
        TamPayService tampay,
        TamPaySettings tampaySettings,
        ReturnService returns,
        TikTokEventsService tiktok)
    {
        _orders = orders;
        _paypal = paypal;
        _paypalSettings = paypalSettings;
        _tampay = tampay;
        _tampaySettings = tampaySettings;
        _returns = returns;
        _tiktok = tiktok;
    }

    [EnableRateLimiting("pay")]
    [HttpPost("paypal")]
    public async Task<IActionResult> StartPayPal(CreateOrderRequest request)
    {
        if (!_paypalSettings.IsConfigured)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "PayPal is not configured yet." });
        }

        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var (paypalOrderId, error) = await _paypal.StartAsync(userId, request);

        if (paypalOrderId is null)
        {
            return BadRequest(new { message = error });
        }

        return Ok(new { paypalOrderId });
    }

    [EnableRateLimiting("pay")]
    [HttpPost("paypal/capture")]
    public async Task<IActionResult> CapturePayPal(CapturePayPalRequest request)
    {
        if (!_paypalSettings.IsConfigured)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "PayPal is not configured yet." });
        }

        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var (order, error) = await _paypal.CaptureAsync(userId, request);

        if (order is null)
        {
            return BadRequest(new { message = error });
        }

        await _tiktok.SendPurchaseAsync(
            order,
            ClientIp.Of(HttpContext),
            Request.Headers.UserAgent.ToString(),
            request.Ttclid,
            request.Ttp,
            request.PageUrl);

        return CreatedAtAction(nameof(GetByNumber), new { orderNumber = order.OrderNumber }, order);
    }

    [EnableRateLimiting("pay")]
    [HttpPost("tampay")]
    public async Task<IActionResult> StartTamPay(CreateOrderRequest request)
    {
        if (!_tampaySettings.IsConfigured)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "Payment is not configured yet." });
        }

        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var (url, tampayOrderId, error) = await _tampay.StartAsync(userId, request);

        if (url is null)
        {
            return BadRequest(new { message = error });
        }

        return Ok(new { url, tampayOrderId });
    }

    [EnableRateLimiting("pay")]
    [HttpPost("tampay/confirm")]
    public async Task<IActionResult> ConfirmTamPay(ConfirmTamPayRequest request)
    {
        if (!_tampaySettings.IsConfigured)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "Payment is not configured yet." });
        }

        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var (order, error) = await _tampay.ConfirmAsync(userId, request);

        if (order is null)
        {
            return BadRequest(new { message = error });
        }

        await _tiktok.SendPurchaseAsync(
            order,
            ClientIp.Of(HttpContext),
            Request.Headers.UserAgent.ToString(),
            null,
            null,
            null);

        return CreatedAtAction(nameof(GetByNumber), new { orderNumber = order.OrderNumber }, order);
    }

    [HttpGet]
    public async Task<IActionResult> GetMine()
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        return Ok(await _orders.GetForUserAsync(userId));
    }

    [HttpGet("{orderNumber}")]
    public async Task<IActionResult> GetByNumber(string orderNumber)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var order = await _orders.GetByNumberAsync(userId, orderNumber);

        return order is null ? NotFound(new { message = "Order not found." }) : Ok(order);
    }

    [EnableRateLimiting("returns")]
    [HttpPost("{orderNumber}/returns")]
    public async Task<IActionResult> RequestReturn(string orderNumber, CreateReturnRequest request)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var (order, error) = await _returns.RequestAsync(userId, orderNumber, request);

        if (order is null)
        {
            return error == "Order not found."
                ? NotFound(new { message = error })
                : BadRequest(new { message = error });
        }

        return Ok(order);
    }

    private bool TryGetUserId(out int userId)
    {
        return int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
    }
}
