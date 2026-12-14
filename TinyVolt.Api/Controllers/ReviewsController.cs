using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyVolt.Business.DTOs;
using TinyVolt.Business.Services;

namespace TinyVolt.Api.Controllers;

[ApiController]
[Route("api/reviews")]
public class ReviewsController : ControllerBase
{
    private readonly ReviewService _reviews;

    public ReviewsController(ReviewService reviews)
    {
        _reviews = reviews;
    }

    [HttpGet]
    public async Task<IActionResult> List([FromQuery] string storefront = StorefrontService.Mini)
    {
        var userId = int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var id) ? id : (int?)null;
        return Ok(new { items = await _reviews.ListAsync(storefront, userId) });
    }

    [Authorize]
    [EnableRateLimiting("activity")]
    [HttpPost]
    public async Task<IActionResult> Create(CreateReviewRequest request)
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Unauthorized();
        }

        var (review, error) = await _reviews.CreateAsync(userId, request);

        if (review is null)
        {
            return BadRequest(new { message = error });
        }

        return Ok(review);
    }
}
