using System.Diagnostics.CodeAnalysis;
using System.Security.Cryptography;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;

namespace TimeClock.Api.Auth;

/// <summary>
/// The HS256 signing key. Comes from configuration; in Development only, a random in-memory
/// key is generated when none is configured (Decision 11). Outside Development, options
/// validation stops startup before this class is ever created without a valid key.
/// </summary>
public sealed class JwtSigningKey
{
    public const int MinimumKeyBytes = 32;

    public JwtSigningKey(IOptions<JwtOptions> options, IHostEnvironment environment, ILogger<JwtSigningKey> logger)
    {
        if (TryDecode(options.Value.SigningKey, out var configured))
        {
            Key = new SymmetricSecurityKey(configured);
        }
        else if (environment.IsDevelopment())
        {
            Key = new SymmetricSecurityKey(RandomNumberGenerator.GetBytes(MinimumKeyBytes));
            logger.LogWarning(
                "No Jwt:SigningKey is configured. Development uses a random in-memory signing key; "
                + "all tokens become invalid when the API restarts.");
        }
        else
        {
            throw new InvalidOperationException("Jwt:SigningKey is missing or invalid.");
        }
    }

    public SymmetricSecurityKey Key { get; }

    public static bool TryDecode(string? base64, [NotNullWhen(true)] out byte[]? bytes)
    {
        bytes = null;
        if (string.IsNullOrWhiteSpace(base64))
        {
            return false;
        }

        try
        {
            bytes = Convert.FromBase64String(base64);
        }
        catch (FormatException)
        {
            return false;
        }

        return bytes.Length >= MinimumKeyBytes;
    }
}
