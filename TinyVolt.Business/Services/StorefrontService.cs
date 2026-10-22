using Microsoft.EntityFrameworkCore;
using TinyVolt.DataAccess;

namespace TinyVolt.Business.Services;

public class StorefrontService
{
    public const string Main = "main";
    public const string Mini = "mini";
    private const string Key = "Storefront";

    private readonly TinyVoltContext _db;

    public StorefrontService(TinyVoltContext db)
    {
        _db = db;
    }

    public async Task<string> GetAsync()
    {
        var value = await _db.StoreSettings
            .AsNoTracking()
            .Where(s => s.SettingKey == Key)
            .Select(s => s.SettingValue)
            .FirstOrDefaultAsync();

        return value == Mini ? Mini : Main;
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
