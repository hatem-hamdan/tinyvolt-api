using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using TinyVolt.Business;
using TinyVolt.Business.DTOs;
using TinyVolt.Business.Services;

namespace TinyVolt.Api.Controllers;

[ApiController]
[Route("api/auth")]
public class AuthController : ControllerBase
{
    private readonly AuthService _auth;
    private readonly GoogleSettings _google;
    private readonly PayPalSettings _paypal;
    private readonly TamPaySettings _tampay;

    public AuthController(AuthService auth, GoogleSettings google, PayPalSettings paypal, TamPaySettings tampay)
    {
        _auth = auth;
        _google = google;
        _paypal = paypal;
        _tampay = tampay;
    }

    [HttpGet("config")]
    public IActionResult Config()
    {
        return Ok(new
        {
            googleClientId = _google.ClientId,
            paypalClientId = _paypal.ClientId,
            tampayEnabled = _tampay.IsConfigured
        });
    }

    [EnableRateLimiting("auth")]
    [HttpPost("google")]
    public async Task<IActionResult> Google(GoogleLoginRequest request)
    {
        if (string.IsNullOrWhiteSpace(_google.ClientId))
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "Google sign-in is not configured yet." });
        }

        var result = await _auth.GoogleLoginAsync(request.IdToken);

        if (result is null)
        {
            return Unauthorized(new { message = "Google sign-in failed. Please try again." });
        }

        return Ok(result);
    }

    [EnableRateLimiting("auth")]
    [HttpPost("register")]
    public async Task<IActionResult> Register(RegisterRequest request)
    {
        var result = await _auth.RegisterAsync(request);

        if (result is null)
        {
            return Conflict(new { message = "An account with this email already exists." });
        }

        return Ok(result);
    }

    [EnableRateLimiting("auth")]
    [HttpPost("login")]
    public async Task<IActionResult> Login(LoginRequest request)
    {
        var result = await _auth.LoginAsync(request);

        if (result is null)
        {
            return Unauthorized(new { message = "Email or password is incorrect." });
        }

        return Ok(result);
    }

    [EnableRateLimiting("auth")]
    [HttpPost("forgot")]
    public async Task<IActionResult> Forgot(ForgotPasswordRequest request)
    {
        var sent = await _auth.RequestPasswordResetAsync(request.Email);

        if (!sent)
        {
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new { message = "Could not send the reset email. Try again in a minute." });
        }

        return Ok(new { message = "If an account exists for that email, we sent a reset link. It expires in 30 minutes." });
    }

    [EnableRateLimiting("auth")]
    [HttpPost("reset")]
    public async Task<IActionResult> Reset(ResetPasswordRequest request)
    {
        var result = await _auth.ResetPasswordAsync(request.Token, request.Password);

        if (result is null)
        {
            return BadRequest(new { message = "This reset link is invalid or has expired." });
        }

        return Ok(result);
    }

    [Authorize]
    [HttpGet("me")]
    public async Task<IActionResult> Me()
    {
        if (!int.TryParse(User.FindFirstValue(ClaimTypes.NameIdentifier), out var userId))
        {
            return Unauthorized();
        }

        var user = await _auth.GetUserAsync(userId);

        return user is null ? Unauthorized() : Ok(user);
    }
}
