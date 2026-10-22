namespace TinyVolt.Business;

public class TamPaySettings
{
    public string ApiKey { get; set; } = "";

    public string BaseUrl { get; set; } = "https://tampay.io/api";

    public string PaymentMethod { get; set; } = "moyasar";

    public string SiteUrl { get; set; } = "https://tinyvolt-web-eight.vercel.app";

    public bool IsConfigured => ApiKey.Length > 8;
}
