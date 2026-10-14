using Google.Apis.Auth;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;
using TinyVolt.Business.DTOs;
using TinyVolt.DataAccess;

namespace TinyVolt.Business.Services;

public class AuthService
{
    private readonly TinyVoltContext _db;
    private readonly JwtTokenGenerator _jwt;
    private readonly GoogleSettings _google;
    private readonly ILogger<AuthService> _log;

    public AuthService(TinyVoltContext db, JwtTokenGenerator jwt, GoogleSettings google, ILogger<AuthService> log)
    {
        _db = db;
        _jwt = jwt;
        _google = google;
        _log = log;
    }

    public async Task<AuthResponse?> RegisterAsync(RegisterRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        if (await _db.Users.AnyAsync(u => u.Email == email))
        {
            return null;
        }

        var user = new User
        {
            FullName = request.FullName.Trim(),
            Email = email,
            PasswordHash = BCrypt.Net.BCrypt.HashPassword(request.Password),
            Provider = "email",
            Role = "Customer",
            CreatedAt = DateTime.UtcNow
        };

        _db.Users.Add(user);
        await _db.SaveChangesAsync();

        return BuildResponse(user);
    }

    public async Task<AuthResponse?> LoginAsync(LoginRequest request)
    {
        var email = request.Email.Trim().ToLowerInvariant();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email);

        if (user?.PasswordHash is null || !BCrypt.Net.BCrypt.Verify(request.Password, user.PasswordHash))
        {
            _log.LogWarning("Sign-in failed for {Email}", email);
            return null;
        }

        return BuildResponse(user);
    }

    public async Task<AuthResponse?> GoogleLoginAsync(string idToken)
    {
        GoogleJsonWebSignature.Payload payload;

        try
        {
            payload = await GoogleJsonWebSignature.ValidateAsync(idToken, new GoogleJsonWebSignature.ValidationSettings
            {
                Audience = new[] { _google.ClientId }
            });
        }
        catch (InvalidJwtException)
        {
            return null;
        }

        if (!payload.EmailVerified)
        {
            return null;
        }

        var email = payload.Email.Trim().ToLowerInvariant();

        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == email);

        if (user is null)
        {
            user = new User
            {
                FullName = string.IsNullOrWhiteSpace(payload.Name) ? email.Split('@')[0] : payload.Name.Trim(),
                Email = email,
                Provider = "google",
                Role = "Customer",
                CreatedAt = DateTime.UtcNow
            };

            _db.Users.Add(user);
            await _db.SaveChangesAsync();
        }

        return BuildResponse(user);
    }

    public async Task<UserDto?> GetUserAsync(int userId)
    {
        var user = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.UserID == userId);

        return user is null ? null : ToDto(user);
    }

    private AuthResponse BuildResponse(User user)
    {
        var (token, expiresAt) = _jwt.Create(user);

        return new AuthResponse
        {
            Token = token,
            ExpiresAt = expiresAt,
            User = ToDto(user)
        };
    }

    private static UserDto ToDto(User user) => new()
    {
        UserID = user.UserID,
        FullName = user.FullName,
        Email = user.Email,
        Provider = user.Provider,
        Role = string.IsNullOrWhiteSpace(user.Role) ? "Customer" : user.Role
    };
}
