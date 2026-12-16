namespace TinyVolt.Business;

// Mapit Ship (shipping aggregator). ApiKey comes from Render: Mapit__ApiKey.
public class MapitSettings
{
    public string ApiKey { get; set; } = "";

    public string BaseUrl { get; set; } = "https://backend.mapit.sa";

    // The merchant's warehouse in Mapit (Yanbu Al Baher), the shipments leave from it.
    // Not a secret; can be overridden with Mapit__WarehouseId.
    public string WarehouseId { get; set; } = "6ae05e59f11db300020029a5";

    // The carrier picked when Mapit offers it (deliveryCompanyName): Aramex, the owner's choice (cheaper than J&T, picks up from the store, known to COD customers). Mapit__PreferredCompany.
    public string PreferredCompany { get; set; } = "aramex";

    // Paid (Tuwaiq) orders also wait for the admin's "create shipment" button (the owner's
    // choice: he prepares the parcel first, then calls the courier). Mapit__AutoShipPaid=true
    // ships them right after payment again.
    public bool AutoShipPaid { get; set; } = false;

    // COD orders wait for the admin's "create shipment" button (the owner's choice), so a
    // fake order costs nothing. Mapit__AutoShipCod=true ships them as soon as they are placed.
    public bool AutoShipCod { get; set; } = false;

    // The bag every order ships in: 20 x 18 cm, about 4 cm thick, under 0.5 kg
    // (0.5 kg is Mapit's minimum weight).
    public decimal BoxLength { get; set; } = 20;

    public decimal BoxWidth { get; set; } = 18;

    public decimal BoxHeight { get; set; } = 4;

    public decimal BoxWeight { get; set; } = 0.5m;
}
