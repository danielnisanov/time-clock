using System.Globalization;
using System.Security.Claims;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using TimeClock.Api.Employees;

namespace TimeClock.Api.Auth;

public sealed record IssuedToken(string AccessToken, DateTime ExpiresAtUtc);

/// <summary>Issues access tokens (Decision 11).</summary>
public sealed class TokenService(JwtSigningKey signingKey, IOptions<JwtOptions> options)
{
    private readonly JsonWebTokenHandler _handler = new() { SetDefaultTimesOnTokenCreation = false };

    public IssuedToken Issue(Employee employee)
    {
        var settings = options.Value;

#pragma warning disable RS0030 // CLAUDE.md rule 1 exception: jwt-lifetime - token issue and expiry times (authentication, not attendance)
        var issuedAtUtc = DateTime.UtcNow;
#pragma warning restore RS0030
        var expiresAtUtc = issuedAtUtc.AddHours(settings.LifetimeHours);

        var token = _handler.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = settings.Issuer,
            Audience = settings.Audience,
            IssuedAt = issuedAtUtc,
            NotBefore = issuedAtUtc,
            Expires = expiresAtUtc,
            Subject = new ClaimsIdentity(
            [
                new Claim(JwtRegisteredClaimNames.Sub, employee.Id.ToString(CultureInfo.InvariantCulture)),
                new Claim(JwtRegisteredClaimNames.Name, employee.DisplayName),
                new Claim(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            ]),
            SigningCredentials = new SigningCredentials(signingKey.Key, SecurityAlgorithms.HmacSha256),
        });

        return new IssuedToken(token, expiresAtUtc);
    }
}
