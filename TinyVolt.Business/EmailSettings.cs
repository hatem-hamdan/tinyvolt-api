namespace TinyVolt.Business;

public class EmailSettings
{
    public string Host { get; set; } = "smtp.gmail.com";

    public int Port { get; set; } = 587;

    public string User { get; set; } = "";

    public string Password { get; set; } = "";

    public string FromName { get; set; } = "NexuvoSaudi";

    public string SiteUrl { get; set; } = "https://tinyvolt-web-eight.vercel.app";

    public string RelayUrl { get; set; } = "";

    public string RelaySecret { get; set; } = "";
}
