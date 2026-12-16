using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TinyVolt.Business.DTOs;
using TinyVolt.DataAccess;

namespace TinyVolt.Business.Services;

public class ReturnService
{
    public const int WindowDays = 7; // Saudi e-commerce law: 7 days from delivery

    private readonly TinyVoltContext _db;
    private readonly OrderService _orders;
    private readonly PayPalService _paypal;
    private readonly PayPalSettings _paypalSettings;
    private readonly ILogger<ReturnService> _log;

    public ReturnService(TinyVoltContext db, OrderService orders, PayPalService paypal, PayPalSettings paypalSettings, ILogger<ReturnService> log)
    {
        _db = db;
        _orders = orders;
        _paypal = paypal;
        _paypalSettings = paypalSettings;
        _log = log;
    }

    public async Task<(OrderDto? Order, string? Error)> RequestAsync(int userId, string orderNumber, CreateReturnRequest request)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();

        var order = await _db.Orders
            .Include(o => o.Items)
            .Include(o => o.Returns).ThenInclude(r => r.Items)
            .FirstOrDefaultAsync(o => o.OrderNumber == orderNumber && o.UserID == userId);

        if (order is null)
        {
            return (null, "Order not found.");
        }

        // A return (a defect, or an unused piece) is asked for after delivery, within 7 days.
        if (order.Status != "Delivered")
        {
            return (null, "Returns open once the order is delivered.");
        }

        var deliveredAt = order.DeliveredAt ?? order.CreatedAt;

        if (deliveredAt < DateTime.UtcNow.AddDays(-WindowDays))
        {
            return (null, "This order is outside the 7-day return window.");
        }

        var wanted = request.Items
            .GroupBy(i => i.OrderItemID)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

        if (wanted.Count == 0 || wanted.Values.Any(q => q < 1))
        {
            return (null, "Choose at least one item to return.");
        }

        foreach (var pair in wanted)
        {
            var line = order.Items.FirstOrDefault(i => i.OrderItemID == pair.Key);

            if (line is null)
            {
                return (null, "One of these items is not on the order.");
            }

            var used = order.Returns
                .Where(r => r.Status != "Rejected")
                .SelectMany(r => r.Items)
                .Where(i => i.OrderItemID == pair.Key)
                .Sum(i => i.Quantity);

            if (pair.Value > line.Quantity - used)
            {
                return (null, "You can only return the quantity you bought.");
            }
        }

        var created = new ReturnRequest
        {
            ReturnNumber = await NewNumberAsync(),
            OrderID = order.OrderID,
            UserID = userId,
            Status = "Requested",
            Reason = request.Reason.Trim(),
            CreatedAt = DateTime.UtcNow
        };

        foreach (var pair in wanted)
        {
            created.Items.Add(new ReturnLine
            {
                OrderItemID = pair.Key,
                Quantity = pair.Value
            });
        }

        _db.Returns.Add(created);
        await _db.SaveChangesAsync();
        await tx.CommitAsync();

        _log.LogInformation("Return {ReturnNumber} requested on order {OrderNumber} by user {UserId}", created.ReturnNumber, order.OrderNumber, userId);

        return (await _orders.GetByNumberAsync(userId, order.OrderNumber), null);
    }

    public async Task<(OrderDto? Order, string? Error)> RequestByPhoneAsync(string orderNumber, string phone, CreateReturnRequest request)
    {
        var digits = OrderService.NormalizePhone(phone);
        var number = (orderNumber ?? "").Trim();

        if (number.Length < 4 || digits.Length < 9)
        {
            return (null, "Order not found.");
        }

        var order = await _db.Orders.AsNoTracking().FirstOrDefaultAsync(o => o.OrderNumber == number);

        if (order is null || OrderService.NormalizePhone(order.Phone) != digits)
        {
            return (null, "Order not found.");
        }

        return await RequestAsync(order.UserID, order.OrderNumber, request);
    }

    public async Task<(List<ReturnAdminDto>? Items, string? Error)> ListAsync(int userId)
    {
        if (!await IsAdminAsync(userId))
        {
            return (null, "Not allowed.");
        }

        var rows = await _db.Returns
            .AsNoTracking()
            .Include(r => r.Order).ThenInclude(o => o.Items)
            .Include(r => r.Items)
            .OrderByDescending(r => r.CreatedAt)
            .Take(100)
            .ToListAsync();

        return (rows.Select(r =>
        {
            var mapped = OrderService.MapReturn(r.Order, r);

            return new ReturnAdminDto
            {
                ReturnNumber = mapped.ReturnNumber,
                OrderNumber = r.Order.OrderNumber,
                Email = r.Order.Email,
                PaymentMethod = r.Order.PaymentMethod,
                ManualRefund = string.IsNullOrWhiteSpace(r.Order.PaypalOrderId),
                Status = mapped.Status,
                Reason = mapped.Reason,
                Currency = mapped.Currency,
                Amount = mapped.Amount,
                CreatedAt = mapped.CreatedAt,
                Items = mapped.Items
            };
        }).ToList(), null);
    }

    public async Task<(bool Ok, string? Error)> RejectAsync(int userId, string returnNumber)
    {
        if (!await IsAdminAsync(userId))
        {
            return (false, "Not allowed.");
        }

        var row = await _db.Returns.FirstOrDefaultAsync(r => r.ReturnNumber == returnNumber);

        if (row is null)
        {
            return (false, "Return not found.");
        }

        if (row.Status != "Requested")
        {
            return (false, "This return can no longer be rejected.");
        }

        row.Status = "Rejected";
        row.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        _log.LogInformation("Return {ReturnNumber} rejected by user {UserId}", returnNumber, userId);

        return (true, null);
    }

    public async Task<(bool Ok, string? Error)> RefundAsync(int userId, string returnNumber)
    {
        if (!await IsAdminAsync(userId))
        {
            return (false, "Not allowed.");
        }

        var row = await _db.Returns
            .Include(r => r.Items)
            .Include(r => r.Order).ThenInclude(o => o.Items)
            .Include(r => r.Order).ThenInclude(o => o.Returns).ThenInclude(x => x.Items)
            .FirstOrDefaultAsync(r => r.ReturnNumber == returnNumber);

        if (row is null)
        {
            return (false, "Return not found.");
        }

        if (row.Status == "Refunded")
        {
            return (true, null);
        }

        if (row.Status != "Requested")
        {
            return (false, "This return can no longer be refunded.");
        }

        var amount = OrderService.RefundAmount(row.Order, row);

        if (amount <= 0)
        {
            return (false, "This return has nothing to refund.");
        }

        // PayPal orders are refunded through the PayPal API. Tuwaiq Pay has no refund API
        // and cash orders have nothing to reverse online, so for those the admin sends the
        // money back by hand (Tuwaiq app, bank transfer) and this call only records it.
        var manual = string.IsNullOrWhiteSpace(row.Order.PaypalOrderId);

        if (!manual)
        {
            if (!_paypalSettings.IsConfigured)
            {
                return (false, "PayPal is not configured yet.");
            }

            var (ok, error) = await _paypal.RefundAsync(row.Order.PaypalOrderId!, amount, row.Order.Currency);

            if (!ok)
            {
                _log.LogWarning("PayPal refund failed for return {ReturnNumber}: {Error}", returnNumber, error);
                return (false, error);
            }
        }

        await using var tx = await _db.Database.BeginTransactionAsync();

        foreach (var line in row.Items)
        {
            var item = row.Order.Items.FirstOrDefault(i => i.OrderItemID == line.OrderItemID);

            if (item is null)
            {
                continue;
            }

            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.Variants SET Stock = Stock + {line.Quantity} WHERE VariantID = {item.VariantID}");
        }

        row.Status = "Refunded";
        row.UpdatedAt = DateTime.UtcNow;
        await _db.SaveChangesAsync();
        await tx.CommitAsync();
        _log.LogInformation("Return {ReturnNumber} refunded {Amount} {Currency} ({How}) by user {UserId}", returnNumber, amount, row.Order.Currency, manual ? "manual" : "PayPal", userId);

        return (true, null);
    }

    private async Task<bool> IsAdminAsync(int userId)
    {
        return await _db.Users.AnyAsync(u => u.UserID == userId && u.Role == "Admin");
    }

    private async Task<string> NewNumberAsync()
    {
        while (true)
        {
            var number = "RT-" + RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8");

            if (!await _db.Returns.AnyAsync(r => r.ReturnNumber == number))
            {
                return number;
            }
        }
    }
}
