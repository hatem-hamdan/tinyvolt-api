using System.Security.Cryptography;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TinyVolt.Business.DTOs;
using TinyVolt.DataAccess;

namespace TinyVolt.Business.Services;

public class OrderService
{
    public const decimal CodShippingSar = 17m;

    // Off the item total when a Saudi order has two pieces or more. Same value in catalog.js ARABIC_BUNDLE_OFF.
    public const decimal BundleOffSar = 19m;

    // Tuwaiq's fee, passed to the customer. Kept in ShippingAmount (the extra charge
    // for the chosen payment method); the store labels it "رسوم خدمة" for TuwaiqPay.
    public const decimal TuwaiqFeeSar = 1.45m;

    private readonly TinyVoltContext _db;
    private readonly ILogger<OrderService> _log;

    public OrderService(TinyVoltContext db, ILogger<OrderService> log)
    {
        _db = db;
        _log = log;
    }

    public async Task<(decimal? Total, string? Error)> QuoteAsync(int userId, CreateOrderRequest request)
    {
        var (order, error) = await BuildAsync(userId, request, "COD");

        return (order?.Total, error);
    }

    public async Task<(OrderDto? Order, string? Error)> SavePaidAsync(int userId, CreateOrderRequest request, string paypalOrderId)
    {
        var existing = await _db.Orders
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.PaypalOrderId == paypalOrderId);

        if (existing is not null)
        {
            return existing.UserID == userId
                ? (ToDto(existing), null)
                : (null, "This payment is already used.");
        }

        var (order, error) = await BuildAsync(userId, request, "PayPal");

        if (order is null)
        {
            return (null, error);
        }

        order.PaypalOrderId = paypalOrderId;
        order.PaymentMethod = "PayPal";
        var (saved, saveError) = await PersistAsync(order, takeStock: true);

        if (saved is null)
        {
            return (null, saveError);
        }

        _log.LogInformation("Order {OrderNumber} saved for user {UserId} total {Total} {Currency}", order.OrderNumber, userId, order.Total, order.Currency);

        return (saved, null);
    }

    public async Task<(OrderDto? Order, string? Error)> CreateTuwaiqPendingAsync(int? userId, CreateOrderRequest request)
    {
        var (order, error) = await BuildAsync(userId, request, "TuwaiqPay");

        if (order is null)
        {
            return (null, error);
        }

        order.Status = "Pending";
        order.PaymentMethod = "TuwaiqPay";
        order.TampayStatus = "pending";
        order.AdsPayload = PackAds(request);
        var (saved, pendingError) = await PersistAsync(order, takeStock: false);

        if (saved is null)
        {
            return (null, pendingError);
        }

        _log.LogInformation("Tuwaiq pending {OrderNumber} total {Total} for user {UserId}", order.OrderNumber, order.Total, userId);

        return (saved, null);
    }

    public async Task<OrderDto?> AttachTuwaiqBillAsync(string orderNumber, string transactionId, string merchantTransactionId, long? billId)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.OrderNumber == orderNumber && o.PaymentMethod == "TuwaiqPay");

        if (order is null)
        {
            return null;
        }

        order.TampayOrderId = transactionId;
        order.TuwaiqMerchantTxId = string.IsNullOrWhiteSpace(merchantTransactionId) ? null : merchantTransactionId;
        order.TuwaiqBillId = billId;
        order.TampayStatus = "pending";
        await _db.SaveChangesAsync();
        return ToDto(order);
    }

    public async Task<(OrderDto? Order, OrderAdsPayload? Ads, string? Error)> MarkTuwaiqPaidAsync(
        string? transactionId,
        string? merchantTransactionId,
        long? billId,
        decimal? amount)
    {
        Order? order = null;

        if (!string.IsNullOrWhiteSpace(transactionId))
        {
            order = await _db.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.TampayOrderId == transactionId);
        }

        if (order is null && !string.IsNullOrWhiteSpace(merchantTransactionId))
        {
            order = await _db.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.TuwaiqMerchantTxId == merchantTransactionId);
        }

        if (order is null && billId is > 0)
        {
            order = await _db.Orders
                .Include(o => o.Items)
                .FirstOrDefaultAsync(o => o.TuwaiqBillId == billId);
        }

        if (order is null)
        {
            return (null, null, "Order not found");
        }

        // Tuwaiq always sends bill.amount; a notice without it is not trusted.
        if (amount is not decimal paid)
        {
            return (null, null, "Amount missing");
        }

        if (Math.Abs(paid - order.Total) > 0.05m)
        {
            return (null, null, "Amount mismatch");
        }

        // The bill id in the notice must be the bill we created for this order.
        if (billId is > 0 && order.TuwaiqBillId is > 0 && billId != order.TuwaiqBillId)
        {
            return (null, null, "Bill mismatch");
        }

        // Already paid: a repeated notice changes nothing (the order may be shipped or cancelled by now).
        if (string.Equals(order.TampayStatus, "paid", StringComparison.OrdinalIgnoreCase))
        {
            return (ToDto(order), UnpackAds(order.AdsPayload), null);
        }

        await using var tx = await _db.Database.BeginTransactionAsync();
        await DeductPaidStockAsync(order);

        order.Status = "Placed";
        order.PaymentMethod = "TuwaiqPay";
        order.TampayStatus = "paid";
        var saveError = await SaveOrderAsync();

        if (saveError is not null)
        {
            return (null, null, saveError);
        }

        await tx.CommitAsync();
        await BumpSoldCountAsync();
        _log.LogInformation("Tuwaiq paid {OrderNumber} total {Total}", order.OrderNumber, order.Total);

        return (ToDto(order), UnpackAds(order.AdsPayload), null);
    }

    public async Task<(OrderDto? Order, string? Error)> GetTuwaiqPaidAsync(string orderNumber, string? phone)
    {
        var number = (orderNumber ?? "").Trim();

        if (number.Length < 4)
        {
            return (null, "Order not found.");
        }

        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.Returns).ThenInclude(r => r.Items)
            .FirstOrDefaultAsync(o => o.OrderNumber == number && o.PaymentMethod == "TuwaiqPay");

        if (order is null)
        {
            return (null, "Order not found.");
        }

        if (!string.IsNullOrWhiteSpace(phone))
        {
            var want = NormalizePhone(phone);
            var have = NormalizePhone(order.Phone);

            if (want.Length >= 9 && have != want)
            {
                return (null, "Order not found.");
            }
        }

        if (order.Status == "Pending" || !string.Equals(order.TampayStatus, "paid", StringComparison.OrdinalIgnoreCase))
        {
            return (null, "The payment is not confirmed yet.");
        }

        return (ToDto(order), null);
    }

    // Cash orders still open (not delivered or cancelled) allowed per phone number.
    public const int MaxOpenCodPerPhone = 2;

    public async Task<(OrderDto? Order, string? Error, bool Repeat)> CreateCodAsync(int? userId, CreateOrderRequest request)
    {
        var (order, error) = await BuildAsync(userId, request, "COD");

        if (order is null)
        {
            return (null, error, false);
        }

        var phone = NormalizePhone(order.Phone);

        if (phone.Length >= 9)
        {
            // Phones are stored as typed, so compare after NormalizePhone in memory.
            // Open cash orders are few, so this list stays small.
            var open = (await _db.Orders
                    .AsNoTracking()
                    .Include(o => o.Items)
                    .Include(o => o.Returns).ThenInclude(r => r.Items)
                    .Where(o => o.PaymentMethod == "COD"
                        && (o.Status == "Placed" || o.Status == "Preparing" || o.Status == "Shipped"))
                    .ToListAsync())
                .Where(o => NormalizePhone(o.Phone) == phone)
                .ToList();

            // Same order sent twice (double tap, or the page sent it again): give back the first one.
            var twin = open
                .Where(o => o.Total == order.Total && o.CreatedAt > DateTime.UtcNow.AddMinutes(-10))
                .OrderByDescending(o => o.CreatedAt)
                .FirstOrDefault();

            if (twin is not null)
            {
                _log.LogInformation("COD repeat for {OrderNumber} returned instead of a new order", twin.OrderNumber);
                return (ToDto(twin), null, true);
            }

            if (open.Count >= MaxOpenCodPerPhone)
            {
                _log.LogWarning("COD refused: phone already has {Count} open cash orders", open.Count);
                return (null, "This phone already has open cash orders. Contact us on WhatsApp.", false);
            }
        }

        order.Status = "Placed";
        order.PaymentMethod = "COD";
        order.AdsPayload = PackAds(request);
        var (saved, saveError) = await PersistAsync(order, takeStock: true);

        if (saved is null)
        {
            return (null, saveError, false);
        }

        _log.LogInformation("COD order {OrderNumber} saved for user {UserId} total {Total} {Currency}", order.OrderNumber, userId, order.Total, order.Currency);

        return (saved, null, false);
    }

    private async Task<(OrderDto? Order, string? Error)> PersistAsync(Order order, bool takeStock)
    {
        await using var tx = await _db.Database.BeginTransactionAsync();

        if (takeStock)
        {
            var stockError = await DeductStockAsync(order);

            if (stockError is not null)
            {
                return (null, stockError);
            }
        }

        _db.Orders.Add(order);
        var saveError = await SaveOrderAsync();

        if (saveError is not null)
        {
            return (null, saveError);
        }

        await tx.CommitAsync();

        if (order.Status == "Placed")
        {
            await BumpSoldCountAsync();
        }

        return (ToDto(order), null);
    }

    public const string SoldOutError = "This item just sold out.";

    // Takes the pieces from stock inside the caller's transaction.
    // The WHERE Stock >= qty makes two buyers of the last piece safe: only one UPDATE wins.
    private async Task<string?> DeductStockAsync(Order order)
    {
        foreach (var item in order.Items)
        {
            var rows = await _db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.Variants SET Stock = Stock - {item.Quantity} WHERE VariantID = {item.VariantID} AND Stock >= {item.Quantity}");

            if (rows == 0)
            {
                return SoldOutError;
            }
        }

        return null;
    }

    // A Tuwaiq customer has already paid, so the order must go through even if the
    // last piece was taken meanwhile: stock stops at 0 and the admin sorts it out.
    private async Task DeductPaidStockAsync(Order order)
    {
        foreach (var item in order.Items)
        {
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.Variants SET Stock = CASE WHEN Stock >= {item.Quantity} THEN Stock - {item.Quantity} ELSE 0 END WHERE VariantID = {item.VariantID}");

            _log.LogInformation("Stock taken for paid order {OrderNumber}, variant {VariantID}", order.OrderNumber, item.VariantID);
        }
    }

    // Puts the pieces back when an order that took stock is cancelled before shipping.
    private async Task RestoreStockAsync(Order order)
    {
        foreach (var item in order.Items)
        {
            await _db.Database.ExecuteSqlInterpolatedAsync(
                $"UPDATE dbo.Variants SET Stock = Stock + {item.Quantity} WHERE VariantID = {item.VariantID}");
        }
    }

    private async Task<string?> SaveOrderAsync()
    {
        try
        {
            await _db.SaveChangesAsync();
            return null;
        }
        catch (Exception ex)
        {
            return MapSaveError(ex);
        }
    }

    private string MapSaveError(Exception ex)
    {
        _log.LogError(ex, "Order save failed");
        var text = ex.GetBaseException().Message;

        if (text.Contains("Currency", StringComparison.OrdinalIgnoreCase)
            || text.Contains("CK_Orders", StringComparison.OrdinalIgnoreCase)
            || text.Contains("trg_Orders", StringComparison.OrdinalIgnoreCase)
            || text.Contains("SoldCount", StringComparison.OrdinalIgnoreCase))
        {
            return "The database still blocks SAR. Run the currency SQL.";
        }

        return "Could not place the order. Try again.";
    }

    private async Task BumpSoldCountAsync()
    {
        try
        {
            await _db.Database.ExecuteSqlRawAsync(
                """
                IF NOT EXISTS (SELECT 1 FROM dbo.StoreSettings WHERE SettingKey = N'SoldCount')
                    INSERT INTO dbo.StoreSettings (SettingKey, SettingValue) VALUES (N'SoldCount', N'1842');
                UPDATE dbo.StoreSettings
                SET SettingValue = CONVERT(varchar(20),
                    CASE WHEN ISNUMERIC(SettingValue) = 1 THEN CONVERT(int, SettingValue) ELSE 1842 END + 1)
                WHERE SettingKey = N'SoldCount';
                """);
        }
        catch (Exception ex)
        {
            _log.LogWarning(ex, "Could not bump sold count");
        }
    }

    private async Task<(Order? Order, string? Error)> BuildAsync(int? userId, CreateOrderRequest request, string paymentMethod)
    {
        User? user = null;

        if (userId is > 0)
        {
            user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserID == userId);
        }

        if (user is null)
        {
            user = await EnsureGuestUserAsync();
        }

        var quantities = request.Items
            .GroupBy(i => i.VariantID)
            .ToDictionary(g => g.Key, g => g.Sum(i => i.Quantity));

        var variants = await _db.Variants
            .AsNoTracking()
            .Where(v => quantities.Keys.Contains(v.VariantID))
            .ToListAsync();

        if (variants.Count != quantities.Count)
        {
            return (null, "One or more items are no longer available.");
        }

        var country = request.Country.Trim();
        var region = string.IsNullOrWhiteSpace(request.Region) ? null : request.Region.Trim();

        if (country == "United States")
        {
            if (request.Currency != "USD")
            {
                return (null, "United States orders are charged in USD.");
            }

            if (region is null || !UsStates.All.Contains(region))
            {
                return (null, "Choose a state.");
            }
        }
        else if (country == "United Kingdom")
        {
            if (request.Currency != "GBP")
            {
                return (null, "United Kingdom orders are charged in GBP.");
            }
        }
        else if (country == "Saudi Arabia")
        {
            if (request.Currency != "SAR")
            {
                return (null, "Saudi Arabia orders are charged in SAR.");
            }

            if (!SaudiAddress.IsValid(region, request.City))
            {
                return (null, "Choose a Saudi region and a city in that region.");
            }
        }
        else
        {
            return (null, "We currently ship to the United States, the United Kingdom, and Saudi Arabia.");
        }

        var order = new Order
        {
            OrderNumber = await NewOrderNumberAsync(),
            UserID = user.UserID,
            FullName = request.FullName.Trim(),
            Email = user.Email,
            Phone = request.Phone.Trim(),
            AddressLine = request.AddressLine.Trim(),
            District = string.IsNullOrWhiteSpace(request.District) ? null : request.District.Trim(),
            City = request.City.Trim(),
            Region = region,
            PostalCode = request.PostalCode.Trim(),
            Country = country,
            Currency = request.Currency,
            Status = "Placed",
            CreatedAt = DateTime.UtcNow
        };

        foreach (var variant in variants)
        {
            var quantity = quantities[variant.VariantID];

            // Early, friendly check (also stops a Tuwaiq payment from starting).
            // The real guard is the UPDATE in DeductStockAsync.
            if (variant.Stock < quantity)
            {
                return (null, SoldOutError);
            }
            var unitPrice = request.Currency == "SAR" ? SarUnitPrice(variant.Capacity) : request.Currency == "GBP" ? variant.PriceGBP : variant.PriceUSD;

            order.Items.Add(new OrderItem
            {
                VariantID = variant.VariantID,
                Color = variant.Color,
                Capacity = variant.Capacity,
                Quantity = quantity,
                UnitPrice = unitPrice,
                LineTotal = unitPrice * quantity
            });
        }

        var itemTotal = order.Items.Sum(i => i.LineTotal);
        var units = order.Items.Sum(i => i.Quantity);
        if (country == "Saudi Arabia" && units >= 2)
        {
            itemTotal = Math.Max(0, itemTotal - BundleOffSar);
        }

        order.ShippingAmount = ShippingFor(country, units, request.Currency, paymentMethod);
        order.Total = itemTotal + order.ShippingAmount;

        return (order, null);
    }

    public static decimal ShippingFor(string country, int units, string currency, string paymentMethod)
    {
        if (country == "Saudi Arabia")
        {
            return paymentMethod switch
            {
                "COD" => CodShippingSar,
                "TuwaiqPay" => TuwaiqFeeSar,
                _ => 0m
            };
        }

        return units >= 2 ? 0m : currency == "GBP" ? 5.50m : 7m;
    }

    public static string PackAds(CreateOrderRequest request)
    {
        var payload = new OrderAdsPayload
        {
            Ttclid = TrimAds(request.Ttclid),
            Ttp = TrimAds(request.Ttp),
            ScClickId = TrimAds(request.ScClickId),
            ScCookie1 = TrimAds(request.ScCookie1),
            PageUrl = TrimAds(request.PageUrl, 300)
        };

        return System.Text.Json.JsonSerializer.Serialize(payload);
    }

    public static OrderAdsPayload UnpackAds(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return new OrderAdsPayload();
        }

        try
        {
            return System.Text.Json.JsonSerializer.Deserialize<OrderAdsPayload>(raw) ?? new OrderAdsPayload();
        }
        catch
        {
            return new OrderAdsPayload();
        }
    }

    private static string? TrimAds(string? value, int max = 200)
    {
        var text = value?.Trim();

        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        return text.Length <= max ? text : text[..max];
    }

    public async Task<List<OrderDto>> GetForUserAsync(int userId)
    {
        var orders = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.Returns).ThenInclude(r => r.Items)
            .Where(o => o.UserID == userId)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();

        return orders.Select(ToDto).ToList();
    }

    public async Task<OrderDto?> GetByNumberAsync(int userId, string orderNumber)
    {
        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.Returns).ThenInclude(r => r.Items)
            .FirstOrDefaultAsync(o => o.OrderNumber == orderNumber && o.UserID == userId);

        return order is null ? null : ToDto(order);
    }

    public async Task<OrderDto?> TrackAsync(string orderNumber, string phone)
    {
        var number = (orderNumber ?? "").Trim();
        var digits = NormalizePhone(phone);

        if (number.Length < 4 || digits.Length < 9)
        {
            return null;
        }

        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.Returns).ThenInclude(r => r.Items)
            .FirstOrDefaultAsync(o => o.OrderNumber == number);

        if (order is null || NormalizePhone(order.Phone) != digits)
        {
            return null;
        }

        return ToDto(order);
    }

    // Caller must check the link key first (OrderLinks.Verify).
    public async Task<OrderDto?> GetByLinkAsync(string orderNumber)
    {
        var number = (orderNumber ?? "").Trim();

        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.Returns).ThenInclude(r => r.Items)
            .FirstOrDefaultAsync(o => o.OrderNumber == number);

        return order is null ? null : ToDto(order);
    }

    public async Task<(List<OrderDto>? Orders, string? Error)> GetAllForAdminAsync(int userId)
    {
        if (!await IsAdminAsync(userId))
        {
            return (null, "Not allowed.");
        }

        var orders = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.Returns).ThenInclude(r => r.Items)
            .OrderByDescending(o => o.CreatedAt)
            .ToListAsync();

        return (orders.Select(ToDto).ToList(), null);
    }

    public async Task<(OrderDto? Order, string? Error)> GetByNumberForAdminAsync(int userId, string orderNumber)
    {
        if (!await IsAdminAsync(userId))
        {
            return (null, "Not allowed.");
        }

        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .Include(o => o.Returns).ThenInclude(r => r.Items)
            .FirstOrDefaultAsync(o => o.OrderNumber == orderNumber);

        return order is null ? (null, "Order not found.") : (ToDto(order), null);
    }

    public static readonly string[] AdminStatuses = ["Placed", "Preparing", "Shipped", "Delivered", "Cancelled"];

    // The customer may cancel until the order is shipped.
    public static readonly string[] CancellableStatuses = ["Placed", "Preparing"];

    public async Task<(OrderDto? Order, string? Error)> CancelAsync(int? userId, string orderNumber, string? phone, bool linkOk)
    {
        var number = (orderNumber ?? "").Trim();

        var order = await _db.Orders
            .Include(o => o.Items)
            .Include(o => o.Returns).ThenInclude(r => r.Items)
            .FirstOrDefaultAsync(o => o.OrderNumber == number);

        if (order is null)
        {
            return (null, "Order not found.");
        }

        var digits = NormalizePhone(phone);
        var allowed = linkOk
            || (userId is int id && order.UserID == id)
            || (digits.Length >= 9 && NormalizePhone(order.Phone) == digits);

        // Same answer as a missing order, so a wrong guess reveals nothing.
        if (!allowed)
        {
            return (null, "Order not found.");
        }

        if (order.Status == "Cancelled")
        {
            return (ToDto(order), null);
        }

        if (!CancellableStatuses.Contains(order.Status))
        {
            return (null, "This order can no longer be cancelled.");
        }

        order.Status = "Cancelled";
        order.CancelledAt = DateTime.UtcNow;
        await RestoreStockAsync(order);
        await _db.SaveChangesAsync();
        _log.LogInformation("Order {OrderNumber} cancelled by customer", order.OrderNumber);

        return (ToDto(order), null);
    }

    public async Task<(OrderDto? Order, string? Error)> UpdateForAdminAsync(int userId, string orderNumber, UpdateOrderAdminRequest request)
    {
        if (!await IsAdminAsync(userId))
        {
            return (null, "Not allowed.");
        }

        var order = await _db.Orders
            .Include(o => o.Items)
            .Include(o => o.Returns).ThenInclude(r => r.Items)
            .FirstOrDefaultAsync(o => o.OrderNumber == orderNumber);

        if (order is null)
        {
            return (null, "Order not found.");
        }

        // A card order that Tuwaiq has not confirmed stays Pending; it must not be shipped.
        if (order.Status == "Pending")
        {
            return (null, "This order is not paid yet.");
        }

        if (order.Status == "Cancelled" && request.Status is not null && request.Status != "Cancelled")
        {
            return (null, "This order is cancelled.");
        }

        if (request.Status is not null && request.Status != order.Status)
        {
            if (!AdminStatuses.Contains(request.Status))
            {
                return (null, "Unknown status.");
            }

            var before = order.Status;
            order.Status = request.Status;

            // Not shipped yet, so the piece is still here: back into stock.
            if (request.Status == "Cancelled" && CancellableStatuses.Contains(before))
            {
                await RestoreStockAsync(order);
            }

            if (request.Status == "Delivered")
            {
                order.DeliveredAt = DateTime.UtcNow;
            }

            if (request.Status == "Cancelled")
            {
                order.CancelledAt = DateTime.UtcNow;
            }
        }

        if (request.RefundDone == true)
        {
            if (!NeedsRefund(order))
            {
                return (null, "Nothing to refund on this order.");
            }

            order.RefundedAt = DateTime.UtcNow;
        }

        if (request.TrackingNumber is not null)
        {
            var tracking = request.TrackingNumber.Trim();
            order.TrackingNumber = tracking.Length == 0 ? null : tracking;
        }

        await _db.SaveChangesAsync();
        _log.LogInformation("Admin {UserId} updated {OrderNumber}: status {Status}, tracking {Tracking}", userId, order.OrderNumber, order.Status, order.TrackingNumber);

        return (ToDto(order), null);
    }

    private async Task<bool> IsAdminAsync(int userId)
    {
        return await _db.Users.AnyAsync(u => u.UserID == userId && u.Role == "Admin");
    }

    private async Task<User> EnsureGuestUserAsync()
    {
        const string guestEmail = "guest@nexuvosaudi.local";
        var guest = await _db.Users.FirstOrDefaultAsync(u => u.Email == guestEmail);

        if (guest is not null)
        {
            return guest;
        }

        guest = new User
        {
            FullName = "Guest",
            Email = guestEmail,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(Convert.ToHexString(RandomNumberGenerator.GetBytes(32))),
            Provider = "email",
            Role = "Customer",
            CreatedAt = DateTime.UtcNow
        };

        _db.Users.Add(guest);

        try
        {
            await _db.SaveChangesAsync();
            return guest;
        }
        catch (DbUpdateException)
        {
            _db.Entry(guest).State = EntityState.Detached;
            return await _db.Users.FirstAsync(u => u.Email == guestEmail);
        }
    }

    public static string NormalizePhone(string? phone)
    {
        var digits = new string((phone ?? "").Where(char.IsDigit).ToArray());

        if (digits.StartsWith("00", StringComparison.Ordinal))
        {
            digits = digits[2..];
        }

        if (digits.Length == 10 && digits.StartsWith("05", StringComparison.Ordinal))
        {
            return "966" + digits[1..];
        }

        if (digits.Length == 9 && digits.StartsWith("5", StringComparison.Ordinal))
        {
            return "966" + digits;
        }

        return digits;
    }

    private static decimal SarUnitPrice(string? capacity)
    {
        if (capacity is not null && capacity.Contains("2000", StringComparison.Ordinal))
        {
            return 70m;
        }

        if (capacity is not null && capacity.Contains("4000", StringComparison.Ordinal))
        {
            return 5m; // TEMP test price, normal price is 79
        }

        return 79m;
    }

    private static string ProductLabel(string? capacity)
    {
        return capacity is not null && capacity.StartsWith("1500", StringComparison.Ordinal)
            ? "Mini Power Bank"
            : "Keychain Power Bank";
    }

    private async Task<string> NewOrderNumberAsync()
    {
        while (true)
        {
            var number = "NX-" + RandomNumberGenerator.GetInt32(0, 100_000_000).ToString("D8");

            if (!await _db.Orders.AnyAsync(o => o.OrderNumber == number))
            {
                return number;
            }
        }
    }

    // A paid card order that was cancelled: the money must be sent back by hand.
    // Cash orders paid nothing, so they never need it.
    public static bool NeedsRefund(Order order) =>
        order.Status == "Cancelled"
        && order.RefundedAt is null
        && order.PaymentMethod == "TuwaiqPay"
        && string.Equals(order.TampayStatus, "paid", StringComparison.OrdinalIgnoreCase);

    internal static OrderDto ToDto(Order order) => new()
    {
        OrderNumber = order.OrderNumber,
        FullName = order.FullName,
        Email = order.Email,
        AddressLine = order.AddressLine,
        District = order.District,
        City = order.City,
        PostalCode = order.PostalCode,
        Country = order.Country,
        Phone = order.Phone,
        Region = order.Region,
        Currency = order.Currency,
        ShippingAmount = order.ShippingAmount,
        Total = order.Total,
        Status = order.Status,
        PaymentMethod = order.PaymentMethod,
        TrackingNumber = order.TrackingNumber,
        CreatedAt = order.CreatedAt,
        DeliveredAt = order.DeliveredAt,
        CancelledAt = order.CancelledAt,
        RefundedAt = order.RefundedAt,
        NeedsRefund = NeedsRefund(order),
        ShipmentStatus = order.ShipmentStatus,
        ShipmentCompany = order.ShipmentCompany,
        TrackingUrl = order.TrackingUrl,
        AwbUrl = order.AwbUrl,
        ShipmentError = order.ShipmentError,
        Items = order.Items
            .OrderBy(i => i.OrderItemID)
            .Select(i => new OrderItemDto
            {
                OrderItemID = i.OrderItemID,
                ProductName = ProductLabel(i.Capacity),
                Color = i.Color,
                Capacity = i.Capacity,
                Quantity = i.Quantity,
                UnitPrice = i.UnitPrice,
                LineTotal = i.LineTotal
            })
            .ToList(),
        Returns = (order.Returns ?? new List<ReturnRequest>())
            .OrderByDescending(r => r.CreatedAt)
            .Select(r => MapReturn(order, r))
            .ToList()
    };

    public static ReturnDto MapReturn(Order order, ReturnRequest request)
    {
        var items = request.Items
            .Select(line =>
            {
                var item = order.Items.First(i => i.OrderItemID == line.OrderItemID);

                return new ReturnItemDto
                {
                    OrderItemID = line.OrderItemID,
                    Color = item.Color,
                    Capacity = item.Capacity,
                    Quantity = line.Quantity
                };
            })
            .ToList();

        return new ReturnDto
        {
            ReturnNumber = request.ReturnNumber,
            Status = request.Status,
            Reason = request.Reason,
            Currency = order.Currency,
            Amount = RefundAmount(order, request),
            CreatedAt = request.CreatedAt,
            Items = items
        };
    }

    public static decimal RefundAmount(Order order, ReturnRequest request)
    {
        var amount = request.Items.Sum(line =>
        {
            var item = order.Items.First(i => i.OrderItemID == line.OrderItemID);
            return item.UnitPrice * line.Quantity;
        });

        var closesOrder = order.Items.All(item =>
        {
            var already = order.Returns
                .Where(r => r.Status == "Refunded" && r.ReturnID != request.ReturnID)
                .SelectMany(r => r.Items)
                .Where(i => i.OrderItemID == item.OrderItemID)
                .Sum(i => i.Quantity);
            var now = request.Items.Where(i => i.OrderItemID == item.OrderItemID).Sum(i => i.Quantity);

            return already + now >= item.Quantity;
        });

        if (closesOrder)
        {
            amount += order.ShippingAmount;
        }

        var already = order.Returns
            .Where(r => r.Status == "Refunded" && r.ReturnID != request.ReturnID)
            .Sum(r => PaidOut(order, r));
        var room = Math.Max(0, order.Total - already);

        return decimal.Round(Math.Min(amount, room), 2);
    }

    private static decimal PaidOut(Order order, ReturnRequest request)
    {
        var amount = request.Items.Sum(line =>
        {
            var item = order.Items.First(i => i.OrderItemID == line.OrderItemID);
            return item.UnitPrice * line.Quantity;
        });
        var closesOrder = order.Items.All(item =>
        {
            var kept = order.Returns
                .Where(r => r.Status == "Refunded" && r.CreatedAt <= request.CreatedAt)
                .SelectMany(r => r.Items)
                .Where(i => i.OrderItemID == item.OrderItemID)
                .Sum(i => i.Quantity);

            return kept >= item.Quantity;
        });

        if (closesOrder)
        {
            amount += order.ShippingAmount;
        }

        return amount;
    }
}
