namespace TinyVolt.Business;

public class PayPalSettings
{
    public string ClientId { get; set; } = "";

    public string Secret { get; set; } = "";

    public string Mode { get; set; } = "sandbox";

    public string BaseUrl => Mode.Equals("live", StringComparison.OrdinalIgnoreCase)
        ? "https://api-m.paypal.com"
        : "https://api-m.sandbox.paypal.com";

    public bool IsConfigured => ClientId.Length > 0 && Secret.Length > 0;
}
