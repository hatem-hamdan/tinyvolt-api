namespace TinyVolt.Business;

public class TikTokSettings
{
    public string PixelId { get; set; } = "";

    public string AccessToken { get; set; } = "";

    public string SiteUrl { get; set; } = "https://tinyvolt-web-eight.vercel.app";

    public bool IsConfigured => PixelId.Length > 0 && AccessToken.Length > 0;
}
