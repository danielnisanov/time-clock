using System.Security.Claims;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace TimeClock.Api.Tests.Api;

/// <summary>
/// Hand-made tokens for the rejection tests. All times are fixed literals; nothing reads a clock.
/// </summary>
internal static class TestTokens
{
    public static readonly DateTime LongAgo = new(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
    public static readonly DateTime StillLongAgo = new(2020, 1, 2, 0, 0, 0, DateTimeKind.Utc);
    public static readonly DateTime FarFuture = new(2099, 1, 1, 0, 0, 0, DateTimeKind.Utc);

    public static string Create(
        byte[] key,
        int employeeId,
        DateTime notBefore,
        DateTime expires,
        string issuer = "time-clock-api",
        string audience = "time-clock-web") =>
        new JsonWebTokenHandler { SetDefaultTimesOnTokenCreation = false }.CreateToken(new SecurityTokenDescriptor
        {
            Issuer = issuer,
            Audience = audience,
            IssuedAt = notBefore,
            NotBefore = notBefore,
            Expires = expires,
            Subject = new ClaimsIdentity([new Claim("sub", employeeId.ToString())]),
            SigningCredentials = new SigningCredentials(new SymmetricSecurityKey(key), SecurityAlgorithms.HmacSha256),
        });

    /// <summary>Changes the "sub" claim in the payload but keeps the original signature.</summary>
    public static string WithTamperedSubject(string token, int newEmployeeId)
    {
        var parts = token.Split('.');
        var payload = JsonNode.Parse(Base64UrlEncoder.Decode(parts[1]))!.AsObject();
        payload["sub"] = newEmployeeId.ToString();
        parts[1] = Base64UrlEncoder.Encode(payload.ToJsonString());
        return string.Join('.', parts);
    }

    /// <summary>An unsigned token ("alg": "none") with otherwise valid claims.</summary>
    public static string Unsigned(int employeeId)
    {
        static string Encode(object value) => Base64UrlEncoder.Encode(Encoding.UTF8.GetBytes(JsonSerializer.Serialize(value)));

        var header = Encode(new { alg = "none", typ = "JWT" });
        var payload = Encode(new Dictionary<string, object>
        {
            ["sub"] = employeeId.ToString(),
            ["iss"] = "time-clock-api",
            ["aud"] = "time-clock-web",
            ["nbf"] = new DateTimeOffset(LongAgo).ToUnixTimeSeconds(),
            ["exp"] = new DateTimeOffset(FarFuture).ToUnixTimeSeconds(),
        });
        return $"{header}.{payload}.";
    }
}
