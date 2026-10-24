using Microsoft.EntityFrameworkCore;
using TinyVolt.Business.DTOs;
using TinyVolt.DataAccess;

namespace TinyVolt.Business.Services;

public class ReviewService
{
    private readonly TinyVoltContext _db;

    public ReviewService(TinyVoltContext db)
    {
        _db = db;
    }

    public async Task<List<ReviewDto>> ListAsync(string storefront, int? userId = null)
    {
        var mode = storefront == StorefrontService.Main ? StorefrontService.Main : StorefrontService.Mini;

        var rows = await _db.ProductReviews
            .AsNoTracking()
            .Include(r => r.User)
            .Where(r => r.Storefront == mode)
            .OrderByDescending(r => r.CreatedAt)
            .ToListAsync();

        return rows.Select(row => Map(row, userId)).ToList();
    }

    public async Task<(ReviewDto? Review, string? Error)> CreateAsync(int userId, CreateReviewRequest request)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserID == userId);

        if (user is null)
        {
            return (null, "Sign in to leave a review.");
        }

        var mode = request.Storefront == StorefrontService.Main ? StorefrontService.Main : StorefrontService.Mini;
        var text = request.Text.Trim();

        if (text.Length < 8)
        {
            return (null, "Write a short review.");
        }

        var exists = await _db.ProductReviews.AnyAsync(r => r.UserID == userId && r.Storefront == mode);

        if (exists)
        {
            return (null, "You already reviewed this.");
        }

        var row = new ProductReview
        {
            UserID = userId,
            Storefront = mode,
            Stars = (byte)Math.Clamp(request.Stars, 1, 5),
            Body = text,
            CreatedAt = DateTime.UtcNow,
        };

        _db.ProductReviews.Add(row);
        await _db.SaveChangesAsync();

        row.User = user;
        return (Map(row, userId), null);
    }

    private static ReviewDto Map(ProductReview row, int? userId)
    {
        var name = string.IsNullOrWhiteSpace(row.User?.FullName) ? "NexuvoSaudi" : row.User.FullName.Trim();

        return new ReviewDto
        {
            ReviewId = row.ReviewID,
            Name = name,
            Letter = name[..1].ToUpper(),
            Stars = row.Stars,
            Text = row.Body,
            Mine = userId.HasValue && row.UserID == userId,
        };
    }
}
