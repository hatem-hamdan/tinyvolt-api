namespace TinyVolt.Business;

public class SnapSettings
{
    public string PixelId { get; set; } = "b32a14d7-fe32-498b-b699-37607bd99005";

    public string AccessToken { get; set; } = "";

    public string SiteUrl { get; set; } = "https://tinyvolt-web-eight.vercel.app";

    public bool IsConfigured => PixelId.Length > 0 && AccessToken.Length > 0;
}
