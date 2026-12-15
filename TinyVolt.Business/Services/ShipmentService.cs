using System.Text.Json.Nodes;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TinyVolt.Business.DTOs;
using TinyVolt.DataAccess;

namespace TinyVolt.Business.Services;

// Sends a store order to Mapit and books the carrier:
// 1) create the order on Mapit, 2) get the carriers and pick one, 3) create the shipment.
// Any failure is saved on the order (ShipmentError) so the admin sees why.
public class ShipmentService
{
    // Shipment states that mean a carrier is (or was) on it: no second shipment.
    private static readonly string[] LiveStates = ["CREATED", "AWAITING_PICKUP", "CURRENTLY_SHIPPING", "DELIVERED"];

    private readonly TinyVoltContext _db;
    private readonly MapitService _mapit;
    private readonly MapitSettings _settings;
    private readonly ILogger<ShipmentService> _log;

    public ShipmentService(TinyVoltContext db, MapitService mapit, MapitSettings settings, ILogger<ShipmentService> log)
    {
        _db = db;
        _mapit = mapit;
        _settings = settings;
        _log = log;
    }

    public bool AutoShipPaid => _settings.AutoShipPaid && _mapit.IsConfigured;

    public bool AutoShipCod => _settings.AutoShipCod && _mapit.IsConfigured;

    public Task<bool> IsAdminAsync(int userId) =>
        _db.Users.AnyAsync(u => u.UserID == userId && u.Role == "Admin");

    public async Task<(OrderDto? Order, string? Error)> ShipAsync(string orderNumber)
    {
        var order = await _db.Orders
            .Include(o => o.Items)
            .Include(o => o.Returns).ThenInclude(r => r.Items)
            .FirstOrDefaultAsync(o => o.OrderNumber == orderNumber);

        if (order is null)
        {
            return (null, "الطلب غير موجود.");
        }

        if (!_mapit.IsConfigured)
        {
            return (OrderService.ToDto(order), "ربط مابت غير مفعّل.");
        }

        if (order.Status is not ("Placed" or "Preparing"))
        {
            return (OrderService.ToDto(order), "الشحن متاح للطلبات اللي حالتها \"تم الطلب\" أو \"قيد التجهيز\" بس.");
        }

        if (order.ShipmentStatus is not null && LiveStates.Contains(order.ShipmentStatus))
        {
            return (OrderService.ToDto(order), "هذا الطلب له شحنة من قبل.");
        }

        var amountToCollect = order.PaymentMethod == "COD" ? order.Total : 0m;

        // Step 1: the order on Mapit (kept, so a retry does not make a second one).
        if (string.IsNullOrWhiteSpace(order.MapitOrderId))
        {
            var (body, buildError) = await BuildMapitOrderAsync(order, amountToCollect);

            if (body is null)
            {
                return await FailAsync(order, buildError!);
            }

            var (mapitOrderId, createError) = await _mapit.CreateOrderAsync(body);

            if (mapitOrderId is null)
            {
                return await FailAsync(order, "مابت رفض الطلب: " + createError);
            }

            order.MapitOrderId = mapitOrderId;
            await _db.SaveChangesAsync();
        }

        // Step 2: the carrier.
        var (options, optionsError) = await _mapit.DeliveryOptionsAsync(order.MapitOrderId!);

        if (options is null || options.Count == 0)
        {
            return await FailAsync(order, "ما فيه شركة شحن متاحة لهذا الطلب. " + optionsError);
        }

        var option = _mapit.PickOption(options, amountToCollect);

        if (option?["deliveryOptionId"] is not JsonNode optionId)
        {
            return await FailAsync(order, "ما فيه شركة توصيل للباب تقدر تحصّل هذا المبلغ.");
        }

        // Step 3: the shipment. The fee leaves the Mapit wallet when the carrier accepts.
        var shipError = await _mapit.CreateShipmentAsync(order.MapitOrderId!, optionId);

        if (shipError is not null)
        {
            return await FailAsync(order, "ما انعملت الشحنة: " + shipError);
        }

        order.ShipmentStatus = "CREATED";
        order.ShipmentCompany = option["deliveryOptionName"]?.ToString() ?? option["deliveryCompanyName"]?.ToString();
        order.ShipmentError = null;

        if (order.Status == "Placed")
        {
            order.Status = "Preparing";
        }

        await _db.SaveChangesAsync();
        _log.LogInformation("Mapit shipment created for {OrderNumber} with {Company}", order.OrderNumber, order.ShipmentCompany);
        return (OrderService.ToDto(order), null);
    }

    // A free rehearsal of ShipAsync for the admin: sends the order to Mapit under a test
    // number, reads the carriers and the one we would pick, then cancels the Mapit order.
    // No shipment is created, so the wallet is not charged, and the store order is untouched.
    public async Task<object> DryRunAsync(string orderNumber)
    {
        var steps = new List<object>();
        void Step(bool ok, string text) => steps.Add(new { ok, text });

        var order = await _db.Orders
            .AsNoTracking()
            .Include(o => o.Items)
            .FirstOrDefaultAsync(o => o.OrderNumber == orderNumber);

        if (order is null)
        {
            Step(false, "الطلب غير موجود.");
            return new { ok = false, steps };
        }

        if (!_mapit.IsConfigured)
        {
            Step(false, "مفتاح مابت غير موجود في السيرفر.");
            return new { ok = false, steps };
        }

        var amountToCollect = order.PaymentMethod == "COD" ? order.Total : 0m;
        var (body, buildError) = await BuildMapitOrderAsync(order, amountToCollect);

        if (body is null)
        {
            Step(false, buildError!);
            return new { ok = false, steps };
        }

        var address = body["user"]?["address"];
        Step(true, $"المدينة عند مابت: {address?["city"]} · الحي: {address?["area"]} · الشارع: {address?["street"]}");
        Step(true, $"الجوال: +966 {body["user"]?["phone"]} · المبلغ اللي يتحصّل: {amountToCollect} ريال");

        // A test number, so the real order can still be sent later under its own number.
        body["merchantOrderNumber"] = $"{order.OrderNumber}-TEST-{DateTime.UtcNow:HHmmss}";

        var (mapitOrderId, createError) = await _mapit.CreateOrderAsync(body);

        if (mapitOrderId is null)
        {
            Step(false, "مابت رفض الطلب: " + createError);
            return new { ok = false, steps };
        }

        Step(true, "مابت قبل الطلب.");

        object? chosen = null;
        var names = new List<string>();
        var ok = false;

        try
        {
            var (options, optionsError) = await _mapit.DeliveryOptionsAsync(mapitOrderId);

            if (options is null || options.Count == 0)
            {
                Step(false, "ما فيه شركات شحن متاحة. " + optionsError);
            }
            else
            {
                foreach (var o in options)
                {
                    names.Add($"{o?["deliveryOptionName"] ?? o?["deliveryCompanyName"]} · {o?["price"]} ريال · {o?["pickupDropoff"]} · {o?["avgDeliveryTime"]}");
                }

                Step(true, $"شركات الشحن المتاحة: {options.Count}");

                var option = _mapit.PickOption(options, amountToCollect);

                if (option is null)
                {
                    Step(false, "ما فيه شركة توصيل للباب تقدر تحصّل هذا المبلغ.");
                }
                else
                {
                    chosen = option.DeepClone();
                    var company = option["deliveryCompanyName"]?.ToString();
                    var preferred = string.Equals(company, _settings.PreferredCompany, StringComparison.OrdinalIgnoreCase);
                    Step(true, $"السعر اللي ينخصم من محفظة مابت: {option["price"]} ريال (منه رسوم الدفع عند الاستلام {option["codCharge"] ?? 0})");
                    Step(preferred, preferred
                        ? $"اختار {option["deliveryOptionName"] ?? company} ✔"
                        : $"أرامكس غير متاحة لهذا الطلب، فاختار بدالها: {option["deliveryOptionName"] ?? company}");
                    ok = true;
                }
            }
        }
        finally
        {
            var cancelError = await _mapit.CancelOrderAsync(mapitOrderId);
            Step(cancelError is null, cancelError is null
                ? "انلغى طلب التجربة من مابت. ما انخصم شي."
                : "ما انلغى طلب التجربة من مابت، ألغه يدوي من لوحة مابت: " + cancelError);
        }

        _log.LogInformation("Mapit dry run for {OrderNumber}: {Ok}", order.OrderNumber, ok);
        return new { ok, steps, options = names, chosen };
    }

    // A track_status notice from Mapit (POST /api/webhooks/mapit). Mapit does not send a
    // notice again if this fails, so every step here is forgiving and nothing throws.
    public async Task ApplyWebhookAsync(JsonNode payload)
    {
        if (payload["event"]?.ToString() != "track_status")
        {
            return; // track_transactions (wallet) is not used by the store
        }

        var mapitOrderId = payload["orderId"]?.ToString();
        var status = payload["status"]?.ToString();

        if (string.IsNullOrWhiteSpace(mapitOrderId) || string.IsNullOrWhiteSpace(status))
        {
            return;
        }

        var order = await _db.Orders.FirstOrDefaultAsync(o => o.MapitOrderId == mapitOrderId);

        if (order is null)
        {
            _log.LogInformation("Mapit notice for an unknown order {MapitOrderId} ({Status})", mapitOrderId, status);
            return;
        }

        // A return shipment (made by hand on Mapit) does not change the sale's own shipment.
        if (payload["reverseShipment"]?.GetValue<bool>() == true)
        {
            _log.LogInformation("Mapit return shipment {Status} for {OrderNumber}", status, order.OrderNumber);
            return;
        }

        static string? Text(JsonNode? node)
        {
            var value = node?.ToString();
            return string.IsNullOrWhiteSpace(value) ? null : value;
        }

        order.ShipmentStatus = Trim(status, 30);
        order.MapitShipmentId = Text(payload["shipmentId"]) ?? order.MapitShipmentId;
        order.TrackingNumber = Text(payload["trackingNumber"]) is string tracking ? Trim(tracking, 50) : order.TrackingNumber;
        order.TrackingUrl = Text(payload["trackingUrl"]) is string url ? Trim(url, 400) : order.TrackingUrl;
        order.AwbUrl = Text(payload["AWB"]) is string awb ? Trim(awb, 400) : order.AwbUrl;
        order.ShipmentCompany = Text(payload["deliveryOptionName"]) is string company ? Trim(company, 80) : order.ShipmentCompany;

        // The store status follows the shipment. A cancelled store order stays cancelled.
        if (order.Status != "Cancelled")
        {
            switch (status)
            {
                case "AWAITING_PICKUP":
                    order.ShipmentError = null;
                    if (order.Status == "Placed") order.Status = "Preparing";
                    break;

                case "CURRENTLY_SHIPPING":
                case "AWAITING_COLLECT":
                    if (order.Status is "Placed" or "Preparing") order.Status = "Shipped";
                    break;

                case "DELIVERED":
                    if (order.Status != "Delivered")
                    {
                        order.Status = "Delivered";
                        order.DeliveredAt = DateTime.UtcNow;
                    }
                    break;

                case "FAILED":
                    order.ShipmentError = "شركة الشحن رفضت الشحنة. جرّب \"حاول مرة ثانية\".";
                    break;

                case "DELIVERY_FAILED":
                    order.ShipmentError = "المندوب ما قدر يسلّم الطلب. ممكن يحاول مرة ثانية.";
                    break;

                case "AWAITING_RETURN":
                case "RETURNED":
                    order.ShipmentError = "الشحنة راجعة لك، العميل ما استلم.";
                    break;

                case "LOST_OR_DAMAGED":
                    order.ShipmentError = "الشحنة ضاعت أو تضررت. كلّم دعم مابت.";
                    break;
            }
        }

        await _db.SaveChangesAsync();
        _log.LogInformation("Mapit {Status} for {OrderNumber}", status, order.OrderNumber);
    }

    // When a store order is cancelled before it ships: cancel on Mapit too, so the
    // carrier does not come and the fee is returned. Never blocks the cancel itself.
    public async Task CancelForOrderAsync(string orderNumber)
    {
        var order = await _db.Orders.FirstOrDefaultAsync(o => o.OrderNumber == orderNumber);

        if (order is null || string.IsNullOrWhiteSpace(order.MapitOrderId) || !_mapit.IsConfigured)
        {
            return;
        }

        string? error = null;

        if (!string.IsNullOrWhiteSpace(order.MapitShipmentId))
        {
            error = await _mapit.CancelShipmentAsync(order.MapitShipmentId);
        }
        else if (order.ShipmentStatus == "CREATED")
        {
            // The webhook with the shipment ID has not come yet: nothing to cancel by ID.
            error = "الشحنة لسا ما وصل رقمها من مابت";
        }

        // With the shipment gone (or never made), the order on Mapit can be cancelled.
        if (error is null)
        {
            error = await _mapit.CancelOrderAsync(order.MapitOrderId);
        }

        order.ShipmentStatus = error is null ? "CANCELED" : order.ShipmentStatus;
        order.ShipmentError = error is null ? null : Trim("ألغِ الشحنة من لوحة مابت يدوي: " + error, 300);
        await _db.SaveChangesAsync();
    }

    private async Task<(JsonObject? Body, string? Error)> BuildMapitOrderAsync(Order order, decimal amountToCollect)
    {
        if (order.Country != "Saudi Arabia")
        {
            return (null, "الشحن عن طريق مابت داخل السعودية بس.");
        }

        var (city, cityError) = await _mapit.FindCityAsync(order.City);

        if (city is null)
        {
            return (null, $"المدينة \"{order.City}\" غير موجودة عند مابت. أنشئ الشحنة يدوي من لوحة مابت. ({cityError})");
        }

        var (district, street) = SplitAddress(order);
        var phone = OrderService.NormalizePhone(order.Phone);

        if (phone.StartsWith("966", StringComparison.Ordinal))
        {
            phone = phone[3..];
        }

        var items = new JsonArray();

        foreach (var item in order.Items)
        {
            items.Add(new JsonObject
            {
                ["item"] = Trim($"باور بانك {item.Capacity} {ColorAr(item.Color)}", 100),
                ["amount"] = item.Quantity.ToString(),
                ["price"] = item.UnitPrice,
                ["sku"] = $"TV-{new string(item.Capacity.Where(char.IsDigit).ToArray())}-{item.Color}"
            });
        }

        var address = new JsonObject
        {
            ["city"] = city,
            ["area"] = Trim(district, 40),
            ["street"] = Trim(street, 40)
        };

        if (!string.IsNullOrWhiteSpace(order.Region))
        {
            address["state"] = Trim(order.Region, 40);
        }

        // The full line as written by the customer, so nothing is lost by the 40-char limits.
        address["landmark"] = Trim(order.AddressLine, 350);

        var body = new JsonObject
        {
            ["amountPayable"] = amountToCollect,
            ["orderItems"] = items,
            ["merchantOrderNumber"] = order.OrderNumber,
            ["user"] = new JsonObject
            {
                ["name"] = Trim(order.FullName, 100),
                ["phone"] = phone,
                ["phoneCode"] = "+966",
                ["address"] = address
            }
        };

        return (body, null);
    }

    // Checkout writes "district، street" in AddressLine and, since Dec 2026, the district
    // alone in District too. Older orders: split on the first Arabic comma.
    private static (string District, string Street) SplitAddress(Order order)
    {
        var line = (order.AddressLine ?? "").Trim();
        var district = order.District?.Trim();

        if (string.IsNullOrWhiteSpace(district))
        {
            var cut = line.IndexOf('،');
            district = cut > 0 ? line[..cut].Trim() : "";
        }

        var street = line;

        if (!string.IsNullOrWhiteSpace(district) && street.StartsWith(district, StringComparison.Ordinal))
        {
            street = street[district.Length..].TrimStart('،', ',', ' ');
        }

        if (string.IsNullOrWhiteSpace(district))
        {
            district = order.City;
        }

        if (string.IsNullOrWhiteSpace(street))
        {
            street = line;
        }

        return (district, street);
    }

    private static string ColorAr(string color) => color switch
    {
        "Black" => "أسود",
        "White" => "أبيض",
        "Pink" => "وردي",
        _ => color
    };

    private static string Trim(string? value, int max)
    {
        var text = (value ?? "").Trim();
        return text.Length <= max ? text : text[..max];
    }

    private async Task<(OrderDto? Order, string? Error)> FailAsync(Order order, string error)
    {
        order.ShipmentStatus = "ERROR";
        order.ShipmentError = Trim(error, 300);
        await _db.SaveChangesAsync();
        _log.LogWarning("Mapit shipment failed for {OrderNumber}: {Error}", order.OrderNumber, error);
        return (OrderService.ToDto(order), order.ShipmentError);
    }
}
