using System.Security.Cryptography;
using System.Text;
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
    private readonly EmailSettings _email;
    private readonly MailService _mail;
    private readonly ILogger<AuthService> _log;

    public AuthService(
        TinyVoltContext db,
        JwtTokenGenerator jwt,
        GoogleSettings google,
        EmailSettings email,
        MailService mail,
        ILogger<AuthService> log)
    {
        _db = db;
        _jwt = jwt;
        _google = google;
        _email = email;
        _mail = mail;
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

    public async Task<bool> RequestPasswordResetAsync(string email)
    {
        if (!_mail.IsConfigured)
        {
            return false;
        }

        var normalized = email.Trim().ToLowerInvariant();
        var user = await _db.Users.FirstOrDefaultAsync(u => u.Email == normalized);

        if (user is null)
        {
            return true;
        }

        var since = DateTime.UtcNow.AddHours(-1);
        var recent = await _db.PasswordResets.CountAsync(r => r.UserID == user.UserID && r.CreatedAt >= since);

        if (recent >= 3)
        {
            _log.LogWarning("Password reset skipped because the hourly limit was reached.");
            return true;
        }

        var open = await _db.PasswordResets.Where(r => r.UserID == user.UserID && r.UsedAt == null).ToListAsync();

        foreach (var row in open)
        {
            row.UsedAt = DateTime.UtcNow;
        }

        var token = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32))
            .TrimEnd('=')
            .Replace('+', '-')
            .Replace('/', '_');

        _db.PasswordResets.Add(new PasswordReset
        {
            UserID = user.UserID,
            TokenHash = HashToken(token),
            ExpiresAt = DateTime.UtcNow.AddMinutes(30),
            CreatedAt = DateTime.UtcNow
        });

        await _db.SaveChangesAsync();

        var site = _email.SiteUrl.Trim().TrimEnd('/');
        var link = site + "/reset-password?token=" + Uri.EscapeDataString(token);
        var body =
            "Set a new NexuvoSaudi password\n\n" +
            "Open this link. It expires in 30 minutes and works once.\n\n" +
            link + "\n\n" +
            "If you did not ask for this, you can ignore this email.";
        var html =
            "<p>Set a new NexuvoSaudi password.</p>" +
            "<p><a href=\"" + link + "\">Set a new password</a></p>" +
            "<p>This link expires in 30 minutes and works once.</p>" +
            "<p>If you did not ask for this, you can ignore this email.</p>";

        try
        {
            await _mail.SendAsync(user.Email, "Set a new NexuvoSaudi password", body, html);
            return true;
        }
        catch (Exception ex)
        {
            _log.LogError(ex, "Password reset email failed.");
            return false;
        }
    }

    public async Task<AuthResponse?> ResetPasswordAsync(string token, string password)
    {
        if (string.IsNullOrWhiteSpace(token) || token.Length > 200)
        {
            return null;
        }

        var hash = HashToken(token.Trim());
        var row = await _db.PasswordResets
            .Include(r => r.User)
            .FirstOrDefaultAsync(r => r.TokenHash == hash && r.UsedAt == null && r.ExpiresAt > DateTime.UtcNow);

        if (row is null)
        {
            return null;
        }

        var now = DateTime.UtcNow;
        row.UsedAt = now;
        row.User.PasswordHash = BCrypt.Net.BCrypt.HashPassword(password);

        var others = await _db.PasswordResets
            .Where(r => r.UserID == row.UserID && r.ResetID != row.ResetID && r.UsedAt == null)
            .ToListAsync();

        foreach (var other in others)
        {
            other.UsedAt = now;
        }

        await _db.SaveChangesAsync();
        return BuildResponse(row.User);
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

    private static string HashToken(string token)
    {
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(token));
        return Convert.ToHexString(hash).ToLowerInvariant();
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
