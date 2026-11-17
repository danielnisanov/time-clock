using System.ComponentModel.DataAnnotations;

namespace TimeClock.Api.Auth;

/// <summary>JWT settings (Decision 11). Validated at startup.</summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";

    [Required]
    public string Issuer { get; set; } = "time-clock-api";

    [Required]
    public string Audience { get; set; } = "time-clock-web";

    [Range(1, 24)]
    public int LifetimeHours { get; set; } = 12;

    /// <summary>
    /// Base64, at least <see cref="JwtSigningKey.MinimumKeyBytes"/> bytes. Required outside
    /// Development. Never committed (CLAUDE.md rule 2) and never logged.
    /// </summary>
    public string? SigningKey { get; set; }
}
