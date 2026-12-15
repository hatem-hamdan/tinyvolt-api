namespace TinyVolt.Business;

// Mapit Ship (shipping aggregator). ApiKey comes from Render: Mapit__ApiKey.
public class MapitSettings
{
    public string ApiKey { get; set; } = "";

    public string BaseUrl { get; set; } = "https://backend.mapit.sa";

    // The merchant's warehouse in Mapit (Yanbu Al Baher), the shipments leave from it.
    // Not a secret; can be overridden with Mapit__WarehouseId.
    public string WarehouseId { get; set; } = "6ae05e59f11db300020029a5";

    // The carrier picked when Mapit offers it (deliveryCompanyName). Mapit__PreferredCompany.
    public string PreferredCompany { get; set; } = "jtexpress";

    // Paid (Tuwaiq) orders get their shipment right after payment.
    public bool AutoShipPaid { get; set; } = true;

    // COD orders get their shipment as soon as they are placed (the owner's choice).
    // Mapit__AutoShipCod=false turns it back to the admin's "create shipment" button.
    public bool AutoShipCod { get; set; } = true;

    // The bag every order ships in: 20 x 18 cm, about 4 cm thick, under 0.5 kg
    // (0.5 kg is Mapit's minimum weight).
    public decimal BoxLength { get; set; } = 20;

    public decimal BoxWidth { get; set; } = 18;

    public decimal BoxHeight { get; set; } = 4;

    public decimal BoxWeight { get; set; } = 0.5m;
}
