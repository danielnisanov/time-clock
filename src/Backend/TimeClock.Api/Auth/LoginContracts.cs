using System.ComponentModel.DataAnnotations;

namespace TimeClock.Api.Auth;

public sealed class LoginRequest
{
    [Required]
    [MaxLength(64)]
    public string? Username { get; init; }

    /// <summary>The length limit also bounds the hashing cost.</summary>
    [Required]
    [MaxLength(256)]
    public string? Password { get; init; }
}

public sealed record LoginResponse(string AccessToken, string TokenType, DateTime ExpiresAtUtc, string DisplayName);
