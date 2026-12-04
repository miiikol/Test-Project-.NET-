using System.ComponentModel.DataAnnotations;

namespace Maintenance.Api.Models;

public sealed class LoginRequest
{
    [Required(ErrorMessage = "Username 不能为空")]
    [StringLength(50, MinimumLength = 3, ErrorMessage = "Username 长度必须在 3-50 个字符之间")]
    public string Username { get; set; } = string.Empty;

    [Required(ErrorMessage = "Password 不能为空")]
    [StringLength(100, MinimumLength = 6, ErrorMessage = "Password 长度必须在 6-100 个字符之间")]
    public string Password { get; set; } = string.Empty;
}

public sealed record LoginUser(string Username, string Role);

public sealed record LoginResponse(string AccessToken, string TokenType, DateTime ExpiresAt, LoginUser User);

public sealed record LoginResult(string AccessToken, DateTime ExpiresAt, string Username, string Role);
