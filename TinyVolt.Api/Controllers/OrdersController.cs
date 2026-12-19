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
    private readonly TuwaiqPayService _tuwaiq;
    private readonly TuwaiqPaySettings _tuwaiqSettings;
    private readonly ReturnService _returns;
    private readonly TikTokEventsService _tiktok;
    private readonly SnapEventsService _snap;
    private readonly OrderLinks _links;
    private readonly ShipmentService _shipments;
    private readonly ActivityService _activity;

    public OrdersController(
        OrderService orders,
        PayPalService paypal,
        PayPalSettings paypalSettings,
        TuwaiqPayService tuwaiq,
        TuwaiqPaySettings tuwaiqSettings,
        ReturnService returns,
        TikTokEventsService tiktok,
        SnapEventsService snap,
        OrderLinks links,
        ShipmentService shipments,
        ActivityService activity)
    {
        _activity = activity;
        _links = links;
        _shipments = shipments;
        _orders = orders;
        _paypal = paypal;
        _paypalSettings = paypalSettings;
        _tuwaiq = tuwaiq;
        _tuwaiqSettings = tuwaiqSettings;
        _returns = returns;
        _tiktok = tiktok;
        _snap = snap;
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

    [AllowAnonymous]
    [EnableRateLimiting("pay")]
    [HttpPost("tuwaiqpay/start")]
    public async Task<IActionResult> StartTuwaiqPay(CreateOrderRequest request)
    {
        if (!_tuwaiqSettings.IsConfigured)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "Card payment is not configured yet." });
        }

        int? userId = TryGetUserId(out var id) ? id : null;
        var (paymentLink, order, error) = await _tuwaiq.StartAsync(userId, request);

        if (paymentLink is null || order is null)
        {
            return BadRequest(new { message = error });
        }

        return Ok(new
        {
            paymentLink,
            orderNumber = order.OrderNumber,
            total = order.Total,
            shippingAmount = order.ShippingAmount,
            currency = order.Currency
        });
    }

    [AllowAnonymous]
    [EnableRateLimiting("pay")]
    [HttpPost("tuwaiqpay/confirm")]
    public async Task<IActionResult> ConfirmTuwaiqPay(ConfirmTuwaiqRequest request)
    {
        var (order, error) = await _tuwaiq.ConfirmAsync(request.OrderNumber, request.Phone);

        if (order is null)
        {
            return BadRequest(new { message = error });
        }

        return Ok(Keyed(order));
    }

    [AllowAnonymous]
    [EnableRateLimiting("pay")]
    [HttpPost("cod")]
    public async Task<IActionResult> CreateCod(CreateOrderRequest request)
    {
        int? userId = TryGetUserId(out var id) ? id : null;
        var (order, error, repeat) = await _orders.CreateCodAsync(userId, request);

        if (order is null)
        {
            return BadRequest(new { message = error });
        }

        // A repeated send got the first order back; its purchase was already reported to the ads.
        if (repeat)
        {
            return Ok(Keyed(order));
        }

        var ip = ClientIp.Of(HttpContext);
        var userAgent = Request.Headers.UserAgent.ToString();

        try
        {
            // The owner's test orders are not reported as sales to the ads.
            if (!await _activity.IsOwnerAsync(ip, userId))
            {
                await Task.WhenAll(
                    _tiktok.SendPurchaseAsync(order, ip, userAgent, request.Ttclid, request.Ttp, request.PageUrl),
                    _snap.SendPurchaseAsync(order, ip, userAgent, request.ScClickId, request.ScCookie1, request.PageUrl));
            }
        }
        catch (Exception)
        {
            // Order is already saved; ads tracking must not block checkout.
        }

        // Book the carrier in the background, so the customer does not wait for Mapit.
        // A failure is saved on the order and shows in the admin board with a retry button.
        if (_shipments.AutoShipCod)
        {
            var orderNumber = order.OrderNumber;
            var scopes = HttpContext.RequestServices.GetRequiredService<IServiceScopeFactory>();
            var log = HttpContext.RequestServices.GetRequiredService<ILogger<OrdersController>>();

            _ = Task.Run(async () =>
            {
                try
                {
                    using var scope = scopes.CreateScope();
                    await scope.ServiceProvider.GetRequiredService<ShipmentService>().ShipAsync(orderNumber);
                }
                catch (Exception ex)
                {
                    log.LogWarning(ex, "Auto shipment failed for COD {OrderNumber}", orderNumber);
                }
            });
        }

        return CreatedAtAction(nameof(GetByNumber), new { orderNumber = order.OrderNumber }, Keyed(order));
    }

    [AllowAnonymous]
    [EnableRateLimiting("activity")]
    [HttpPost("track")]
    public async Task<IActionResult> Track(TrackOrderRequest request)
    {
        var order = await _orders.TrackAsync(request.OrderNumber, request.Phone);

        return order is null
            ? NotFound(new { message = "Order not found." })
            : Ok(Keyed(order));
    }

    [AllowAnonymous]
    [EnableRateLimiting("activity")]
    [HttpGet("link/{orderNumber}")]
    public async Task<IActionResult> GetByLink(string orderNumber, [FromQuery] string? k)
    {
        // Same answer for a wrong key and a missing order, so the link reveals nothing.
        if (!_links.Verify(orderNumber, k))
        {
            return NotFound(new { message = "Order not found." });
        }

        var order = await _orders.GetByLinkAsync(orderNumber);

        return order is null ? NotFound(new { message = "Order not found." }) : Ok(Keyed(order));
    }

    [EnableRateLimiting("activity")]
    [HttpGet]
    public async Task<IActionResult> GetMine()
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        return Ok((await _orders.GetForUserAsync(userId)).Select(Keyed).ToList());
    }

    [HttpGet("{orderNumber}")]
    public async Task<IActionResult> GetByNumber(string orderNumber)
    {
        if (!TryGetUserId(out var userId))
        {
            return Unauthorized();
        }

        var order = await _orders.GetByNumberAsync(userId, orderNumber);

        return order is null ? NotFound(new { message = "Order not found." }) : Ok(Keyed(order));
    }

    [AllowAnonymous]
    [EnableRateLimiting("returns")]
    [HttpPost("{orderNumber}/returns")]
    public async Task<IActionResult> RequestReturn(string orderNumber, CreateReturnRequest request)
    {
        OrderDto? order = null;
        string? error = "Order not found.";

        if (TryGetUserId(out var userId))
        {
            (order, error) = await _returns.RequestAsync(userId, orderNumber, request);
        }

        if (order is null && !string.IsNullOrWhiteSpace(request.Phone))
        {
            (order, error) = await _returns.RequestByPhoneAsync(orderNumber, request.Phone, request);
        }

        if (order is null)
        {
            return error == "Order not found."
                ? NotFound(new { message = error })
                : BadRequest(new { message = error });
        }

        return Ok(Keyed(order));
    }

    [AllowAnonymous]
    [EnableRateLimiting("returns")]
    [HttpPost("{orderNumber}/cancel")]
    public async Task<IActionResult> Cancel(string orderNumber, CancelOrderRequest request)
    {
        int? userId = TryGetUserId(out var id) ? id : null;
        var linkOk = !string.IsNullOrWhiteSpace(request.Key) && _links.Verify(orderNumber, request.Key);

        var (order, error) = await _orders.CancelAsync(userId, orderNumber, request.Phone, linkOk);

        if (order is null)
        {
            return error == "Order not found."
                ? NotFound(new { message = error })
                : BadRequest(new { message = error });
        }

        // Cancel the shipment on Mapit too, so the carrier does not come.
        try
        {
            await _shipments.CancelForOrderAsync(order.OrderNumber);
        }
        catch
        {
            // The customer's cancel stands; the admin board shows the shipment problem.
        }

        return Ok(Keyed(order));
    }

    private OrderDto Keyed(OrderDto order)
    {
        order.AccessKey = _links.Sign(order.OrderNumber);
        return order;
    }

    private bool TryGetUserId(out int userId)
    {
        return int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out userId);
    }
}
