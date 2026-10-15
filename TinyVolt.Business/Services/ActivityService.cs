using Microsoft.EntityFrameworkCore;
using TinyVolt.Business.DTOs;
using TinyVolt.DataAccess;

namespace TinyVolt.Business.Services;

public class ActivityService
{
    private readonly TinyVoltContext _db;

    public ActivityService(TinyVoltContext db)
    {
        _db = db;
    }

    public async Task RecordVisitAsync(string ipAddress)
    {
        var ip = CleanIp(ipAddress);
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

    public async Task<ActivityDto?> ListAsync(int userId)
    {
        var isAdmin = await _db.Users.AnyAsync(u => u.UserID == userId && u.Role == "Admin");

        if (!isAdmin)
        {
            return null;
        }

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

        return new ActivityDto
        {
            Visits = visits,
            CartEvents = carts
        };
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
