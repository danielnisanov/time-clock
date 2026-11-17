using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using TimeClock.Api.Data;

namespace TimeClock.Api.Auth;

public static class AuthServiceCollectionExtensions
{
    /// <summary>
    /// JWT bearer authentication and an authenticated-by-default fallback policy (Decision 11).
    /// Token lifetime validation happens inside the JwtBearer library, not in this code.
    /// </summary>
    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        services.AddOptions<JwtOptions>()
            .Bind(configuration.GetSection(JwtOptions.SectionName))
            .ValidateDataAnnotations()
            .Validate<IHostEnvironment>(
                (options, environment) =>
                    JwtSigningKey.TryDecode(options.SigningKey, out _)
                    || (environment.IsDevelopment() && string.IsNullOrWhiteSpace(options.SigningKey)),
                $"Jwt:SigningKey must be a base64 value of at least {JwtSigningKey.MinimumKeyBytes} bytes. "
                + "It is required outside Development.")
            .ValidateOnStart();

        services.AddSingleton<JwtSigningKey>();
        services.AddSingleton<TokenService>();
        services.AddSingleton<PasswordVerifier>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
            .Configure<IOptions<JwtOptions>, JwtSigningKey>((bearer, jwt, signingKey) =>
            {
                bearer.MapInboundClaims = false;
                // Do not tell clients why a token was rejected.
                bearer.IncludeErrorDetails = false;
                bearer.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwt.Value.Issuer,
                    ValidateAudience = true,
                    ValidAudience = jwt.Value.Audience,
                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = signingKey.Key,
                    ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
                    RequireSignedTokens = true,
                    RequireExpirationTime = true,
                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.FromMinutes(1),
                    NameClaimType = "name",
                };
                bearer.Events = new JwtBearerEvents
                {
                    // Decision 1 and 11: a valid token of an employee that no longer exists gets 401.
                    OnTokenValidated = async context =>
                    {
                        if (context.Principal is null || !context.Principal.TryGetEmployeeId(out var employeeId))
                        {
                            context.Fail("The token has no valid employee id.");
                            return;
                        }

                        var db = context.HttpContext.RequestServices.GetRequiredService<TimeClockDbContext>();
                        if (!await db.Employees.AnyAsync(e => e.Id == employeeId, context.HttpContext.RequestAborted))
                        {
                            context.Fail("The employee no longer exists.");
                        }
                    },
                };
            });

        services.AddAuthorizationBuilder()
            .SetFallbackPolicy(new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

        return services;
    }
}
