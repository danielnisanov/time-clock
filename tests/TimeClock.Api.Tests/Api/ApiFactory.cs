using System.Net.Http.Headers;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using TimeClock.Api.Auth;
using TimeClock.Api.Employees;
using TimeClock.Api.Time;

namespace TimeClock.Api.Tests.Api;

/// <summary>
/// Hosts the real API in memory (environment "Testing" by default: no auto-migration, no
/// seed). The time source is replaced by <see cref="FakeAuthoritativeTimeProvider"/>.
/// The JWT signing key is random per factory, so no key is ever committed (CLAUDE.md rule 2).
/// </summary>
public sealed class ApiFactory(string connectionString, ApiFactoryOptions? options = null)
    : WebApplicationFactory<Program>
{
    private readonly ApiFactoryOptions _options = options ?? new ApiFactoryOptions();

    public FakeAuthoritativeTimeProvider Time { get; } = new();

    public CapturingLoggerProvider Logs { get; } = new();

    public byte[] SigningKeyBytes { get; } = RandomNumberGenerator.GetBytes(JwtSigningKey.MinimumKeyBytes);

    /// <summary>A client that sends a real token issued by the app for <paramref name="employee"/>.</summary>
    public HttpClient CreateClientFor(Employee employee)
    {
        var client = CreateClient();
        var token = Services.GetRequiredService<TokenService>().Issue(employee).AccessToken;
        client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(_options.Environment);
        builder.UseSetting("ConnectionStrings:TimeClock", connectionString);
        if (!_options.Settings.ContainsKey("Jwt:SigningKey"))
        {
            builder.UseSetting("Jwt:SigningKey", Convert.ToBase64String(SigningKeyBytes));
        }

        foreach (var (key, value) in _options.Settings)
        {
            builder.UseSetting(key, value);
        }

        builder.ConfigureLogging(logging => logging.AddProvider(Logs));
        builder.ConfigureTestServices(services =>
        {
            services.RemoveAll<IAuthoritativeTimeProvider>();
            services.AddSingleton<IAuthoritativeTimeProvider>(Time);

            if (_options.IncludeProbeController)
            {
                services.AddControllers().AddApplicationPart(typeof(ProbeController).Assembly);
            }
        });
    }
}

public sealed class ApiFactoryOptions
{
    public string Environment { get; init; } = "Testing";

    public bool IncludeProbeController { get; init; }

    /// <summary>Extra settings. Setting "Jwt:SigningKey" (even to an empty value) replaces the random test key.</summary>
    public Dictionary<string, string?> Settings { get; init; } = [];
}
