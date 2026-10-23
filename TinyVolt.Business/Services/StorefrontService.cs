using Microsoft.EntityFrameworkCore;
using TinyVolt.DataAccess;

namespace TinyVolt.Business.Services;

public class StorefrontService
{
    public const string Main = "main";
    public const string Mini = "mini";
    private const string Key = "Storefront";
    public const int DefaultSoldCount = 1842;
    public const decimal DefaultRating = 4.5m;

    private readonly TinyVoltContext _db;

    public StorefrontService(TinyVoltContext db)
    {
        _db = db;
    }

    public async Task<string> GetAsync()
    {
        var info = await GetInfoAsync();
        return info.Mode;
    }

    public async Task<StorefrontInfo> GetInfoAsync()
    {
        var rows = await _db.StoreSettings.AsNoTracking().ToListAsync();
        var map = rows.ToDictionary(s => s.SettingKey, s => s.SettingValue, StringComparer.OrdinalIgnoreCase);
        var mode = map.GetValueOrDefault(Key) == Mini ? Mini : Main;
        var sold = int.TryParse(map.GetValueOrDefault("SoldCount"), out var soldCount) ? soldCount : DefaultSoldCount;
        var rating = decimal.TryParse(map.GetValueOrDefault("DisplayRating"), out var displayRating) ? displayRating : DefaultRating;
        var reviews = mode == Mini && int.TryParse(map.GetValueOrDefault("DisplayReviewCount"), out var reviewCount)
            ? reviewCount
            : mode == Mini ? 86 : 214;

        return new StorefrontInfo(mode, sold, rating, reviews);
    }

    public async Task<(string? Mode, string? Error)> SetAsync(int userId, string mode)
    {
        var isAdmin = await _db.Users.AnyAsync(u => u.UserID == userId && u.Role == "Admin");

        if (!isAdmin)
        {
            return (null, "Not allowed.");
        }

        var next = mode == Mini ? Mini : Main;
        var row = await _db.StoreSettings.FirstOrDefaultAsync(s => s.SettingKey == Key);

        if (row is null)
        {
            _db.StoreSettings.Add(new StoreSetting { SettingKey = Key, SettingValue = next });
        }
        else
        {
            row.SettingValue = next;
        }

        await _db.SaveChangesAsync();
        return (next, null);
    }
}

public record StorefrontInfo(string Mode, int SoldCount, decimal Rating, int ReviewCount);
