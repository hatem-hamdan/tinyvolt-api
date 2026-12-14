namespace TinyVolt.Api;

public class RateLimitSettings
{
    public int PermitLimit { get; set; } = 120;

    public int AuthPermitLimit { get; set; } = 8;

    public int PayPermitLimit { get; set; } = 10;

    public int ReturnPermitLimit { get; set; } = 6;

    public int ActivityPermitLimit { get; set; } = 30;

    public int AdminPermitLimit { get; set; } = 40;

    public int WindowSeconds { get; set; } = 60;
}
