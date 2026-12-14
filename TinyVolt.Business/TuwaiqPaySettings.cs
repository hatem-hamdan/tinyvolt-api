namespace TinyVolt.Business;

public class TuwaiqPaySettings
{
    public string Username { get; set; } = "";

    public string Password { get; set; } = "";

    public string UserNameType { get; set; } = "MOBILE";

    public string BaseUrl { get; set; } = "https://onboarding-prod.tuwaiqpay.com.sa";

    public string SiteUrl { get; set; } = "https://nexuvosaudi.shop";

    public string WebhookSecret { get; set; } = "";

    public string WebhookHeaderName { get; set; } = "x-signature";

    public string[] PaymentMethods { get; set; } = ["VISA", "MASTER", "MADA", "AMEX"];

    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(Username) && !string.IsNullOrWhiteSpace(Password);
}
