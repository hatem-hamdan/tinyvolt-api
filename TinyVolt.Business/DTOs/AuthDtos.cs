using System.ComponentModel.DataAnnotations;

namespace TinyVolt.Business.DTOs;

public class RegisterRequest
{
    [Required]
    [StringLength(100, MinimumLength = 2)]
    public string FullName { get; set; } = "";

    [Required]
    [EmailAddress]
    [StringLength(255)]
    public string Email { get; set; } = "";

    [Required]
    [StringLength(100, MinimumLength = 8)]
    public string Password { get; set; } = "";
}

public class LoginRequest
{
    [Required]
    [EmailAddress]
    public string Email { get; set; } = "";

    [Required]
    public string Password { get; set; } = "";
}

public class GoogleLoginRequest
{
    [Required]
    public string IdToken { get; set; } = "";
}

public class ForgotPasswordRequest
{
    [Required]
    [EmailAddress]
    [StringLength(255)]
    public string Email { get; set; } = "";
}

public class ResetPasswordRequest
{
    [Required]
    [StringLength(200, MinimumLength = 20)]
    public string Token { get; set; } = "";

    [Required]
    [StringLength(100, MinimumLength = 8)]
    public string Password { get; set; } = "";
}

public class UserDto
{
    public int UserID { get; set; }

    public string FullName { get; set; } = "";

    public string Email { get; set; } = "";

    public string Provider { get; set; } = "";

    public string Role { get; set; } = "Customer";
}

public class AuthResponse
{
    public string Token { get; set; } = "";

    public DateTime ExpiresAt { get; set; }

    public UserDto User { get; set; } = new();
}
