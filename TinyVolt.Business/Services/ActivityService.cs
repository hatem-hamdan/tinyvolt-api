using Microsoft.EntityFrameworkCore;
using TinyVolt.Business.DTOs;
using TinyVolt.DataAccess;

namespace TinyVolt.Business.Services;

public class ActivityService
{
    private const string OwnerIpsKey = "OwnerIps";

    private readonly TinyVoltContext _db;

    public ActivityService(TinyVoltContext db)
    {
        _db = db;
    }

    public async Task RecordVisitAsync(string ipAddress, int? userId = null)
    {
        var ip = CleanIp(ipAddress);

        if (userId is not null && await IsAdminAsync(userId))
        {
            return;
        }

        // The owner's own devices (remembered when the admin board opens) are not visitors.
        if ((await ReadOwnerIpsAsync()).Contains(ip))
        {
            return;
        }

        var since = DateTime.UtcNow.AddHours(-6);

        if (await _db.Visits.AnyAsync(v => v.IpAddress == ip && v.CreatedAt >= since))
        {
            return;
        }

        _db.Visits.Add(new Visit
        {
            IpAddress = ip,
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
    }

    // The owner (admin account, or one of the owner's remembered internet connections).
    // Ad events from the owner are not sent, so tests don't count as customers.
    public async Task<bool> IsOwnerAsync(string ipAddress, int? userId)
    {
        if (await IsAdminAsync(userId))
        {
            return true;
        }

        var ip = CleanIp(ipAddress);
        return ip != "unknown" && (await ReadOwnerIpsAsync()).Contains(ip);
    }

    // Same check for an order: placed by the admin account, or from an owner connection.
    public async Task<bool> IsOwnerOrderAsync(string orderNumber, string? ipAddress)
    {
        var userId = await _db.Orders
            .AsNoTracking()
            .Where(o => o.OrderNumber == orderNumber)
            .Select(o => (int?)o.UserID)
            .FirstOrDefaultAsync();

        return await IsOwnerAsync(ipAddress ?? "", userId);
    }

    public async Task<(bool Ok, string? Error)> RecordCartAsync(CartEventRequest request, string ipAddress, int? userId)
    {
        var variantExists = await _db.Variants.AnyAsync(v => v.VariantID == request.VariantID);

        if (!variantExists)
        {
            return (false, "That item is not available.");
        }

        if (userId is not null && !await _db.Users.AnyAsync(u => u.UserID == userId))
        {
            userId = null;
        }

        var ip = CleanIp(ipAddress);

        if (userId is not null && await IsAdminAsync(userId))
        {
            return (true, null);
        }

        if ((await ReadOwnerIpsAsync()).Contains(ip))
        {
            return (true, null);
        }

        var since = DateTime.UtcNow.AddHours(-1);
        var recent = await _db.CartEvents.CountAsync(c => c.IpAddress == ip && c.CreatedAt >= since);

        if (recent >= 20)
        {
            return (true, null);
        }

        _db.CartEvents.Add(new CartEvent
        {
            UserID = userId,
            VariantID = request.VariantID,
            Quantity = request.Quantity,
            IpAddress = ip,
            CreatedAt = DateTime.UtcNow
        });
        await _db.SaveChangesAsync();
        return (true, null);
    }

    public async Task<ActivityDto?> ListAsync(int userId, string ipAddress)
    {
        if (!await IsAdminAsync(userId))
        {
            return null;
        }

        await RememberOwnerIpAsync(CleanIp(ipAddress));
        var ownerIps = await ReadOwnerIpsAsync();

        var visits = await _db.Visits
            .OrderByDescending(v => v.CreatedAt)
            .Take(100)
            .Select(v => new VisitDto
            {
                VisitID = v.VisitID,
                IpAddress = v.IpAddress,
                CreatedAt = v.CreatedAt
            })
            .ToListAsync();

        foreach (var visit in visits)
        {
            visit.Mine = ownerIps.Contains(visit.IpAddress);
        }

        var carts = await _db.CartEvents
            .OrderByDescending(c => c.CreatedAt)
            .Take(100)
            .Select(c => new CartEventDto
            {
                CartEventID = c.CartEventID,
                Email = c.User != null ? c.User.Email : null,
                Color = c.Variant.Color,
                Capacity = c.Variant.Capacity,
                Quantity = c.Quantity,
                IpAddress = c.IpAddress,
                CreatedAt = c.CreatedAt
            })
            .ToListAsync();

        foreach (var cart in carts)
        {
            cart.Mine = !string.IsNullOrWhiteSpace(cart.IpAddress) && ownerIps.Contains(cart.IpAddress);
        }

        return new ActivityDto
        {
            Visits = visits,
            CartEvents = carts
        };
    }

    private async Task<bool> IsAdminAsync(int? userId)
    {
        return userId is > 0 && await _db.Users.AnyAsync(u => u.UserID == userId && u.Role == "Admin");
    }

    private async Task RememberOwnerIpAsync(string ip)
    {
        if (ip.Length == 0 || ip == "unknown")
        {
            return;
        }

        var row = await _db.StoreSettings.FirstOrDefaultAsync(s => s.SettingKey == OwnerIpsKey);
        var ips = ParseOwnerIps(row?.SettingValue);

        if (ips.Count > 0 && string.Equals(ips[0], ip, StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        ips.RemoveAll(item => string.Equals(item, ip, StringComparison.OrdinalIgnoreCase));
        ips.Insert(0, ip);

        var value = string.Join(",", ips.Take(8));

        if (value.Length > 200)
        {
            value = string.Join(",", ips.Take(4));
        }

        if (row is null)
        {
            _db.StoreSettings.Add(new StoreSetting { SettingKey = OwnerIpsKey, SettingValue = value });
        }
        else
        {
            row.SettingValue = value;
        }

        await _db.SaveChangesAsync();
    }

    private async Task<HashSet<string>> ReadOwnerIpsAsync()
    {
        var value = await _db.StoreSettings
            .AsNoTracking()
            .Where(s => s.SettingKey == OwnerIpsKey)
            .Select(s => s.SettingValue)
            .FirstOrDefaultAsync();

        return ParseOwnerIps(value).ToHashSet(StringComparer.OrdinalIgnoreCase);
    }

    private static List<string> ParseOwnerIps(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return new List<string>();
        }

        return value
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(ip => ip.Length > 0 && ip.Length <= 45 && ip != "unknown")
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    private static string CleanIp(string ipAddress)
    {
        var ip = (ipAddress ?? "").Trim();

        if (ip.Length == 0 || ip.Length > 45)
        {
            return "unknown";
        }

        return ip;
    }
}
