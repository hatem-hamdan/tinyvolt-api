using System.ComponentModel.DataAnnotations;

namespace TinyVolt.Business.DTOs;

public class CreateOrderRequest
{
    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string FullName { get; set; } = "";

    [Required]
    [StringLength(255, MinimumLength = 3)]
    public string AddressLine { get; set; } = "";

    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string City { get; set; } = "";

    [Required]
    [StringLength(20, MinimumLength = 2)]
    public string PostalCode { get; set; } = "";

    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string Country { get; set; } = "";

    [Required]
    [StringLength(30, MinimumLength = 7)]
    public string Phone { get; set; } = "";

    [StringLength(100)]
    public string? Region { get; set; }

    // Saudi district, sent apart from the street (Mapit needs them apart, 40 chars each).
    [StringLength(60)]
    public string? District { get; set; }

    [Required]
    [RegularExpression("USD|GBP|SAR")]
    public string Currency { get; set; } = "";

    [Required]
    [MinLength(1)]
    public List<CreateOrderItem> Items { get; set; } = new();

    [StringLength(200)]
    public string? Ttclid { get; set; }

    [StringLength(200)]
    public string? Ttp { get; set; }

    [StringLength(300)]
    public string? PageUrl { get; set; }

    [StringLength(200)]
    public string? ScClickId { get; set; }

    [StringLength(200)]
    public string? ScCookie1 { get; set; }
}

public class UpdateOrderAdminRequest
{
    // Leave a field null to keep its current value.
    [StringLength(20)]
    public string? Status { get; set; }

    // Empty string clears the tracking number.
    [StringLength(50)]
    public string? TrackingNumber { get; set; }

    // true: the admin has sent the money back for a cancelled card order.
    public bool? RefundDone { get; set; }
}

public class CancelOrderRequest
{
    // A guest proves the order is theirs with the phone or the private link key.
    [StringLength(30)]
    public string? Phone { get; set; }

    [StringLength(60)]
    public string? Key { get; set; }
}

public class TrackOrderRequest
{
    [Required]
    [StringLength(40, MinimumLength = 4)]
    public string OrderNumber { get; set; } = "";

    [Required]
    [StringLength(30, MinimumLength = 7)]
    public string Phone { get; set; } = "";
}

public class CapturePayPalRequest : CreateOrderRequest
{
    [Required]
    [RegularExpression("^[A-Za-z0-9]+$")]
    [StringLength(40, MinimumLength = 8)]
    public string PaypalOrderId { get; set; } = "";
}

public class ConfirmTuwaiqRequest
{
    [Required]
    [StringLength(40, MinimumLength = 4)]
    public string OrderNumber { get; set; } = "";

    [StringLength(30)]
    public string? Phone { get; set; }
}

public class OrderAdsPayload
{
    public string? Ttclid { get; set; }

    public string? Ttp { get; set; }

    public string? ScClickId { get; set; }

    public string? ScCookie1 { get; set; }

    public string? PageUrl { get; set; }
}

public class CreateOrderItem
{
    public int VariantID { get; set; }

    [Range(1, 10)]
    public int Quantity { get; set; }
}

public class OrderDto
{
    public string OrderNumber { get; set; } = "";

    public string FullName { get; set; } = "";

    public string Email { get; set; } = "";

    public string AddressLine { get; set; } = "";

    public string? District { get; set; }

    public string City { get; set; } = "";

    public string PostalCode { get; set; } = "";

    public string Country { get; set; } = "";

    public string? Phone { get; set; }

    public string? Region { get; set; }

    public string Currency { get; set; } = "";

    public decimal ShippingAmount { get; set; }

    public decimal Total { get; set; }

    public string Status { get; set; } = "";

    public string? PaymentMethod { get; set; }

    public string? TrackingNumber { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? DeliveredAt { get; set; }

    public DateTime? CancelledAt { get; set; }

    public DateTime? RefundedAt { get; set; }

    // Cancelled after a card payment, and the money is not sent back yet.
    public bool NeedsRefund { get; set; }

    public string? ShipmentStatus { get; set; }

    public string? ShipmentCompany { get; set; }

    public string? TrackingUrl { get; set; }

    public string? AwbUrl { get; set; }

    public string? ShipmentError { get; set; }

    public List<OrderItemDto> Items { get; set; } = new();

    public List<ReturnDto> Returns { get; set; } = new();

    // Key for the private order link. Only sent to someone who already proved access
    // (owner, phone match, or the link itself).
    public string? AccessKey { get; set; }
}

public class OrderItemDto
{
    public int OrderItemID { get; set; }

    public string ProductName { get; set; } = "";

    public string Color { get; set; } = "";

    public string Capacity { get; set; } = "";

    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal LineTotal { get; set; }
}

public class CreateReturnRequest
{
    [Required]
    [StringLength(500, MinimumLength = 5)]
    public string Reason { get; set; } = "";

    [Required]
    [MinLength(1)]
    public List<CreateReturnItem> Items { get; set; } = new();

    [StringLength(30)]
    public string? Phone { get; set; }
}

public class CreateReturnItem
{
    public int OrderItemID { get; set; }

    [Range(1, 10)]
    public int Quantity { get; set; }
}

public class ReturnDto
{
    public string ReturnNumber { get; set; } = "";

    public string Status { get; set; } = "";

    public string Reason { get; set; } = "";

    public string Currency { get; set; } = "";

    public decimal Amount { get; set; }

    public DateTime CreatedAt { get; set; }

    public List<ReturnItemDto> Items { get; set; } = new();
}

public class ReturnItemDto
{
    public int OrderItemID { get; set; }

    public string Color { get; set; } = "";

    public string Capacity { get; set; } = "";

    public int Quantity { get; set; }
}

public class ReturnAdminDto : ReturnDto
{
    public string OrderNumber { get; set; } = "";

    public string Email { get; set; } = "";

    public string? PaymentMethod { get; set; }

    // True when the money goes back by hand (Tuwaiq Pay, cash); false for PayPal.
    public bool ManualRefund { get; set; }
}
