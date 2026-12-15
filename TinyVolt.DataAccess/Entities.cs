namespace TinyVolt.DataAccess;

public class User
{
    public int UserID { get; set; }

    public string FullName { get; set; } = "";

    public string Email { get; set; } = "";

    public string? PasswordHash { get; set; }

    public string Provider { get; set; } = "";

    public string Role { get; set; } = "Customer";

    public DateTime CreatedAt { get; set; }

    public ICollection<Order> Orders { get; set; } = new List<Order>();

    public ICollection<PasswordReset> PasswordResets { get; set; } = new List<PasswordReset>();
}

public class PasswordReset
{
    public int ResetID { get; set; }

    public int UserID { get; set; }

    public string TokenHash { get; set; } = "";

    public DateTime ExpiresAt { get; set; }

    public DateTime? UsedAt { get; set; }

    public DateTime CreatedAt { get; set; }

    public User User { get; set; } = null!;
}

public class Product
{
    public int ProductID { get; set; }

    public string Name { get; set; } = "";

    public string Description { get; set; } = "";

    public string? Image1 { get; set; }

    public string? Image2 { get; set; }

    public string? Image3 { get; set; }

    public ICollection<Variant> Variants { get; set; } = new List<Variant>();
}

public class Variant
{
    public int VariantID { get; set; }

    public int ProductID { get; set; }

    public string Color { get; set; } = "";

    public string Capacity { get; set; } = "";

    public decimal PriceUSD { get; set; }

    public decimal PriceGBP { get; set; }

    public int Stock { get; set; }

    public Product? Product { get; set; }

    public ICollection<OrderItem> OrderItems { get; set; } = new List<OrderItem>();
}

public class Order
{
    public int OrderID { get; set; }

    public string OrderNumber { get; set; } = "";

    public int UserID { get; set; }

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

    public string? TrackingNumber { get; set; }

    public string? PaypalOrderId { get; set; }

    public string? PaymentMethod { get; set; }

    public string? TampayOrderId { get; set; }

    public string? TampayStatus { get; set; }

    public string? TuwaiqMerchantTxId { get; set; }

    public long? TuwaiqBillId { get; set; }

    public string? AdsPayload { get; set; }

    public DateTime CreatedAt { get; set; }

    public DateTime? DeliveredAt { get; set; }

    public DateTime? CancelledAt { get; set; }

    // Set by the admin once a cancelled card payment has been sent back by hand.
    public DateTime? RefundedAt { get; set; }

    // Shipping through Mapit. MapitOrderId: the order on Mapit's side.
    // MapitShipmentId, TrackingUrl and AwbUrl come later in Mapit's webhook.
    public string? MapitOrderId { get; set; }

    public string? MapitShipmentId { get; set; }

    // CREATED (we asked Mapit), then Mapit's own: AWAITING_PICKUP, CURRENTLY_SHIPPING,
    // DELIVERED, RETURNED, CANCELED, FAILED. ERROR: our attempt failed, see ShipmentError.
    public string? ShipmentStatus { get; set; }

    public string? ShipmentCompany { get; set; }

    public string? TrackingUrl { get; set; }

    public string? AwbUrl { get; set; }

    public string? ShipmentError { get; set; }

    public User? User { get; set; }

    public ICollection<OrderItem> Items { get; set; } = new List<OrderItem>();

    public ICollection<ReturnRequest> Returns { get; set; } = new List<ReturnRequest>();
}

public class ReturnRequest
{
    public int ReturnID { get; set; }

    public string ReturnNumber { get; set; } = "";

    public int OrderID { get; set; }

    public int UserID { get; set; }

    public string Status { get; set; } = "Requested";

    public string Reason { get; set; } = "";

    public DateTime CreatedAt { get; set; }

    public DateTime? UpdatedAt { get; set; }

    public Order Order { get; set; } = null!;

    public ICollection<ReturnLine> Items { get; set; } = new List<ReturnLine>();
}

public class ReturnLine
{
    public int ReturnItemID { get; set; }

    public int ReturnID { get; set; }

    public int OrderItemID { get; set; }

    public int Quantity { get; set; }

    public ReturnRequest Return { get; set; } = null!;

    public OrderItem OrderItem { get; set; } = null!;
}

public class Visit
{
    public int VisitID { get; set; }

    public string IpAddress { get; set; } = "";

    public DateTime CreatedAt { get; set; }
}

public class CartEvent
{
    public int CartEventID { get; set; }

    public int? UserID { get; set; }

    public int VariantID { get; set; }

    public int Quantity { get; set; }

    public string? IpAddress { get; set; }

    public DateTime CreatedAt { get; set; }

    public User? User { get; set; }

    public Variant Variant { get; set; } = null!;
}

public class OrderItem
{
    public int OrderItemID { get; set; }

    public int OrderID { get; set; }

    public int VariantID { get; set; }

    public string Color { get; set; } = "";

    public string Capacity { get; set; } = "";

    public int Quantity { get; set; }

    public decimal UnitPrice { get; set; }

    public decimal LineTotal { get; set; }

    public Order? Order { get; set; }

    public Variant? Variant { get; set; }
}

public class StoreSetting
{
    public string SettingKey { get; set; } = "";

    public string SettingValue { get; set; } = "";
}

public class ProductReview
{
    public int ReviewID { get; set; }

    public int UserID { get; set; }

    public string Storefront { get; set; } = "mini";

    public byte Stars { get; set; }

    public string Body { get; set; } = "";

    public DateTime CreatedAt { get; set; }

    public User User { get; set; } = null!;
}
